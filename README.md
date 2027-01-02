<p><img src="docs/images/hero.webp" width="100%" alt="WheelDesk, with the Buttons page that shows what every control on the wheel does"></p>

<p align="center">
  <a href="../../releases/latest"><img src="https://img.shields.io/github/v/release/anuranborah99-ui/WheelDesk?style=flat-square&label=version&color=2f6feb" alt="Latest version"></a>
  <img src="https://img.shields.io/badge/Windows-10_and_11-30363d?style=flat-square" alt="Windows 10 and 11">
  <img src="https://img.shields.io/badge/wheel-MOZA_R3-30363d?style=flat-square" alt="MOZA R3">
  <a href="LICENSE"><img src="https://img.shields.io/badge/licence-MIT-30363d?style=flat-square" alt="MIT licence"></a>
</p>

<p align="center">
  <b><a href="../../releases/latest/download/WheelDesk-Setup.exe">Download for Windows</a></b>
  &nbsp;·&nbsp; <a href="#install">Install</a>
  &nbsp;·&nbsp; <a href="#controls">Controls</a>
  &nbsp;·&nbsp; <a href="#troubleshooting">Troubleshooting</a>
  &nbsp;·&nbsp; <a href="CHANGELOG.md">Changelog</a>
</p>

WheelDesk lets you use Windows from a racing seat. The wheel and pedals move the pointer, the paddles click, and the buttons open menus, switch apps and type. Every button on the MOZA R3 has a job from the start, and you can change all of them.

It works only while the R3 is connected. Other wheels and gamepads are ignored, and WheelDesk pauses by itself when a full-screen game is in front.

## Mouse mode

<p><img src="docs/images/modes.webp" width="100%" alt="The settings for Mouse mode and Console mode"></p>

Turn the wheel to move the pointer sideways. The gas pedal moves it down and the brake moves it up. Press both pedals to bring it back to the centre of the screen.

If you prefer, the D-pad can move the pointer, alone or together with the wheel. Speed, curve and dead zone are set for each pedal.

## Console mode

<p><img src="docs/images/console.webp" width="100%" alt="The highlight moving between folders in File Explorer"></p>

Press START to switch. The pointer is replaced by a highlight that jumps from item to item, as in a console menu. The D-pad moves it, A selects, B goes back, and the paddles switch between open apps.

## Typing

<p><img src="docs/images/typing.webp" width="100%" alt="The on-screen keyboard typing into Notepad"></p>

A keyboard opens when you click a text box and closes when you are done. Pick a key with the D-pad and press R to type it. X deletes, Y adds a space and A presses Enter. RADIO starts Windows voice typing.

## Changing a button

<p><img src="docs/images/buttons.webp" width="100%" alt="The Buttons page with every control labelled"></p>

Hold START or click the tray icon to open the settings. On the Buttons page, press a button on the wheel or click it in the picture, then choose what it does.

## Tuning

<p><img src="docs/images/testpad.webp" width="100%" alt="The tuning testpad with live input and sliders"></p>

The testpad shows what the wheel and pedals are sending. It can run a test with 15 targets and suggest settings from the result.

## Install

1. Hold **S1** and **S2** on the R3 to switch it from Xbox to PC mode.
2. Connect the wheel base by USB. The pedals plug into the base or into the PC.
3. Run [WheelDesk-Setup.exe](../../releases/latest/download/WheelDesk-Setup.exe). It needs no administrator rights.

Windows may warn that the app is not signed. Choose **More info**, then **Run anyway**.

To run it without installing, download [WheelDesk.exe](../../releases/latest/download/WheelDesk.exe) instead. .NET and Pit House are not needed.

## Controls

| Control | Mouse mode | Keyboard open | Console mode |
|---|---|---|---|
| Wheel | Pointer left and right | | Scroll |
| Gas, brake | Pointer down, up | Space, delete | Scroll down, up |
| Gas and brake together | Centre the pointer | | |
| Clutch | Scroll | | |
| Right paddle | Left click | Next suggestion | Next app |
| Left paddle | Right click | Previous suggestion | Previous app |
| A | Enter | Enter and close | Select |
| B | Esc | Leave and close | Back |
| X | Show desktop | Backspace | |
| Y | Switch app | Space | |
| R | Hold and turn: pointer up and down | Type the key | |
| D-pad | Arrow keys | Choose a key | Next item |

These work in every mode:

| Button | Action |
|---|---|
| START | Tap to switch mode, hold to open WheelDesk |
| HOME | Show or hide the keyboard |
| BOX | Start menu |
| P | Task view |
| MENU | Quick settings, hold to pause WheelDesk |
| CAM | Hold and turn the wheel to scroll |
| N, WIP | Back, forward |
| FL, PL | Copy, paste |
| RADIO | Voice typing |
| S1, S2 | Volume down, up |

In the Start menu, search, Alt+Tab and right-click menus, the D-pad moves, A selects and B cancels.

## Troubleshooting

**Nothing happens.** Check that the R3 is in PC mode (hold S1 and S2) and that WheelDesk is not paused.

**A button does the wrong thing.** Pit House may have changed its number. Open **Settings › Buttons**, press the button and choose its action again.

**Console mode moves like the Tab key.** Some apps do not tell Windows where their buttons are. For Firefox, choose **Settings › Console › Fix Firefox** and restart the browser.

**The pointer drifts.** Raise the dead zone in the testpad.

**It stops in Task Manager.** Windows blocks normal apps from controlling apps that run as administrator. Turn on **Settings › General › Run as administrator**.

**Something else.** Right-click the tray icon, choose **Export logs to Desktop** and attach the zip to an [issue](../../issues). Logs stay on your PC for 14 days and are never sent anywhere.

The sign-in screen and the lock screen cannot be controlled.

## Build

With the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0):

```
dotnet publish src/WheelDesk.csproj -c Release -o out
```

`src/Input` reads the wheel and sends mouse and keyboard input. `src/Core` holds the settings, the button layout and Console mode. `src/UI` has the windows and the keyboard.

Each push to `main` publishes the version in `WheelDesk.csproj`. Settings are saved in `%APPDATA%\WheelDesk\settings.json`.

## Licence

[MIT](LICENSE). The .NET runtime inside WheelDesk has its own [notices](THIRD-PARTY-NOTICES.txt). WheelDesk is an independent project and is not connected to MOZA Racing.
