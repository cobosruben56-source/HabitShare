# HabitShare Terms and Conditions

HabitShare is an offline-first application. Habit data, local identity, contacts and received friend snapshots are stored on the device. No account is created on a HabitShare server, and no HabitShare-operated server hosts accounts, habits or backups.

## Every user is their own node

On first launch HabitShare creates a local database/node for that user on that device. Each user stores their own data locally and is responsible for it. HabitShare does not operate a central account server, user directory or habit database. The desktop application is an optional peer and backup target; it is a client, not a server, and does not host accounts for other users.

## Local identity and backups

The app generates a 12-word BIP-39 recovery phrase on first use and derives an Ed25519 identity from it. The user ID is the SHA-256 hash of the Ed25519 public key. A separate secp256k1 key is derived from the same seed solely so that public Nostr relays can carry encrypted transport events.

The identity private keys remain in local application storage. Anyone who obtains the private keys, the recovery phrase or an unlocked device can act as that identity and read that user's local data. HabitShare cannot recover a lost phrase, and no server can reset it.

Identity exports are encrypted with AES-GCM using a key derived from the password chosen by the user. Keep the password, recovery phrase and exported backups safe. Losing them can permanently lose access to the identity.

## Friend invitations and sharing

Invitations and acceptances are signed locally with Ed25519 and exchanged directly as links or QR codes. Contacts are stored on-device. There is no public friend directory and no friend suggestions.

One signed invitation link carries the inviter's public keys, display name and habit-sharing choice. Accepting it and returning the signed acceptance completes pairing. Only accepted contacts receive habit snapshots, and incoming snapshots are checked against the contact's Ed25519 signature before being merged.

Each habit has a sharing toggle. A habit marked private stays on the user's device and is not shown to friends; the next sync sends a signed removal marker so friends stop seeing any earlier shared copy. The habit and its full history remain available to the user.

## Synchronization and third parties

Habit snapshots are encrypted end-to-end with NIP-44 and published as opaque signed events to public Nostr relays. Relays are independent third parties; they may be unreliable, may retain events indefinitely and can observe connection metadata such as IP addresses and timing. They cannot read habit contents without the derived conversation key. HabitShare does not operate, control or fund any relay.

LAN and WebRTC transport layers are planned but not enabled in this build. Manual link/QR exchange works without any network service.

## Data and availability

Habit tracking, identity management and manual pairing work offline. Relay sync requires internet access and at least one reachable public relay; delivery may be delayed until both peers have been online.

Local data can be lost if the device or its application data is removed, or if the operating system clears it. Users are responsible for keeping their own encrypted backups and recovery phrase secure. Android can route `habitshare://` links to the app. Windows URI registration is an optional per-user PowerShell step shipped beside the published desktop executable; no Windows installer is included and no server component is installed.

## No warranty

HabitShare is provided as-is, without warranty of any kind. The authors are not liable for lost data, lost identities, missed reminders, relay outages or unauthorized access resulting from a compromised device, phrase, password or backup.
