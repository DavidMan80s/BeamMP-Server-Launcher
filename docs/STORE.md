# Publishing to the Microsoft Store

Notes from Microsoft's documentation, read on 2026-12-27 (Store Policies version 7.20). Check the current text before submitting. This isn't legal advice.

## Packaging
- **Submit as MSIX.** Microsoft lists free code signing as a benefit of MSIX. Submitting an EXE or MSI needs our own code signing certificate.
- Store signing covers the Store version only. The exe on GitHub stays unsigned, so SmartScreen can still warn about it.
- The app is currently built as an unpackaged single exe, so an MSIX build has to be added.
- Settings: in a package, new files under AppData go to a private per-app folder. Microsoft's docs don't state plainly that they survive updates, so test this with a real package. Expect them to be removed on uninstall.
- The server lives outside AppData, so Windows doesn't redirect it and uninstalling shouldn't remove it.

## Before submitting
| Item | Policy | Status |
|---|---|---|
| Name: must not mislead about the relationship to other products. "BeamMP" is another project's name, so ask the BeamMP team for permission, or use a name like "Server Launcher for BeamMP" | 10.1.1, 11.2 | To do |
| Say at the **start** of the description that the app needs BeamMP-Server, a separate download | 10.2.4 | To do |
| Privacy policy at a public URL (always required for desktop apps). Cover: GitHub downloads, the public IP lookup (ipify, icanhazip), phone control, and that the AuthKey stays on the PC | 10.5.1 | To do |
| Downloaded third-party software must add to the app's function. The server clearly does; the one-click mods are the greyer area | 10.2.2, 10.2.3 | Review risk |
| Phone control uses plain HTTP, but personal information must be sent securely. Player names and chat may count | 10.5.4 | Review risk |
| Chase Mode declares no licence. We only link to its author's download, but ask the author first | 11.2 | To do |
| Clean uninstall: tell people the server folder stays and can be deleted by hand | 10.2.7 | Said in the guide; add to the listing |
| Certification notes: how to test, including that starting a server needs an AuthKey | 10.3.2 | To do |
| Screenshots must not show a real AuthKey, public IP or server name | | To do |
