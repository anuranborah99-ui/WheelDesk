# WheelDesk: use a Moza R3 (or any wheel) as your Windows 11 mouse and keyboard

WheelDesk is a small tray app. It reads your wheel, pedals and buttons in the background
and turns them into pointer movement, clicks, scrolling, app switching and an on-screen
keyboard that never steals focus.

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

It's designed for hands at 9 and 3 o'clock: fingers on the paddles, thumbs on the buttons, feet on the pedals.

| Control | Normal | Keyboard open | In menus / Alt+Tab | Item highlighted (console nav) |
|---|---|---|---|---|
| Turn the wheel | Pointer left/right (knob style) | | | ends console nav |
| Gas / brake | Pointer down / up | | | ends console nav |
| Clutch (if fitted) | Scroll down | | | |
| Right paddle | Left click (hold to drag) | | | |
| Left paddle | Right click | | | |
| A | Enter | **Enter + close keyboard** | Select / pick window | **Click the item** |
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

A big badge on screen shows which mode you're in.

**Mouse mode** drives the pointer in one of three ways (Settings or testpad):

| Way | Left / right | Up / down | D-pad |
|---|---|---|---|
| Wheel + pedals (default) | Wheel | Gas / brake | Arrow keys |
| D-pad | D-pad | D-pad | Moves the pointer (starts slow, speeds up) |
| Hybrid | Wheel | D-pad | ↕ moves the pointer, ↔ arrow keys |

**Console mode** has no pointer, just like a game menu:

- **D-pad:** a yellow frame jumps to the nearest button, link, tab, list item or text field in that direction. At the edge of the page it scrolls.
- **A:** selects the highlighted item. **B:** goes back (Esc).
- **Wheel and pedals:** scroll the page.
- **Paddles:** previous / next browser tab.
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

## Limits

- Windows doesn't let normal apps send input to apps running **as administrator** (Task Manager, some
  installers). To control those, right-click WheelDesk.exe and choose **Run as administrator**.
- The Windows sign-in / lock screen can't be controlled by any app like this.
- The built-in layout uses the button numbers published for the R3 wheel. Pit House can renumber buttons; if it
  has, use Learn on the rows that are off.

## Building from source

Needs the .NET 8 SDK (Windows, or Linux/macOS with the official SDK):

```
cd src
dotnet publish -c Release -o ../out
```

Settings are stored in `%APPDATA%\WheelDesk\settings.json`.
