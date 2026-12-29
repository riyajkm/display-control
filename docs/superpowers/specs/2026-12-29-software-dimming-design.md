# Software dimming: design

Status: go-ahead given 2026-12-29. The approach below is the builder's call.

## Why

Some screens offer no brightness control: TVs, USB/DisplayLink adapters, docks and KVM switches that block DDC/CI, and monitors with it locked. They were listed without a working slider. Every screen should have one.

## Approaches

1. **A see-through black layer over the screen (chosen).** Works with any connection and with HDR. Goes away by itself if the app closes or crashes.
2. **Gamma ramp.** Dims the pointer too, but Windows limits how dark it goes, HDR and Night Light interfere, and it's already used for colour matching. A crash leaves the screen dark.
3. **Magnification API.** Applies to the whole desktop, not one screen.

## Design

- **Screens Windows can't control** get a working slider automatically. It starts at 100, so nothing changes until it's moved.
- **DDC/CI monitors that don't answer, or ignore changes**, get a "Dim in software" button on their card and a switch in Settings > Screens. It's never automatic, because a monitor that's waking up often answers a few seconds later.
- At 0 the layer is 80% black, so the screen can always be read.
- The level is remembered, like a monitor remembers its own.
- Presets, Move together, brightness matching and Follow laptop brightness treat it like any other screen.
- The layer ignores clicks and focus, isn't treated as a full-screen app, and is left out of screenshots and screen sharing (Windows 10 2004 and later).

## Limits (documented in the README)

- It darkens the picture, not the backlight: it saves no power and blacks look greyer than with real dimming.
- The mouse pointer, the Start menu and some system pop-ups stay at full brightness.
- Exclusive full-screen games may cover it.

## Not in this phase

Dimming below a monitor's own minimum ("extra dim"), and saved profiles.
