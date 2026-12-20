# Switchboard

A tray launcher for Windows, styled like macOS Control Center.

## Install

Download **Switchboard-win-Setup.exe** from the latest release on the repo's GitHub **Releases** page and run it.
It installs to `%LocalAppData%\Switchboard`, adds a Start menu shortcut and an uninstaller (Settings › Apps), and starts Switchboard.
It installs just for you, without admin rights. Switchboard uses Microsoft's .NET 10 Desktop Runtime; Setup installs it if your PC doesn't have it yet, which keeps the download small.

Switchboard isn't code-signed yet, so Windows may show **"Windows protected your PC"** the first time you run Setup. Click **More info**, then **Run anyway**. Updates after that install without the warning. A four-square icon appears in the tray. Click it, or press **Ctrl + Alt + Space**.

Your settings live in `%AppData%\Switchboard\` (`settings.json` and `log.txt`) and carry over. If you used the old `dist\Switchboard.exe`, quit it first; **Launch at login** is pointed at the installed copy the next time it starts.

## Updates

Switchboard updates itself. Shortly after it starts, and every 4 hours, it checks GitHub for a newer release and downloads it in the background.
It installs the update (a quick restart, back into the tray) once nothing would be interrupted: Keep Awake is off, the displays are on, and no Switchboard window is open.
The tray menu shows **Check for Updates**, or **Restart to Update to x.y.z** once one is downloaded. The same is under Settings › About.

Prefer to choose when? Turn off **Update automatically** in Settings › About. Switchboard then only tells you once when a new version is out, and **Update and Restart** (in About or the tray menu) installs it.

After an update, a notification says what's new; the notes are listed in Settings › About.

Something not working? Settings › Advanced › **Copy diagnostics** copies a report (versions, what each display answers over DDC/CI, your settings and the recent log) to paste into an issue. It includes your monitor and PC names.

### Publishing a new version

1. Change the code and raise `<Version>` in `Switchboard.csproj` (e.g. 0.3.0 → 0.3.1).
2. For changes people will notice, add notes for that version in `WhatsNew.cs`.
3. Commit and push to `main`.

GitHub Actions (`.github/workflows/release.yml`) runs the tests (`tests/Switchboard.Tests`), builds it, packages it with [Velopack](https://velopack.io) and publishes release `v0.3.1`.
Pushes that don't change `<Version>` don't publish anything. `build.cmd` makes a local test copy in `dist\` that never updates itself and never sets itself to start with Windows.

## The panel

| Module | What it does |
|---|---|
| **Turn Off Displays** | Turns every display off, the same way your screen timeout does. Hotkey: **Win + Alt + End**. |
| **Keep Awake** | Click the cup to keep the PC awake. The arrow gives 30 minutes, or 1, 2, 4 or 8 hours. |
| **Displays** | A brightness slider for each monitor, plus a **Switch Displays to …** button for each other PC once you've set them up. |
| **Shortcuts** | Your apps, folders, project files and websites. Add them with the + button. Right-click a tile to rename or remove it. |
| **Shiba** | Your Shiba's mood, plus gentle walk and bedtime reminders. See *Breaks & Bedtime* below. |

Right-click the tray icon for a quick menu.

## Goodnight screen

When you turn off the displays, every screen dims, a sleeping Shiba and **Goodnight** (or **Goodnight, *your name***) fade in on your main display, and after about two seconds everything fades to black just before the monitors switch off. Press any key or click while it's showing to cancel. Moving the mouse doesn't cancel it.

To turn it off, change the name or play a preview, go to Settings › Displays. Leave the name blank and it just says "Goodnight". While the goodnight screen is on, it replaces the delay setting.

## How "Turn Off Displays" works

Switchboard asks the Windows power manager to turn the displays off (`SC_MONITORPOWER`). That's the same thing that happens when the "Turn off my screen after" timer runs out:

- the monitors go into standby
- any key, click or mouse move wakes them
- sleep, renders and downloads carry on as normal

It also handles the things that usually make a button like this fail:

- **It waits for you to let go.** Releasing a key or mouse button counts as input and would wake the screens straight away. Switchboard waits until every key and button is released, then waits for the delay you choose (½ second by default).
- **It ignores small mouse bumps.** If the displays wake from a few pixels of mouse movement with no click, key or scroll (a phone buzzing on the desk, a bumped desk), Switchboard turns them back off, however long they've been off. Each one is noted in the log. A click or key press always wakes them, and so does any wake while the PC is locked. You can turn this off in Settings › Displays.
- **They stay off until you touch something.** If an app, Windows or a scheduled wake-up turns the displays back on with no keyboard or mouse input, Switchboard turns them off again (up to 5 times, and each one is noted in the log).
- **It works with Keep Awake.** While the displays are off, Switchboard stops asking for them to stay on but keeps the PC awake, so a render can run overnight with the screens dark.

You can also run it from a Stream Deck, a script or a desktop shortcut:

```
Switchboard.exe --displays-off
```

The installed copy is `%LocalAppData%\Switchboard\current\Switchboard.exe`.

## Keep Awake

This uses the same Windows request that video players use, so nothing in your power plan is changed. It's released as soon as you turn it off or quit.

## Breaks & Bedtime

Switchboard's Shiba keeps an eye on how long you've been at the PC and gently suggests a break. There's no timer to watch, and nothing is ever blocked.

- **Walk reminder:** after an hour at the PC without a break (stepping away for 5 minutes counts as one).
- **Touch-grass reminder:** once your time at the PC today adds up to 8 hours.
- **Bedtime reminder:** from 11:30 PM until 5 AM, if you're still at the PC. Its **Goodnight** button plays the goodnight screen and turns off the displays.
- **Snooze:** the walk and bedtime cards have a Snooze menu (10 minutes to 2 hours, or *Rest of tonight* for bedtime). A snoozed reminder comes back as soon as the snooze ends; taking a break ends a walk snooze.
- At most one reminder every 30 minutes, shown in a small card above the tray that never takes focus. Reminders wait while the displays are off or an exclusive full-screen game or presentation is running.
- The Shiba in the panel shows its mood (happy, restless, ready for a walk, sleepy), never a number. Each mood has its own little animation: wagging and blinking, fidgeting, trotting, sniffing the grass with a butterfly about, nodding off and yawning. They stay still if Windows' animation effects are turned off.

Change the times, turn any of them off, or preview them in Settings › Breaks & Bedtime. Only time you're using the keyboard or mouse, or watching a video, counts; a locked PC never does. It's kept on this PC in `%AppData%\Switchboard\activity.json`; Switchboard doesn't record which apps you use, window titles or anything on screen.

## Brightness and input switching

These use **DDC/CI**, the same channel as the buttons on your monitor. If a monitor is missing, turn on DDC/CI in its on-screen menu.

To switch your monitors to another PC with one click:

1. Open Settings › Displays. Under *Switching to Other PCs*, name your other PC. Use **Add another PC** for a third computer (up to two other PCs).
2. For each display, choose the input each PC is plugged into. Inputs the monitor reports are listed, and the one this PC is on is marked "(this PC)".
3. Press **Test** next to an input. The display switches to it and comes back after 8 seconds, so you can check each one.
4. To leave a display alone when switching, turn off its switch. That applies to every PC.
5. Install Switchboard on the other PCs too, set up the other way round, so they can switch the displays back.
6. Your KVM still switches the keyboard and mouse.

The panel and the tray menu get a **Switch Displays to …** button for each PC that has at least one input set.

Don't need it? Turn off **Switch displays to other PCs** at the top of that section. The buttons disappear from the panel and tray menu, and Switchboard stops reading your monitors' inputs.

**LG monitors.** Many LG models (for example the 27UN500) ignore the standard input command and report their input wrongly. For LG monitors that don't report their input, Switchboard also sends LG's own input command, which needs an NVIDIA graphics card (it goes through the NVIDIA driver). LG monitors that do report their input (for example the older 24UD58) only get the standard command: on those, LG's command switches the picture without updating the monitor's menu, and the monitor then ignores the switch back. Once a monitor has reported a real input, Switchboard never sends it LG's command again. Each LG display has an **Input command** choice (Standard, or Standard + LG's own) in Settings › Displays if you need to change it. If a display ever gets stuck on the other input, choose a different input in its menu, then the right one; if that doesn't help, a factory reset from the monitor's menu does. When a monitor doesn't report its input, Switchboard works it out from how it's cabled (DisplayPort or HDMI).

**Monitors that don't come back.** Some monitors (for example the LG 24UD58) stop listening to this PC as soon as they switch away, so nothing this PC sends can switch them back. Test spots this, tells you, and notes it under that monitor. Switch those back with the monitor's input button, or with Switchboard on the other PC.

Switching inputs this way doesn't harm the monitor; it's the same channel as the buttons on it.

## Known limits

- LG's input command needs an NVIDIA graphics card. On AMD or Intel graphics, LG monitors that ignore the standard command can't be switched.
- **Lock the PC too** (Settings › Displays) is off by default. On some PCs, the lock screen wakes the displays again. If that happens, leave it off.
- Frosted glass needs Windows 11 22H2 or newer. On older versions the panel uses a solid background.
