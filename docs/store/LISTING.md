# Store listing text

Copy each block into the matching Partner Center field. Limits are from Microsoft's documentation on 2026-12-27.

## Properties
- **Category:** Utilities + tools. (Not Games: Microsoft doesn't let an app move out of Games later.)
- **Does it access, collect or transmit personal information?** Yes. If the user clicks "Look up public address", an outside service sees their IP address, and phone control sends player names to a paired phone.
- **Privacy policy URL:** https://madsoftware.gotpants.co.uk/beammp-server-launcher/privacy.html
- **Website:** https://madsoftware.gotpants.co.uk/
- **Support contact:** https://github.com/DavidMan80s/BeamMP-Server-Launcher/issues

## Short description (under 270 characters)
```text
Run your own BeamMP server on your PC. Set it up with a simple guide, then change settings, maps and mods, and see who's playing. Needs BeamMP-Server, a separate free download the app can install for you. Unofficial.
```

## Description (up to 10,000 characters, no web addresses)
```text
This app needs BeamMP-Server, a separate free program made by the BeamMP team. It isn't included, but the app can download the official version from GitHub and set it up for you. You also need a free AuthKey from BeamMP, and players need BeamNG.drive with the BeamMP mod.

Run a BeamMP multiplayer server on your own Windows PC without editing config files or typing into a console window.

GET STARTED QUICKLY
A three-step guide installs the server, creates its settings and adds your AuthKey. Already have a server? Just choose its folder.

RUN YOUR SERVER
Start, stop and restart it with one click. Watch the live console, send commands, see who's online and kick players. The addresses players need are ready to copy, and you can hide your public one while streaming.

CHANGE SETTINGS SAFELY
Edit the server's name, description, tags, player and car limits and more in a clear form. Your existing file's comments and layout are kept, and a backup is saved.

PICK MAPS AND MANAGE MODS
Choose any built-in BeamNG.drive map, or a map from your own mods. Add mods and server plugins, or turn them on and off without deleting them.

USE YOUR PHONE
Turn on phone control to manage the server from a phone on your home network, with nothing to install on it. It's off by default, and only phones you pair can connect. Your AuthKey is never sent to the phone.

FREE AND OPEN SOURCE
No adverts, accounts or tracking.

GOOD TO KNOW
- The app manages servers on the same PC, not on another computer or a hosting service.
- For friends to join over the internet, you usually need to forward a port on your router.
- Uninstalling the app leaves your server where it is. To remove the server too, delete its folder.

This is an unofficial fan project by MAD Software. It is not affiliated with, endorsed by or supported by the BeamMP team or BeamNG GmbH. BeamMP and BeamNG.drive are trademarks of their respective owners.
```

## Product features (up to 20, one per box)
```text
Guided setup that can install the server for you
Start, stop and restart with one click
Live console and player list
Easy forms for every server setting
Map picker with all built-in maps
Add mods and turn them on or off
Control from your phone on your home network
Hide your public IP while streaming
Free and open source, with no adverts or tracking
```

## Screenshots (`docs/store/screenshots`, in this order)
| File | Caption |
|---|---|
| `1-dashboard.png` | See your server, console and players in one place |
| `2-guided-setup.png` | New to servers? Let the app install one for you |
| `3-server-settings.png` | Change every setting without editing a file |
| `4-maps.png` | Pick a map in one click |

They show a demo server with made-up players. `phone-control.png` is for the website, not the Store: it shows the phone page, not the Windows app.

## Store logos (`docs/store/logos`)
| Box in Partner Center | File |
|---|---|
| 9:16 Poster art | `poster-1440x2160.png` |
| 1:1 Box art | `box-2160x2160.png` |
| 1:1 App tile icon, 300 x 300 | `icon-300x300.png` |
| 1:1, 150 x 150 | `icon-150x150.png` |
| 1:1, 71 x 71 | `icon-71x71.png` |

Drawn by `src/BeamMPServerLauncher/Store/make-icons.py`.

## Search terms, if Partner Center asks
```text
BeamMP server
server manager
game server
multiplayer server
```

## Submission options: why runFullTrust is needed
```text
This is a desktop (Win32) app that starts, controls and stops a separate server program, BeamMP-Server.exe, and edits its configuration in a folder the user chooses.
```

## Submission options: notes for certification
```text
You can test this app without an account or the game.

1. Open the app. The Setup page shows a three-step guide.
2. Click "Install it for me". This downloads BeamMP-Server, an open-source program by the BeamMP team, from its official GitHub releases. An internet connection is needed.
3. If the PC doesn't have the Microsoft Visual C++ Redistributable (x64), the guide links to Microsoft's download. Install it and click Continue.
4. When asked for an AuthKey, enter this test value: 00000000-0000-0000-0000-000000000000
   Keep the suggested server name and click "Save and finish".
5. On the Dashboard, click Start. The server runs privately on this PC. If Windows Firewall asks, you can choose Cancel. Click Stop to end it.

Phone control is off by default. To test it, turn it on in Setup > Phone control, click "Pair a phone" and scan the code with a phone on the same network.

The app is unofficial and says so in its name, description and About page. BeamMP-Server is not included in the package. Uninstalling the app leaves the server folder, which the user can delete.
```
