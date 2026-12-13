<h1 align="center">WheelDesk</h1>
<p align="center"><b>Use a MOZA R3 (or any racing wheel) as your everyday Windows 11 mouse, keyboard and game-style navigator.</b></p>
<p align="center">
  <a href="../../releases/latest"><img alt="Download" src="https://img.shields.io/badge/download-latest%20release-00AAFF?style=for-the-badge"></a>
  <img alt="Windows 11" src="https://img.shields.io/badge/Windows-10%20%7C%2011-0078D6?style=for-the-badge&logo=windows">
  <img alt=".NET 8" src="https://img.shields.io/badge/.NET-8-512BD4?style=for-the-badge&logo=dotnet">
  <a href="LICENSE"><img alt="MIT" src="https://img.shields.io/badge/license-MIT-green?style=for-the-badge"></a>
</p>

<p align="center"><img src="docs/layout.png" alt="Built-in MOZA R3 button layout" width="900"></p>

WheelDesk is a small tray app. It reads your wheel, pedals and buttons in the background
and turns them into pointer movement, clicks, scrolling, app switching and an on-screen
keyboard that never steals focus. It has two modes: **Mouse mode**, where the wheel, pedals or
D-pad drive the pointer, and **Console mode**, where the D-pad jumps between buttons and links like
a game menu.

**Download:** get **WheelDesk.exe** (or the zip with the README) from the [latest release](../../releases/latest). See the [changelog](CHANGELOG.md) for what changed in each version.
It's a single self-contained exe with no installer and no .NET install needed.

> WheelDesk is an independent open-source project and isn't affiliated with or endorsed by MOZA Racing.
> It works with any wheel or controller that Windows sees as a game controller; the built-in layout
> is tuned for the MOZA R3. The pictures on this page are illustrations of the app, not screenshots.

## Features

- **Ready to use.** A built-in layout for the R3 wheel, pedals and every button. No mapping needed.
- **Two modes.** Mouse mode (wheel + pedals, D-pad, or hybrid pointer) and Console mode (jump between buttons like a game menu). START switches.
- **Keyboard that opens itself** whenever you click into a text box, and closes when you're done. Type with the D-pad and buttons.
- **Game-menu controls everywhere.** Start, search, Alt+Tab and right-click menus use the D-pad, A and B.
- **Handy shortcuts.** X = desktop, Y = Alt+Tab, BOX = Start, copy/paste, back/forward, volume, voice typing.
- **Tuning testpad** with live meters, per-pedal speed and curve, and a target test that suggests settings.
- **Scales to any display**, from a small laptop to a 4K TV, and across monitors with different scaling.
- **Stays out of games.** Pauses itself in full-screen games and listed sim racing titles.
- **Background input** through Raw Input HID, so it works whatever app is in front and has no 32-button limit.
- **Light on your PC.** It sleeps while the wheel is untouched (about zero CPU in the tray) and wakes instantly on the next input.

| Console mode | Keyboard that opens itself |
|---|---|
| <img src="docs/console-mode.gif" alt="Console mode: the D-pad moves a highlight between items" width="440"> | <img src="docs/keyboard.gif" alt="On-screen keyboard typing with the D-pad" width="440"> |

## Setup (about 2 minutes)

1. **Put the R3 in PC mode.** On the R3 bundle, hold the two buttons S1 + S2 together to
   switch between PC and Xbox mode. In Xbox mode Windows sees an Xbox controller, not a wheel.
2. Plug the base into USB. Pedals can go into the base (RJ port) or into USB; both work.
3. (Optional) Open Moza Pit House once to update the firmware. WheelDesk doesn't need Pit
   House running.
4. Unzip `WheelDesk-win-x64.zip` anywhere (for example `C:\Tools\WheelDesk`) and run `WheelDesk.exe`.
   - Windows SmartScreen may say "Windows protected your PC" because the app isn't code-signed.
     Click **More info**, then **Run anyway**.
5. That's it. The built-in R3 layout is active right away, and a cheat sheet pops up showing it.
   Right-click the tray icon to see the cheat sheet again or turn on **Start WheelDesk with Windows** in Settings.

## The built-in Moza R3 layout

The same wheel picture, showing what each button does with your current settings, is in the app's **cheat sheet** (tray icon › Controls cheat sheet).
It's designed for hands at 9 and 3 o'clock: fingers on the paddles, thumbs on the buttons, feet on the pedals.

| Control | Mouse mode | Keyboard open | In menus / Alt+Tab | Console mode |
|---|---|---|---|---|
| Turn the wheel | Pointer left/right (knob style) | | | Scroll |
| Gas / brake | Pointer down / up | | | Scroll down / up |
| Clutch (if fitted) | Scroll down | | | |
| Right paddle | Left click (hold to drag) | | | Next app |
| Left paddle | Right click | | | Previous app |
| A | Enter | **Enter + close keyboard** | Select / pick window | **Click the item** (on a text box: open the keyboard) |
| B | Esc | **Leave text box + close keyboard** | Back / cancel | Back (Esc) |
| X | **Go home (show desktop)** | Backspace | | |
| Y | **Alt+Tab** (tap again for next) | Space | | |
| R | Hold + turn = pointer up/down | Type the highlighted key | | |
| D-pad | Arrow keys / pointer (mouse mode), jump between items (console mode) | Move the key highlight | Arrow keys (moves the Alt+Tab selection) | Next item |
| BOX | **Start menu** | | | |
| START | **Switch Mouse / Console mode** | | | |
| HOME | Show / hide keyboard | | | |
| CAM (hold) + turn | Scroll | | | |
| RADIO | Voice typing (Win+H) | | | |
| N / WIP | Back / Forward | | | |
| FL / PL | Copy / Paste | | | |
| P | Task view | | | |
| MENU | Tap: quick settings · Hold 1.5 s: pause WheelDesk | | | |
| S1 / S2 | Volume down / up (one at a time) | | | |

**The keyboard opens by itself** when you click into any text box, and closes when you leave it.
It opens on the opposite half of the screen from the pointer, so it never covers what you're typing in.

## Two modes: Mouse and Console (START switches)

<p align="center"><img src="docs/modes.png" alt="Mouse mode and Console mode" width="900"></p>

A big badge on screen shows which mode you're in.

**Mouse mode** drives the pointer in one of three ways (Settings or testpad):

| Way | Left / right | Up / down | D-pad |
|---|---|---|---|
| Wheel + pedals (default) | Wheel | Gas / brake | Arrow keys |
| D-pad | D-pad | D-pad | Moves the pointer (starts slow, speeds up) |
| Hybrid | Wheel | D-pad | ↕ moves the pointer, ↔ arrow keys |

**Console mode** has no pointer, just like a game menu:

- **D-pad:** a slim, softly glowing frame glides to the nearest button, link, tab, list item or text field in that direction. At the edge of the page it scrolls.
- **A:** selects the highlighted item. **B:** goes back (Esc).
- **Wheel and pedals:** scroll the page.
- **Paddles:** jump straight to the previous / next open app (no Alt+Tab or Task view on screen). You can switch them to browser tabs in Settings › Console.
- **In a text box:** the D-pad moves the text cursor.
- **Apps that don't describe their buttons to Windows:** the D-pad falls back to Tab / Shift+Tab focus moves, and a badge tells you.

**Firefox:** console mode needs Firefox's accessibility support (UI Automation). Click **Settings › Fix Firefox for
console mode** and restart Firefox. This writes two settings into your Firefox profile's `user.js`:
`accessibility.force_disabled = 0` and `accessibility.uia.enable = 1`. Delete those lines to undo it.

In both modes, the Start menu, search, Alt+Tab and right-click menus use the D-pad as arrow keys, A to select and B to go back.

**Press gas and brake together** to jump the pointer to the centre of the screen. It flashes so you can find it.

**Which buttons click** (Settings or testpad): paddles (default), **A = left / B = right click**, or
**B = left / A = right click**. When A/B click, the paddles take over Enter (right) and Esc (left).
While the on-screen keyboard is open, A still types and B still deletes.

Pedals are found automatically: WheelDesk locks onto the pedal axis the first time you press it and
detects its resting position by itself. To swap gas and brake directions, tick **Swap pedals** in
Settings or the testpad.

## Settings

<p align="center"><img src="docs/settings.png" alt="Settings window" width="800"></p>

Right-click the tray icon and choose **Settings**. It's a Material You style window with tabs down the side:

| Tab | What's there |
|---|---|
| Home | Whether your wheel is connected, an on/off switch, Mouse / Console mode and quick links. Nothing else. |
| Buttons | The wheel picture. **Pick a button** (click it, or press it on the wheel), then choose what it does from a list grouped by category, with a one-line hint for every action. Each button can also do something different in Console mode, while the keyboard is open, in menus, or when held. |
| Mouse | What moves the pointer, which buttons click, pedal options, and the tuning testpad. |
| Console | How Console mode works, what the paddles do (switch apps or switch tabs), and the Firefox fix. |
| Keyboard | When the keyboard opens by itself, and the keys you use while it's open. |
| General | Start with Windows, game-style menus, pausing for games, reset. |
| Devices | What Windows sees from your wheel and pedals, live. |

## How it works

<p align="center"><img src="docs/architecture.png" alt="Exploded axonometric diagram of WheelDesk's eight software layers" width="900"></p>

The drawing shows WheelDesk as a stack of eight layers, like an exploded building model. Wheel input enters at the bottom and moves up (green arrows). Your settings feed down into the engine (purple arrow).

| Layer | What happens there |
|---|---|
| **1 · Hardware** | The MOZA R3 base, wheel and pedals, in PC mode, connected over USB. Windows sees a standard HID game controller, so no extra driver is needed. |
| **2 · Windows Raw Input** | WheelDesk registers for joystick, gamepad and multi-axis devices with `RIDEV_INPUTSINK`. Reports arrive in the background, whatever app is in front. They are read on a dedicated thread with its own message loop, so nothing in the UI can block them. `HidP_GetUsages` and `HidP_GetUsageValue` decode every button, axis and the D-pad hat, with no 32-button limit. |
| **3 · Device state** | Each controller has one state: its axes (0 to 1), pressed buttons (`B9.n`) and hat directions (`H1.39.0.U/R/D/L`). A version counter goes up on every report, so the engine only copies the state when something actually changed. |
| **4 · Context awareness** | WheelDesk watches which app is in front, follows keyboard focus with UI Automation (to open the keyboard in text boxes), pauses for full-screen games and listed sim titles, and notices apps running as administrator. Windows blocks input to those, so WheelDesk pauses and releases any stuck keys. |
| **5 · Mapping engine** | A 250 Hz loop turns wheel, pedal and button input into actions. It applies curves, dead zones and pedal auto-detection. Context layers decide who gets each button, in this order: keyboard open, menus and Alt+Tab, Console mode, Mouse mode. When nothing is touched, the loop sleeps and wakes on the next report. |
| **6 · Output** | `SendInput` moves the pointer, clicks, drags, scrolls and sends keys and shortcuts. In Console mode, the AppSwitcher brings the previous or next app to the front directly. |
| **7 · Overlays** | The on-screen keyboard, the Console-mode highlight, toasts and the pointer flash. They are click-through windows with per-pixel alpha that never take focus, so typing goes straight into your app. |
| **8 · Settings and tray** | The Material You settings window (pick a button, then choose its action), cheat sheet, tuning testpad and tray menu. Changes save to `%APPDATA%\WheelDesk\settings.json` and take effect immediately. |

The layer schedule at the bottom of the drawing lists the source files for each layer and the thread it runs on.

## Display scaling

Every WheelDesk window follows Windows display scaling per monitor (100% to 300%+). Windows shrink to fit
small screens and scroll when needed. The on-screen keyboard sizes itself to the monitor the pointer is on:
almost full width on a laptop, a comfortable size on a big monitor or TV, and never more than 45% of the screen height.

## Pointer layouts

Choose what moves the pointer in **Settings** or the **testpad**:

| Layout | Left / right | Up / down |
|---|---|---|
| Wheel + pedals (default) | Wheel | Gas / brake |
| Hybrid | Wheel | D-pad |
| D-pad only | D-pad | D-pad |
| Everything | Wheel and D-pad | Pedals and D-pad |

When the D-pad moves the pointer, it starts slow so a quick tap nudges it a few pixels, then
eases up to its top speed while you hold it. Start speed, top speed and ramp time are in the testpad,
along with how fast held D-pad arrows repeat. In these layouts the
D-pad no longer sends arrow keys, but it still moves the highlight on the on-screen keyboard.

## Tuning testpad

Right-click the tray icon and choose **Tuning testpad**. It has:

- **Live meters** for steering, both pedals and scrolling, so you can see what WheelDesk reads.
- **Every tuning slider in one place**, applied instantly: steering mode, sensitivity, acceleration,
  **separate top speed, curve and dead zone for the gas and the brake**, D-pad speed, scroll speed, and swap pedals.
- **A 15-target test.** Click each target with the right paddle. It measures your time, misses, and
  overshoot separately for side to side, moving down and moving up (so each pedal gets its own suggestion). Then **Apply suggestion**
  adjusts the settings. Run it two or three times and it settles on what suits you.
- **A scroll test list** for trying CAM + wheel and the clutch.

If a button does the wrong thing on your wheel (Pit House can renumber buttons), open **Settings**
and click **Learn** on that row, then press the button you want.

**Velocity mode** (steering mode in the testpad) is an alternative where the wheel angle sets the
pointer speed, like a joystick. It only feels right if the wheel springs back to centre, so turn on a
spring/centering effect in Pit House if you use it.

## Games

WheelDesk pauses itself in exclusive full-screen games and when one of the listed sim exes is in front
(ACC, iRacing, F1, AC, AMS2, BeamNG, Forza, Dirt, RaceRoom; you can edit the list). You can also
assign a **Pause / resume WheelDesk** button, or right-click the tray icon and choose **Pause**.

## Troubleshooting

| Problem | Fix |
|---|---|
| Nothing happens | Check the R3 is in **PC mode** (hold S1 + S2). Make sure WheelDesk isn't paused (tray icon, or hold MENU). |
| A button does the wrong thing | Pit House may have renumbered it. **Settings › Learn** on that row. |
| Console mode only does Tab / Shift+Tab | That app doesn't describe its buttons to Windows. For Firefox use **Fix Firefox**. |
| Pointer drifts | Raise the dead zone in the testpad, or press gas + brake together to recentre. |
| Controls stop in Task Manager or an installer | That app runs as administrator. Switch away, or run WheelDesk as administrator (Settings › General). |

## Limits

- Windows doesn't let normal apps send input to apps running **as administrator** (Task Manager, some
  installers). WheelDesk notices, pauses itself while such an app is in front, and carries on (with any stuck
  keys released) as soon as you switch away. To control admin apps too, use **Settings › General ›
  Restart as administrator now**, or **Start as administrator when I sign in** (a scheduled task, so there's no
  UAC prompt at every start).
- The Windows sign-in / lock screen can't be controlled by any app like this.
- The built-in layout uses the button numbers from MOZA's official R3 diagram (1 A, 2 B, 3 Y, 4 X, 5-8 D-pad, 13/14 paddles, 19-25 left side, 32-38 right side). Pit House can renumber buttons; if it
  has, use Learn on the rows that are off.

## Building from source

You need the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).

```
dotnet publish src/WheelDesk.csproj -c Release -o out
```

This produces `out/WheelDesk.exe`, a self-contained single file for Windows x64.
It also builds on Linux and macOS, because the project sets `EnableWindowsTargeting`. GitHub Actions builds every
push and publishes the zip as release `v<Version>` from the csproj (see `.github/workflows/build.yml`).

Settings are stored in `%APPDATA%\WheelDesk\settings.json`.

### Source layout

| Folder | What's inside |
|---|---|
| `src/Input` | Raw Input HID reader (`HidInput`), with no 32-button limit, works in the background. `SendInput` helpers (`KeySender`). Foreground-window checks and UI Automation focus watching (`Foreground`). |
| `src/Core` | `Settings` (JSON), the action list (`Actions`), the built-in R3 layout (`MozaR3Preset`), the 250 Hz mapping loop (`Engine`), console-mode spatial navigation over UI Automation (`Navigator`), and the Firefox accessibility switch (`FirefoxFix`). |
| `src/UI` | Tray app, on-screen keyboard, settings, tuning testpad, cheat sheet and the dark theme. |

## License

[MIT](LICENSE)
