create table public.profiles (
    id uuid primary key references auth.users (id) on delete cascade,
    username text not null,
    created_at timestamptz not null default now(),
    constraint profiles_username_format check (username ~ '^[A-Za-z0-9_]{3,24}$')
);

create unique index profiles_username_case_insensitive_idx
    on public.profiles (lower(username));

create table public.friend_requests (
    id uuid primary key default gen_random_uuid(),
    requester_id uuid not null references public.profiles (id) on delete cascade,
    recipient_id uuid not null references public.profiles (id) on delete cascade,
    status text not null default 'pending' check (status in ('pending', 'accepted', 'declined')),
    created_at timestamptz not null default now(),
    constraint friend_requests_not_self check (requester_id <> recipient_id),
    constraint friend_requests_unique_pair unique (requester_id, recipient_id)
);

create table public.shared_habits (
    user_id uuid not null references public.profiles (id) on delete cascade,
    local_id text not null,
    name text not null,
    reason text not null default '',
    schedule_mask integer not null check (schedule_mask between 1 and 127),
    created_date date not null,
    completed_dates text[] not null default '{}',
    is_shared boolean not null default true,
    is_archived boolean not null default false,
    deleted_at timestamptz,
    updated_at timestamptz not null default now(),
    primary key (user_id, local_id)
);

create index friend_requests_recipient_status_idx
    on public.friend_requests (recipient_id, status);
create index shared_habits_user_shared_idx
    on public.shared_habits (user_id, is_shared, is_archived)
    where deleted_at is null;

create function public.create_profile_for_new_user()
returns trigger
language plpgsql
security definer
set search_path = ''
as $$
declare
    chosen_username text;
begin
    chosen_username := new.raw_user_meta_data ->> 'username';
    if chosen_username is null or chosen_username !~ '^[A-Za-z0-9_]{3,24}$' then
        raise exception 'Username must be 3-24 letters, numbers, or underscores';
    end if;

    insert into public.profiles (id, username)
    values (new.id, chosen_username);
    return new;
end;
$$;

create trigger on_auth_user_created
    after insert on auth.users
    for each row execute procedure public.create_profile_for_new_user();

create function public.send_friend_request(target_username text)
returns table (request_id uuid, request_status text)
language plpgsql
security definer
set search_path = ''
as $$
declare
    target_id uuid;
    existing public.friend_requests%rowtype;
    new_request_id uuid;
begin
    if auth.uid() is null then
        raise exception 'Sign in is required';
    end if;

    select p.id into target_id
    from public.profiles p
    where lower(p.username) = lower(trim(target_username))
      and p.id <> auth.uid()
    limit 1;

    if target_id is null then
        raise exception 'No user found with that username';
    end if;

    if exists (
        select 1
        from public.friend_requests r
        where r.status = 'accepted'
          and (
              (r.requester_id = auth.uid() and r.recipient_id = target_id)
              or (r.requester_id = target_id and r.recipient_id = auth.uid())
          )
    ) then
        raise exception 'You are already friends';
    end if;

    select * into existing
    from public.friend_requests r
    where r.requester_id = target_id
      and r.recipient_id = auth.uid()
      and r.status = 'pending'
    for update;

    if found then
        update public.friend_requests
        set status = 'accepted'
        where id = existing.id;
        return query select existing.id, 'accepted'::text;
        return;
    end if;

    select * into existing
    from public.friend_requests r
    where r.requester_id = auth.uid()
      and r.recipient_id = target_id
    for update;

    if found then
        if existing.status = 'accepted' then
            raise exception 'You are already friends';
        elsif existing.status = 'pending' then
            raise exception 'Friend request already sent';
        end if;

        update public.friend_requests
        set status = 'pending', created_at = now()
        where id = existing.id;
        return query select existing.id, 'pending'::text;
        return;
    end if;

    insert into public.friend_requests (requester_id, recipient_id)
    values (auth.uid(), target_id)
    returning id into new_request_id;
    return query select new_request_id, 'pending'::text;
end;
$$;

create function public.respond_to_friend_request(target_request_id uuid, accept_request boolean)
returns boolean
language plpgsql
security definer
set search_path = ''
as $$
begin
    update public.friend_requests
    set status = case when accept_request then 'accepted' else 'declined' end
    where id = target_request_id
      and recipient_id = auth.uid()
      and status = 'pending';
    return found;
end;
$$;

create function public.get_my_connections()
returns table (
    request_id uuid,
    user_id uuid,
    username text,
    status text,
    is_incoming boolean
)
language sql
security definer
set search_path = ''
as $$
    select r.id,
           p.id,
           p.username,
           r.status,
           r.recipient_id = auth.uid()
    from public.friend_requests r
    join public.profiles p
      on p.id = case when r.requester_id = auth.uid() then r.recipient_id else r.requester_id end
    where auth.uid() is not null
      and (r.requester_id = auth.uid() or r.recipient_id = auth.uid())
    order by r.created_at desc;
$$;

alter table public.profiles enable row level security;
alter table public.friend_requests enable row level security;
alter table public.shared_habits enable row level security;

create policy "Users can read and update their own profile"
    on public.profiles for select to authenticated
    using (id = auth.uid());
create policy "Users can update their own profile"
    on public.profiles for update to authenticated
    using (id = auth.uid())
    with check (id = auth.uid());

create policy "Users can read their friend requests"
    on public.friend_requests for select to authenticated
    using (requester_id = auth.uid() or recipient_id = auth.uid());
create policy "Recipients can respond to pending requests"
    on public.friend_requests for update to authenticated
    using (recipient_id = auth.uid() and status = 'pending')
    with check (recipient_id = auth.uid() and status in ('accepted', 'declined'));

create function public.prevent_friend_request_identity_change()
returns trigger
language plpgsql
set search_path = ''
as $$
begin
    if new.requester_id <> old.requester_id or new.recipient_id <> old.recipient_id then
        raise exception 'Friend request participants cannot be changed';
    end if;
    return new;
end;
$$;

create trigger friend_request_identity_immutable
    before update on public.friend_requests
    for each row execute procedure public.prevent_friend_request_identity_change();

create policy "Users can manage their own shared habits"
    on public.shared_habits for all to authenticated
    using (user_id = auth.uid())
    with check (user_id = auth.uid());

create policy "Friends can read explicitly shared active habits"
    on public.shared_habits for select to authenticated
    using (
        is_shared
        and not is_archived
        and deleted_at is null
        and exists (
            select 1
            from public.friend_requests r
            where r.status = 'accepted'
              and (
                  (r.requester_id = auth.uid() and r.recipient_id = shared_habits.user_id)
                  or (r.recipient_id = auth.uid() and r.requester_id = shared_habits.user_id)
              )
        )
    );

revoke all on function public.send_friend_request(text) from public;
revoke all on function public.respond_to_friend_request(uuid, boolean) from public;
revoke all on function public.get_my_connections() from public;
grant execute on function public.send_friend_request(text) to authenticated;
grant execute on function public.respond_to_friend_request(uuid, boolean) to authenticated;
grant execute on function public.get_my_connections() to authenticated;
grant select, update on public.profiles to authenticated;
grant select, update on public.friend_requests to authenticated;
grant select, insert, update, delete on public.shared_habits to authenticated;
