# CastDeck

CastDeck is a dark-themed Windows 10/11 desktop app that launches streaming apps and sends group
play/pause/stop commands to several **Android TV** and **Google TV** devices from one dashboard.
It talks to your TVs over your local network using Android debugging (ADB), with no accounts,
sign-ins, or cloud services involved.

## Download

[**Download CastDeck.exe (v1.0.0, 67.8 MB)**](https://github.com/PurrfectMIstake/CastDeck/releases/download/v1.0.0/CastDeck.exe) ·
[Release notes](https://github.com/PurrfectMIstake/CastDeck/releases/tag/v1.0.0)

The download is a portable, self-contained Windows 10/11 x64 executable; no installer or separate
.NET installation is needed. SHA-256:
`40B04414E1AC7A68A18FE72DA350763B5ECC2CDD7891D4CE3F7270A358E6DFD5`.

![CastDeck in preview mode](docs/screenshot-demo.png)

> The screenshot above shows **preview (demo) mode**, which uses sample TVs and sends no commands.

## Highlights

- **One dashboard for every TV** — saved Android TV / Google TV devices with live connection state,
  current app, and playback status.
- **Streaming app launcher** — a built-in catalog of 16 services (YouTube, Netflix, Disney+, Prime
  Video, Max, Hulu, Apple TV, Peacock, Paramount+, Crunchyroll, Tubi, Pluto TV, Plex, Jellyfin,
  Spotify, Twitch), each with its own brand icon. Launch an app on one TV or on every connected TV
  in the selected group.
- **Custom apps with icons** — add any other Android TV package name, pick a tile icon from a
  built-in set of ten generic icons (or keep a monogram), and it shows up as a launch tile.
- **YouTube links** — paste a link or an 11-character video ID and open it directly on the TVs in
  the group.
- **TV groups** — “All TVs” plus your own named groups (for example *Movie Night*); open apps,
  send remote commands, create, rename, edit membership, and delete.
- **Group remote** — Play/Pause (key code `85`) and Stop (key code `86`) sent to every connected TV
  in the group as best-effort media key events, plus per-TV Play/Pause, Stop, and Reconnect.
- **Managing TVs** — rename or remove saved TVs and reconnect offline ones from the app.
- **Network discovery** — mDNS browsing for Android wireless debugging endpoints plus a bounded
  `/24` TCP scan for classic port `5555` endpoints; pair once in the app and CastDeck remembers the TV.
- **Activity log & diagnostics** — timestamped, colour-coded activity stream, a rolling log file,
  ADB status in the sidebar, and a one-click data folder shortcut.
- **Self-contained** — one `dist\CastDeck.exe` with the .NET runtime, WPF, and Google's ADB
  platform-tools bundled inside.

## Requirements

- Windows 10 or Windows 11, x64. The published executable needs no separate .NET installation.
- TVs running **Android TV** or **Google TV** (including Chromecast with Google TV) with Android
  debugging enabled over Wi-Fi and allowed on the TV.
- The PC and the TVs on the same local network. Discovery uses mDNS (multicast UDP 5353), so a
  router with client isolation or multicast filtering may hide TVs from *Scan network*; adding a TV
  by IP address still works as long as the PC can reach the TV's debugging port.
- Streaming apps are signed in **once on each TV**, outside CastDeck. CastDeck stores no accounts,
  passwords, or tokens.

Not supported: Apple TV / AirPlay, Samsung or LG native TV control, Roku, and Cast-only Chromecast
devices (a Chromecast with Google TV works because it runs Google TV and supports ADB).

## Quick start

1. Download `CastDeck.exe` from [Releases](https://github.com/PurrfectMIstake/CastDeck/releases/latest)
   and run it, or build it yourself with the [source build](#building-from-source) commands.
2. Turn on debugging on each TV — see [Preparing your TVs](#preparing-your-tvs).
3. Open **TVs** in the sidebar, then click **Add a TV** or **Scan network**.
4. Go to **Cast**, pick a group, and click a streaming app tile, open a YouTube link, or use the
   group remote.

## Preparing your TVs

CastDeck supports both the modern pairing flow (Android 11+) and classic network debugging
(older Android TV devices and some TV brands that expose it directly).

### Android 11 and newer (wireless debugging pairing)

1. On the TV, open **Settings → System → About** and click **Build number** seven times to unlock
   developer options.
2. Open **Settings → System → Developer options** (some TVs call it *Debugging*), enable
   **Wireless debugging**, and confirm the prompt.
3. In CastDeck, open **TVs → Add a TV**. Enter the TV's IP address (shown on the TV's network
   screen and on the *Wireless debugging* screen).
4. On the TV choose **Pair device with pairing code**. It shows a six-digit code and a pairing
   port. Enter both in CastDeck and click **Pair TV**.
5. Keep the *Wireless debugging* screen open. CastDeck looks up the connect port via mDNS
   automatically after pairing. If it can't find it, type the **IP address & port** shown on the
   TV's *Wireless debugging* screen (the port is different from the pairing port) and click
   **Connect & add TV**.
6. If the TV shows an **Allow debugging?** prompt, choose **Allow**.

### Android 10 and older, or TVs with network debugging

1. Enable **Developer options** on the TV (usually by clicking **Build number** seven times in
   *About*), then enable **USB debugging** / **Debugging** / **Network debugging** (the label varies
   by manufacturer).
2. Some TVs have a built-in *Network debugging* switch; on others, connect the TV with a USB cable
   once or use the TV's own settings to enable ADB over TCP on port `5555`.
3. In CastDeck, open **TVs → Add a TV**, enter the TV's IP address, click **Use 5555** (or type
   the port), and click **Connect & add TV**.
4. Accept the **Allow debugging?** prompt on the TV.

> **Notes**
> - Keep the TV awake during setup.
> - On Android 11+, turning *Wireless debugging* off (or rebooting some TVs) revokes the pairing;
>   pair again from **Add a TV → Pair TV**.
> - If a TV shows as **Unauthorized**, accept the debugging prompt on the TV, then click
>   **Reconnect** on the TV card.

## Using CastDeck

### Cast view

- **Groups** — chips across the top: **All TVs** (everything saved) and your own groups. Pick a
  group to scope app launches, YouTube links, the group remote, and the TV list below. Use
  **New group** / **Edit group** to manage groups; a group must contain at least one TV.
- **Streaming apps** — each tile shows the service's brand icon and launches the app on every
  connected TV in the selected group. Under each tile, the app shows how many TVs in the group are
  online and have the app installed (for example `2/2 checked`), so you can spot missing installs
  before launching. Launching uses the TV launch activity (`LEANBACK_LAUNCHER`, then `LAUNCHER`,
  then a launcher fallback).
- **Custom apps** — click **Custom apps** to add any package name (for example
  `com.curiositystream.androidtv`). Pick a tile icon in the same dialog: **Monogram** (the default
  two-letter tile), **TV**, **Movies**, **Play**, **Music**, **Games**, **Sports**, **News**,
  **Favorites**, **Casting**, or **Apps**. Custom tiles can be removed from the same dialog;
  duplicate packages and invalid package names are rejected.
- **Open a YouTube link** — paste any of the formats below and press **Open on TVs** (or Enter).
  The canonical `https://www.youtube.com/watch?v=<id>` URL is opened with
  `am start -a android.intent.action.VIEW -d <url>`.
- **Group remote** — **Play / Pause** sends key code `85` and **Stop** sends key code `86` to every
  connected TV in the group. Key events are best-effort: native apps decide how to interpret them,
  and some players may need a moment to respond.
- **TVs in this group** — one card per TV in the selected group with name, model/address, live
  state, current app and playback state (Playing / Paused / Buffering / Stopped), per-TV
  Play/Pause and Stop buttons, and **Reconnect** for offline TVs.

![The Custom apps dialog with the icon picker](docs/screenshot-custom-apps.png)

*The Custom apps dialog: choose an icon for a new tile, or leave it on **Monogram**.*

Accepted YouTube inputs:

| Input | Example |
| --- | --- |
| Watch link (any YouTube host) | `https://www.youtube.com/watch?v=dQw4w9WgXcQ` |
| Short link | `https://youtu.be/dQw4w9WgXcQ` |
| Shorts / Live / Embed | `https://www.youtube.com/shorts/dQw4w9WgXcQ` |
| Music | `https://music.youtube.com/watch?v=dQw4w9WgXcQ` |
| Bare video ID | `dQw4w9WgXcQ` |
| Link without scheme | `www.youtube.com/watch?v=dQw4w9WgXcQ` |

Non-YouTube links are rejected with an inline message. Netflix, Disney+, and every other
non-YouTube service are **app-launch only** — CastDeck does not attempt deep links for them.

### TVs view

- **Scan network** — searches for mDNS endpoints (`_adb-tls-connect._tcp`, `_adb-tls-pairing._tcp`,
  `_adb._tcp`, `_androidtvremote2._tcp`) and probes port `5555` across the local `/24`. Results
  show an action per endpoint: **Pair** (opens the pairing dialog prefilled), **Connect**
  (prefills the connect dialog), or **Use IP**.
- **Add a TV** — manual pairing/connecting dialog described above.
- **Saved TVs** — each row shows the TV's name, connection state, identity details (manufacturer,
  model, Android version, address), and what is on screen. Use the pencil button to rename it or
  the trash button to remove it (with confirmation); offline TVs also show **Reconnect**.

### Activity view

- Shows recent activity with timestamps and levels (`INFO`, `OK`, `WARN`, `ERROR`) in chronological
  order, auto-scrolling to the newest entry at the bottom. **Clear** empties the list and the
  current log file; **Open data folder** opens the folder containing saved data and logs.
  Debug-level details go only to the log file, never to the UI.

## Preview (demo) mode

Set `CASTDECK_DEMO=1` before launching to explore the UI without any TVs or ADB. Preview mode:

- uses `%TEMP%\CastDeck-demo` as its data folder and never starts ADB or sends network commands;
- loads three sample TVs (two online with statuses, one offline), the groups *Movie Night* and
  *Whole Home*, and a custom app *Curiosity Stream*;
- simulates launch, remote, reconnect, and network-scan actions with `Preview: …` messages in the
  banner and activity log.

Optional: `CASTDECK_DEMO_SECTION=Cast|Devices|Activity` picks the starting view. The sidebar shows
**Preview mode** instead of **ADB ready**.

## Where data is stored

Everything is local to your Windows account. The default data root is `%LOCALAPPDATA%\CastDeck`;
set `CASTDECK_DATA_DIR` to override it.

| Path | Purpose |
| --- | --- |
| `devices.json` | Saved TVs (address, display name, model, manufacturer, Android version, last connected time) |
| `groups.json` | Your TV groups and their device addresses |
| `custom-apps.json` | Custom app tiles (name, package, monogram, colour, optional `iconKey`) |
| `logs\castdeck.log` | Rolling diagnostic log (rotated to `castdeck.log.old` once it passes 2 MB) |
| `tools\adb-37.0.3\` | Bundled ADB binaries extracted on first run (`adb.exe`, `AdbWinApi.dll`, `AdbWinUsbApi.dll`, `NOTICE.txt`, `source.properties`) |

JSON files are camelCase, indented, and written atomically (temporary file + move). If a file is
corrupt, CastDeck logs a warning and starts with an empty list instead of crashing.

### Environment variables

| Variable | Effect |
| --- | --- |
| `CASTDECK_DATA_DIR` | Override the data folder (useful for portable or isolated setups) |
| `CASTDECK_DEMO=1` | Start in preview mode (see above) |
| `CASTDECK_DEMO_SECTION` | Starting view in preview mode: `Cast`, `Devices`, or `Activity` |

## How it works

- **ADB server isolation** — the bundled `adb.exe` runs on its own server port `15037`
  (`ANDROID_ADB_SERVER_PORT` / `-P 15037`), so it never collides with a developer's existing ADB
  server. CastDeck starts the server at launch and runs `adb kill-server` on exit. Only one
  CastDeck window can run at a time.
- **Connecting** — wireless TVs are addressed as `ip:port` (`adb connect`). After `adb pair`,
  CastDeck resolves the connect port via mDNS, falling back to the classic port `5555` check or
  manual entry.
- **Launching apps** — for each launch CastDeck runs
  `cmd package resolve-activity --brief -a android.intent.action.MAIN -c <category> <package>`
  with `LEANBACK_LAUNCHER` first and `LAUNCHER` second, then `am start -n <component>`. If no
  component resolves or `am start` fails, it falls back to
  `monkey -p <package> -c android.intent.category.LEANBACK_LAUNCHER 1`. A service with several
  package names (for example Max) launches the first one installed on that TV.
- **App icons** — built-in brand marks and the generic custom-app icons are bundled as 24×24 SVG
  path data (`src\CastDeck\Services\AppIconData.cs`) and rendered as WPF vector geometry, recoloured
  for contrast on each tile. Nothing is downloaded at runtime. Custom apps store an optional
  `iconKey`; missing or unknown keys fall back to the monogram.
- **Status polling** — a background loop refreshes ADB device states every few seconds, reconnects
  saved TVs that dropped off, and reads each online TV's foreground app from
  `dumpsys activity activities` and media state from `dumpsys media_session` to show Playing /
  Paused / Buffering / Stopped. Installed packages are read with `pm list packages`; model and
  Android version with `getprop`.
- **mDNS** — one multicast query covers all four service types. The legacy scan is bounded to 254
  addresses in the local `/24` with a short connect timeout.
- **No auth in the app** — no OAuth, account linking, passwords, or token storage. The only
  credential-like value is Android's six-digit pairing code, which is passed to `adb pair` and
  never written to disk (it is redacted in debug logs).
- **No media handling** — CastDeck never captures, transcodes, or re-streams video and includes no
  media server, receiver APK, or DRM logic.

## Known limitations

- Streaming apps must already be installed and signed in on each TV.
- Non-YouTube services are app-launch only; CastDeck does not deep-link to titles or episodes.
- App icons are bundled vector marks, not icons extracted from the TV's installed APK. Built-in
  services always use their bundled logo; custom apps use the icon chosen in the picker (or a
  monogram).
- Group Play/Pause and Stop are best-effort `input keyevent` calls; playback apps differ in how
  they respond, and media sessions don't report playback for every app.
- Android 11+ wireless debugging ports change when wireless debugging is toggled; if a TV goes
  offline after a reboot, re-enable wireless debugging and pair/connect again.
- Pairing state is remembered per TV as long as the TV keeps authorizing this PC.
- The bundled platform-tools target Windows x64 only; the app targets Windows 10/11 x64.
- CastDeck has no telemetry and makes no internet requests.

## Building from source

Prerequisites: [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) on Windows. The
bundled ADB binaries live in `src\CastDeck\Adb\` and require no downloads.

```powershell
# Build (Debug)
dotnet build src\CastDeck\CastDeck.csproj

# Run the tests (unit tests + bundled-ADB integration checks)
dotnet test tests\CastDeck.Tests\CastDeck.Tests.csproj

# Publish the self-contained single-file executable to dist\CastDeck.exe
dotnet publish src\CastDeck\CastDeck.csproj -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true -p:DebugType=None -p:DebugSymbols=false -o dist
```

Helper scripts with the same commands:

```powershell
powershell -ExecutionPolicy Bypass -File scripts\build.ps1
powershell -ExecutionPolicy Bypass -File scripts\test.ps1
powershell -ExecutionPolicy Bypass -File scripts\publish.ps1
```

The test project (`tests\CastDeck.Tests`, xUnit) covers:

- ADB output parsing (`devices -l`, `getprop`, `pm list packages`, `resolve-activity`, `dumpsys
  activity activities`, `dumpsys media_session`, playback-state resolution);
- YouTube link parsing, app icon parsing (every built-in and custom option renders), IP/port/endpoint
  validation, the streaming catalog and custom-app rules;
- atomic JSON persistence (including custom-app icon keys) and corrupt-file recovery, logging and
  rotation, the watch-party no-op backend;
- `MainViewModel` behaviors in preview mode (groups, custom apps, renaming/removing TVs, YouTube
  validation, banners/activity, network scan, reconnect);
- an ADB CLI integration suite that extracts the bundled platform-tools to a temp folder, starts a
  real `adb.exe` server on a free port, and verifies `devices`, `connect`, `pair`, and shutdown
  behavior without needing a TV.

## Project layout

```
CastDeck/
├─ dist/                          Published single-file executable (created by publish)
├─ docs/                          README screenshots
├─ scripts/                       build.ps1, test.ps1, publish.ps1, make-icon.ps1
├─ src/CastDeck/
│  ├─ Adb/                        Bundled platform-tools (v37.0.3) embedded as resources
│  ├─ Assets/                     App icon (.ico, .png)
│  ├─ Converters/                 WPF value converters
│  ├─ Interop/                    Dark title-bar helper (DWM)
│  ├─ Models/                     Device, group, custom-app, catalog, ADB and discovery records
│  ├─ Services/                   AppPaths, AdbProvisioner, AdbClient, AdbParsers, DiscoveryService,
│  │                              StreamingCatalog, AppIcons, AppIconData, YouTubeLinkParser,
│  │                              EndpointUtil, LocalStore, LogService, WatchParty
│  ├─ Themes/                     Theme.xaml (dark palette, styles, control templates)
│  ├─ ViewModels/                 MainViewModel, DeviceViewModel, GroupViewModel, ServiceViewModel,
│  │                              commands, UI helpers
│  ├─ Views/                      CastView, DevicesView, ActivityView, and dialogs
│  ├─ App.xaml(.cs)               Startup, single-instance guard, demo mode, ADB lifecycle
│  └─ MainWindow.xaml(.cs)        Window chrome, sidebar navigation, banner
└─ tests/CastDeck.Tests/          xUnit test project
```

## Stream.io watch-party extension seam

CastDeck ships an extension interface for a future Stream.io-backed watch-party feature but
contains **no** GetStream dependency, API keys, authentication, or backend calls. The seam is
`IWatchPartyBackend` in `src\CastDeck\Services\WatchParty.cs`, with `NullWatchPartyBackend` as the
default no-op implementation passed into `MainViewModel`. A future backend can be plugged in
without touching the UI or ADB layers.

## Third-party notices and trademarks

- **Android platform-tools (ADB)** — © Google, licensed under the Apache License 2.0. The binaries
  and Google's `NOTICE.txt` are bundled unmodified in `src\CastDeck\Adb\` and extracted alongside
  `adb.exe` at runtime (`%LOCALAPPDATA%\CastDeck\tools\adb-37.0.3\NOTICE.txt`).
- **Zeroconf** (NuGet, v3.7.16) — MIT License; used for mDNS service discovery.
- **.NET 8 / WPF** — MIT License; bundled into the self-contained executable.
- **Simple Icons** (simpleicons.org) — CC0 1.0 Universal; source of most built-in brand marks.
- **Custom Brand Icons** (github.com/elax46/custom-brand-icons) — MIT License; source of the Disney+,
  Prime Video, Peacock, and Pluto TV marks.
- **Material Design Icons** (Pictogrammers, github.com/Templarian/MaterialDesign) — Apache License
  2.0; source of the generic custom-app icons.

CastDeck is an independent project and is not affiliated with, endorsed by, or sponsored by
Google, Android, Netflix, YouTube, Disney+, Amazon, Apple, or any other streaming service or device
maker. All product names, logos, and brands are property of their respective owners and are used
only for identification. Bundled brand marks are simplified icons used only to identify the apps
they launch.
