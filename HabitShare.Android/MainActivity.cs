using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Avalonia;
using Avalonia.Android;
using HabitShare.UI.Social;

namespace HabitShare.Android;

[Activity(
    Label = "HabitShare",
    Theme = "@style/MyTheme.NoActionBar",
    Icon = "@drawable/icon",
    MainLauncher = true,
    Exported = true,
    LaunchMode = LaunchMode.SingleTop,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.UiMode)]
[IntentFilter(
    new[] { Intent.ActionView },
    Categories = new[] { Intent.CategoryDefault, Intent.CategoryBrowsable },
    DataScheme = "habitshare")]
public class MainActivity : AvaloniaMainActivity<global::HabitShare.UI.App>
{
    protected override AppBuilder CustomizeAppBuilder(AppBuilder builder)
        => base.CustomizeAppBuilder(builder).WithInterFont();

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        InvitationLaunchStore.Receive(Intent?.DataString);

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

    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        InvitationLaunchStore.Receive(intent?.DataString);
    }
}
