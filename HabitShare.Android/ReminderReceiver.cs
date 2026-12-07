using Android.App;
using Android.Content;
using HabitShare.Core;

namespace HabitShare.Android;

/// <summary>Receives a reminder alarm and only notifies when the habit is still due.</summary>
[BroadcastReceiver(Enabled = true, Exported = false)]
[IntentFilter(["com.habitshare.app.REMINDER"])]
public sealed class ReminderReceiver : BroadcastReceiver
{
    public const string ActionReminder = "com.habitshare.app.REMINDER";
    public const string ExtraHabitId = "habitId";
    public const string ExtraReminderTime = "reminderTime";

    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is null || intent?.Action != ActionReminder)
        {
            return;
        }

        var habitId = intent.GetStringExtra(ExtraHabitId);
        if (string.IsNullOrEmpty(habitId))
        {
            return;
        }

        var reminderTime = intent.GetStringExtra(ExtraReminderTime);

        Habit? habit = null;
        try
        {
            habit = new HabitStore().Load().FirstOrDefault(item => item.Id == habitId);
            if (habit is null || habit.IsArchived || habit.DeletedAt is not null)
            {
                return;
            }

            var reminders = HabitService.GetReminderTimes(habit);
            if (reminders.Count == 0)
            {
                return;
            }

            // Ignore an alarm whose time was removed or edited since it was set.
            if (!string.IsNullOrWhiteSpace(reminderTime)
                && !reminders.Contains(reminderTime, StringComparer.OrdinalIgnoreCase))
            {
                return;
            }

            var today = HabitService.Today;
            if (!HabitService.IsScheduledOn(habit, today) || HabitService.IsCompletedOn(habit, today))
            {
                return;
            }

            HabitReminders.ShowNotification(context, habit, reminderTime);
        }
        catch (Exception exception)
        {
            global::Android.Util.Log.Warn("HabitShare", $"Reminder failed: {exception.Message}");
        }
        finally
        {
            if (habit is not null)
            {
                try
                {
                    // One-shot alarms are re-armed here for the next occurrence.
                    HabitReminders.ScheduleNext(habit);
                }
                catch (Exception exception)
                {
                    global::Android.Util.Log.Warn("HabitShare", $"Could not re-arm reminder: {exception.Message}");
                }
            }
        }
    }
}
