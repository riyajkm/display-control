# Windows 11 look: design

Status: approved 2026-12-29 (from a mockup of the panel in dark and light, a screen turned off, an opened monitor, and the Settings window).

## Why

The panel works but looks hand-drawn. It should feel like part of Windows 11.

## Approaches

1. **WPF with Microsoft's built-in Fluent theme (chosen).** Real Windows 11 controls, light/dark and accent colours, smooth animation, no extra packages. The theme switch (`ThemeMode`) is marked experimental.
2. **Restyle Windows Forms.** Smallest change, but every control is drawn by hand.
3. **WinUI 3.** Closest match, but a full rewrite and an extra Microsoft component to ship.

## Design

- **Panel:** 360 wide, rounded, acrylic background, one card per screen with an on/off switch and a slider. A screen that's off shrinks to one line. The arrow opens contrast, colour, input and "Keep windows in place when off".
- **Night / Evening / Day / Max** are icon tiles; the matching one is highlighted.
- **Move together** replaces the All screens slider. On by default. Brightness matching still applies.
- **Settings window:** Screens, Hotkeys, Matching, General, About. The tray menu keeps only Open, the screens, Turn all screens on, Settings and Exit.
- **Motion:** at most 200 ms, ease-out, off when Windows animations are off.
- **Windows 10:** same layout on a solid background.

## How it's built

- Windows Forms keeps the message loop, tray icon and the two matching wizards. WPF windows run inside it.
- `FlyoutWindow`, `ScreenCard`, `SettingsWindow`, `Styles.xaml` and `Ui.cs` are new. `Panel.cs` and `HotkeyForm.cs` go.
- Detection, DDC/CI and on/off code don't change.

## Not in this phase

Saved profiles, software dimming, and a redesign of the two matching wizards (they get a dark title bar only).
