using System;
using System.Diagnostics;
using System.Threading.Tasks;

namespace Switchboard
{
    /// <summary>
    /// Turns the displays off the same way Windows does when the "Turn off my screen after"
    /// timer runs out: the request goes to the Windows power manager (SC_MONITORPOWER),
    /// which puts every display into standby. Any key press, click or mouse move wakes them,
    /// and the PC keeps running and sleeps on its own timer exactly as before.
    /// </summary>
    internal sealed class DisplayPower
    {
        const int GuardMs = 2500;
        const int MaxReissues = 3;

        readonly MessageWindow msg;
        readonly Func<AppSettings> settings;
        readonly KeepAwake awake;

        bool busy;
        DateTime offAt = DateTime.MinValue;
        int reissues;
        volatile bool realInput;
        InputWatch watch;

        const int MaxStrayWakes = 5;

        DateTime onAt = DateTime.UtcNow;
        bool offByUs;           // Switchboard turned them off, and nobody has woken them since
        int strayWakes;

        public bool DisplaysOn { get; private set; } = true;
        /// <summary>How long the displays have been on (zero while off).</summary>
        public TimeSpan OnFor => DisplaysOn ? DateTime.UtcNow - onAt : TimeSpan.Zero;
        public event Action Changed;

        /// <summary>
        /// The displays came on with no keyboard or mouse input at all since they went off: an app, Windows or a
        /// scheduled wake-up did it, not a person. (Allows a little slack for the clocks behind the two numbers.)
        /// </summary>
        internal static bool WokeByItself(TimeSpan inputIdle, TimeSpan offFor) =>
            inputIdle + TimeSpan.FromSeconds(1) >= offFor;

        /// <summary>Mouse travel (in screen pixels) below this, with no click, key or wheel, is a nudge, not a person.</summary>
        internal const double NudgePixels = 60;
        const int SettleMs = 1500;
        const int MaxNudges = 20;
        int nudges;

        /// <summary>
        /// Whether a wake-up was only a nudge: the mouse shifted a few pixels (a phone buzzing on the desk, a bumped desk,
        /// sensor jitter) and nothing was clicked, typed or scrolled. Someone waking the PC on purpose moves the mouse further.
        /// </summary>
        internal static bool IsNudge(bool realInput, double travelPixels, bool missedInput = false) =>
            !realInput && !missedInput && travelPixels < NudgePixels;

        /// <summary>
        /// Windows saw keyboard or mouse input more recently than Switchboard's watch did. Windows hides input from the
        /// watch while an app running as administrator is in front, or drops the watch if the PC was too busy; then a
        /// key press would look like nothing happened. Missed input always counts as a person.
        /// </summary>
        internal static bool MissedInput(TimeSpan windowsIdle, TimeSpan? watchIdle) =>
            watchIdle is not TimeSpan seen || windowsIdle + TimeSpan.FromMilliseconds(500) < seen;

        bool Missed() => watch != null && MissedInput(Native.IdleTime(), watch.SinceLastSeen);

        /// <summary>
        /// True for a moment after the displays wake from a possible nudge, while Switchboard waits to see whether
        /// someone's really there. Reminders treat the displays as still off.
        /// </summary>
        public bool Settling { get; private set; }

        public DisplayPower(MessageWindow msg, Func<AppSettings> settings, KeepAwake awake)
        {
            this.msg = msg;
            this.settings = settings;
            this.awake = awake;
            msg.DisplayState += OnDisplayState;
        }

        public async void TurnOff()
        {
            if (busy) return;
            busy = true;
            try
            {
                // Releasing a key or mouse button is input and would wake the displays straight
                // back up, so wait until everything is let go, then for the chosen delay.
                await WaitForInputRelease();
                var s = settings();
                bool overlay = false;
                if (s.GoodnightEnabled)
                {
                    // The goodnight screen takes the place of the delay.
                    if (!await GoodnightOverlay.Play(s.GoodnightName)) return; // cancelled
                    overlay = true;
                }
                else
                {
                    int delay = Math.Max(0, s.DisplayOffDelayMs);
                    if (delay > 0) await Task.Delay(delay);
                }

                // Keep Awake: stop asking for the displays to stay on while they're off,
                // but keep the PC itself awake.
                awake.SuspendDisplay(true);

                realInput = false;
                reissues = 0;
                strayWakes = 0;
                nudges = 0;
                offByUs = true;
                offAt = DateTime.UtcNow;

                if (s.WiggleGuard)
                {
                    // Watches for the whole time the displays are off, so a nudge at 3 AM is caught too.
                    watch?.Dispose();
                    watch = new InputWatch(() => realInput = true);
                }

                Post();
                if (overlay) _ = CloseOverlayLater();

                if (s.LockOnDisplayOff)
                {
                    await Task.Delay(400);
                    Native.LockWorkStation();
                }
            }
            catch (Exception ex)
            {
                App.Log("Turn off displays failed: " + ex);
            }
            finally
            {
                busy = false;
            }
        }

        void Post()
        {
            Native.PostMessage(msg.Handle, Native.WM_SYSCOMMAND, (IntPtr)Native.SC_MONITORPOWER, (IntPtr)2);
        }

        /// <summary>
        /// Keeps the black overlay up until the monitors have actually gone dark,
        /// so there's no flash of the desktop in between.
        /// </summary>
        async Task CloseOverlayLater()
        {
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < 2500 && DisplaysOn) await Task.Delay(50);
            await Task.Delay(DisplaysOn ? 0 : 400);
            GoodnightOverlay.Hide();
        }

        void EndWatch()
        {
            watch?.Dispose();
            watch = null;
        }

        /// <summary>Puts the displays back to sleep after a nudge, watching afresh.</summary>
        void BackToSleep()
        {
            realInput = false;
            watch?.ResetTravel();
            offAt = DateTime.UtcNow;
            reissues = 0;
            Post();
        }

        /// <summary>After a possible nudge, waits a moment: still only a few pixels and no click or key means back to sleep.</summary>
        async void SettleAfterWake()
        {
            Settling = true;
            try
            {
                await Task.Delay(SettleMs);
                if (watch == null || !offByUs || !DisplaysOn) return;
                double travel = watch.Travel;
                bool missed = Missed();
                if (IsNudge(realInput, travel, missed) && nudges < MaxNudges && !Native.IsLocked())
                {
                    nudges++;
                    App.Log($"Displays: woken by a mouse nudge ({travel:0} px, no click or key{(watch.Injected ? ", sent by an app" : "")}) after {(DateTime.UtcNow - offAt).TotalMinutes:0} min; turning them off again ({nudges}/{MaxNudges}).");
                    Settling = false;
                    BackToSleep();
                    return;
                }
                WokenByPerson($"keyboard or mouse ({(realInput ? "click or key" : missed ? "input Switchboard couldn't see, e.g. with an admin app in front" : $"{travel:0} px of mouse movement")})");
            }
            finally { Settling = false; }
        }

        void WokenByPerson(string how)
        {
            App.Log($"Displays: woken by {how} after {(DateTime.UtcNow - offAt).TotalMinutes:0} min.");
            offByUs = false;
            EndWatch();
            awake.SuspendDisplay(false);
        }

        void OnDisplayState(int state)
        {
            bool on = state != 0; // 2 = dimmed still counts as on
            if (on && !DisplaysOn)
            {
                bool inGuard = (DateTime.UtcNow - offAt).TotalMilliseconds < GuardMs;
                if (inGuard && watch != null && !realInput && !Missed() && reissues < MaxReissues)
                {
                    // Woken by a small mouse bump right after turning off: put them back to sleep.
                    reissues++;
                    Post();
                    return;
                }

                var idle = Native.IdleTime();
                var offFor = DateTime.UtcNow - offAt;
                // At the lock screen Switchboard can't see the keyboard or mouse, so any wake there is taken as a person.
                bool locked = Native.IsLocked();
                if (offByUs && !inGuard && !locked && WokeByItself(idle, offFor) && strayWakes < MaxStrayWakes)
                {
                    // Nobody touched anything: something else (an app keeping the screen on, Windows, a scheduled
                    // wake-up) turned them on. They were turned off on purpose, so put them back.
                    strayWakes++;
                    App.Log($"Displays: came back on by themselves after {offFor.TotalMinutes:0} min with no keyboard or mouse input; turning them off again ({strayWakes}/{MaxStrayWakes}).");
                    BackToSleep();
                    return;
                }
                onAt = DateTime.UtcNow;
                if (offByUs && !locked && watch != null && IsNudge(realInput, watch.Travel, Missed()) && nudges < MaxNudges)
                {
                    // Maybe just a nudge: wait a moment before deciding (keeps Keep Awake's screen request paused).
                    SettleAfterWake();
                }
                else if (offByUs)
                {
                    WokenByPerson(WokeByItself(idle, offFor) ? $"something other than the keyboard or mouse (after {strayWakes} stray wakes)"
                        : watch != null ? $"keyboard or mouse ({(realInput ? "click or key" : $"{watch.Travel:0} px of mouse movement")})" : "keyboard or mouse");
                }
                else awake.SuspendDisplay(false);
            }

            if (DisplaysOn != on)
            {
                DisplaysOn = on;
                Changed?.Invoke();
            }
        }

        static async Task WaitForInputRelease()
        {
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < 4000)
            {
                bool anyDown = false;
                for (int vk = 1; vk < 255; vk++)
                {
                    if ((Native.GetAsyncKeyState(vk) & 0x8000) != 0) { anyDown = true; break; }
                }
                if (!anyDown) return;
                await Task.Delay(25);
            }
        }
    }

    /// <summary>Watches (never blocks) keyboard and mouse input for a short time.</summary>
    internal sealed class InputWatch : IDisposable
    {
        readonly Native.HookProc kbProc, msProc;
        readonly Action onRealInput;
        IntPtr kbHook, msHook;
        int lastX = int.MinValue, lastY;
        long lastMoveAt;

        /// <summary>How far the mouse has moved (screen pixels) in its latest burst of movement: a pause of 3 seconds starts a new one.</summary>
        public double Travel { get; private set; }
        /// <summary>Some of the input was sent by an app rather than a device.</summary>
        public bool Injected { get; private set; }

        public void ResetTravel() { Travel = 0; Injected = false; lastX = int.MinValue; }

        long lastSeenAt;
        /// <summary>How long since the watch last saw any keyboard or mouse event; null if it hasn't seen one.</summary>
        public TimeSpan? SinceLastSeen => lastSeenAt == 0 ? null : TimeSpan.FromMilliseconds(Environment.TickCount64 - lastSeenAt);

        public InputWatch(Action onRealInput)
        {
            this.onRealInput = onRealInput;
            kbProc = KeyboardProc;
            msProc = MouseProc;
            IntPtr mod = Native.GetModuleHandle(null);
            kbHook = Native.SetWindowsHookEx(13 /* WH_KEYBOARD_LL */, kbProc, mod, 0);
            msHook = Native.SetWindowsHookEx(14 /* WH_MOUSE_LL */, msProc, mod, 0);
        }

        IntPtr KeyboardProc(int code, IntPtr wParam, IntPtr lParam)
        {
            if (code >= 0)
            {
                int m = wParam.ToInt32();
                lastSeenAt = Environment.TickCount64;
                if ((System.Runtime.InteropServices.Marshal.ReadInt32(lParam, 8) & 0x10) != 0) Injected = true;   // LLKHF_INJECTED
                if (m == 0x0100 || m == 0x0104) onRealInput(); // WM_KEYDOWN, WM_SYSKEYDOWN
            }
            return Native.CallNextHookEx(kbHook, code, wParam, lParam);
        }

        IntPtr MouseProc(int code, IntPtr wParam, IntPtr lParam)
        {
            if (code >= 0)
            {
                int m = wParam.ToInt32();
                lastSeenAt = Environment.TickCount64;
                // MSLLHOOKSTRUCT: pt.x, pt.y, mouseData, flags.
                int x = System.Runtime.InteropServices.Marshal.ReadInt32(lParam, 0), y = System.Runtime.InteropServices.Marshal.ReadInt32(lParam, 4);
                if ((System.Runtime.InteropServices.Marshal.ReadInt32(lParam, 12) & 0x1) != 0) Injected = true;    // LLMHF_INJECTED
                if (m == 0x0200)   // WM_MOUSEMOVE
                {
                    long now = Environment.TickCount64;
                    if (now - lastMoveAt > 3000) Travel = 0;   // separate nudges hours apart don't add up
                    if (lastX != int.MinValue) Travel += Math.Abs(x - lastX) + Math.Abs(y - lastY);
                    lastX = x; lastY = y; lastMoveAt = now;
                }
                // Button presses and wheel count as "I meant it". Plain moves don't.
                if (m == 0x0201 || m == 0x0204 || m == 0x0207 || m == 0x020A || m == 0x020B || m == 0x020E)
                    onRealInput();
            }
            return Native.CallNextHookEx(msHook, code, wParam, lParam);
        }

        public void Dispose()
        {
            if (kbHook != IntPtr.Zero) { Native.UnhookWindowsHookEx(kbHook); kbHook = IntPtr.Zero; }
            if (msHook != IntPtr.Zero) { Native.UnhookWindowsHookEx(msHook); msHook = IntPtr.Zero; }
        }
    }
}
