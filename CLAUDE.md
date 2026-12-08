# Switchboard

Windows tray launcher styled like macOS Control Center (.NET 8 WPF + a little WinForms for the tray, C#). Single project, all sources at the repo root.

## Build
- `dotnet build -c Release` to check it compiles.
- `build.cmd` publishes a local test copy to `dist\` and starts it (no update address, never self-updates, never touches the launch-at-login entry; only the installed copy writes that).

## Releases and auto-update
- Installer and self-update use Velopack (`Updater.cs`; `VelopackApp.Build().Run()` at the top of `Program.Main`, which replaces WPF's generated Main via `<StartupObject>`).
- `.github/workflows/release.yml` runs on every push to `main`. It publishes a GitHub release `v<Version>` only when `<Version>` in `Switchboard.csproj` has no release yet.
- **To ship a change: bump `<Version>` in `Switchboard.csproj`, commit, push to `main`.** Keep `app.manifest`'s assemblyIdentity version roughly in step.
- The workflow passes `-p:UpdateUrl=<repo url>`; the csproj embeds it as `AssemblyMetadata("UpdateUrl")`. Builds without it have updates turned off.
- Keep `VPK_VERSION` in the workflow equal to the Velopack package version in the csproj.
- Updates install only when Keep Awake is off, displays are on, and no panel/settings window is open (`App.OnStartup`).
- User data lives in `%AppData%\Switchboard` (settings, log), separate from the install folder `%LocalAppData%\Switchboard`.
