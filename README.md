<h1 align="center">WheelDesk</h1>
<p align="center"><b>Run Windows with your MOZA R3.</b><br>Wheel, pedals and buttons become your mouse, keyboard and menu controller.</p>
<p align="center">
  <a href="../../releases/latest"><img alt="Download" src="https://img.shields.io/github/v/release/anuranborah99-ui/WheelDesk?style=for-the-badge&label=download&color=00AAFF"></a>
  <img alt="Windows 10 and 11" src="https://img.shields.io/badge/Windows-10%20%7C%2011-0078D6?style=for-the-badge&logo=windows">
  <img alt="MOZA R3" src="https://img.shields.io/badge/for-MOZA%20R3-E4002B?style=for-the-badge">
  <a href="LICENSE"><img alt="MIT license" src="https://img.shields.io/badge/license-MIT-green?style=for-the-badge"></a>
</p>

<p align="center"><img src="docs/layout.png" alt="MOZA R3 button layout" width="900"></p>

## Download

Get it from the [latest release](../../releases/latest). No .NET needed.

- **WheelDesk-Setup.exe** installs it. Start menu entry, optional start at sign-in, clean uninstall. No admin prompt.
- **WheelDesk.exe** is portable. One file, runs from anywhere.
What's new: [CHANGELOG](CHANGELOG.md).

> Independent project. Not affiliated with or endorsed by MOZA Racing. Pictures are illustrations, not screenshots.

## Features

- **Works out of the box.** Every R3 button is already mapped.
- **Two modes.** Mouse mode moves a pointer. Console mode jumps between items like a game menu. START switches.
- **Auto keyboard.** Opens when you click a text box. Closes when you're done. Never steals focus.
- **Menu control everywhere.** Start, search, Alt+Tab and right-click menus follow the D-pad, A and B.
- **R3 only.** Turns on when the R3 connects. Idle without it. Other joysticks and gamepads are ignored.
- **Game aware.** Pauses in full-screen games and sim titles.
- **Self-repairing.** A watchdog restarts any stuck part and logs why.
- **Light.** Near-zero CPU when idle. Instant wake.
- **Any display.** Per-monitor scaling, from laptop to 4K TV.

| Console mode | Auto keyboard |
|---|---|
| <img src="docs/console-mode.gif" alt="Console mode highlight moving between items" width="440"> | <img src="docs/keyboard.gif" alt="On-screen keyboard typing with the D-pad" width="440"> |

## Setup

1. **PC mode.** Hold **S1 + S2** on the R3 to switch from Xbox to PC mode.
2. **Plug in** the base over USB. Pedals go in the base or in USB.
3. **Install** with `WheelDesk-Setup.exe`, or run the portable `WheelDesk.exe`. If SmartScreen appears, click **More info › Run anyway**.

Done. A cheat sheet shows the layout. Pit House is not needed.

## Layout

Built for hands at 9 and 3. Fingers on the paddles, thumbs on the buttons.

| Control | Mouse mode | Keyboard open | Console mode |
|---|---|---|---|
| Wheel | Pointer ↔ | | Scroll |
| Gas / brake | Pointer ↓ / ↑ | Space / delete | Scroll ↓ / ↑ |
| Gas + brake | Centre pointer | | |
| Clutch | Scroll | | |
| Right paddle | Left click | Next suggestion | Next app |
| Left paddle | Right click | Previous suggestion | Previous app |
| A | Enter | Enter + close | Select |
| B | Esc | Leave + close | Back |
| X | Show desktop | Backspace | |
| Y | Alt+Tab | Space | |
| R | Hold + turn: pointer ↕ | Type key | |
| D-pad | Arrows | Move key | Next item |
| BOX | Start | | |
| START | Tap: switch mode · hold: open WheelDesk | | |
| HOME | Keyboard | | |
| CAM (hold) | Wheel scrolls | | |
| RADIO | Voice typing | | |
| N / WIP | Back / Forward | | |
| FL / PL | Copy / Paste | | |
| P | Task view | | |
| MENU | Quick settings · hold: pause | | |
| S1 / S2 | Volume − / + | | |

In menus and Alt+Tab: D-pad moves, A picks, B cancels.
Change anything in **Settings › Buttons**: pick a button, then pick an action.

## Modes

<p align="center"><img src="docs/modes.png" alt="Mouse mode and Console mode" width="900"></p>

**Mouse mode.** Choose what moves the pointer:

| Option | ↔ | ↕ |
|---|---|---|
| Wheel + pedals (default) | Wheel | Pedals |
| Hybrid | Wheel | D-pad |
| D-pad | D-pad | D-pad |
| Everything | Wheel + D-pad | Pedals + D-pad |

The D-pad pointer starts slow and ramps up. Speed, curve and dead zone are set per pedal.

**Console mode.** No pointer.
- **D-pad** moves a soft highlight to the next item.
- **A** selects. On a text box it opens the keyboard.
- **B** goes back.
- **Paddles** switch apps directly.
- **Down twice at the bottom** opens the taskbar, even when hidden. Up leaves it.
- Apps without accessibility info fall back to Tab navigation.

**Firefox:** click **Settings › Console › Fix Firefox**, then restart Firefox.

## Settings

<p align="center"><img src="docs/settings.png" alt="Settings window" width="800"></p>

Hold **START** on the wheel, or right-click the tray icon › **Settings**.

| Tab | Contents |
|---|---|
| Home | Status, on/off, mode. |
| Buttons | Wheel picture. Pick a button, choose its action. Hint for every action. |
| Mouse | Pointer source, click buttons, pedals, testpad. |
| Console | Paddle behaviour, Firefox fix. |
| Keyboard | When it opens. Keys while it's open. |
| General | Startup, games, administrator, logs, reset. |
| Devices | Controllers WheelDesk listens to. Live input. |

**Tuning testpad.** Live meters, every slider, and a 15-target test that suggests settings.

## How it works

<p align="center"><img src="docs/architecture.png" alt="How WheelDesk works" width="900"></p>

1. **Read.** Raw Input picks up the R3 in the background.
2. **Check.** Which app is in front. Text box, menu, game or admin app.
3. **Decide.** Keyboard first, then menus, then your mode.
4. **Act.** Pointer, clicks, keys and app switches go out through Windows input.
5. **Show.** Keyboard, highlight and notices draw on top.

## Troubleshooting

| Problem | Fix |
|---|---|
| Nothing happens | Put the R3 in PC mode (S1 + S2). Check WheelDesk isn't paused. |
| Wrong button | Pit House may have renumbered it. **Settings › Buttons**, press it, reassign. |
| Another controller moves the pointer | **Settings › Devices**, switch it off. |
| Console mode only tabs | The app hides its controls. Firefox: use **Fix Firefox**. |
| Pointer drifts | Raise the dead zone. Gas + brake recentres. |
| Stops in Task Manager | Admin apps block input. **Settings › General › Run as administrator**. |
| Anything else | Tray icon › **Export logs to Desktop**. Share the zip in an issue. |

**Logs** live in `%LOCALAPPDATA%\WheelDesk\logs`. One file per day, kept 14 days. Nothing leaves your PC.

## Limits

- Admin apps need WheelDesk to run as administrator too.
- The sign-in and lock screens can't be controlled.
- Button numbers follow MOZA's official R3 diagram.

## Build

Requires the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).

```
dotnet publish src/WheelDesk.csproj -c Release -o out
```

Output: `out/WheelDesk.exe`, self-contained, Windows x64. Every push to `main` builds and publishes release `v<Version>`.
Settings live in `%APPDATA%\WheelDesk\settings.json`.

| Folder | Contents |
|---|---|
| `src/Input` | Raw Input reader, input sender, foreground and focus checks, app switcher. |
| `src/Core` | Settings, actions, R3 preset, 250 Hz engine, console navigator, elevation. |
| `src/UI` | Tray, keyboard, settings, testpad, cheat sheet, theme. |

## License

[MIT](LICENSE)
