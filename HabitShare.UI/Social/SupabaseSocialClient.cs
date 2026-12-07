using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using HabitShare.Core;

namespace HabitShare.UI.Social;

public sealed class SupabaseSocialClient : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly HttpClient _httpClient = new();
    private readonly SemaphoreSlim _tokenGate = new(1, 1);
    private readonly string _baseUrl;
    private readonly string _anonKey;
    private string? _accessToken;
    private string? _refreshToken;
    private string? _email;
    private DateTimeOffset _accessTokenExpiresAt = DateTimeOffset.MinValue;

    public SupabaseSocialClient(SupabaseSettings settings)
    {
        if (!settings.IsConfigured)
        {
            throw new ArgumentException("Enter a valid HTTPS Supabase URL and public anon key.", nameof(settings));
        }

        _baseUrl = settings.Url.TrimEnd('/');
        _anonKey = settings.AnonKey.Trim();
    }

    public string? UserId { get; private set; }

    public string? Email => _email;

    /// <summary>Raised when a sign-in or token refresh changes the stored session.</summary>
    public event EventHandler? SessionChanged;

    public bool IsSignedIn => !string.IsNullOrWhiteSpace(_accessToken) && UserId is not null;

    public SupabaseSession? Session => IsSignedIn && !string.IsNullOrWhiteSpace(_refreshToken)
        ? new SupabaseSession(
            _accessToken!,
            _refreshToken!,
            UserId!,
            _email ?? string.Empty,
            _accessTokenExpiresAt)
        : null;

    public async Task<bool> SignUpAsync(string email, string password, string username, CancellationToken cancellationToken = default)
    {
        var response = await SendAsync<AuthResponse>(
            HttpMethod.Post,
            "auth/v1/signup",
            new
            {
                email,
                password,
                data = new { username }
            },
            authenticated: false,
            cancellationToken);

        if (response?.AccessToken is null || response.User?.Id is null)
        {
            return false;
        }

        SetSession(response, email);
        return true;
    }

    public async Task SignInAsync(string email, string password, CancellationToken cancellationToken = default)
    {
        var response = await SendAsync<AuthResponse>(
            HttpMethod.Post,
            "auth/v1/token?grant_type=password",
            new { email, password },
            authenticated: false,
            cancellationToken);

        SetSession(response, email);
    }

    /// <summary>
    /// Re-establishes a previous session with its refresh token. Returns false
    /// when the token was revoked or the project no longer accepts it.
    /// </summary>
    public async Task<bool> RestoreSessionAsync(SupabaseSession session, CancellationToken cancellationToken = default)
    {
        if (!session.CanRefresh)
        {
            return false;
        }

        _refreshToken = session.RefreshToken;
        _email = session.Email;
        UserId = session.UserId;

        try
        {
            await RefreshAccessTokenAsync(cancellationToken);
            return IsSignedIn;
        }
        catch
        {
            SignOut();
            return false;
        }
    }

    public void SignOut()
    {
        _accessToken = null;
        _refreshToken = null;
        _email = null;
        UserId = null;
        _accessTokenExpiresAt = DateTimeOffset.MinValue;
    }

    public async Task<IReadOnlyList<FriendConnection>> GetConnectionsAsync(CancellationToken cancellationToken = default)
        => await SendAsync<List<FriendConnection>>(
            HttpMethod.Post,
            "rest/v1/rpc/get_my_connections",
            new { },
            authenticated: true,
            cancellationToken) ?? [];

    public async Task SendFriendRequestAsync(string username, CancellationToken cancellationToken = default)
    {
        _ = await SendAsync<List<FriendRequestResult>>(
            HttpMethod.Post,
            "rest/v1/rpc/send_friend_request",
            new { target_username = username },
            authenticated: true,
            cancellationToken);
    }

    public async Task RespondToFriendRequestAsync(string requestId, bool accept, CancellationToken cancellationToken = default)
    {
        _ = await SendAsync<bool>(
            HttpMethod.Post,
            "rest/v1/rpc/respond_to_friend_request",
            new { target_request_id = requestId, accept_request = accept },
            authenticated: true,
            cancellationToken);
    }

    public async Task<IReadOnlyList<SharedHabitRecord>> GetSharedHabitsAsync(
        IReadOnlyCollection<string> friendUserIds,
        CancellationToken cancellationToken = default)
    {
        if (friendUserIds.Count == 0)
        {
            return [];
        }

        var ids = string.Join(",", friendUserIds.Select(id => $"\"{id}\""));
        var path = "rest/v1/shared_habits"
            + "?select=user_id,local_id,name,reason,schedule_mask,created_date,completed_dates,is_shared,is_archived,deleted_at,updated_at"
            + $"&user_id=in.({Uri.EscapeDataString(ids)})"
            + "&is_shared=eq.true&is_archived=eq.false&deleted_at=is.null&order=user_id,name";

        return await SendAsync<List<SharedHabitRecord>>(
            HttpMethod.Get,
            path,
            body: null,
            authenticated: true,
            cancellationToken) ?? [];
    }

    /// <summary>
    /// Downloads every habit owned by the signed-in user, including private and
    /// archived ones, so the phone and the PC can converge on the same data.
    /// </summary>
    public async Task<IReadOnlyList<SharedHabitRecord>> GetMyHabitsAsync(CancellationToken cancellationToken = default)
    {
        EnsureSignedIn();
        await EnsureAccessTokenAsync(cancellationToken);

        var path = "rest/v1/shared_habits"
            + "?select=user_id,local_id,name,reason,schedule_mask,created_date,completed_dates,is_shared,is_archived,deleted_at,updated_at"
            + $"&user_id=eq.{Uri.EscapeDataString(UserId!)}"
            + "&order=local_id";

        return await SendAsync<List<SharedHabitRecord>>(
            HttpMethod.Get,
            path,
            body: null,
            authenticated: true,
            cancellationToken) ?? [];
    }

    public async Task SyncHabitsAsync(IEnumerable<Habit> habits, CancellationToken cancellationToken = default)
    {
        EnsureSignedIn();
        await EnsureAccessTokenAsync(cancellationToken);

        var localHabits = habits.ToList();
        var records = localHabits.Select(habit => new SharedHabitRecord
        {
            UserId = UserId!,
            LocalId = habit.Id,
            Name = habit.Name,
            Reason = habit.Reason,
            ScheduleMask = habit.ScheduleMask,
            CreatedDate = habit.CreatedDate,
            CompletedDates = habit.CompletedDates.Order(StringComparer.Ordinal).ToArray(),
            IsShared = habit.ShareWithFriends,
            IsArchived = habit.IsArchived,
            DeletedAt = habit.DeletedAt,
            UpdatedAt = habit.UpdatedAt
        }).ToList();

        if (records.Count > 0)
        {
            var payload = JsonSerializer.Serialize(records, JsonOptions);
            using var request = CreateRequest(
                HttpMethod.Post,
                "rest/v1/shared_habits?on_conflict=user_id,local_id",
                authenticated: true);
            request.Headers.TryAddWithoutValidation("Prefer", "resolution=merge-duplicates,return=minimal");
            request.Content = new StringContent(payload, Encoding.UTF8, "application/json");
            using var response = await _httpClient.SendAsync(request, cancellationToken);
            await EnsureSuccessAsync(response, cancellationToken);
        }

    }

    private void SetSession(AuthResponse? response, string email)
    {
        if (response is null
            || string.IsNullOrWhiteSpace(response.AccessToken)
            || string.IsNullOrWhiteSpace(response.User?.Id))
        {
            throw new InvalidOperationException(
                "No active session was returned. If this is a new account, confirm your email and sign in.");
        }

        _accessToken = response.AccessToken;
        _refreshToken = response.RefreshToken ?? _refreshToken;
        _email = string.IsNullOrWhiteSpace(response.User.Email) ? email : response.User.Email;
        UserId = response.User.Id;
        _accessTokenExpiresAt = DateTimeOffset.UtcNow.AddSeconds(
            response.ExpiresIn > 0 ? response.ExpiresIn : 3600);
        SessionChanged?.Invoke(this, EventArgs.Empty);
    }

    private async Task EnsureAccessTokenAsync(CancellationToken cancellationToken)
    {
        EnsureSignedIn();
        if (string.IsNullOrWhiteSpace(_refreshToken)
            || _accessTokenExpiresAt > DateTimeOffset.UtcNow.AddSeconds(60))
        {
            return;
        }

        await _tokenGate.WaitAsync(cancellationToken);
        try
        {
            // Another request may have refreshed the token while this one waited.
            if (_accessTokenExpiresAt > DateTimeOffset.UtcNow.AddSeconds(60))
            {
                return;
            }

            await RefreshAccessTokenAsync(cancellationToken);
        }
        catch
        {
            SignOut();
            throw;
        }
        finally
        {
            _tokenGate.Release();
        }
    }

    private async Task RefreshAccessTokenAsync(CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(_refreshToken))
        {
            throw new InvalidOperationException("The saved session cannot be refreshed. Sign in again.");
        }

        var response = await SendAsync<AuthResponse>(
            HttpMethod.Post,
            "auth/v1/token?grant_type=refresh_token",
            new { refresh_token = _refreshToken },
            authenticated: false,
            cancellationToken);

        SetSession(response, _email ?? string.Empty);
    }

    private async Task<T?> SendAsync<T>(
        HttpMethod method,
        string path,
        object? body,
        bool authenticated,
        CancellationToken cancellationToken)
    {
        if (authenticated)
        {
            await EnsureAccessTokenAsync(cancellationToken);
        }

        using var request = CreateRequest(method, path, authenticated);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body, options: JsonOptions);
        }

        using var response = await _httpClient.SendAsync(request, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        if (response.Content.Headers.ContentLength == 0
            || response.StatusCode == System.Net.HttpStatusCode.NoContent)
        {
            return default;
        }

        return await response.Content.ReadFromJsonAsync<T>(JsonOptions, cancellationToken);
    }

    private HttpRequestMessage CreateRequest(HttpMethod method, string path, bool authenticated)
    {
        EnsureSignedInWhenRequired(authenticated);
        var request = new HttpRequestMessage(method, $"{_baseUrl}/{path}");
        request.Headers.Add("apikey", _anonKey);
        if (authenticated && !string.IsNullOrWhiteSpace(_accessToken))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _accessToken);
        }

        return request;
    }

    private async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);
        var message = responseBody.Length > 500 ? responseBody[..500] : responseBody;
        throw new HttpRequestException(
            $"Supabase returned {(int)response.StatusCode} ({response.ReasonPhrase}): {message}",
            inner: null,
            response.StatusCode);
    }

    private void EnsureSignedIn()
    {
        if (!IsSignedIn)
        {
            throw new InvalidOperationException("Sign in to sync habits.");
        }
    }

    private void EnsureSignedInWhenRequired(bool authenticated)
    {
        if (authenticated)
        {
            EnsureSignedIn();
        }
    }

    public void Dispose()
    {
        _httpClient.Dispose();
        _tokenGate.Dispose();
    }

    private sealed class AuthResponse
    {
        [JsonPropertyName("access_token")]
        public string? AccessToken { get; init; }

        [JsonPropertyName("refresh_token")]
        public string? RefreshToken { get; init; }

        [JsonPropertyName("expires_in")]
        public int ExpiresIn { get; init; }

        [JsonPropertyName("user")]
        public AuthUser? User { get; init; }
    }

    private sealed class AuthUser
    {
        [JsonPropertyName("id")]
        public string? Id { get; init; }

        [JsonPropertyName("email")]
        public string? Email { get; init; }
    }

    private sealed class FriendRequestResult
    {
        [JsonPropertyName("request_id")]
        public string RequestId { get; init; } = string.Empty;

        [JsonPropertyName("request_status")]
        public string Status { get; init; } = string.Empty;
    }
}

public sealed class FriendConnection
{
    [JsonPropertyName("request_id")]
    public string RequestId { get; init; } = string.Empty;

    [JsonPropertyName("user_id")]
    public string UserId { get; init; } = string.Empty;

    [JsonPropertyName("username")]
    public string Username { get; init; } = string.Empty;

    [JsonPropertyName("status")]
    public string Status { get; init; } = string.Empty;

    [JsonPropertyName("is_incoming")]
    public bool IsIncoming { get; init; }
}

public sealed class SharedHabitRecord
{
    [JsonPropertyName("user_id")]
    public string UserId { get; set; } = string.Empty;

    [JsonPropertyName("local_id")]
    public string LocalId { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("reason")]
    public string Reason { get; set; } = string.Empty;

    [JsonPropertyName("schedule_mask")]
    public int ScheduleMask { get; set; } = HabitService.EveryDayMask;

    [JsonPropertyName("created_date")]
    public string CreatedDate { get; set; } = string.Empty;

    [JsonPropertyName("completed_dates")]
    public string[] CompletedDates { get; set; } = [];

    [JsonPropertyName("is_shared")]
    public bool IsShared { get; set; }

    [JsonPropertyName("is_archived")]
    public bool IsArchived { get; set; }

    [JsonPropertyName("deleted_at")]
    public DateTimeOffset? DeletedAt { get; set; }

    [JsonPropertyName("updated_at")]
    public DateTimeOffset UpdatedAt { get; set; }
}
