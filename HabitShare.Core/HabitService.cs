using System.Text;
using HabitShare.Core.Localization;

namespace HabitShare.Core;

/// <summary>Shared habit behavior used by the console demo, the GUI and the Android reminders.</summary>
public static class HabitService
{
    public const int EveryDayMask = 0b1111111;
    public const int WeekdaysMask = 0b0011111;
    public const int WeekendsMask = 0b1100000;
    public const int MaxReminders = 3;

    public static string FormatDate(DateOnly date) => date.ToString("yyyy-MM-dd");

    public static DateOnly Today => DateOnly.FromDateTime(DateTime.Today);

    public static string TodayKey => FormatDate(Today);

    public static string GetDailyQuote(DateOnly? date = null)
    {
        var index = (date ?? Today).DayOfYear % 7 + 1;
        return Localizer.Instance.T($"Quote{index}");
    }

    public static bool TryParseDate(string? value, out DateOnly date)
        => DateOnly.TryParseExact(value, "yyyy-MM-dd", out date)
           || DateOnly.TryParse(value, out date);

    /// <summary>Weekday bit index: Monday = 0 … Sunday = 6.</summary>
    public static int DayIndex(DateOnly date) => ((int)date.DayOfWeek + 6) % 7;

    public static string WeekdayShortName(int index)
    {
        var culture = Localizer.Instance.Culture;
        var day = index == 6 ? DayOfWeek.Sunday : (DayOfWeek)(index + 1);
        var name = culture.DateTimeFormat.GetAbbreviatedDayName(day).TrimEnd('.');
        // English abbreviations are capitalised ("Mon"); Spanish ones stay
        // lowercase ("lun") as Spanish typography expects.
        return culture.TwoLetterISOLanguageName == "es" || name.Length == 0
            ? name
            : char.ToUpper(name[0], culture) + name[1..];
    }

    /// <summary>
    /// Repairs values written by older versions or bad input. Returns true when
    /// anything changed, so the caller can persist the migration.
    /// </summary>
    public static bool EnsureDefaults(Habit habit)
    {
        var changed = false;

        if (string.IsNullOrWhiteSpace(habit.Id))
        {
            habit.Id = Guid.NewGuid().ToString("N");
            changed = true;
        }

        if (habit.Name is null)
        {
            habit.Name = string.Empty;
            changed = true;
        }

        if (habit.Reason is null)
        {
            habit.Reason = string.Empty;
            changed = true;
        }

        if (habit.CompletedDates is null)
        {
            habit.CompletedDates = [];
            changed = true;
        }

        if (habit.Notes is null)
        {
            habit.Notes = [];
            changed = true;
        }

        if (habit.ReminderTimes is null)
        {
            habit.ReminderTimes = [];
            changed = true;
        }

        var normalizedMask = NormalizeMask(habit.ScheduleMask);
        if (normalizedMask != habit.ScheduleMask)
        {
            habit.ScheduleMask = normalizedMask;
            changed = true;
        }

        if (!TryParseDate(habit.CreatedDate, out var created))
        {
            created = habit.CompletedDates
                .Select(date => TryParseDate(date, out var parsed) ? parsed : (DateOnly?)null)
                .Where(date => date.HasValue)
                .Select(date => date!.Value)
                .DefaultIfEmpty(Today)
                .Min();
            habit.CreatedDate = FormatDate(created);
            changed = true;
        }

        if (habit.UpdatedAt == default)
        {
            habit.UpdatedAt = new DateTimeOffset(created.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
            changed = true;
        }

        var reminders = GetReminderTimes(habit);
        if (habit.ReminderTime is not null)
        {
            // Older versions stored a single reminder time; fold it into the list.
            habit.ReminderTime = null;
            changed = true;
        }

        if (!reminders.SequenceEqual(habit.ReminderTimes))
        {
            habit.ReminderTimes = reminders.ToList();
            changed = true;
        }

        // Drop duplicate or malformed keys rather than crashing later.
        if (habit.CompletedDates.Count > 0)
        {
            var valid = habit.CompletedDates
                .Where(value => TryParseDate(value, out _))
                .Select(value =>
                {
                    TryParseDate(value, out var date);
                    return FormatDate(date);
                })
                .ToHashSet();
            if (valid.Count != habit.CompletedDates.Count || !valid.SetEquals(habit.CompletedDates))
            {
                habit.CompletedDates = valid;
                changed = true;
            }
        }

        if (habit.Notes.Count > 0)
        {
            var valid = new Dictionary<string, string>();
            foreach (var (key, value) in habit.Notes)
            {
                if (TryParseDate(key, out var noteDate) && !string.IsNullOrWhiteSpace(value))
                {
                    valid[FormatDate(noteDate)] = value.Trim();
                }
            }

            if (valid.Count != habit.Notes.Count)
            {
                habit.Notes = valid;
                changed = true;
            }
        }

        return changed;
    }

    public static int NormalizeMask(int mask)
    {
        var normalized = mask & EveryDayMask;
        return normalized == 0 ? EveryDayMask : normalized;
    }

    public static bool TryParseReminder(string? value, out TimeOnly time)
        => TimeOnly.TryParseExact(value, "HH:mm", out time)
           || TimeOnly.TryParse(value, out time);

    public static string FormatReminder(string value)
        => TryParseReminder(value, out var time)
            ? DateTime.Today.Add(time.ToTimeSpan()).ToString("t", Localizer.Instance.Culture)
            : value;

    /// <summary>
    /// Validated, de-duplicated reminder times in <c>HH:mm</c> order, capped at
    /// <see cref="MaxReminders"/>. Invalid and empty values are dropped.
    /// </summary>
    public static IReadOnlyList<string> NormalizeReminderTimes(IEnumerable<string?>? values)
    {
        if (values is null)
        {
            return [];
        }

        var times = new List<TimeOnly>();
        foreach (var value in values)
        {
            if (TryParseReminder(value, out var time) && !times.Contains(time))
            {
                times.Add(time);
            }
        }

        times.Sort();
        return times
            .Take(MaxReminders)
            .Select(time => time.ToString("HH:mm"))
            .ToList();
    }

    /// <summary>
    /// Returns a habit's reminder times, including the legacy single value, so
    /// callers work correctly before <see cref="EnsureDefaults"/> migrates it.
    /// </summary>
    public static IReadOnlyList<string> GetReminderTimes(Habit habit)
    {
        var values = new List<string?>();
        if (habit.ReminderTimes is not null)
        {
            values.AddRange(habit.ReminderTimes);
        }

        if (!string.IsNullOrWhiteSpace(habit.ReminderTime))
        {
            values.Add(habit.ReminderTime);
        }

        return NormalizeReminderTimes(values);
    }

    public static bool HasReminders(Habit habit) => GetReminderTimes(habit).Count > 0;

    public static bool IsScheduledOn(Habit habit, DateOnly date)
        => (habit.ScheduleMask & (1 << DayIndex(date))) != 0;

    public static bool IsDueToday(Habit habit)
        => habit.DeletedAt is null && !habit.IsArchived && IsScheduledOn(habit, Today);

    public static bool IsCompletedOn(Habit habit, DateOnly date)
        => habit.CompletedDates.Contains(FormatDate(date));

    public static bool IsCompletedToday(Habit habit) => IsCompletedOn(habit, Today);

    /// <summary>
    /// Records a check-in. Future dates and days the habit is not scheduled for
    /// are rejected, and a duplicate check-in returns false. Pass a note to
    /// store a journal entry alongside it.
    /// </summary>
    public static bool CheckIn(Habit habit, DateOnly? date = null, string? note = null)
    {
        var day = date ?? Today;
        if (day > Today || !IsScheduledOn(habit, day))
        {
            return false;
        }

        if (note is not null)
        {
            SetNote(habit, day, note);
        }

        var added = habit.CompletedDates.Add(FormatDate(day));
        if (added)
        {
            habit.UpdatedAt = DateTimeOffset.UtcNow;
        }

        return added;
    }

    public static bool UndoCheckIn(Habit habit, DateOnly? date = null)
    {
        if (!habit.CompletedDates.Remove(FormatDate(date ?? Today)))
        {
            return false;
        }

        habit.UpdatedAt = DateTimeOffset.UtcNow;
        return true;
    }

    public static bool ToggleCheckIn(Habit habit, DateOnly? date = null)
        => IsCompletedOn(habit, date ?? Today)
            ? UndoCheckIn(habit, date)
            : CheckIn(habit, date);

    public static void SetNote(Habit habit, DateOnly date, string? note)
    {
        var key = FormatDate(date);
        if (string.IsNullOrWhiteSpace(note))
        {
            habit.Notes.Remove(key);
        }
        else
        {
            habit.Notes[key] = note.Trim();
        }
    }

    public static string? GetNote(Habit habit, DateOnly date)
        => habit.Notes.TryGetValue(FormatDate(date), out var note) ? note : null;

    /// <summary>
    /// Current streak counted in scheduled days. Days the habit is not scheduled
    /// are skipped, and today still counts as "on time" until the day is over.
    /// </summary>
    public static int GetStreak(Habit habit, DateOnly? asOf = null)
    {
        var end = asOf ?? Today;
        if (end > Today)
        {
            end = Today;
        }

        var cursor = end;
        var streak = 0;

        for (var guard = 0; guard < 4000; guard++)
        {
            if (!IsScheduledOn(habit, cursor))
            {
                cursor = cursor.AddDays(-1);
                continue;
            }

            if (IsCompletedOn(habit, cursor))
            {
                streak++;
                cursor = cursor.AddDays(-1);
                continue;
            }

            // Today is not over yet, so an unchecked today does not end the streak.
            if (cursor == Today && end == Today)
            {
                cursor = cursor.AddDays(-1);
                continue;
            }

            break;
        }

        return streak;
    }

    /// <summary>Longest run of consecutive scheduled days ever completed.</summary>
    public static int GetBestStreak(Habit habit)
    {
        var completed = habit.CompletedDates
            .Select(value => TryParseDate(value, out var parsed) ? parsed : (DateOnly?)null)
            .Where(date => date.HasValue)
            .Select(date => date!.Value)
            .Where(date => IsScheduledOn(habit, date))
            .Distinct()
            .OrderBy(date => date)
            .ToList();

        var runs = new Dictionary<DateOnly, int>();
        var best = 0;

        foreach (var date in completed)
        {
            var previous = PreviousScheduledDate(habit, date);
            var run = previous.HasValue && runs.TryGetValue(previous.Value, out var previousRun)
                ? previousRun + 1
                : 1;

            runs[date] = run;
            if (run > best)
            {
                best = run;
            }
        }

        return best;
    }

    private static DateOnly? PreviousScheduledDate(Habit habit, DateOnly date)
    {
        var cursor = date.AddDays(-1);
        for (var guard = 0; guard < 14; guard++)
        {
            if (IsScheduledOn(habit, cursor))
            {
                return cursor;
            }

            cursor = cursor.AddDays(-1);
        }

        return null;
    }

    public static int GetTotalCheckIns(Habit habit) => habit.CompletedDates.Count;

    /// <summary>Percentage of scheduled days completed over the last <paramref name="days"/> days.</summary>
    public static int GetCompletionRate(Habit habit, int days = 30)
    {
        var end = Today;
        var start = end.AddDays(-(days - 1));

        if (TryParseDate(habit.CreatedDate, out var created) && created > start)
        {
            start = created;
        }

        if (start > end)
        {
            return 0;
        }

        var scheduled = 0;
        var done = 0;

        for (var date = start; date <= end; date = date.AddDays(1))
        {
            if (!IsScheduledOn(habit, date))
            {
                continue;
            }

            scheduled++;
            if (IsCompletedOn(habit, date))
            {
                done++;
            }
        }

        return scheduled == 0 ? 0 : (int)Math.Round(done * 100.0 / scheduled);
    }

    /// <summary>
    /// Success rate for each month, oldest first, capped at the most recent
    /// <paramref name="maxMonths"/> months. Months before the habit existed are
    /// omitted; the current month only counts days up to today.
    /// </summary>
    public static IReadOnlyList<MonthlySuccess> GetMonthlySuccessRates(
        Habit habit,
        int maxMonths = 12,
        DateOnly? asOf = null)
    {
        var today = asOf ?? Today;
        if (maxMonths < 1)
        {
            maxMonths = 1;
        }

        var currentMonth = new DateOnly(today.Year, today.Month, 1);
        var created = TryParseDate(habit.CreatedDate, out var parsedCreated) ? parsedCreated : today;
        var createdMonth = new DateOnly(created.Year, created.Month, 1);

        var months = new List<MonthlySuccess>();
        for (var offset = maxMonths - 1; offset >= 0; offset--)
        {
            var monthStart = currentMonth.AddMonths(-offset);
            if (monthStart < createdMonth)
            {
                continue;
            }

            var monthEnd = monthStart.AddMonths(1).AddDays(-1);
            var start = monthStart < created ? created : monthStart;
            var end = monthEnd > today ? today : monthEnd;
            if (start > end)
            {
                continue;
            }

            var scheduled = 0;
            var done = 0;
            for (var date = start; date <= end; date = date.AddDays(1))
            {
                if (!IsScheduledOn(habit, date))
                {
                    continue;
                }

                scheduled++;
                if (IsCompletedOn(habit, date))
                {
                    done++;
                }
            }

            months.Add(new MonthlySuccess(monthStart, done, scheduled));
        }

        return months;
    }

    /// <summary>Check-ins completed out of the days scheduled for the current week.</summary>
    public static (int Done, int Target) GetWeekProgress(Habit habit, DateOnly? asOf = null)
    {
        var today = asOf ?? Today;
        var monday = today.AddDays(-DayIndex(today));
        var created = TryParseDate(habit.CreatedDate, out var parsedCreated) ? parsedCreated : DateOnly.MinValue;
        var done = 0;
        var target = 0;

        for (var offset = 0; offset < 7; offset++)
        {
            var date = monday.AddDays(offset);
            if (date < created || !IsScheduledOn(habit, date))
            {
                continue;
            }

            target++;
            if (date <= Today && IsCompletedOn(habit, date))
            {
                done++;
            }
        }

        return (done, target);
    }

    public static string GetScheduleLabel(Habit habit) => GetScheduleLabel(habit.ScheduleMask);

    public static string GetScheduleLabel(int mask) => mask switch
    {
        EveryDayMask => Localizer.Instance.T("EveryDay"),
        WeekdaysMask => Localizer.Instance.T("Weekdays"),
        WeekendsMask => Localizer.Instance.T("Weekends"),
        _ => string.Join(", ", Enumerable.Range(0, 7)
            .Where(index => (mask & (1 << index)) != 0)
            .Select(index => WeekdayShortName(index)))
    };

    public static string GetReminderLabel(Habit habit)
    {
        var times = GetReminderTimes(habit);
        return times.Count == 0
            ? Localizer.Instance.T("NoReminder")
            : string.Join(", ", times.Select(FormatReminder));
    }

    public static string BuildShareCard(IEnumerable<Habit> habits)
    {
        var localizer = Localizer.Instance;
        var selected = habits.ToList();
        if (selected.Count == 0)
        {
            return localizer.T("ShareCardPick");
        }

        var card = new StringBuilder();
        card.AppendLine(localizer.T("ShareCardHeader"));

        foreach (var habit in selected)
        {
            var (done, target) = GetWeekProgress(habit);
            card.AppendLine(localizer.T("ShareCardHabit", habit.Name, GetCompletionRate(habit)));
            card.AppendLine(localizer.T(
                "ShareCardWeek",
                GetScheduleLabel(habit),
                done,
                target,
                GetStreak(habit)));
            if (!string.IsNullOrWhiteSpace(habit.Reason))
            {
                card.AppendLine($"  {habit.Reason}");
            }
        }

        card.AppendLine(localizer.T("ShareCardFooter"));
        card.AppendLine("----------------------------------------");
        return card.ToString().TrimEnd();
    }
}
