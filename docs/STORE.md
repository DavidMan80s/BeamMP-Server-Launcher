# Publishing to the Microsoft Store

Notes from Microsoft's documentation, read on 2026-12-27 (Store Policies version 7.20). Check the current text before submitting. This isn't legal advice.

## Packaging
- **Submit as MSIX.** Microsoft lists free code signing as a benefit of MSIX. Submitting an EXE or MSI needs our own code signing certificate.
- Store signing covers the Store version only. The exe on GitHub stays unsigned, so SmartScreen can still warn about it.
- Settings are kept in the package's own `LocalState` folder. On first run the Store version copies the exe version's settings if there are any. Expect Windows to remove them on uninstall.
- The Store needs versions like 1.2.3 that don't start with 0, and every upload needs a higher one.
- After an update Windows may ask about the firewall again for phone control, because the app's install path changes with the version.

## Building it
1. Reserve the app's name in [Partner Center](https://partner.microsoft.com/dashboard).
2. Open **Product management > View app identity details** and copy the values into `src/BeamMPServerLauncher/Store/identity.json`. They must match exactly, including capitals. Done on 2026-12-27; the account's publisher display name is "mad software" in lower case. They aren't secret.
3. Set `<Version>` in the csproj, then run `powershell -ExecutionPolicy Bypass -File build-store.ps1`.
4. Upload `artifacts\store\*.msixupload`. It's unsigned on purpose: the Store signs it.

`build-store.ps1 -Test` makes a package for trying on this PC (Windows 11). Installing it needs an administrator PowerShell and `Add-AppxPackage -Path <file> -AllowUnsigned`. Build a second one with `-TestVersion 1.0.1` to test an update.

The package declares `runFullTrust`, a restricted capability that desktop apps need. If Partner Center asks why: "This is a desktop (Win32) app that starts, controls and stops a separate server program, BeamMP-Server.exe, and edits its configuration in a folder the user chooses."
- The server lives outside AppData, so Windows doesn't redirect it and uninstalling shouldn't remove it.

**Tested 2026-12-27** with a local unsigned package: it starts, runs and stops a server, and keeps its settings through an update. Not run: Microsoft's Windows App Certification Kit.

## Before submitting
| Item | Policy | Status |
|---|---|---|
| Name: "Unofficial BeamMP Server Launcher" is reserved. It still contains another project's name, so ask the BeamMP team for a written OK | 10.1.1, 11.2 | Reserved; ask BeamMP |
| Say at the **start** of the description that the app needs BeamMP-Server, a separate download | 10.2.4 | Written in [store/LISTING.md](store/LISTING.md) |
| Privacy policy at a public URL (always required for desktop apps) | 10.5.1 | Live at <https://madsoftware.gotpants.co.uk/beammp-server-launcher/privacy.html>, copied from [store/privacy.html](store/privacy.html). Update both whenever the app starts sending or storing something new |
| Opt-in consent before personal information goes to an outside service | 10.5.2 | Done: the public IP is only looked up when the user clicks |
| Downloaded third-party software must add to the app's function. The server clearly does; the one-click mods are the greyer area | 10.2.2, 10.2.3 | Review risk |
| Phone control uses plain HTTP, but personal information must be sent securely. Player names and chat may count | 10.5.4 | Review risk |
| Chase Mode declares no licence. We only link to its author's download, but ask the author first | 11.2 | To do |
| Clean uninstall: tell people the server folder stays and can be deleted by hand | 10.2.7 | In the guide and listing |
| Certification notes: how to test. The all-zero AuthKey runs a private server, so testers need no account | 10.3.2 | Written in store/LISTING.md |
| Screenshots must not show a real AuthKey, public IP or server name | | Done: `store/screenshots` |
