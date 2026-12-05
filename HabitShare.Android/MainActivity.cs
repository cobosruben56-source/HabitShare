using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Avalonia.Android;

namespace HabitShare.Android;

[Activity(
    Label = "HabitShare",
    Theme = "@style/MyTheme.NoActionBar",
    Icon = "@drawable/icon",
    MainLauncher = true,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.UiMode)]
public class MainActivity : AvaloniaMainActivity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);

        var preferences = GetSharedPreferences("habit-reminders", FileCreationMode.Private);
        var askedBefore = preferences?.GetBoolean("asked-notifications", false) ?? false;

#pragma warning disable CA1416 // Guarded by the API level check below.
        if (!askedBefore
            && Build.VERSION.SdkInt >= BuildVersionCodes.Tiramisu
            && CheckSelfPermission(global::Android.Manifest.Permission.PostNotifications) != Permission.Granted)
        {
            preferences?.Edit()?.PutBoolean("asked-notifications", true)?.Apply();
            RequestPermissions([global::Android.Manifest.Permission.PostNotifications], 1001);
        }
#pragma warning restore CA1416
    }
}
