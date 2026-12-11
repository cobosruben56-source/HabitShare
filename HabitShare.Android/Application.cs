using Android.App;
using Android.Runtime;
using HabitShare.Core;
using HabitShare.Core.Localization;

[assembly: UsesPermission(Android.Manifest.Permission.PostNotifications)]
[assembly: UsesPermission(Android.Manifest.Permission.ReceiveBootCompleted)]
[assembly: UsesPermission(Android.Manifest.Permission.Internet)]

namespace HabitShare.Android;

[Application]
public class Application : global::Android.App.Application
{
    protected Application(nint javaReference, JniHandleOwnership transfer)
        : base(javaReference, transfer)
    {
    }

    public override void OnCreate()
    {
        base.OnCreate();

        // Initialize localization before platform services build localized content.
        // The localizer defaults to English and restores an explicitly saved Spanish choice.
        _ = Localizer.Instance;

        HabitReminders.Initialize(this);
        HabitEvents.Saved += habits => HabitReminders.Reschedule(habits);

        try
        {
            HabitReminders.Reschedule(new HabitStore().Load());
        }
        catch (Exception exception)
        {
            global::Android.Util.Log.Warn("HabitShare", $"Could not restore reminders: {exception.Message}");
        }
    }
}
