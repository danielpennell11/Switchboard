using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Threading;
using Velopack;
using Velopack.Sources;

namespace Switchboard
{
    /// <summary>
    /// Keeps an installed Switchboard up to date from the GitHub releases it was built from.
    /// Checks shortly after start and then every few hours, downloads new versions in the background,
    /// and installs them (a quick restart) once nothing would be interrupted. With automatic updates
    /// turned off it only looks, says once that a new version is out, and waits to be asked.
    /// Does nothing for a local developer build, which isn't installed and has no update address.
    /// </summary>
    internal sealed class Updater
    {
        static readonly TimeSpan FirstCheckDelay = TimeSpan.FromSeconds(30);
        static readonly TimeSpan CheckInterval = TimeSpan.FromHours(4);

        readonly UpdateManager mgr;
        readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
        DateTime nextCheck = DateTime.Now + FirstCheckDelay;
        bool busy;

        /// <summary>The release that's downloaded and waiting to be installed, if any.</summary>
        public VelopackAsset Ready { get; private set; }

        /// <summary>With automatic updates off: a newer version found on GitHub but not downloaded yet.</summary>
        public string Available => available?.TargetFullRelease.Version.ToString();
        UpdateInfo available;

        /// <summary>Raised (with the version) when automatic updates are off and a newer version turns up.</summary>
        public event Action<string> FoundUpdate;

        /// <summary>When this returns false, nothing happens on its own; Check Now and Update and Restart still work.</summary>
        public Func<bool> Automatic { get; set; } = () => true;

        /// <summary>Asked before installing automatically; return false to wait (e.g. Keep Awake is on).</summary>
        public Func<bool> CanRestartNow { get; set; } = () => true;

        /// <summary>Called to shut Switchboard down cleanly so the update can be installed.</summary>
        public Action ExitApp { get; set; }

        /// <summary>Called when an update has finished downloading.</summary>
        public event Action Downloaded;

        /// <summary>Where updates come from, baked in at build time by the release workflow.</summary>
        public static string FeedUrl =>
            typeof(Updater).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
                .FirstOrDefault(a => a.Key == "UpdateUrl")?.Value is { Length: > 0 } url ? url : null;

        public bool Enabled => mgr != null;

        /// <summary>True when running from the Setup install (…\Switchboard\current\Switchboard.exe next to ..\Update.exe).</summary>
        public static bool IsInstalledCopy
        {
            get
            {
                var dir = Path.GetDirectoryName(Environment.ProcessPath);
                return dir != null && Path.GetFileName(dir).Equals("current", StringComparison.OrdinalIgnoreCase)
                    && File.Exists(Path.Combine(Path.GetDirectoryName(dir)!, "Update.exe"));
            }
        }

        public Updater()
        {
            if (FeedUrl is not string url) { App.Log("Updates: off (developer build)."); return; }
            try
            {
                var m = new UpdateManager(new GithubSource(url, null, prerelease: false));
                if (!m.IsInstalled) { App.Log("Updates: off (not installed with Setup)."); return; }
                mgr = m;
                Ready = m.UpdatePendingRestart;
            }
            catch (Exception ex)
            {
                App.Log("Updates: couldn't start: " + ex.Message);
                return;
            }
            timer.Tick += async (s, e) => await TickAsync();
            timer.Start();
        }

        async Task TickAsync()
        {
            if (busy || mgr == null) return;
            busy = true;
            try
            {
                bool auto = Automatic();
                if (Ready == null && DateTime.Now >= nextCheck)
                {
                    nextCheck = DateTime.Now + CheckInterval;
                    if (auto) await CheckAsync(userAsked: false);
                    else await LookAsync();
                }
                if (auto && Ready != null && CanRestartNow()) InstallNow();
            }
            finally { busy = false; }
        }

        /// <summary>Automatic updates off: only asks GitHub whether there's a newer version, and says so once.</summary>
        async Task LookAsync()
        {
            try
            {
                var info = await mgr.CheckForUpdatesAsync();
                if (info == null) return;
                bool isNew = Available != info.TargetFullRelease.Version.ToString();
                available = info;
                if (isNew)
                {
                    App.Log("Updates: version " + Available + " is available (automatic updates are off).");
                    FoundUpdate?.Invoke(Available);
                }
            }
            catch (Exception ex)
            {
                App.Log("Updates: check failed: " + ex.Message);
            }
        }

        /// <summary>Downloads the newest version if needed, then installs it and restarts Switchboard. Returns a message if it couldn't.</summary>
        public async Task<string> UpdateNowAsync()
        {
            string result = Ready != null ? "" : await CheckAsync();
            if (Ready == null) return result;
            InstallNow();
            return "";
        }

        /// <summary>Checks GitHub for a newer version and downloads it. Returns a short status line.</summary>
        public async Task<string> CheckAsync(bool userAsked = true)
        {
            if (mgr == null) return "Updates are off for this copy of Switchboard.";
            if (Ready != null) return "Version " + Ready.Version + " is ready to install.";
            try
            {
                var info = await mgr.CheckForUpdatesAsync();
                if (info == null)
                {
                    if (userAsked) App.Log("Updates: Switchboard is up to date.");
                    return "Switchboard is up to date.";
                }
                var target = info.TargetFullRelease;
                App.Log("Updates: downloading version " + target.Version + "…");
                await mgr.DownloadUpdatesAsync(info);
                Ready = target;
                available = null;
                App.Log("Updates: version " + target.Version + " downloaded; it installs when Switchboard is idle.");
                Downloaded?.Invoke();
                return "Version " + target.Version + " downloaded.";
            }
            catch (Exception ex)
            {
                App.Log("Updates: check failed: " + ex.Message);
                return "Couldn't check for updates: " + ex.Message;
            }
        }

        /// <summary>Hands the downloaded version to the Velopack updater, then quits; it restarts Switchboard.</summary>
        public void InstallNow()
        {
            if (mgr == null || Ready == null) return;
            try
            {
                App.Log("Updates: installing version " + Ready.Version + " and restarting.");
                timer.Stop();
                // Restart in the tray, without popping the panel open.
                mgr.WaitExitThenApplyUpdates(Ready, silent: true, restart: true, restartArgs: new[] { "--background" });
                ExitApp?.Invoke();
            }
            catch (Exception ex)
            {
                App.Log("Updates: couldn't install: " + ex.Message);
                timer.Start();
            }
        }
    }
}
