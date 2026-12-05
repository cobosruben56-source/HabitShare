# HabitShare

HabitShare is a small, offline habit tracker. It has a mobile-first Avalonia GUI for Android, a desktop preview app, and a console demo. All front ends share the same habit model, schedule logic, statistics and local JSON storage.

## Download and install the app

The signed, ready-to-run Android package is available from the repository's Releases page:

**[Download HabitShare.apk](https://github.com/cobosruben56-source/HabitShare/releases/download/v1.0/HabitShare.apk)** — about 105 MB

A copy is also kept locally as `HabitShare.apk` in this folder.

| Property | Value |
| --- | --- |
| Package | `com.habitshare.app` |
| Version | 1.0 (versionCode 1) |
| Minimum Android | 7.0 / API 24 |
| Target Android | API 37 |
| Architectures | `arm64-v8a`, `x86_64` |
| SHA-256 | `8C8239F6D93711E6DA876E0634E4DD61A367EF8530F5DEB8522EB02EFAD0FDB7` |
| Permissions | Notifications, receive boot completed |

This APK is self-signed for sideloading. It is not published on Google Play. It works on 64-bit Android phones/tablets and on x86_64 emulators such as Windows Subsystem for Android. It has no network permission and does not require an account.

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
- Daily motivational quote, weekly progress and a status banner
- Share-card overlay with per-habit selection and clipboard copy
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

- Everything is stored locally. The app does not request internet access.
- Android data: `/data/data/com.habitshare.app/files/HabitShare/habits.json` (app-private storage).
- Desktop and console data: `%LOCALAPPDATA%\HabitShare\habits.json`.
- The previous save is kept as `habits.json.bak`.
- Older single-reminder data is migrated to the new three-reminder format automatically on load.

## Projects

| Project | Purpose |
| --- | --- |
| `HabitShare.Core` | Habit model, JSON store, streaks, statistics, reminders and share-card logic |
| `HabitShare.UI` | Shared Avalonia views and view models |
| `HabitShare.Android` | Android head, alarms and notifications → installable APK |
| `HabitShare.Desktop` | Windows/Linux/macOS head for quick preview and testing |
| `ConsoleApp.csproj` | Console demo using `HabitShare.Core` |

## Run from VS Code

The workspace includes launch and task configurations in `.vscode`:

- Press `F5` and pick **Console demo** or **Desktop app**. Each option builds first, then starts in the integrated terminal.
- `Ctrl+Shift+B` builds the desktop app by default; other tasks are under **Terminal → Run Task**.
- **install bundled apk** installs the included `HabitShare.apk` with adb.
- **install android apk** builds a fresh Release APK and installs it.
- **launch android app** starts HabitShare on the connected device.

Install the recommended C# Dev Kit extension when prompted. The Android tasks assume the SDK and JDK live in `%LOCALAPPDATA%\Android\Sdk` and `%LOCALAPPDATA%\Android\jdk`; adjust `.vscode/tasks.json` if yours are elsewhere.

## Run the desktop preview

```powershell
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
