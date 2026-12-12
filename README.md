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
5. The settings window opens. Click **Quick setup** and follow the yellow prompts:
   turn the wheel, press the throttle and brake, then press the button you want for each action.
   Click **Skip** for anything you don't want.
6. Close the window. WheelDesk keeps running in the tray (the blue steering-wheel icon by the clock).
   Tick **Start WheelDesk with Windows** if you want it every day.

## How it works by default (after Quick setup)

| Input | Does |
|---|---|
| Turn the wheel | Moves the pointer left/right. It works like a big knob, so the wheel doesn't need to re-centre. |
| Hold the "vertical" button/paddle + turn | Moves the pointer up/down |
| Hold the "scroll" button/paddle + turn | Scrolls pages |
| Throttle / brake | Pointer down / up (press harder to move faster) |
| D-pad | Arrow keys (when the keyboard is open, it moves the yellow highlight instead) |
| Left / right click buttons | Clicks. Hold the left click button to drag. |
| Keyboard button | Shows or hides the on-screen keyboard |
| "Type key" button | Types the highlighted key on the on-screen keyboard |
| Switch app button | Alt+Tab. Tap again for the next window; it lets go of Alt after about 1 s. |
| Enter / Escape / Start | Those keys |

The settings grid has many more actions you can assign: middle click, double click, scroll buttons,
Task view, Show desktop, Back/Forward, close window, volume, play/pause, and 4 **custom key combos**
(type things like `Ctrl+Shift+T` or `LWin+H` in the Keys column; `LWin+H` opens Windows voice typing).

**Velocity mode** (in the settings) is an alternative where the wheel angle sets the pointer speed,
like a joystick. It only feels right if the wheel springs back to centre, so turn on a
spring/centering effect in Pit House if you use it.

## Games

WheelDesk pauses itself in exclusive full-screen games and when one of the listed sim exes is in front
(ACC, iRacing, F1, AC, AMS2, BeamNG, Forza, Dirt, RaceRoom; you can edit the list). You can also
assign a **Pause / resume WheelDesk** button, or right-click the tray icon and choose **Pause**.

## Limits

- Windows doesn't let normal apps send input to apps running **as administrator** (Task Manager, some
  installers). To control those, right-click WheelDesk.exe and choose **Run as administrator**.
- The Windows sign-in / lock screen can't be controlled by any app like this.
- Wheel buttons are numbered however Moza's firmware numbers them, which is why Quick setup asks you
  to press them rather than guessing.

## Building from source

Needs the .NET 8 SDK (Windows, or Linux/macOS with the official SDK):

```
cd src
dotnet publish -c Release -o ../out
```

Settings are stored in `%APPDATA%\WheelDesk\settings.json`.
