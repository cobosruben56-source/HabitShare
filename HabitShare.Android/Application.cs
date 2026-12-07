using Android.App;
using Android.Runtime;
using Avalonia;
using Avalonia.Android;
using HabitShare.Core;
using HabitShare.UI;

[assembly: UsesPermission(Android.Manifest.Permission.PostNotifications)]
[assembly: UsesPermission(Android.Manifest.Permission.ReceiveBootCompleted)]
[assembly: UsesPermission(Android.Manifest.Permission.Internet)]

namespace HabitShare.Android;

[Application]
public class Application : AvaloniaAndroidApplication<App>
{
    protected Application(nint javaReference, JniHandleOwnership transfer)
        : base(javaReference, transfer)
    {
    }

    public override void OnCreate()
    {
        base.OnCreate();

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

    protected override AppBuilder CustomizeAppBuilder(AppBuilder builder)
        => base.CustomizeAppBuilder(builder).WithInterFont();
}
