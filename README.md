# Switchboard

A tray launcher for Windows, styled like macOS Control Center.

## Install

Download **Switchboard-win-Setup.exe** from the latest release on the repo's GitHub **Releases** page and run it.
It installs to `%LocalAppData%\Switchboard`, adds a Start menu shortcut and an uninstaller (Settings › Apps), and starts Switchboard.
No .NET install is needed, and it installs just for you, without admin rights.

Switchboard isn't code-signed yet, so Windows may show **"Windows protected your PC"** the first time you run Setup. Click **More info**, then **Run anyway**. Updates after that install without the warning. A four-square icon appears in the tray. Click it, or press **Ctrl + Alt + Space**.

Your settings live in `%AppData%\Switchboard\` (`settings.json` and `log.txt`) and carry over. If you used the old `dist\Switchboard.exe`, quit it first; **Launch at login** is pointed at the installed copy the next time it starts.

## Updates

Switchboard updates itself. Shortly after it starts, and every 4 hours, it checks GitHub for a newer release and downloads it in the background.
It installs the update (a quick restart, back into the tray) once nothing would be interrupted: Keep Awake is off, the displays are on, and no Switchboard window is open.
The tray menu shows **Check for Updates**, or **Restart to Update to x.y.z** once one is downloaded. The same is under Settings › About.

### Publishing a new version

1. Change the code and raise `<Version>` in `Switchboard.csproj` (e.g. 0.3.0 → 0.3.1).
2. Commit and push to `main`.

GitHub Actions (`.github/workflows/release.yml`) builds it, packages it with [Velopack](https://velopack.io) and publishes release `v0.3.1`.
Pushes that don't change `<Version>` don't publish anything. `build.cmd` makes a local test copy in `dist\` that never updates itself.

## The panel

| Module | What it does |
|---|---|
| **Turn Off Displays** | Turns every display off, the same way your screen timeout does. Hotkey: **Ctrl + Alt + End**. |
| **Keep Awake** | Click the cup to keep the PC awake. The arrow gives 30 min, 1/2/4/8 hours, or **Until renders finish**. |
| **Displays** | A brightness slider for each monitor, plus **Switch Displays to Second PC** once you've set it up. |
| **Shortcuts** | Your apps, folders, project files and websites. Add them with the + button. Right-click a tile to rename or remove it. |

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
- **It ignores small mouse bumps.** If only mouse movement wakes the displays in the first two seconds, Switchboard turns them back off. A click or key press always wakes them. You can turn this off in Settings › Displays.
- **It works with Keep Awake.** While the displays are off, Switchboard stops asking for them to stay on but keeps the PC awake, so a render can run overnight with the screens dark.

You can also run it from a Stream Deck, a script or a desktop shortcut:

```
Switchboard.exe --displays-off
```

The installed copy is `%LocalAppData%\Switchboard\current\Switchboard.exe`.

## Keep Awake

This uses the same Windows request that video players use, so nothing in your power plan is changed. It's released as soon as you turn it off or quit.

**Until renders finish** watches `husk`, `hython`, `hbatch` and `mantra`. You can change the list in Settings › Keep Awake. It ends one minute after the last watched program closes. You can choose what happens then: do nothing, turn off the displays, or sleep.

## Brightness and input switching

These use **DDC/CI**, the same channel as the buttons on your monitor. If a monitor is missing, turn on DDC/CI in its on-screen menu.

To switch your monitors to your second PC with one click:

1. Open Settings › Displays. Under *Switching to Your Other PC*, choose the input each monitor uses for the second PC. Inputs the monitor reports are listed, and the one this PC is on is marked "(this PC)".
2. Press **Test** next to a monitor. It switches to the other PC's input and comes back after 8 seconds, so you can check each one.
3. Install Switchboard on the second PC too, set up the other way round, so its button switches the monitors back.
4. Your KVM still switches the keyboard and mouse.

**LG monitors.** Many LG models (for example the 27UN500) ignore the standard input command and report their input wrongly. For LG monitors, Switchboard also sends LG's own input command, which needs an NVIDIA graphics card (it goes through the NVIDIA driver). When a monitor doesn't report its input, Switchboard works it out from how it's cabled (DisplayPort or HDMI).

**Monitors that don't come back.** Some monitors (for example the LG 24UD58) stop listening to this PC as soon as they switch away, so nothing this PC sends can switch them back. Test spots this, tells you, and notes it under that monitor. Switch those back with the monitor's input button, or with Switchboard on the other PC.

Switching inputs this way doesn't harm the monitor; it's the same channel as the buttons on it.

## Known limits

- LG's input command needs an NVIDIA graphics card. On AMD or Intel graphics, LG monitors that ignore the standard command can't be switched.
- **Lock the PC too** (Settings › Displays) is off by default. On some PCs, the lock screen wakes the displays again. If that happens, leave it off.
- Frosted glass needs Windows 11 22H2 or newer. On older versions the panel uses a solid background.
