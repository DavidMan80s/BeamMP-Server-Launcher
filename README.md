# Unofficial BeamMP Server Launcher

A free, open-source Windows app for running and managing a **local** [BeamMP](https://www.beammp.com/) server, i.e. one running on the same PC as the app. No more hand-editing `ServerConfig.toml` or juggling a console window.

Made by [MAD Software](https://madsoftware.gotpants.co.uk/).

> Managing a remote server (on another machine or a host) isn't supported yet.

## Download

**[⬇ Download BeamMPServerLauncher.exe (latest, Windows x64)](https://github.com/DavidMan80s/BeamMP-Server-Launcher/releases/latest/download/BeamMPServerLauncher.exe)**. All versions: [Releases](https://github.com/DavidMan80s/BeamMP-Server-Launcher/releases).

It's a single file: put it anywhere and run it. There's no installer, and .NET and the Windows App SDK are built in. The first start takes a few seconds longer while it unpacks to a cache folder. The app isn't code-signed yet, so Windows SmartScreen may warn the first time: click **More info → Run anyway**.

The download contains only the launcher. It doesn't include BeamMP-Server.exe, any config, or any mods; the app downloads the server from the official BeamMP releases when you ask it to.

> **Unofficial.** Not affiliated with or endorsed by the BeamMP team or BeamNG GmbH. This app will never be sold.

## Features

- **Mod controls**: for installed known mods (Chase Mode, BeamJoy Revived), command help, buttons that post a command in chat, Run buttons for console commands, Start/Stop chase with settings, and a BeamJoy Set group shortcut.
- **Dashboard**: start, stop (graceful `exit`), restart or force-close the server. A Connect card shows your local `IP:port`, and your public one if you ask it to look it up, with copy buttons (the public IP can be hidden for streaming). Live colour-coded console, command box with history, quick commands (status, list, reloadmods, say...), online player list with kick.
- **Server settings**: edit every `ServerConfig.toml` option in a friendly form: name (with `^` colour-code preview), description, official tag picker, AuthKey, private/public, guests, player and car limits, port, logging and update reminders. **Comments and formatting in the file are kept**, only changed values are rewritten, and a `.bak` backup is kept.
- **Maps**: one-click selection of every built-in BeamNG.drive level, plus map mods found automatically inside your `Resources/Client` zips. Custom path entry too.
- **Mods & plugins**: add client mods (.zip) by picker or drag-and-drop, enable/disable without deleting, protect/unprotect, reload on a running server. Add/enable/disable server Lua plugins. Removals go to the Recycle Bin.
- **Get mods**: one-click install, update and uninstall of community mods (currently [BeamJoy Revived](https://github.com/foodcache3/BeamJoy-Revived) by foodcache3 and [Chase Mode](https://github.com/NikolasSnorkell/BeamMP_Chase_Mode) by NikolasSnorkell), downloaded straight from each author's GitHub releases, with credits and links. See [CREDITS.md](CREDITS.md).
- **Phone control**: a web page served by the launcher, so a phone on your network can do most of this with nothing to install. Off by default, paired by QR code. See [Phone control](#phone-control).
- **Setup**: a three-step guide for first-time users recommends a folder and can install the server for you. You can also pick the server folder yourself, download or update `BeamMP-Server.exe` from the **official GitHub releases**, generate a fresh config, plus launcher preferences (auto-restart after a crash, theme...).
- Safety: the server can't be left running orphaned. If the launcher closes or crashes, Windows stops the server too.

## Requirements

- Windows 10 (version 2004 or later) or Windows 11, 64-bit (x64; Windows on ARM runs it under emulation, the same as BeamMP-Server.exe)
- [Microsoft Visual C++ Redistributable (x64)](https://aka.ms/vs/17/release/vc_redist.x64.exe) (needed by BeamMP-Server.exe itself)
- A BeamMP AuthKey from [Keymaster](https://keymaster.beammp.com/)

## Getting started

1. [Download](#download) and run `BeamMPServerLauncher.exe`.
2. **New to BeamMP servers?** Click **Install it for me**. The launcher downloads the official server into `BeamMP-Server` in your user folder (or a folder you choose) and creates its settings.
   **Already have one?** Click **I already have a server** and choose the folder with `BeamMP-Server.exe` in it. Shortcut: put `BeamMPServerLauncher.exe` in that folder and it's picked automatically.
3. Paste your AuthKey, name the server and click **Save and finish**.
4. Pick a map, then press **Start** on the Dashboard.

If you choose your own folder, avoid Program Files (Windows blocks the server from saving there), OneDrive (it would sync your AuthKey) and the BeamNG.drive game folder.

### Updating

Replace `BeamMPServerLauncher.exe` with the new one. Launcher settings and paired phones are kept in `%LOCALAPPDATA%\BeamMPServerLauncher`, with a backup copy, and the server, its config and its mods stay in the server folder. Updating the launcher touches neither.

For players outside your network, forward the server port (default 30814, TCP **and** UDP) and allow it through Windows Firewall. See the [BeamMP server guide](https://docs.beammp.com/server/create-a-server/).

## Phone control

1. On **Setup > Phone control**, turn it on. If Windows asks about the firewall, allow private networks.
2. Click **Pair a phone** and scan the QR code with a phone on the same network.
3. Optional: use **Add to Home Screen** in the phone's browser. On iPhone the home-screen version may ask to be paired again; use a new code.

From the phone you can start, stop and restart the server, use the console, kick players, message everyone, edit settings, change map and use the mod controls. The launcher must be open and the PC awake.

- Only paired devices get in. A pairing code works once and lasts five minutes, and you can remove a phone on the same page.
- **A paired phone can control the server, so only pair phones you trust.** The AuthKey is never sent to it. The AuthKey, resource folder, server files, mod installs and the `lua` console stay on the PC.
- The connection is plain HTTP, meant for a home network. **Don't forward this port on your router**: the launcher refuses internet addresses anyway. Away from home, use a private VPN such as Tailscale and open the PC's VPN address.

## Building from source

Needs the [.NET 10 SDK or newer](https://dotnet.microsoft.com/download). Visual Studio 2022/2026 with the *WinUI application development* workload works too, but isn't required.

After cloning, turn on the repo's pre-commit hook. It refuses commits that would include a ServerConfig.toml or anything that looks like an AuthKey:

```powershell
git config core.hooksPath .githooks
```

```powershell
dotnet build src\BeamMPServerLauncher -p:Platform=x64
```

```powershell
dotnet test tests\BeamMPServerLauncher.Tests
```

Release build: one self-contained `BeamMPServerLauncher.exe` (no .NET install needed on the target PC):

```powershell
dotnet publish src\BeamMPServerLauncher -c Release -o publish
```

## Project layout

```
src/BeamMPServerLauncher/
  Services/   TomlDocument (format-preserving TOML), ServerProcess, ModManager,
              MapCatalog, ServerTags, ServerDownloader, AppSettings, AppState
  Models/     ServerConfig (typed view of ServerConfig.toml)
  Views/      Dashboard, Config, Maps, Mods, Setup, About pages
  Controls/   SettingRow
tests/BeamMPServerLauncher.Tests/   unit tests for config read/write
docs/DECISIONS.md                   why things are the way they are
CREDITS.md                          third-party notices and credits
```

Settings are stored in `%LOCALAPPDATA%\BeamMPServerLauncher\settings.json`. Crash logs, if any, go to `crash.log` in the same folder.

## Licence

MIT. See [LICENSE](LICENSE). BeamMP-Server itself is AGPL-3.0 and is **not** included; see [CREDITS.md](CREDITS.md).
