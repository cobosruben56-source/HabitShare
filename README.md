# HabitShare

HabitShare is a habit tracker for building routines with friends. It has a mobile-first Avalonia GUI for Android, a PC-optimised Avalonia shell for Windows and Linux, and a console demo. Habits stay in local JSON storage; when signed in, the phone and PC share one account and the same Supabase-backed friend feed.

## Download and install the app

The signed, ready-to-run Android package is available from the repository's Releases page:

**[Download HabitShare.apk](https://github.com/cobosruben56-source/HabitShare/releases/download/v1.1/HabitShare.apk)** — about 106 MB

A copy is also kept locally as `HabitShare.apk` in this folder.

### Download the PC build

- **Windows x64:** [HabitShare-win-x64.zip](https://github.com/cobosruben56-source/HabitShare/releases/download/v1.1/HabitShare-win-x64.zip) — unzip and run `HabitShare.Desktop.exe`.
- **Linux x64:** [HabitShare-linux-x64.zip](https://github.com/cobosruben56-source/HabitShare/releases/download/v1.1/HabitShare-linux-x64.zip) — unzip, run `chmod +x HabitShare.Desktop`, then start it.

Both builds are self-contained, so the .NET runtime is included. They read and write the same account data as the Android app when you sign in with the same email and password.

| Property | Value |
| --- | --- |
| Package | `com.habitshare.app` |
| Version | 1.1 (versionCode 2) |
| Minimum Android | 7.0 / API 24 |
| Target Android | API 37 |
| Architectures | `arm64-v8a`, `x86_64` |
| SHA-256 | `CD169B945E19B6FE1177A6F9D0012A8A366655198DE9E7CBAC02D43A5D5381EC` |
| Permissions | Notifications, receive boot completed, internet |

This v1.1 APK includes friend accounts, shared-habit progress and two-way sync with the PC app. It is self-signed for sideloading, is not published on Google Play, and works on 64-bit Android phones/tablets and x86_64 emulators. Configure your Supabase project in the app's **Friends** page to use sync.

### Install on a phone or tablet

1. Copy `HabitShare.apk` to the device with USB, a cloud drive, or a file-sharing app.
2. Open the APK from the device's file manager.
3. If prompted, allow the file manager or browser to install unknown apps.
4. Tap **Install**, then open **HabitShare**.

### Install with ADB

```powershell
adb install -r HabitShare.apk
```

If more than one device is connected, add `-s <serial>`.

### Install on Windows Subsystem for Android

```powershell
adb connect 127.0.0.1:58526
adb install -r HabitShare.apk
adb shell am start -n com.habitshare.app/crc64401e98319671b4b6.MainActivity
```

WSA-Next users can also double-click the APK or use `WSA-Next.exe install-apk HabitShare.apk`.

## Features

- Add, edit and delete habits with a name, reason and any Mon–Sun schedule
- Quick schedule presets: every day, weekdays, weekends
- One-tap check-in/undo for today, plus backfill or undo any past day
- Per-day notes, editable from the habit history sheet
- Current streak, best streak, total check-ins and 30-day completion rate
- Eight-week heatmap with done / missed / rest / future states
- Archive and restore habits without losing history
- Up to **three daily reminder times per habit** on Android
- Friend accounts and username-based friend requests
- Friend feed with shared habits, weekly progress, and 30-day consistency percentages
- PC shell for Windows and Linux with a navigation rail, wide habit grid and side-by-side friends view
- Two-way sync of your own habits between the phone and the PC: check-ins are merged, the newest edit wins, and deletions propagate
- Saved Supabase session so the PC stays signed in and keeps syncing with the phone after a restart
- Keyboard shortcuts on PC: `Ctrl+N` new habit, `Ctrl+R` sync, `Ctrl+1`/`Ctrl+2` switch pages, `Esc` close
- Daily motivational quote, weekly progress and a status banner
- Progress-card overlay with per-habit selection and clipboard copy
- Local JSON persistence with a `.bak` copy of the previous save

## Reminders

Each reminder time becomes its own Android local notification:

- Alarms are one-shot `AlarmManager` alarms, re-armed after every firing so they repeat daily.
- The receiver re-reads the habit and stays silent if the habit is archived, is not scheduled that day, or is already checked in.
- Alarms are re-registered after a device reboot and whenever habits are saved.
- Android 13+ asks for notification permission on first launch. Reminders are stored without it, but no notification is shown until permission is granted.
- `SetAndAllowWhileIdle` avoids the exact-alarm permission. Battery saver or Doze can still delay a reminder by a few minutes.
- The desktop and console front ends store reminder times, but only the Android head posts notifications.

## Data and privacy

- Habit data is stored locally. Signing in enables online sharing through the Supabase project you configure.
- When signed in, every habit uploads its name, reason, schedule, archive state and check-in dates to your own account row so the phone and PC stay in sync. Habits are shared with accepted friends by default; turn sharing off on a habit to hide it.
- Journal notes and reminder times are never uploaded. They stay in the local `habits.json` on each device.
- Habits are visible to accepted friends by default. Row-level security still lets you download your own hidden habits on another device; friends cannot read them.
- Email/password authentication and friend relationships are handled by your Supabase project. The app stores the refresh token in the app's private `social-session.json` so the phone and PC can stay signed in; signing out deletes it.
- The project URL and public anon key are stored in the app's local `social-settings.json`. On desktop you can also set `HABITSHARE_SUPABASE_URL` and `HABITSHARE_SUPABASE_ANON_KEY` before launch. Do not enter a Supabase service-role key.
- Network calls use HTTPS (except loopback URLs for local development). Android requests internet permission for account and sync features.
- Android data: `/data/data/com.habitshare.app/files/HabitShare/habits.json` (app-private storage).
- Desktop and console data: `%LOCALAPPDATA%\HabitShare\habits.json` on Windows, `~/.local/share/HabitShare/habits.json` on Linux.
- The previous save is kept as `habits.json.bak`.
- Older single-reminder data is migrated to the new three-reminder format automatically on load.

### Set up friend sharing

1. Create a Supabase project and run [`HabitShare.Core/SupabaseSchema.sql`](./HabitShare.Core/SupabaseSchema.sql) in its SQL Editor.
2. Enable email/password sign-in in **Authentication → Providers**. If email confirmation is enabled, confirm new accounts before signing in.
3. In HabitShare, open **Friends**, enter the project's URL and public anon/publishable key, then choose **Save project settings**.
4. Create an account with a unique username, or sign in. Add friends by username and accept incoming requests.
5. Sign in on the phone and the PC with the same account. Every save syncs your own habits across devices; **Sync now** pulls the latest copy and refreshes the friend feed.
6. Habits are shared with friends by default. Open a habit and turn sharing off if you want to hide it. Hidden habits still sync to your own phone and PC.

The Supabase project is the online backend, so it must remain available for friends to connect across devices. The app does not upload data to a HabitShare-operated server.

## Projects

| Project | Purpose |
| --- | --- |
| `HabitShare.Core` | Habit model, JSON store, streaks, statistics, reminders, share-card logic and Supabase schema |
| `HabitShare.UI` | Shared Avalonia views, view models and Supabase social client |
| `HabitShare.Android` | Android head, alarms and notifications → installable APK |
| `HabitShare.Desktop` | PC head for Windows and Linux with the wide desktop shell |
| `ConsoleApp.csproj` | Console demo using `HabitShare.Core` |

## Run from VS Code

The workspace includes launch and task configurations in `.vscode`:

- Press `F5` and pick **Console demo** or **Desktop app**. Each option builds first, then starts in the integrated terminal.
- `Ctrl+Shift+B` builds the desktop app by default; other tasks are under **Terminal → Run Task**.
- **install bundled apk** installs the included `HabitShare.apk` with adb.
- **install android apk** builds a fresh Release APK and installs it.
- **launch android app** starts HabitShare on the connected device.

Install the recommended C# Dev Kit extension when prompted. The Android tasks assume the SDK and JDK live in `%LOCALAPPDATA%\Android\Sdk` and `%LOCALAPPDATA%\Android\jdk`; adjust `.vscode/tasks.json` if yours are elsewhere.

## Run the PC app on Windows and Linux

The desktop head uses the same habit model, view model and Supabase client as Android, but swaps the mobile-first view for a wide PC shell: navigation rail, two/three-column habit grid, side-by-side friends view and keyboard shortcuts. Sign in with the same Supabase account on the phone and the PC to see the same shared habits and consistency.

```powershell
dotnet run --project HabitShare.Desktop/HabitShare.Desktop.csproj
```

Publish a self-contained build for each platform:

```powershell
dotnet publish HabitShare.Desktop/HabitShare.Desktop.csproj -c Release -r win-x64 --self-contained true -o publish/win-x64
dotnet publish HabitShare.Desktop/HabitShare.Desktop.csproj -c Release -r linux-x64 --self-contained true -o publish/linux-x64
```

### Build and test in WSL

WSL needs the .NET 11 SDK. Install it once inside the distribution:

```bash
curl -fsSL https://dot.net/v1/dotnet-install.sh -o /tmp/dotnet-install.sh
bash /tmp/dotnet-install.sh --channel 11.0 --install-dir "$HOME/.dotnet"
export PATH="$HOME/.dotnet:$PATH"
```

Then build the same sources from the Linux side. Replace the path with your checkout if it is not on `C:`:

```bash
cd /mnt/c/Users/RB/Documents/Projects/ConsoleApp
dotnet build HabitShare.Desktop/HabitShare.Desktop.csproj -c Debug
```

On a Linux desktop with X11 or Wayland, run `dotnet run --project HabitShare.Desktop/HabitShare.Desktop.csproj`. In a headless WSL session you can still smoke-test the window with Xvfb:

```bash
sudo apt-get install -y xvfb
timeout 15s xvfb-run -a dotnet run --project HabitShare.Desktop/HabitShare.Desktop.csproj --no-build
```

A timeout exit code of `124` means the app stayed running without crashing. WSLg or an external X server is needed to see the actual window.

On Linux, habits and the saved session live in `~/.local/share/HabitShare/`. You can provide the backend without typing it into the UI:

```bash
export HABITSHARE_SUPABASE_URL="https://your-project.supabase.co"
export HABITSHARE_SUPABASE_ANON_KEY="sb_publishable_..."
dotnet run --project HabitShare.Desktop/HabitShare.Desktop.csproj
```

## Run the console demo

```powershell
dotnet run --project ConsoleApp.csproj
```

The console and desktop app share the same habit file on the same machine. The menu covers viewing habits, adding a habit with a schedule and up to three reminder times, check-in/undo, history with backfill and notes, share cards, and exit.

## Build the Android APK

Prerequisites: .NET 11 SDK, the Android workload, and an Android SDK with JDK.

```powershell
dotnet workload install android

# One-time SDK/JDK provisioning (if not already installed):
dotnet build HabitShare.Android/HabitShare.Android.csproj -t:InstallAndroidDependencies -f net11.0-android `
  -p:AndroidSdkDirectory="$env:LOCALAPPDATA\Android\Sdk" `
  -p:JavaSdkDirectory="$env:LOCALAPPDATA\Android\jdk" `
  -p:AcceptAndroidSDKLicenses=True

# Release APK:
dotnet build HabitShare.Android/HabitShare.Android.csproj -c Release `
  -p:AndroidSdkDirectory="$env:LOCALAPPDATA\Android\Sdk" `
  -p:JavaSdkDirectory="$env:LOCALAPPDATA\Android\jdk"
```

The build writes:

```text
HabitShare.Android/bin/Release/net11.0-android/com.habitshare.app-Signed.apk
```

Replace the root `HabitShare.apk` with that file after rebuilding if you want to distribute the new build. The root copy is a snapshot of the verified Release build.

> Release builds intentionally disable trimming, ReadyToRun and AOT (see `HabitShare.Android.csproj`). With them enabled the app crashes on startup with a `Java.Interop` resolution failure. `--no-incremental` avoids `Incremental installation not allowed` on WSA.

Build the Android project on its own rather than building the whole solution in parallel; the desktop and Android heads share the same UI output path.

If Windows Controlled Folder Access blocks the build inside `Documents`, allow your terminal or `dotnet.exe` in **Windows Security → Virus & threat protection → Ransomware protection → Manage controlled folder access**, or build with an allowed output path:

```powershell
dotnet build HabitShare.Android/HabitShare.Android.csproj -c Release `
  --artifacts-path "$env:LOCALAPPDATA\Temp\habitshare-build" `
  -p:AndroidSdkDirectory="$env:LOCALAPPDATA\Android\Sdk" `
  -p:JavaSdkDirectory="$env:LOCALAPPDATA\Android\jdk"
```

## Android / WSA notes

- Package `com.habitshare.app`, launcher `com.habitshare.app/crc64401e98319671b4b6.MainActivity`, minimum SDK 24.
- The bundled APK contains `arm64-v8a` and `x86_64` native libraries.
- Avalonia exposes its control tree to `uiautomator`, so `adb shell uiautomator dump` is useful for UI checks on emulators.
- WSA can lose app focus when its host window is backgrounded; bring the window forward before sending `adb shell input` events.
