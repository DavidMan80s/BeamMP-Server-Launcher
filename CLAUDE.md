# Notes for Claude

- WinUI 3 (Windows App SDK 2.7.2), .NET 10, unpackaged. Build with `dotnet build src\BeamMPServerLauncher -p:Platform=x64`; test with `dotnet test tests\BeamMPServerLauncher.Tests`.
- The owner wants notes kept current: record every significant decision in `docs/DECISIONS.md` (dated entry) and every new dependency, asset or information source in `CREDITS.md` (with its licence).
- Legal constraints: free and open source, never sold. Never bundle BeamMP-Server (AGPL-3.0) or any BeamMP/BeamNG artwork; only use MIT/BSD/Apache-style dependencies unless the owner agrees otherwise.
- `Sample Server/` holds a real AuthKey: it is git-ignored and must never be committed, logged or copied into the repo. The `.githooks/pre-commit` hook (enabled via `core.hooksPath`) blocks ServerConfig.toml files and AuthKey-looking GUIDs; never bypass it with `--no-verify`. Tests use only the all-zero GUID.
- Get mods catalog (`Services/ModLibrary.cs`): never bundle a mod; check its licence and release layout before adding one, and credit it in CREDITS.md and the About page.
- Phone control (`Remote/`): never send the AuthKey to the phone or make it editable there; every `/api` route except `/api/pair` needs a paired device; in `app.js` insert text only with `textContent`. Add a test for each new route.
- To run the app without touching real settings, set `BEAMMP_LAUNCHER_DATA_DIR` and use `"RemoteBindAddress": "127.0.0.1"`.
- `AppSettings` must stay readable across versions: add properties, never rename or repurpose them. Store requirements are in `docs/STORE.md`.
- Store package: `build-store.ps1` (`-Test` for a local, unsigned one). Versions can't start with 0.
- `TomlDocument` must keep the user's ServerConfig.toml byte-for-byte except for edited values; add a unit test for any change there.
