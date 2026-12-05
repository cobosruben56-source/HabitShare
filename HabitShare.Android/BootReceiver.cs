using Android.App;
using Android.Content;
using HabitShare.Core;

namespace HabitShare.Android;

/// <summary>Alarms do not survive a reboot, so re-register reminders when the device boots.</summary>
[BroadcastReceiver(Enabled = true, Exported = true)]
[IntentFilter([Intent.ActionBootCompleted])]
public sealed class BootReceiver : BroadcastReceiver
{
    public override void OnReceive(Context? context, Intent? intent)
    {
        if (intent?.Action != Intent.ActionBootCompleted)
        {
            return;
        }

        try
        {
            HabitReminders.Reschedule(new HabitStore().Load());
        }
        catch (Exception exception)
        {
            global::Android.Util.Log.Warn("HabitShare", $"Boot reminder restore failed: {exception.Message}");
        }
    }
}
