# HabitShare

HabitShare is an offline-first, mobile-focused habit tracker built with Avalonia. Habits, identity, contacts and friend snapshots are stored locally as JSON. There is no account, no Google integration, no Supabase/Firebase, and no HabitShare-operated server.

## Download

[![Download for Android](https://img.shields.io/badge/Download-Android%20APK-3DDC84?style=for-the-badge&logo=android&logoColor=white)](https://github.com/cobosruben56-source/HabitShare/releases/download/v2.5/HabitShare-2.5-android.apk)
[![Download for Windows](https://img.shields.io/badge/Download-Windows%20x64-0078D4?style=for-the-badge&logo=windows&logoColor=white)](https://github.com/cobosruben56-source/HabitShare/releases/download/v2.5/HabitShare-2.5-win-x64.exe)
[![Download for Linux](https://img.shields.io/badge/Download-Linux%20x64-FCC624?style=for-the-badge&logo=linux&logoColor=black)](https://github.com/cobosruben56-source/HabitShare/releases/download/v2.5/HabitShare-2.5-linux-x64)

All three builds are self-contained and free of any account server.

- **Android:** download `HabitShare-2.5-android.apk`, open it on the device and allow install from unknown apps if prompted.
- **Windows:** download `HabitShare-2.5-win-x64.exe` and run it. HabitShare registers the `habitshare://` link handler automatically when it launches. To register it before the first launch, also download `Register-HabitShareProtocol.ps1`, place it beside the EXE and run it once.
- **Linux:** download `HabitShare-2.5-linux-x64`, then run `chmod +x HabitShare-2.5-linux-x64 && ./HabitShare-2.5-linux-x64`.

See the [v2.5 release](https://github.com/cobosruben56-source/HabitShare/releases/tag/v2.5) for SHA-256 hashes and release notes.

### Sharing across versions

- **v2.5 works with v2.0–v2.4 in both directions.** Signed invitation links, acceptance packages, encrypted habit snapshots, schedules, notes, check-ins, per-habit privacy tombstones and existing local data directories remain compatible.
- **A v2.5 device can share with several friends at once, even if some of those friends still run older versions.** Each friend receives a separately keyed event, so updates do not overwrite one another on the relay.
- **Update devices that share with multiple friends to v2.5.** Older v2.3 and v2.4 senders used one event key for every recipient, so when they synced with more than one friend the relay kept only the last snapshot. That sender-side overwrite cannot be repaired after the fact; single-friend sharing with those versions still works.
- **Per-habit privacy was added in v2.1.** v2.5 can hide a habit from a v2.0 friend, but v2.0 cannot restore it after re-sharing; update that device to v2.5 if you need privacy toggles to round-trip.

## How the local-first design works

- **Identity is created on the device.** On first use the app generates a 12-word BIP-39 recovery phrase and derives an Ed25519 key pair from it. The user ID is the lowercase SHA-256 hash of the 32-byte Ed25519 public key.
- **A separate Nostr key is derived for transport.** Standard Nostr relays only understand secp256k1/BIP-340 keys, so the app derives a deterministic secp256k1 key from the same seed. It is used only to publish and fetch NIP-01 events. The Ed25519 identity remains the primary identity and signs invitations, acceptances and habit snapshots.
- **All data is local.** Habits, contacts, the identity file and received friend snapshots live in the app's local data directory. The network is only a sync layer.
- **One signed link shares a profile and its habits.** An invitation contains the Ed25519 public key, Nostr public key, display name, habit-sharing choice and a random token, all signed with Ed25519. It is shared as a `habitshare://invite?data=...` link or a QR code. Accepting produces a signed `habitshare://accept?data=...` package; once the inviter verifies it, both sides have an authenticated contact and can sync.
- **Habit sync is end-to-end encrypted.** Each accepted friend receives a snapshot of the sender's habits encrypted with NIP-44 (X25519/ChaCha20-Poly1305 with a secp256k1 ECDH-derived key) and signed with Ed25519. Snapshots are published to public Nostr relays as opaque events (kind `31415`) addressed to the friend. Each friend gets a separate parameterized replaceable event key, so syncing with several friends does not overwrite another friend's pending update. The receiver verifies the signature against the contact's Ed25519 key before merging.
- **Merges are conflict-safe.** Newest `UpdatedAt` wins for habit fields; check-ins are unioned; notes merge with the newest edit winning per date; `DeletedAt` tombstones remove shared habits on both sides. A habit marked private is sent as a bare tombstone — its name, reason, notes and check-ins are never transmitted — and a newer live copy restores it when sharing is turned back on.
- **Manual fallback always works.** Invitations, acceptances and QR images can be exchanged by hand. No relay, LAN or account is required to pair.

## Features

- Create, edit, archive and delete habits; set weekday schedules and up to three Android reminders.
- Record check-ins, notes, streaks and progress locally while offline.
- See a success rate for every month in a habit's history, plus the current month's rate based only on scheduled days that have already passed.
- English by default, with Spanish available from the sidebar or mobile header. The choice is stored locally and dates, schedules and reminders follow the selected language.
- Check-ins are only allowed on days a habit is scheduled for. Rest days show as read-only and the Mark done action is hidden, so unscheduled days can never count as done.
- Share or keep any habit private with a per-habit toggle. Private habits stay on the device and are removed from friends on the next sync.
- Create Identity, Show Seed Phrase and Scan QR Code screens (first-run setup gates sharing).
- Ed25519 identity with a 12-word BIP-39 recovery phrase and a v3 identity/backup format.
- AES-GCM identity backups with a PBKDF2 password-derived key.
- Signed invitations/acceptances with QR codes and `habitshare://` handling on Android and Windows.
- Read-only friend habit lists with completion, streak and schedule summaries.
- Manual "Sync friend habits now" plus automatic sync when the friends view opens.
- Previous local habit save kept as `habits.json.bak`.

## What is not implemented yet

- **LAN transport** (UDP multicast discovery / direct TCP) and **WebRTC** are planned layers in the sync design but are not implemented in this build. Sync currently uses the public-relay layer plus the manual link/QR fallback.
- **Live camera QR capture** on Android is not wired up. QR codes are generated in-app and scanned from a photo/screenshot with the image picker; links can also be pasted.
- The PC build is an optional peer/backup target. It is a normal client: it does not listen for peers and never hosts accounts.

Public Nostr relays are independent third-party transport. They store only opaque signed ciphertext and see connection metadata. HabitShare does not operate or fund a relay.

## Data, backups and recovery

The identity private key is stored in the application's local data directory. Anyone with the private key or the recovery phrase can act as that identity. Keep the phrase offline; protect exported backups with a strong password. The recovery phrase and encrypted backup are not account-recovery services and cannot be reset by any server.

Local data can be lost if the device or its application data is removed. Users are responsible for their own backups. See [TERMS.md](TERMS.md).

## Build

Prerequisites: .NET 8 SDK. Android publishing also requires the .NET Android workload for .NET 8, Android SDK API 34 and a Java SDK. If they are not auto-detected, pass `-p:AndroidSdkDirectory=... -p:JavaSdkDirectory=...`.

```powershell
# Android APK (net8.0-android, API 34)
dotnet publish HabitShare.Android/HabitShare.Android.csproj -f net8.0-android -c Release

# Windows x64 single-file executable
dotnet publish HabitShare.Desktop/HabitShare.Desktop.csproj -f net8.0-windows -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish/win-x64

# Linux x64 single-file executable
dotnet publish HabitShare.Desktop/HabitShare.Desktop.csproj -f net8.0 -c Release -r linux-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish/linux-x64
```

The APK is written under `HabitShare.Android/bin/Release/net8.0-android/`. Windows and Linux outputs are written to `publish/win-x64/` and `publish/linux-x64/`. On Windows, `HabitShare-*-win-x64.exe` registers the per-user `habitshare://` handler itself on launch; `Register-HabitShareProtocol.ps1` can register it ahead of time from the published folder. No installer is required.

## Projects

| Project | Purpose |
| --- | --- |
| `HabitShare.Core` | Habit logic, local JSON storage, Ed25519 identity, invitations, NIP-44 encryption, Nostr events/relays and encrypted habit sync |
| `HabitShare.UI` | Shared Avalonia UI, view models, QR rendering/decoding and `habitshare://` launch handling |
| `HabitShare.Android` | Android app, local reminders and `habitshare://` intent handling |
| `HabitShare.Desktop` | Windows and Linux desktop client |
| `ConsoleApp.csproj` | Console demo using the local habit store |
