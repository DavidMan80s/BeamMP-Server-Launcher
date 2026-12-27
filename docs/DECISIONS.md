# Decisions log

Why the project is built the way it is. Add a new entry when a decision changes; don't rewrite history, mark old entries as superseded.

---

## 2026-12-20: Initial architecture

### UI framework: WinUI 3 (Windows App SDK 2.7.2) on .NET 10
- **Why:** requested by the project owner. WinUI 3 is Microsoft's current native UI stack for Windows desktop apps, and Windows App SDK 2.7.2 was the latest stable release on NuGet when the project started.
- **.NET 10, not .NET 11:** .NET 10 is the LTS release (supported until Nov 2028). .NET 11 is STS. We can move up when the next LTS (.NET 12) ships.
- **Minimum OS:** Windows 10 1809+ (`TargetPlatformMinVersion 10.0.19041.0`), the WinUI 3 floor.

### Unpackaged, self-contained Windows App SDK
- `WindowsPackageType=None`: the app is a plain `.exe`, with no MSIX, certificate or Store needed. That makes it easy to ship on GitHub as a zip.
- `WindowsAppSDKSelfContained=true`: the Windows App SDK runtime ships in the app folder, so users don't install it separately.
- Consequence: `Windows.Storage.ApplicationData` isn't available, so settings live in `%LOCALAPPDATA%\BeamMPServerLauncher\settings.json` (see `AppSettings.cs`).
- `EnableMsixTooling=true` is required even though we're unpackaged. Without it, `dotnet publish` leaves out the app's own `.pri`/`.xbf` files and the Release build crashes at startup with a XamlParseException (found and fixed 2026-12-20).
- The self-contained x64 publish is about 233 MB / 520 files (it includes the .NET runtime and the Windows App SDK). Zipped for release it's much smaller. Trimming satellite languages is a possible later size win.
- Revisit if we want Store distribution or auto-update through MSIX/App Installer.

### BeamMP-Server is never bundled
- BeamMP-Server is AGPL-3.0. We **don't redistribute it**. The Setup page downloads the official `BeamMP-Server.exe` from the GitHub releases API (`api.github.com/repos/BeamMP/BeamMP-Server/releases/latest`), and only when the user clicks.
- The launcher runs the server as a **separate process**. It doesn't link to or include any BeamMP code, so the AGPL doesn't apply to this app's own code, and we're free to choose our own licence (MIT).
- The GitHub request sends a generic `User-Agent: BeamMPServerLauncher` and no user data.

### Format-preserving TOML editor instead of a TOML library
- The `ServerConfig.toml` the server generates contains helpful **comments** for each key. Most .NET TOML libraries (Tomlyn's model API, Tommy, etc.) lose or reorder comments when they re-serialize.
- `TomlDocument.cs` is a small line-based editor. It parses tables and single-line `key = value` pairs (string, int, float, bool) and, on save, **replaces only the value text of keys that changed**. Every other byte (comments, blank lines, plugin sections, arrays, unknown keys) is kept exactly. Unit tests cover this.
- Saves are atomic (write `.tmp`, then `File.Replace`) and keep the previous file as `ServerConfig.toml.bak`.
- Limits: multi-line strings, arrays and inline tables can be *preserved* but not *edited*. The BeamMP config doesn't use them for any key we edit.
- Revisit if BeamMP adds structured config values we need to edit (then consider Tomlyn's syntax-tree API, which can round-trip).

### Controlling the server via redirected stdin/stdout
- Tested against BeamMP-Server v3.9.3: with stdin/stdout redirected, the server accepts its normal console commands (`help`, `list`, `status`, `say`, `kick`, `reloadmods`, `protectmod`, `exit`, ...) and prints plain text with no ANSI codes.
- **Stop = send `exit`** (graceful shutdown, about 2 s), and only kill the process if it hasn't exited after 20 s. A separate "Force close" button kills immediately.
- v3.9.3 often exits with code `0xC0000005` (-1073741819) right after a clean `exit`. That's a server-side quirk, so the launcher doesn't report the code when it asked the server to stop.
- The server process is placed in a **Windows Job Object** with `KILL_ON_JOB_CLOSE`. If the launcher crashes, Windows ends the server too, so it never keeps the port busy invisibly.
- "Running" state is detected from the log line `ALL SYSTEMS STARTED SUCCESSFULLY`.
- The online player list is built by parsing log lines (`Assigned ID n to NAME`, `NAME Connection Terminated`). That's best-effort and may need updating if BeamMP changes its log wording.

### Creating a config: let the server write it
- Rather than writing our own default `ServerConfig.toml` (which would lack the server's own comments and could drift from new versions), "Create config" runs the server once, waits for the file to appear, then sends `exit`/kills it.

### Mods: disable by moving, delete via the Recycle Bin
- Client mods: `.zip` files in `<ResourceFolder>/Client`. Server plugins: folders in `<ResourceFolder>/Server` (documented BeamMP layout).
- **Disable** moves the item to a sibling `Client.disabled` / `Server.disabled` folder that the server ignores, so nothing is lost.
- **Remove** sends it to the Recycle Bin (`SHFileOperation` with `FOF_ALLOWUNDO`) so mistakes can be undone.
- Map mods are found by looking for `levels/<name>/` entries inside each client zip. The Maps page then offers them as `/levels/<name>/info.json`.
- `Resources/Client/mods.json` is created by the server itself, and we leave it alone.

### MVVM-light structure
- `AppState` (shared, observable) owns settings, the loaded config, the server process, console lines and players. Pages use code-behind for view logic plus `x:Bind`. That's simpler than a full MVVM layer for an app this size.
- CommunityToolkit.Mvvm is used for `ObservableObject` / `[ObservableProperty]` source generation.
- No CommunityToolkit WinUI controls package: a small `SettingRow` UserControl gives the Windows 11 settings look without adding a dependency.

### Branding
- No BeamMP or BeamNG logos or artwork are used. The app icon is original (generated in-repo).
- The name says what it's *for* ("BeamMP Server Launcher"). The About page and README say clearly that it's an **unofficial fan project, not affiliated with or endorsed by BeamMP or BeamNG GmbH**.
- If the BeamMP team ever objects to the name, rename it (e.g. "Server Launcher for BeamMP").

### Licence: MIT (placeholder, owner to confirm)
- Chosen as a permissive default for a free, never-sold tool. The owner may prefer GPL/AGPL to keep forks open; change `LICENSE` before the first public release if so.

---

## 2026-12-20: "Get mods" page (curated mod installer)

- The owner asked for one-click installs of **BeamJoy Revived** (foodcache3) and **Chase Mode** (NikolasSnorkell), with credits and GitHub links.
- **Never bundled.** As with BeamMP-Server, each mod is downloaded from its author's own GitHub release (the `releases/latest` API) only when the user clicks Install. The app ships only the name, author, description, links and licence of each mod (`Services/ModLibrary.cs`).
- **Licences checked via the GitHub API:**
  - BeamJoy Revived: the repository's `LICENSE` is **GPL-3.0**, which allows redistribution anyway. Its website says MIT, so the app shows GPL-3.0 (the file in the repo) and mentions the discrepancy. It's a fork of `my-name-is-samael/BeamJoy-sandbox` (per the GitHub fork parent), and that author is credited too.
  - Chase Mode: **no licence declared**, so all rights stay with the author. We must not redistribute it, which is why downloading from the author's own release (not a copy we host) matters. The app says this plainly. If the author objects, remove the entry.
- **Install layout:** release zips mirror the Resources folder (`Client/...`, `Server/<plugin>/...`). Chase Mode ships its client zip at the zip root, so root-level `.zip` files go to `Resources/Client`. A single wrapper folder is unwrapped. READMEs and loose files are skipped. Paths are checked against zip-slip before anything is written.
- **Updates overwrite files but delete nothing**, so plugin data (e.g. `BeamJoyData`, or files a plugin writes into its own folder) survives.
- **Install record:** `<Resources>/launcher-mods.json` stores version and top-level items per mod. Uninstall moves exactly those items to the Recycle Bin.
- Install, update and uninstall require the server to be **stopped** (Lua plugins and client zips are loaded at startup).
- The confirm dialog warns that this is third-party code running on the server and on players' games.
- **Adding a mod:** append a `LibraryMod` to `ModLibrary.Mods`, verify its licence and release layout, and add it to CREDITS.md and the About page.

## 2026-12-20: Console clean-up for plugin output
- Lua plugins (BeamJoy) print ANSI colour codes. `AppState.AddConsoleLine` strips them, and the console colours lines by log level itself.
- BeamJoy runs `powershell` for zip jobs, and PowerShell's CLIXML progress records end up on the server's stderr. `ServerProcess` drops lines that are PowerShell CLIXML.

## 2026-12-20: Keeping AuthKeys out of git
- The owner asked that AuthKeys never be committed. There are three layers:
  1. `.gitignore` ignores `Sample Server/`, every `ServerConfig.toml` (plus `.bak`/`.tmp`), and server runtime files.
  2. A versioned **pre-commit hook** (`.githooks/pre-commit`, enabled with `git config core.hooksPath .githooks`) blocks commits that stage a ServerConfig.toml or anything under `Sample Server/`, or that add a line with `AuthKey` plus a GUID. The all-zero test placeholder is allowed. Matches are printed redacted. Tested: it blocks both cases and passes on the clean tree.
  3. Unit tests only ever use `00000000-0000-0000-0000-000000000000`.
- A fresh clone must run `git config core.hooksPath .githooks` once (noted in the README).

## 2026-12-20: Local and public IP on the Dashboard
- The owner asked to see the LAN and WAN addresses. A **Connect** card above Online players shows `ip:port` for both, with copy buttons, a refresh button, and the port-forwarding hint.
- **Local IP:** the IPv4 address of the adapter that has a default gateway, so virtual adapters (VirtualBox/Hyper-V host-only, e.g. 192.168.56.x) are skipped. Tested on a PC with both a real and a host-only adapter: it picks the real one.
- **Public IP:** a PC behind a router can't see its own WAN address, so we ask a plain-text echo service: `https://api.ipify.org`, falling back to `https://ipv4.icanhazip.com`. The request reveals nothing beyond the IP itself (which any server sees) plus a generic User-Agent. It's looked up once per session when the Dashboard first opens, and again only when the user clicks refresh.
- **Hide toggle** (eye icon) masks the public IP for streamers. It's saved as `HidePublicIp` in settings.
- The card first went in the top strip as a 4th column, but that truncated the addresses and the Restart/Force-close buttons at 1200 px wide, so it moved to the right-hand column (widened to 320 px).
- Not done: checking whether the port is actually reachable from the internet. That needs an outside service to probe the port; see the ideas list.

## 2026-12-20: Mod controls page
- The owner asked for per-mod buttons, and then for a help page per mod listing its commands, with a button to post a command in chat.
- **Chat commands are client-side input.** `/chaseme` and `/stopchase` only run when a player types them, because the mod reads `onChatMessage` with that player's ID. The server console can't type as a player. So chat commands get an **Announce** button that posts e.g. `[Chase Mode] /chaseme - become the fugitive…` with `say`, telling players what to type.
- **Running a mod's code from the launcher:** BeamMP's console has `lua <state>` (the state is the plugin's folder name), then `:exit`. Chase Mode's in-game panel calls the global `chasesStartChaseFromUIFunc(playerId, json)`, so the launcher calls that same function with a chosen fugitive and the panel's settings. Its stop button calls `endChase(reason, 'system')`, which returns early if no chase is running. This works with no change to the mod.
- **BeamJoy** registers real console commands (`bj …`), so those get **Run** buttons that send them straight to the server (Run… asks for arguments first). There's also a Set group shortcut (`bj group <name> <group>`).
- **`say` vs `bj say`:** BeamJoy's console hook also handles plain `say`, so the message could appear twice. With BeamJoy installed the launcher announces with `bj say`.
- The command lists live in `Services/ModGuides.cs`, taken from each mod's source and English locale file (BeamJoy v2.3.0, Chase Mode release in use). If a mod changes its commands, update this file.
- A mod's card only shows when its server folder exists (`Server/chases`, `Server/BeamJoyServer`). Buttons are disabled while the server isn't running.
- About page: removed "It will never be sold." at the owner's request. The free/never-sold rule still stands in CLAUDE.md.

## 2026-12-20: First release and GitHub repo
- Repo: `DavidMan80s/BeamMP-Server-Launcher`, **private** for now. Its description says it manages **local** BeamMP servers, because there's no remote-server support yet.
- There's no MSIX or installer: MSIX needs a signing certificate, and an unsigned one won't install for others. README links to `releases/latest/download/<asset>` so the link always points at the newest version.
- **Revised the same day (owner feedback):** v0.1.0 first went up as zips of a plain publish folder, 434 files in 88 folders, plus an ARM64 zip. Now:
  - **Single file:** `PublishSingleFile` + `EnableCompressionInSingleFile` make one self-contained `BeamMPServerLauncher.exe`, about 91 MB. The Windows App SDK forces `IncludeAllContentForSelfExtract`, so it unpacks to `%TEMP%\.net` on first run: about 1.4 s cold, 0.5 s after that.
  - **English-only WinUI strings:** 86 of the folders were WinUI's translated control strings (`*.mui`). The app's UI is English, so a `DropNonEnglishMui` target removes all but `en-*` from the publish list.
  - **No ARM64:** BeamMP-Server.exe ships for Windows x64 only, and Windows on ARM runs x64 apps under emulation, so the project is now x64-only.
  - The single exe was checked by unpacking it and scanning all 349 files for the AuthKey and server name: none found.
- Before upload, every file in the publish folders was scanned for the real AuthKey and server name (UTF-8 and UTF-16), and for any .toml/.bak/.log/settings.json: none found. The staged repo files were scanned too: the real server name had been used in a unit-test sample and was replaced.
- The zips contain only the launcher: no BeamMP-Server.exe (AGPL, never bundled), no config, no mods.
- While the repo is private, the download link only works for people with access to it.

## 2026-12-20: Launcher next to the server picks that folder (v0.1.1)
- The owner asked for this: if `BeamMP-Server.exe` is in the same folder as the launcher at startup, that folder becomes the server folder. It is saved and a console line says so.
- The check uses `Environment.ProcessPath`, not `AppContext.BaseDirectory`. In the single-file build the latter is the temp extraction folder.
- It wins over a different saved folder, because putting the launcher there is a clear signal. With no server next to it, the saved folder is left alone. Tested both ways.

## 2026-12-24: Phone control (v0.2.0)
- The owner wanted the app's controls on a phone without maintaining a phone app. The launcher serves a web page on the local network instead. Code is in `Remote/`, the page in `Remote/Web/` (plain HTML/CSS/JS, embedded in the exe, no build step or framework).
- **Kestrel** (ASP.NET Core) rather than `HttpListener`, which needs admin rights to listen beyond localhost. It adds about 13 MB to the exe (95 to 108 MB), and the first-ever start takes about 5 s to unpack (1.4 s after that). It is built with `CreateEmptyBuilder`, so no stray `appsettings.json` or environment variable can change where it listens.
- **One code path:** requests go through `AppRemoteBackend` to `AppState` on the UI thread, like a button click. The page polls every 1.5 s, because phones suspend long-lived connections when the screen is off.
- **Security:**
  - Off by default. Only private, loopback, link-local and Tailscale (100.64.0.0/10) source addresses are answered.
  - Pairing codes are 8 digits, single use, last 5 minutes and are cancelled after 5 wrong guesses. In the QR link the code sits after `#`, so it is never sent in a URL.
  - A paired phone holds a random 256-bit token in an HttpOnly, SameSite=Strict cookie. Only its SHA-256 hash is saved.
  - Other websites can't act as the phone: POSTs need a custom header and JSON, and the Host must be an IP address or this PC's name.
  - The AuthKey is never sent, only whether one is set, and it is masked in console text. AuthKey, IP and ResourceFolder can't be changed from the phone.
  - The `lua` console command is refused, because server Lua can run programs on the PC. Multi-line input is refused, so a value can't carry a second command.
  - Player names and chat are untrusted, so the page only inserts text with `textContent`, backed by a strict Content-Security-Policy.
  - **Accepted risk:** it is plain HTTP, so someone already on the same network could read the traffic, including the phone's token. HTTPS would need a certificate that phones distrust without manual setup.
- Settings edits send only changed fields and are applied to a fresh copy of the file, so an invalid edit changes nothing.
- `BEAMMP_LAUNCHER_DATA_DIR` moves the settings folder, and `RemoteBindAddress` in settings.json limits the address used. Both exist mainly for testing without touching real settings or the firewall.
- Tested in a phone-sized browser over loopback against a scratch server with faked players. **Not yet tested:** a real phone over Wi-Fi, and the Windows Firewall prompt.

## 2026-12-27: Guided setup and safer settings (v0.3.0)
- Preparing for the Microsoft Store: someone who finds the app there may know nothing about BeamMP servers. Setup now opens with a three-step guide (install or choose a server, create its config, add the AuthKey). The step shown follows from what's on disk, so it can be left and resumed.
- **Recommended folder: `%USERPROFILE%\BeamMP-Server`.** No admin rights needed, not synced by OneDrive (Documents often is), and outside AppData, which Windows redirects for Store apps and clears on uninstall. The guide refuses Program Files, Windows, AppData, OneDrive, network folders, drive roots and the game folder for new installs. An existing server can stay wherever it is.
- The server is still never bundled: it's downloaded from BeamMP's GitHub releases when the user clicks.
- **Settings:** saved by writing a new file and swapping it in, with `settings.json.bak` used if the main file is damaged. Unknown properties are kept, so going back a version loses nothing. Rule: add properties, never rename or repurpose them.
- The theme is now also applied at app level, which fixes near-invisible window buttons, status dots and console text when the launcher's theme differs from Windows.
- Tested: fresh install, bad and good key, upgrade from the released v0.2.0 exe with settings kept, and a missing server folder. **Not tested:** a PC without the Visual C++ runtime, and running as a Store (MSIX) package.
- What the Store itself needs is in [STORE.md](STORE.md).

## 2026-12-27: Microsoft Store package (v1.0.0)
- `build-store.ps1` builds an MSIX from the same project (`StorePackage=true`). The plain exe is unchanged and stays on GitHub. How to build and submit is in [STORE.md](STORE.md).
- **Version 1.0.0** instead of 0.3.0, because the Store refuses versions starting with 0. 0.3.0 was never released.
- The Store identity lives in `Store/identity.json`. The script refuses to build an upload while it holds placeholders.
- The Windows App SDK and .NET are included in the package, like the exe, so there's one tested combination. Cost: about 106 MB.
- **Settings** use the package's `LocalState` folder rather than relying on Windows redirecting AppData, so the location is explicit and the "open data folder" link works. The exe version's settings are copied once, so switching to the Store version loses nothing.
- No firewall rule is declared in the package, so installing never opens a port. Windows asks when phone control is first turned on.
- **Developer name: MAD Software** (<https://madsoftware.gotpants.co.uk/>), used for the publisher, file details, licence and About page. The app keeps its own icon; the MAD logo is only used for the developer.
- Tested by installing an unsigned test package: it starts, copies the exe version's settings, runs and stops a server, and keeps its settings (including paired phones) through an update from 1.0.0 to 1.0.1.
- **Name: "Unofficial BeamMP Server Launcher"**, reserved in Partner Center on 2026-12-27 and used everywhere the app shows its name. "Unofficial" makes the relationship to BeamMP clear. The exe, repo and settings folder keep their old names, so links, updates and saved settings still work.
- Store icons are drawn by `Store/make-icons.py` from the same original design as the app icon.

## 2026-12-27: Public IP lookup only on click
- Replaces the automatic lookup from 2026-12-20. The Dashboard now shows **Look up public address**, with a note saying which services are asked and that they see the user's IP. Nothing is contacted until it's clicked, and the choice isn't remembered between sessions.
- Why: Store policy 10.5.2 wants opt-in consent before personal information goes to an outside service, and it's better for privacy anyway.

## Ideas / not done yet
- Scheduled restarts (e.g. nightly) and a crash-restart limit.
- Multiple server profiles (several folders/ports).
- Tray icon / run minimized.
- Show public IP and test whether the port is reachable.
- Edit `BEAMMP_*` environment-variable overrides.
- Lua plugin template generator.
- Localisation.
