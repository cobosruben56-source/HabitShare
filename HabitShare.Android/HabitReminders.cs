using Android.App;
using Android.Content;
using Android.OS;
using HabitShare.Core;
using HabitShare.Core.Localization;

namespace HabitShare.Android;

/// <summary>Schedules daily local reminder notifications for habits that ask for them.</summary>
public static class HabitReminders
{
    public const string ChannelId = "habit-reminders";
    private const string PreferencesName = "habit-reminders";
    private const string ScheduledIdsKey = "scheduled-ids";

    public static void Initialize(Context context)
    {
        if (Build.VERSION.SdkInt < BuildVersionCodes.O)
        {
            return;
        }

        var manager = (NotificationManager?)context.GetSystemService(Context.NotificationService);
        if (manager is null)
        {
            return;
        }

#pragma warning disable CA1416 // The API level check above guarantees Android 8+.
        var channel = new NotificationChannel(
            ChannelId,
            Localizer.Instance.T("ReminderChannelName"),
            NotificationImportance.Default)
        {
            Description = Localizer.Instance.T("ReminderChannelDescription")
        };

        manager.CreateNotificationChannel(channel);
#pragma warning restore CA1416
    }

    /// <summary>
    /// Cancels every alarm registered by this or older versions, then schedules
    /// one alarm per reminder time for the current set of habits.
    /// </summary>
    public static void Reschedule(IReadOnlyList<Habit> habits)
    {
        var context = global::Android.App.Application.Context;
        if (context is null)
        {
            return;
        }

        Initialize(context);

        var alarms = (AlarmManager?)context.GetSystemService(Context.AlarmService);
        if (alarms is null)
        {
            return;
        }

        var preferences = context.GetSharedPreferences(PreferencesName, FileCreationMode.Private);
        var editor = preferences?.Edit();

        // The stored keys include legacy habit-only ids, so this also removes
        // alarms created by versions that supported a single reminder.
        foreach (var key in preferences?.GetStringSet(ScheduledIdsKey, new List<string>()) ?? [])
        {
            CancelAlarm(context, alarms, key);
        }

        var scheduled = new HashSet<string>();
        foreach (var habit in habits)
        {
            foreach (var time in HabitService.GetReminderTimes(habit))
            {
                if (ScheduleNext(context, alarms, habit, time))
                {
                    scheduled.Add(ReminderKey(habit.Id, time));
                }
            }
        }

        editor?.PutStringSet(ScheduledIdsKey, scheduled);
        editor?.Apply();
    }

    /// <summary>
    /// Arms the next occurrence of every reminder for one habit. A one-shot
    /// alarm is used because a repeating inexact alarm may be deferred by many
    /// hours; the receiver calls this again after each reminder.
    /// </summary>
    public static void ScheduleNext(Habit habit)
    {
        var context = global::Android.App.Application.Context;
        if (context is null)
        {
            return;
        }

        Initialize(context);
        var alarms = (AlarmManager?)context.GetSystemService(Context.AlarmService);
        if (alarms is null)
        {
            return;
        }

        var preferences = context.GetSharedPreferences(PreferencesName, FileCreationMode.Private);
        var ids = new HashSet<string>(
            preferences?.GetStringSet(ScheduledIdsKey, new List<string>()) ?? []);

        var armed = false;
        foreach (var time in HabitService.GetReminderTimes(habit))
        {
            if (ScheduleNext(context, alarms, habit, time))
            {
                ids.Add(ReminderKey(habit.Id, time));
                armed = true;
            }
        }

        if (armed)
        {
            preferences?.Edit()?.PutStringSet(ScheduledIdsKey, ids)?.Apply();
        }
    }

    private static bool ScheduleNext(Context context, AlarmManager alarms, Habit habit, string timeValue)
    {
        if (habit.IsArchived || habit.DeletedAt is not null || !HabitService.TryParseReminder(timeValue, out var time))
        {
            return false;
        }

        var value = time.ToString("HH:mm");
        var now = DateTime.Now;
        var next = now.Date.Add(time.ToTimeSpan());
        if (next <= now)
        {
            next = next.AddDays(1);
        }

        var pending = CreatePendingIntent(
            context,
            ReminderKey(habit.Id, value),
            habit.Id,
            value,
            PendingIntentFlags.UpdateCurrent);
        if (pending is null)
        {
            return false;
        }

        // Allowed without the exact-alarm permission; Doze may delay it slightly.
        alarms.SetAndAllowWhileIdle(
            AlarmType.RtcWakeup,
            new DateTimeOffset(next).ToUnixTimeMilliseconds(),
            pending);
        return true;
    }

    public static void ShowNotification(Context context, Habit habit, string? reminderTime = null)
    {
        Initialize(context);

        var manager = (NotificationManager?)context.GetSystemService(Context.NotificationService);
        if (manager is null)
        {
            return;
        }

        try
        {
            var launchIntent = new Intent(context, typeof(MainActivity));
            launchIntent.SetFlags(ActivityFlags.SingleTop | ActivityFlags.ClearTop);
            var contentIntent = PendingIntent.GetActivity(
                context,
                RequestCode("launch:" + habit.Id),
                launchIntent,
                PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable);

#pragma warning disable CA1422, CA1416 // Notification.Builder(Context) is only used on pre-O devices.
            var builder = Build.VERSION.SdkInt >= BuildVersionCodes.O
                ? new Notification.Builder(context, ChannelId)
                : new Notification.Builder(context);
#pragma warning restore CA1422, CA1416

            var text = string.IsNullOrWhiteSpace(habit.Reason)
                ? Localizer.Instance.T("ReminderNotificationText")
                : habit.Reason;

            var notificationKey = reminderTime is null
                ? habit.Id
                : ReminderKey(habit.Id, reminderTime);

            builder
                .SetContentTitle(Localizer.Instance.T("ReminderNotificationTitle", habit.Name))
                .SetContentText(text)
                .SetSmallIcon(global::Android.Resource.Drawable.IcDialogInfo)
                .SetContentIntent(contentIntent)
                .SetAutoCancel(true)
                .SetWhen(Java.Lang.JavaSystem.CurrentTimeMillis());

            if (!string.IsNullOrWhiteSpace(reminderTime))
            {
                builder.SetSubText(HabitService.FormatReminder(reminderTime));
            }

            manager.Notify(RequestCode("notify:" + notificationKey), builder.Build());
        }
        catch (Exception exception)
        {
            global::Android.Util.Log.Warn("HabitShare", $"Could not show reminder: {exception.Message}");
        }
    }

    private static void CancelAlarm(Context context, AlarmManager alarms, string key)
    {
        var pending = CreatePendingIntent(
            context,
            key,
            key,
            null,
            PendingIntentFlags.UpdateCurrent);

        if (pending is not null)
        {
            alarms.Cancel(pending);
        }
    }

    private static PendingIntent? CreatePendingIntent(
        Context context,
        string key,
        string habitId,
        string? reminderTime,
        PendingIntentFlags flags)
    {
        var intent = new Intent(context, typeof(ReminderReceiver));
        intent.SetAction(ReminderReceiver.ActionReminder);
        intent.PutExtra(ReminderReceiver.ExtraHabitId, habitId);
        if (reminderTime is not null)
        {
            intent.PutExtra(ReminderReceiver.ExtraReminderTime, reminderTime);
        }

        return PendingIntent.GetBroadcast(
            context,
            RequestCode(key),
            intent,
            flags | PendingIntentFlags.Immutable);
    }

    private static string ReminderKey(string habitId, string time) => $"{habitId}|{time}";

    /// <summary>Deterministic request code, stable across app restarts.</summary>
    private static int RequestCode(string value)
    {
        unchecked
        {
            var hash = 2166136261u;
            foreach (var character in value)
            {
                hash ^= character;
                hash *= 16777619u;
            }

            return (int)(hash & 0x7FFFFFFF);
        }
    }
}
