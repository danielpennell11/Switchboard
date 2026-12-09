# Switchboard

Windows tray launcher styled like macOS Control Center (.NET 10 WPF + a little WinForms for the tray, C#; needs the .NET 10 SDK to build). Single project, all sources at the repo root.

## Tests
- `dotnet test tests/Switchboard.Tests` (xunit; reminder rules, LG input-command learning, settings migration, What's new). CI (`ci.yml`) runs them on PRs and branches; `release.yml` runs them before publishing.
- Add a test with any change to the reminder rules, monitor input logic or settings migration.

## Build
- `dotnet build -c Release` to check it compiles.
- `build.cmd` publishes a local test copy to `dist\` and starts it (no update address, never self-updates, never touches the launch-at-login entry; only the installed copy writes that).

## Releases and auto-update
- Installer and self-update use Velopack (`Updater.cs`; `VelopackApp.Build().Run()` at the top of `Program.Main`, which replaces WPF's generated Main via `<StartupObject>`).
- `.github/workflows/release.yml` runs on every push to `main`. It publishes a GitHub release `v<Version>` only when `<Version>` in `Switchboard.csproj` has no release yet.
- **To ship a change: bump `<Version>` in `Switchboard.csproj`, add a `WhatsNew.cs` entry for user-visible changes, commit, push to `main`.** Keep `app.manifest`'s assemblyIdentity version roughly in step.
- The workflow passes `-p:UpdateUrl=<repo url>`; the csproj embeds it as `AssemblyMetadata("UpdateUrl")`. Builds without it have updates turned off.
- Keep `VPK_VERSION` in the workflow equal to the Velopack package version in the csproj.
- The app is framework-dependent (`SelfContained=false`); `vpk pack --framework net10.0-x64-desktop` makes Setup and updates install the .NET 10 Desktop Runtime when missing. Keep that in step with `TargetFramework`.
- Settings › About › Update automatically (`AutoUpdate`): when off, the updater only looks and notifies once per version (`NotifiedUpdate`); Update and Restart installs.
- Automatic updates install only when Keep Awake is off, displays are on, and no panel/settings window is open (`App.OnStartup`).
- User data lives in `%AppData%\Switchboard` (settings, log), separate from the install folder `%LocalAppData%\Switchboard`.
