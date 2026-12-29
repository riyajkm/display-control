# Turn monitors off and on: design

Status: approved and built. Phase 1 of 3 (later: support for any screen, then the redesigned panel with profiles).

## Why

Switch either monitor off and on without touching its button. It must work on any Windows PC and monitor, not only the MSI MD342CQP and ViewSonic VA2759 on the development desk.

## Approaches

1. **Disconnect in Windows (chosen).** `SetDisplayConfig` removes the screen from the desktop. Windows moves its open windows to a screen that's still on. Doesn't depend on DDC/CI.
2. **DDC/CI power command (VCP 0xD6).** Windows stay in place, but waking depends on the monitor. The MSI lists only `05` (off); the ViewSonic lists `01 04 05`. Offered as an option, not the default.
3. **Black window over the screen.** Works anywhere, but the backlight stays on, so the screen isn't really off. Rejected.

## Test results (2026-12-29)

A throwaway script disconnected each screen for 10 s, then reconnected it.

| | ViewSonic | MSI (main screen) |
|---|---|---|
| Disconnect call | 191 ms | 228 ms |
| Reconnect call | 356 ms | 349 ms |
| Resolution and position restored | yes | yes |
| Windows in the same place after | 11 of 12 | 12 of 12 |

- Windows confirmed each screen left and rejoined the desktop. Whether the panel visibly went dark needs a person to confirm.
- During the first switch, detection labelled the remaining MSI as "VA2759". It was correct once things settled.
- The ViewSonic missed brightness reads about 1.5 s after a reconnect. It answered normally when checked later.

## What the user gets

- **Power button on each screen's card.** Click for off, click again for on.
- **Off screens stay listed**, dimmed and marked "Off", with the slider disabled.
- **Tray menu:** a "Turn off / Turn on" entry per screen, and "Turn all screens on".
- **Hotkeys:** one per screen, default `Ctrl+Alt+1`, `Ctrl+Alt+2`, … left to right, plus `Ctrl+Alt+0` for all on. Each can be changed or cleared. If another app already uses one, say so and leave it unset.
- **Keep windows in place:** per-monitor option using the power command. Shown only when the monitor lists `01` and `04`. Off by default.

```
 VA2759 Series           [power]  37%
 ----------o-------------------------
 MSI MD342CQP       Off  [power]   -
```

## Rules

- Never turn off the last screen that's on. Its button is disabled and its hotkey shows a short message.
- If the main screen is turned off, another screen becomes main. The original main screen returns when it's turned back on.
- With several screens off, turning one on leaves the others off.
- Turning on restores the saved layout. If Windows refuses it, extend the desktop to all screens, which may turn on others too.
- Exiting, updating or uninstalling turns every screen back on first.
- Changes are not saved to Windows' own display settings. The app records which screens it turned off, and turns them on at its next start if it closed unexpectedly.
- If Windows turns a screen on by itself (after sleep or replugging), show it as on. Don't fight it.
- An off screen that's unplugged stays listed until the app restarts, because some monitors look unplugged while asleep.
- If the last lit screen disappears, turn the others back on.
- Default hotkeys skip combinations that type a character on an installed keyboard layout, and add Shift instead.

## How it's built

- `DisplayTopology.cs` (new): query, validate and apply layouts; turn a screen off or on by its device path; restore all.
- `Standby.cs` (new): the "keep windows in place" power command, under the same lock.
- `Hotkeys.cs` (new): register, change and release global hotkeys.
- `Screen2` gains an off state; `Panel` and `App` show it and call `DisplayTopology`.
- `Monitors.Detect()` identifies each screen by its active device path instead of taking the first monitor Windows lists. This is the likely cause of the wrong label in the test.
- After a reconnect, re-read brightness again a few seconds later, so a slow monitor isn't left showing "Not answering yet".
- `Settings` stores hotkeys, the per-monitor option and the list of screens turned off.

## Checks

- Unit tests for layout changes: removing the main screen, removing one of three, mirrored screens, last-screen guard, several off and one back on.
- On the real desk: each screen off and on by button and hotkey, exit while off, forced close while off, and sleep/resume while off.
- Laptop screens and desks with three or more monitors can't be tested here. Say so in the release notes.

## Known limits

- Some windows may not return to their old place.
- A monitor that searches its inputs may show another connected device instead of sleeping.
- "Off" is standby: the power light may stay on or blink.

## Not in this phase

Software dimming, profiles, schedules, volume and the panel redesign.
