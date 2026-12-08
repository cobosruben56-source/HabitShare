using System;
using System.IO;
using Avalonia;
using HabitShare.UI.Social;
using Microsoft.Win32;

namespace HabitShare.Desktop;

sealed class Program
{
    // Initialization code. Don't use any Avalonia, third-party APIs or any
    // SynchronizationContext-reliant code before AppMain is called: things aren't initialized
    // yet and stuff might break.
    [STAThread]
    public static void Main(string[] args)
    {
        var invitationLink = Array.Find(
            args,
            argument => Uri.TryCreate(argument, UriKind.Absolute, out var uri)
                && string.Equals(uri.Scheme, "habitshare", StringComparison.OrdinalIgnoreCase));
        InvitationLaunchStore.Receive(invitationLink);
        RegisterProtocolOnWindows();
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    /// <summary>
    /// Registers the per-user habitshare:// handler for the published executable.
    /// This is a local shell registration, not a server or installer requirement.
    /// </summary>
    private static void RegisterProtocolOnWindows()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        try
        {
            var executable = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(executable)
                || string.Equals(Path.GetFileNameWithoutExtension(executable), "dotnet", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            using var protocol = Registry.CurrentUser.CreateSubKey(@"Software\Classes\habitshare");
            if (protocol is null)
            {
                return;
            }

            protocol.SetValue(null, "URL:HabitShare Protocol");
            protocol.SetValue("URL Protocol", string.Empty);
            using var command = protocol.CreateSubKey(@"shell\open\command");
            command?.SetValue(null, $"\"{executable}\" \"%1\"");
        }
        catch
        {
            // Link registration is a convenience; the app still works without it.
        }
    }

    // Avalonia configuration, don't remove; also used by visual designer.
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<HabitShare.UI.App>()
        .UsePlatformDetect()
        .WithInterFont()
        .LogToTrace();
}
