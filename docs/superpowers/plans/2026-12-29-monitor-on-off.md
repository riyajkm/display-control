# Monitor On/Off Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Turn each screen off and on from the panel, tray menu and global hotkeys, on any Windows PC.

**Architecture:** `TopologyLayout` holds pure layout edits (testable without screens). `DisplayTopology` wraps the Windows display API and tracks which screens the app turned off. `App` owns the actions; `Panel`, the tray menu and `Hotkeys` all call the same `App.TogglePower`.

**Tech Stack:** C# / .NET 10 Windows Forms, user32 P/Invoke, no new packages.

**Spec:** `docs/superpowers/specs/2026-12-29-monitor-on-off-design.md`

## Global Constraints

- Windows 10 version 1809 or later; no admin rights; no new packages.
- Never turn off the last screen that's on.
- Never pass `SDC_SAVE_TO_DATABASE`.
- Display calls and DDC/CI run off the UI thread.
- Match the existing style: one class per file, comments that explain why, British spelling in the UI.
- Don't commit; the user asks for commits.

## Review Focus

1. Pressing a hotkey repeatedly while a switch is running: ignored until it finishes.
2. App killed while a screen is off: next start turns it back on.
3. Main screen turned off: a remaining screen moves to 0,0.
4. Mirrored screens sharing one desktop area: turning one off keeps the other.
5. An off screen is unplugged: turning everything on still succeeds.

---

### Task 1: Layout edits

**Files:** Create `src/DisplayControl/TopologyLayout.cs`; Test `tests/unit.cs`

**Produces:** `class TopologyLayout { byte[] Paths; byte[] Modes; int Count; TopologyLayout Without(ICollection<int> skip); }`. Path records are 72 bytes, mode records 64.

- [ ] Add failing tests: remove second of two; remove main (remaining at 0,0); remove middle of three keeps relative positions; mirrored pair sharing a source mode; original arrays unchanged.
- [ ] Implement by keeping the other paths, re-indexing their modes, and shifting positions if nothing sits at 0,0.
- [ ] Build and run the unit tests; all pass.

### Task 2: Turning screens off and on

**Files:** Create `src/DisplayControl/DisplayTopology.cs`; Modify `Native.cs`, `Settings.cs`, `Monitors.cs`, `Screen2.cs`

**Produces:**
- `DisplayTopology.ActiveTargets() -> List<TopologyTarget>` (`Id`, `Name`, `Device`)
- `DisplayTopology.TurnOff(string id, out string error) -> bool`, `TurnOn(string id, out string error) -> bool`, `RestoreAll() -> bool`, `RecoverAfterCrash()`
- `DisplayTopology.OffScreens() -> List<OffScreen>` (`Id`, `Name`)
- `Settings.TurnedOff : List<string>`; `MonitorSettings.KeepWindows : bool`, `Hotkey : string`
- `Screen2.Off : bool`, `Screen2.CanStandby : bool`, `Screen2.SetPower(bool on, Action<bool> done)`

- [ ] `TurnOff` snapshots the full layout when nothing is off yet, records the ID in settings, then applies. On failure, removes the ID.
- [ ] `TurnOn` applies the snapshot without the screens still off; if refused, uses `SDC_TOPOLOGY_EXTEND`.
- [ ] `Detect()` takes ID and name from the active target for each GDI device, falling back to today's lookup.
- [ ] `App` adds off screens to the detected list.

### Task 3: Hotkeys

**Files:** Create `src/DisplayControl/Hotkeys.cs`, `src/DisplayControl/HotkeyForm.cs`; Test `tests/unit.cs`

**Produces:** `Hotkeys.TryParse(string, out uint modifiers, out Keys key) -> bool`, `Hotkeys.Format(Keys) -> string`, `Hotkeys.Apply(IEnumerable<KeyValuePair<string, Action>>) -> List<string>` (the ones Windows refused).

- [ ] Add failing tests: `Ctrl+Alt+1` round-trips; empty means none; a key with no modifier is rejected.
- [ ] Implement with `RegisterHotKey` and `MOD_NOREPEAT` on a message-only window.
- [ ] `HotkeyForm` lists each screen plus "Turn all screens on", with a key-capture box and Clear.

### Task 4: Panel, tray menu and lifecycle

**Files:** Modify `Panel.cs`, `App.cs`, `Lifecycle.cs`, `README.md`, `docs/privacy.md` if it lists stored settings

- [ ] Power button on each card; off cards are dimmed, say "Off" and have a disabled slider.
- [ ] "Keep windows in place" checkbox in monitor settings, only when `CanStandby`.
- [ ] Tray menu: one entry per screen, "Turn all screens on", "Hotkeys…".
- [ ] Exit, `--exit` and `--uninstall` call `RestoreAll` first; start calls `RecoverAfterCrash`.
- [ ] Re-read brightness about 4 s after a switch.
- [ ] README: feature, usage, limits.

### Task 5: Real-screen checks

- [ ] Each screen off and on; layout identical afterwards.
- [ ] Last-screen guard.
- [ ] Exit while off, and forced close while off followed by a restart.
- [ ] Screenshot of the panel with a screen off.
- [ ] Independent review of the whole change.
