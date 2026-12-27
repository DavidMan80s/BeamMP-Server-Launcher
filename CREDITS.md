# Credits & third-party notices

Unofficial BeamMP Server Launcher is an **unofficial** fan-made tool. It is not affiliated with, endorsed by, or supported by the BeamMP team or BeamNG GmbH. "BeamMP" and "BeamNG.drive" are trademarks of their respective owners and are used here only to describe what this app works with.

## Software this app works with (not included)

| Project | Author | Licence | How it's used |
|---|---|---|---|
| [BeamMP-Server](https://github.com/BeamMP/BeamMP-Server) | BeamMP team | AGPL-3.0 | **Not bundled.** Downloaded on request from the official GitHub releases and run as a separate process. |
| [Microsoft Visual C++ Redistributable](https://aka.ms/vs/17/release/vc_redist.x64.exe) | Microsoft | Microsoft licence | Needed by BeamMP-Server.exe. We only link to Microsoft's download. |

## Community mods offered on the "Get mods" page (not included)

These are **not bundled**. The app only stores each mod's name, author, description and links. When you click Install, the mod is downloaded directly from its author's GitHub release. All credit goes to their developers. Please star their repositories and report problems to them, not to this project.

| Mod | Author | Licence | Links |
|---|---|---|---|
| BeamJoy Revived | [foodcache3](https://github.com/foodcache3) | GPL-3.0 (repository LICENSE file; the website says MIT) | [GitHub](https://github.com/foodcache3/BeamJoy-Revived) · [Docs](https://beamjoy.net/docs/) |
| BeamJoy Sandbox (the project BeamJoy Revived continues) | [my-name-is-samael](https://github.com/my-name-is-samael) | see repository | [GitHub](https://github.com/my-name-is-samael/BeamJoy-sandbox) |
| Chase Mode | [NikolasSnorkell](https://github.com/NikolasSnorkell) | **No licence declared**: all rights reserved by the author | [GitHub](https://github.com/NikolasSnorkell/BeamMP_Chase_Mode) |

## Online services the app contacts

| Service | When | What is sent |
|---|---|---|
| GitHub API / releases (`api.github.com`, `github.com`) | When you check for or download server updates, or open/install from Get mods | Generic `User-Agent: BeamMPServerLauncher` |
| [ipify](https://www.ipify.org/) (`api.ipify.org`), fallback [icanhazip](https://icanhazip.com/) (`ipv4.icanhazip.com`) | Only when you click **Look up public address** on the Dashboard (or refresh it after that) | Nothing but the request itself, to learn your public IP |

## Libraries included in the app

| Package | Version | Author | Licence |
|---|---|---|---|
| [Microsoft.WindowsAppSDK](https://github.com/microsoft/WindowsAppSDK) (WinUI 3) | 2.7.2 | Microsoft | MIT |
| [Microsoft.Windows.SDK.BuildTools](https://www.nuget.org/packages/Microsoft.Windows.SDK.BuildTools) | 10.0.28000.3231 | Microsoft | MIT (build-time only) |
| [CommunityToolkit.Mvvm](https://github.com/CommunityToolkit/dotnet) | 8.4.2 | .NET Foundation and contributors | MIT |
| [QRCoder](https://github.com/codebude/QRCoder) | 1.10.0 | Raffael Herrmann, Shane Krueger | MIT |
| [System.Drawing.Common](https://github.com/dotnet/winforms) (needed by QRCoder) | 8.0.34 | .NET Foundation and contributors | MIT |
| [ASP.NET Core](https://github.com/dotnet/aspnetcore) (serves the phone page) | 10.0 | .NET Foundation and contributors | MIT |
| [.NET runtime](https://github.com/dotnet/runtime) | 10.0 | .NET Foundation and contributors | MIT |

Test-only (not shipped): xUnit (Apache-2.0), Microsoft.NET.Test.Sdk (MIT), coverlet.collector (MIT).

## Information sources

- [BeamMP documentation](https://docs.beammp.com/): setting descriptions, the built-in map list, the server tag list, the Resources folder layout and value limits. Text in the app is paraphrased, not copied.
- Console commands and log formats were checked by running BeamMP-Server v3.9.3 locally.

## Artwork

- App icon: original artwork made for this project (`src/BeamMPServerLauncher/Assets/AppIcon.ico`, and `Store/Images` and `docs/store/logos` for the Microsoft Store). No BeamMP or BeamNG logos are used.
- MAD Software logo (`Assets/MadSoftware-*.png`): the developer's own logo, supplied by the owner. <https://madsoftware.gotpants.co.uk/>
- In-app icons: Segoe Fluent Icons, the system icon font that ships with Windows 11 (used through WinUI's `FontIcon`, not redistributed).

## Contributors

- Project owner and maintainers: see the Git history.
- Initial implementation written with the help of Claude (Anthropic).
