# Changelog

All notable changes to WheelDesk are documented here.
The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and versions follow [Semantic Versioning](https://semver.org/).

## [1.6.2] - 2027-01-02

### Security
- **Start as administrator is now safe from other programs.** The sign-in task started WheelDesk from your own programs folder, where any program could replace the file and be started as administrator. The task now starts a protected copy in Program Files. If you use this option, it is moved over by itself the next time WheelDesk runs as administrator. After an update, Windows asks for permission once.
- WheelDesk no longer unpacks its libraries to a temporary folder when it starts, where other programs could swap them.
- A file planted next to WheelDesk.exe can no longer be loaded into it in place of a Windows library.
- GitHub signs a record of each build, so a download can be checked. See `SECURITY.md`.
- A published version is never replaced with different files.

### Added
- The licences of the open-source parts inside WheelDesk, in `THIRD-PARTY-NOTICES.txt`.

## [1.6.1] - 2027-01-01

### Fixed
- **Keyboard without the wheel.** A MOZA device that stayed listed in Windows but sent nothing (powered off, Xbox mode, asleep) still counted as connected, so WheelDesk stayed on. It now needs live input from the R3, and goes idle within 3 seconds when that stops.
- The log now records every time the keyboard opens, and why.

## [1.6.0] - 2026-12-19

### Changed
- **Tray icon opens WheelDesk.** Clicking the tray icon opens the main window on Home. The cheat sheet is in the tray menu.
- **Sleeker Material look.** The navigation rail has an app mark and a sliding indicator. Cards have softer corners and a hairline edge. Scroll bars, text boxes and lists use the dark theme.

### Fixed
- **Blank white blocks in the window.** Controls that failed to draw showed as white boxes. Drawing errors are now caught and logged, and shared fonts are reused instead of created on every repaint.
- Logs now include the window resources in use, to track down any remaining drawing problem.

## [1.5.1] - 2026-12-19

### Changed
- **Pedals type while the keyboard is open.** Gas types a space and brake deletes (backspace). Hold either one to repeat. They no longer move the pointer while you type. Turn this off in **Settings › Keyboard**.

## [1.5.0] - 2026-12-19

### Added
- **Taskbar in Console mode.** Press down twice at the bottom of a window to reach the taskbar, even when it auto-hides. Left and right move between apps, A opens one, up or B goes back.

### Changed
- **Only the R3 turns WheelDesk on.** With no MOZA R3 connected, WheelDesk stays idle: no pointer, keyboard or notices. It turns on when the R3 connects and goes idle when it disconnects, with a short notice each time.

### Fixed
- **Slow first press after a pause.** Windows put WheelDesk into efficiency mode in the background, and its memory was trimmed after start-up. Both are now off, so input stays instant.
- **Slow D-pad in Console mode after a pause.** The window is scanned ahead of time after an app switch or a scroll, and an old scan is used immediately and refreshed afterwards.

## [1.4.0] - 2026-12-13

### Added
- **Installer.** `WheelDesk-Setup.exe` installs for your account (no admin prompt), adds a Start menu entry, an optional desktop shortcut and an optional start at sign-in, and appears in Installed apps for a clean uninstall. The portable exe is still available.
- **Starting a new copy replaces the running one.** Run a newer WheelDesk.exe and the old one closes by itself.
- **Pick suggestions while typing.** With the keyboard open, the left and right paddles move up and down through the suggestions under the text box (address bar, search). A picks one.
- **Hold START to open WheelDesk.** Hold for 1.5 s to bring the WheelDesk window to the front, or hold again to close it. A tap still switches modes.

### Changed
- The keyboard opens only when you choose: click a text box (Mouse mode) or press A on one (Console mode). Apps that put the cursor in a box by themselves, like browser start pages and chat apps, no longer open it.

### Fixed
- The Console mode highlight no longer stays on screen after you open Task view, show the desktop, open Start or Alt+Tab, or switch to another app.
- Pressing B to close the keyboard no longer also right-clicks. One press now does one thing, even when the keyboard or a menu closes while the button is held.
- In Mouse mode, console navigation can no longer move the pointer.
- **Pointer stuck while typing.** In the D-pad pointer layout, an open keyboard took over the D-pad and nothing could move the pointer. The wheel and pedals now move it while the keyboard is open. Found in your logs.
- Pressing A to type Enter no longer also clicks, and in Console mode no longer reopens the keyboard.

## [1.3.0] - 2026-12-13

### Added
- **Logs.** WheelDesk keeps daily log files on your PC (`%LOCALAPPDATA%\WheelDesk\logs`, 14 days). They record controllers, pauses, restarts and errors. No typed text.
- **Export logs to Desktop** from the tray menu or **Settings › General › Logs**. One zip with logs, settings and a diagnostic report.
- **Detailed logging** switch that also records every button press.
- **Self-repair.** A watchdog checks wheel input, the pointer loop and console navigation every second. A stuck part is logged and restarted, and a notice says so.
- Notices when WheelDesk pauses: holding MENU, or a full-screen game.

### Fixed
- The pointer could stop when an app in front stopped responding. App switching with the paddles now runs off the pointer loop.
- A pedal read mid-travel at start-up could stay dead until restart. It now recovers once released.
- Errors no longer open message boxes that pile up. They go to the log.

## [1.2.2] - 2026-12-13

### Fixed
- Other joysticks, gamepads and controllers no longer move the pointer or press keys. WheelDesk now listens only to MOZA devices by default and ignores everything else.

### Added
- **Settings › Devices › Controllers:** every connected controller is listed with an on/off switch, so you can turn a MOZA device off or let another controller drive WheelDesk.

## [1.2.1] - 2026-12-12

### Fixed
- Controls no longer stop working after switching to an app that runs as administrator. Windows blocks input from normal apps to elevated ones, which could leave Alt, Ctrl, Win or a mouse button logically held down. WheelDesk now detects elevated apps, pauses while one is in front, and releases any stuck keys and buttons when a normal app returns.

### Added
- **Settings › General › Administrator:** restart WheelDesk as administrator, or start it elevated at sign-in through a scheduled task with highest privileges (one UAC approval, no prompt at each start).
- A notice explains why WheelDesk paused in front of an administrator app.

## [1.2.0] - 2026-12-12

### Added
- Redesigned Settings in Material You style, with a navigation rail (Home, Buttons, Mouse, Console, Keyboard, General, Devices) and a clean Home page showing connection status, an on/off switch, the mode and quick links.
- Button-first mapping: pick a button by clicking it on the wheel picture or pressing it, then choose its action. Each button can have a separate action in Console mode, while the keyboard is open, in menus, and when held.
- A one-line explanation for every action.
- Console mode paddles switch directly to the previous or next open app, without Alt+Tab or Task view. Tab switching remains available.
- Option to open the keyboard automatically in Start and Windows search (off by default).

### Changed
- Console mode selection highlight is now a slim outline with a soft glow, and it glides between items.
- In Console mode the keyboard opens only when A selects a text box.
- In Mouse mode, opening Start or search no longer opens the keyboard.

### Performance
- The input engine sleeps while the wheel is idle and wakes instantly on the next input, keeping CPU use near zero in the tray.
- Input state is copied only when a new report arrives.
- Faster startup (ReadyToRun, uncompressed single file), workstation GC and memory trimming after windows close.

## [1.1.2] - 2026-12-12

### Fixed
- The keyboard now opens for search boxes that identify themselves as combo boxes (Google, YouTube and many apps).
- The keyboard now opens when you select a text box that already had focus, in Console mode or with a wheel click.

## [1.1.1] - 2026-12-12

### Fixed
- Clicking close or minimise on a WheelDesk window no longer freezes wheel input. Raw input now runs on its own thread.
- Pointer stutter on Windows 11. A high-resolution timer keeps the engine at a steady 250 Hz for a tray app.
- X and Y button numbers now match MOZA's official R3 diagram (X = 4, Y = 3). Existing settings are migrated.

### Added
- The controls cheat sheet shows a drawing of the R3 laid out like MOZA's diagram, with live callouts for every button.

## [1.1.0] - 2026-12-12

### Changed
- The Mode setting comes first in Settings, above the Mouse mode options.
- Actions are grouped into categories.
- Every window and overlay scales per monitor, from small laptops to 4K displays and TVs.

### Added
- README with a features list, illustrations, GIFs, settings overview, scaling and troubleshooting sections.

## [1.0.0] - 2026-12-12

### Added
- First release: a tray app that turns a MOZA R3 wheel and pedals into a Windows mouse and keyboard.
- Built-in R3 layout, Mouse mode (wheel and pedals, D-pad or hybrid pointer) and Console mode (D-pad jumps between buttons and links).
- On-screen keyboard that never steals focus and opens by itself in text boxes.
- Game-style controls in Start, search, Alt+Tab and menus.
- Tuning testpad with live meters, per-pedal tuning and a target test that suggests settings.
- Automatic pause in full-screen games and listed sim racing titles.

## [0.2.0-beta] - 2026-12-12

Pre-release. The last preview build before 1.0.0.

### Added
- Ready-made MOZA R3 layout using the wheel's own buttons, so no mapping is needed.
- Mouse mode with three ways to move the pointer: wheel and pedals, D-pad, or hybrid. The D-pad pointer starts slow and ramps up.
- Console mode: the D-pad jumps between buttons and links using UI Automation, with A to select and B to go back.
- On-screen keyboard opens by itself in text boxes. A enters and closes it, B leaves the box.
- Game-style D-pad, A and B controls in Start, search, Alt+Tab and menus.
- X shows the desktop, Y opens Alt+Tab, BOX opens Start.
- Per-pedal speed, curve and dead zone. Pressing both pedals centres the pointer and flashes it.
- Option to use A and B (or B and A) as the click buttons.
- Option to swap the pedals.
- Tuning testpad with live meters and a target test that suggests settings.
- Dark interface, a controls cheat sheet, and a Firefox accessibility fix for Console mode.

## [0.1.0-beta] - 2026-12-12

Pre-release. The first preview build.

### Added
- Tray app that reads the wheel, pedals and buttons in the background with Raw Input.
- The wheel moves the pointer like a knob, and the pedals move it up and down.
- Clicks, scrolling, Alt+Tab, arrow keys and custom key combos.
- On-screen keyboard that never steals focus.
- Settings window with Quick setup: press each control to assign it.
- Automatic pause in full-screen games.

[1.6.2]: https://github.com/anuranborah99-ui/WheelDesk/compare/v1.6.1...v1.6.2
[1.6.1]: https://github.com/anuranborah99-ui/WheelDesk/compare/v1.6.0...v1.6.1
[1.6.0]: https://github.com/anuranborah99-ui/WheelDesk/compare/v1.5.1...v1.6.0
[1.5.1]: https://github.com/anuranborah99-ui/WheelDesk/compare/v1.5.0...v1.5.1
[1.5.0]: https://github.com/anuranborah99-ui/WheelDesk/compare/v1.4.0...v1.5.0
[1.4.0]: https://github.com/anuranborah99-ui/WheelDesk/compare/v1.3.0...v1.4.0
[1.3.0]: https://github.com/anuranborah99-ui/WheelDesk/compare/v1.2.2...v1.3.0
[1.2.2]: https://github.com/anuranborah99-ui/WheelDesk/compare/v1.2.1...v1.2.2
[1.2.1]: https://github.com/anuranborah99-ui/WheelDesk/compare/v1.2.0...v1.2.1
[1.2.0]: https://github.com/anuranborah99-ui/WheelDesk/compare/v1.1.2...v1.2.0
[1.1.2]: https://github.com/anuranborah99-ui/WheelDesk/compare/v1.1.1...v1.1.2
[1.1.1]: https://github.com/anuranborah99-ui/WheelDesk/compare/v1.1.0...v1.1.1
[1.1.0]: https://github.com/anuranborah99-ui/WheelDesk/compare/v1.0.0...v1.1.0
[1.0.0]: https://github.com/anuranborah99-ui/WheelDesk/releases/tag/v1.0.0
[0.2.0-beta]: https://github.com/anuranborah99-ui/WheelDesk/compare/v0.1.0-beta...v0.2.0-beta
[0.1.0-beta]: https://github.com/anuranborah99-ui/WheelDesk/releases/tag/v0.1.0-beta
