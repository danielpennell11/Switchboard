using System;
using System.Diagnostics;
using System.Windows.Threading;

namespace Switchboard
{
    internal enum AwakeMode { Off, Indefinite, Timed, UntilRenders }

    /// <summary>Amphetamine-style keep-awake, using the same request Windows media players use.</summary>
    internal sealed class KeepAwake
    {
        const uint ES_CONTINUOUS = 0x80000000;
        const uint ES_SYSTEM_REQUIRED = 0x00000001;
        const uint ES_DISPLAY_REQUIRED = 0x00000002;

        public static readonly (string Label, int Minutes)[] Durations =
        {
            ("Indefinitely", 0),
            ("For 30 minutes", 30),
            ("For 1 hour", 60),
            ("For 2 hours", 120),
            ("For 4 hours", 240),
            ("For 8 hours", 480),
            ("Until renders finish", -1),
        };

        readonly Func<AppSettings> settings;
        readonly DispatcherTimer timer;
        bool seenRender;
        DateTime lastRenderSeen;
        bool displaySuspended;
        int ticks;

        public AwakeMode Mode { get; private set; } = AwakeMode.Off;
        public DateTime EndsAt { get; private set; }
        public int RunningRenders { get; private set; }
        public int ActiveMinutes { get; private set; }
        public bool IsOn => Mode != AwakeMode.Off;

        public event Action Changed;
        /// <summary>Raised when Keep Awake turns itself off. True when it was waiting on renders.</summary>
        public event Action<bool> Ended;

        public KeepAwake(Func<AppSettings> settings)
        {
            this.settings = settings;
            timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            timer.Tick += (s, e) => Tick();
        }

        public void Start(int minutes)
        {
            ActiveMinutes = minutes;
            if (minutes < 0)
            {
                Mode = AwakeMode.UntilRenders;
                seenRender = false;
                RunningRenders = CountRenders();
                if (RunningRenders > 0) { seenRender = true; lastRenderSeen = DateTime.UtcNow; }
            }
            else if (minutes == 0)
            {
                Mode = AwakeMode.Indefinite;
            }
            else
            {
                Mode = AwakeMode.Timed;
                EndsAt = DateTime.UtcNow.AddMinutes(minutes);
            }
            ticks = 0;
            timer.Start();
            Apply();
            Changed?.Invoke();
        }

        public void Stop()
        {
            Mode = AwakeMode.Off;
            timer.Stop();
            Apply();
            Changed?.Invoke();
        }

        public void Reapply() => Apply();

        public void SuspendDisplay(bool suspended)
        {
            displaySuspended = suspended;
            Apply();
        }

        void Apply()
        {
            uint flags = ES_CONTINUOUS;
            if (Mode != AwakeMode.Off)
            {
                flags |= ES_SYSTEM_REQUIRED;
                if (settings().KeepDisplaysOn && !displaySuspended) flags |= ES_DISPLAY_REQUIRED;
            }
            Native.SetThreadExecutionState(flags);
        }

        void Tick()
        {
            ticks++;
            if (Mode == AwakeMode.Timed && DateTime.UtcNow >= EndsAt)
            {
                Stop();
                Ended?.Invoke(false);
                return;
            }

            if (Mode == AwakeMode.UntilRenders && ticks % 5 == 0)
            {
                RunningRenders = CountRenders();
                if (RunningRenders > 0)
                {
                    seenRender = true;
                    lastRenderSeen = DateTime.UtcNow;
                }
                else if (seenRender && (DateTime.UtcNow - lastRenderSeen).TotalSeconds >= 60)
                {
                    Stop();
                    Ended?.Invoke(true);
                    return;
                }
            }

            if (Mode != AwakeMode.Indefinite) Changed?.Invoke();
        }

        public string Status
        {
            get
            {
                switch (Mode)
                {
                    case AwakeMode.Off: return "Off";
                    case AwakeMode.Indefinite: return "On";
                    case AwakeMode.Timed: return FormatRemaining(EndsAt - DateTime.UtcNow) + " left";
                    default:
                        if (RunningRenders == 1) return "1 render running";
                        if (RunningRenders > 1) return RunningRenders + " renders running";
                        return seenRender ? "Render finished" : "Waiting for a render";
                }
            }
        }

        static string FormatRemaining(TimeSpan t)
        {
            if (t.TotalMinutes < 1) return Math.Max(0, (int)t.TotalSeconds) + " sec";
            int totalMin = (int)Math.Ceiling(t.TotalMinutes);
            int h = totalMin / 60, m = totalMin % 60;
            if (h == 0) return m + " min";
            return m == 0 ? h + " hr" : h + " hr " + m + " min";
        }

        int CountRenders()
        {
            int n = 0;
            foreach (var raw in settings().RenderProcesses)
            {
                var name = (raw ?? "").Trim();
                if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = name.Substring(0, name.Length - 4);
                if (name.Length == 0) continue;
                try
                {
                    var procs = Process.GetProcessesByName(name);
                    n += procs.Length;
                    foreach (var p in procs) p.Dispose();
                }
                catch { }
            }
            return n;
        }
    }
}
