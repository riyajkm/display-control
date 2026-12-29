# Display Control

**Brightness, colour and settings for every screen, from the Windows taskbar.** External monitors and the laptop screen, all at once or one by one, without reaching for the monitor's buttons.

*Formerly **Brightness Control**. Updating keeps your settings.*

![Display Control in dark and light theme](docs/images/hero.png)

- **Every screen in one place.** External monitors are controlled over **DDC/CI**, the laptop screen through Windows.
- **Turn any screen off and on** from the panel, the menu or a hotkey, without touching its button.
- **Move together:** one slider moves every screen. Plus **Night / Evening / Day / Max** presets.
- **Monitor settings:** contrast, colour preset (sRGB, 6500 K, …) and input source, for monitors that support them.
- **Brightness matching:** one slider looks equally bright on every screen, even when their panels differ.
- **Colour matching:** make whites look the same on every screen.
- **A slider for every screen:** TVs, USB adapters and monitors that can't be controlled are dimmed in software.
- **Follow laptop brightness:** external monitors follow the laptop's brightness keys.
- **Doesn't lose monitors:** screens that don't answer stay listed and are checked again automatically.
- Windows 11 look with your light or dark theme and accent colour, sharp on high-DPI screens, keyboard and screen-reader friendly.
- **Tells you about new versions** and updates with one click.
- **Private:** collects no data, and goes online only to look for updates, which you can turn off ([privacy policy](docs/privacy.md)).

## Install

Requires Windows 10 (version 1809 or later) or Windows 11.

### Installer (recommended)

1. Download **`DisplayControl-…-setup.exe`** from the [latest release](https://github.com/riyajkm/display-control/releases/latest). One installer works on every PC (Intel, AMD and ARM).
2. Run it. Windows may show **"Windows protected your PC"** because the download is new and not yet signed: click **More info > Run anyway**.
3. Choose **Install for me only** (no admin rights needed) or for all users, accept the licence and pick your options:

   <img src="docs/images/setup-tasks.png" alt="Installer options" width="460">

   - **Create a desktop shortcut**
   - **Start Display Control when I sign in to Windows**. Recommended: colour matching on laptop screens only applies while the app runs.
4. Click **Install**, then **Finish** to start Display Control.

   <img src="docs/images/setup-finish.png" alt="Installer finished" width="460">

The panel opens and the Display Control icon (a monitor with a sun) appears in the taskbar. If you don't see it, click **^** next to the clock and drag it onto the taskbar. Display Control is also in the Start menu.

**Updating:** Display Control tells you when there's a new version. Click **Update** in the panel or under **Settings > About**; your settings are kept. Versions before 1.4.0 can't do this, so download and run the newer setup once. Coming from **Brightness Control 1.0.0**? The installer closes the old app; your calibrations, colour matching and *Start with Windows* carry over. You can then delete the old app's folder and `%LOCALAPPDATA%\BrightnessControl`.

### Uninstall

**Settings > Apps > Installed apps > Display Control > Uninstall.** Uninstalling also:

- puts every monitor's colours back exactly as they were before colour matching,
- removes the *Start with Windows* entry and all shortcuts,
- asks whether to delete your settings too (calibration, colour matching, log). Keep them if you might reinstall.

<img src="docs/images/uninstall-settings.png" alt="Uninstall asks about settings" width="426">

### Portable (no installer)

Prefer not to install? Download `DisplayControl-…-win-x64.zip` (most PCs) or `-win-arm64.zip` (ARM laptops; check Settings > System > About > *System type*), unzip it to a folder you'll keep and run **DisplayControl.exe**. Nothing else is needed; .NET is built in. Turn on **Start with Windows** under Settings > General if you like.

To remove the portable version: choose **Settings > Matching > Reset colours** (if you used colour matching), right-click the tray icon and choose **Exit**, then delete the folder and `%LOCALAPPDATA%\DisplayControl`.

### Microsoft Store

Coming soon. The Store version installs and updates automatically.

### Before you start: let your monitors be controlled

Most monitors support this, but some have it switched off. In each external monitor's own on-screen menu:

1. Turn **DDC/CI** on (often under *Setup* or *System*).
2. Set **ECO mode** to *Standard* and turn off **Dynamic Contrast**. These lock brightness.
3. Connect the monitor directly to the PC if you can. Docks, USB display adapters and some KVM switches block DDC/CI.

## Use

### The panel

Click the Display Control icon in the taskbar to open the panel. Each screen gets a slider. With **Move together** on, moving one moves them all; turn it off to set each screen on its own. The presets set everything in one click.

<img src="docs/images/panel.png" alt="The brightness panel" width="340">

- Drag a slider, scroll on it with the mouse wheel, or use the keyboard: arrows, Page Up / Page Down, Home / End.
- Esc or clicking elsewhere closes the panel.
- The gear opens **Settings**, where everything else is. Right-clicking the icon gives you a short menu.

<img src="docs/images/settings.png" alt="The Settings window" width="640">

### Turn a screen off and on

Use the switch next to a screen's name. The same entries are in the right-click menu, and each screen has a hotkey that works in any app:

- **Ctrl+Alt+1**, **Ctrl+Alt+2**, …: turn that screen off or on, numbered left to right.
- **Ctrl+Alt+0**: turn every screen on.

Change or clear them under **Settings > Hotkeys**. On keyboards where a combination already types a character (with AltGr), the default adds Shift.

Windows stops using a screen that's off, so its open windows move to a screen that's on and the monitor goes to sleep. When it's turned on again, your layout is restored; a few windows may not return to their old place. The last screen that's on can't be turned off, and closing Display Control turns every screen back on.

**Keep windows in place when off**, in a monitor's settings, uses the monitor's own standby instead. It's only offered for monitors that say they can be woken again. If one doesn't wake, press its power button.

### Monitor settings

Click the arrow next to a monitor's name for its **contrast**, **colour preset** and **input source**. Only the settings that monitor reports supporting are shown. Switching the input shows another device's picture on that screen.

<img src="docs/images/panel-settings.png" alt="Monitor settings" width="340">

### Dim a screen that can't be controlled

TVs, USB display adapters and some docks don't let Windows change their brightness. Their slider dims the picture in software instead. If a monitor doesn't answer or ignores changes, choose **Dim in software** on its card, or under **Settings > Screens**.

This darkens the picture, not the screen's light, so it saves no power and black looks greyer. The mouse pointer, the Start menu and some full-screen games stay at full brightness. Screenshots and screen sharing aren't darkened.

### Make screens equally bright

The same percentage rarely looks the same on two screens. **Settings > Matching > Calibrate brightness** fixes that in two steps:

1. A grey square appears on every screen. Your laptop (or first screen) is set to a dim level.
2. Move each other screen's slider until its square looks as bright as the reference. Click **Next**.
3. Do the same at a bright level, then **Save**.

From then on, **Move together**, the presets and *Follow laptop brightness* keep every screen looking alike. Your screens go back to their previous brightness when the wizard closes. To switch matching off, turn off **Match brightness across screens**.

<img src="docs/images/brightness-wizard.png" alt="Brightness matching wizard" width="456">

### Make screens show the same colours

**Settings > Matching > Match colours** puts a white square on every screen.

1. Under **Reference screen**, pick the screen whose white looks right to you.
2. For each other screen, move **Cooler ↔ Warmer** and **Greener ↔ Magenta** until its square looks the same. Changes show immediately.
3. Tick **Grey squares** to double-check on grey, then **Save**.

<img src="docs/images/colour-wizard.png" alt="Colour matching wizard" width="516">

How it's applied:

- **Monitors that accept colour commands** are adjusted in their own settings. They usually switch to their *User* colour mode, and they keep the colour even when the app isn't running.
- **Laptop screens and monitors that ignore colour commands** are adjusted through Windows, while the app is running. Turn on **Start with Windows** to keep them matched.

**Reset colours**, on the same page, puts every screen back exactly as it was. Match brightness first: screens at different brightness never look the same colour. Whites and greys can match closely; strong colours may still differ a little, because each panel can show a different range of colour.

### Follow laptop brightness

Turn on **Settings > Matching > Follow laptop brightness**. When you press the laptop's brightness keys, or Windows changes the laptop's brightness by itself, external monitors follow, through brightness matching if you've calibrated it.

## Troubleshooting

- **A screen didn't come back on.** Press Ctrl+Alt+0, or press Win+P and choose **Extend**. Restarting the PC also brings every screen back.
- **A monitor shows another device instead of sleeping.** It switched to another input when the PC's signal stopped. Turn off automatic input selection in the monitor's own menu.
- **A monitor is missing or says "Not answering yet".** Check the monitor menu steps above, then choose **Refresh** under Settings > Screens. Opening the panel also re-checks.
- **A monitor ignores brightness changes.** Its ECO or picture mode may lock brightness. Switch it to *Standard* in the monitor's menu.
- **Find out what happened.** Open the **Detection log** under Settings > General. It lists every screen Windows reports and what each one answered. Attach it to an issue if you need help.
- **Colours of the laptop screen change back.** Windows Night Light and some other apps adjust the same colour output. Opening the panel re-applies your matched colours.

Questions or problems: [open an issue](https://github.com/riyajkm/display-control/issues).

## Build from source

Needs the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (`winget install Microsoft.DotNet.SDK.10`).

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1          # bin\DisplayControl.exe
powershell -ExecutionPolicy Bypass -File .\build-release.ps1  # dist\*.zip portable downloads
powershell -ExecutionPolicy Bypass -File .\build-installer.ps1 # dist\*-setup.exe installer (needs Inno Setup 6)
dotnet run --file tests/unit.cs -- bin/DisplayControl.dll   # unit tests
```

### Microsoft Store package

Also needs the Windows SDK (`winget install Microsoft.WindowsSDK.10.0.26100`) for `makeappx` and `makepri`.

```powershell
# Local test build with a placeholder identity
powershell -ExecutionPolicy Bypass -File .\build-msix.ps1

# Store build: identity values from Partner Center > Product management > Product identity
powershell -ExecutionPolicy Bypass -File .\build-msix.ps1 -IdentityName "<Package/Identity/Name>" `
    -Publisher "<Package/Identity/Publisher>" -PublisherDisplayName "<Publisher display name>" `
    -DisplayName "<the app name you reserved>"
```

Output: `dist\DisplayControl_<version>.msixbundle` (x64 + arm64, self-contained) to upload to Partner Center. The Store signs it. Listing text is in [docs/store-listing.md](docs/store-listing.md). Icons are generated by `dotnet run --file tools/make-assets.cs`.

## Roadmap

**1.0:** detection that doesn't drop monitors, monitor settings from capabilities, brightness matching, colour matching, follow laptop brightness, theme/DPI/accessibility, Store packaging, installer.

**Later:**

- [ ] Hotkeys for brightness and presets
- [ ] Schedules and sunrise/sunset
- [ ] Ambient light sensor, on laptops that have one
- [ ] Software dimming: "extra dim" below 0%, and control for screens with no DDC/CI
- [ ] More monitor settings: volume, monitor info (EDID)

Research notes: [docs/feature-research.md](docs/feature-research.md).

## Layout

```
src/DisplayControl/          app source (.NET 10, WPF and Windows Forms), one class per file
  Monitors.cs, Screen2.cs       detection and per-screen DDC/CI / WMI I/O
  Capabilities.cs               MCCS capabilities parser
  Matching.cs, MatchWizard.cs   brightness matching
  ColorBalance.cs, ColorWizard.cs  colour matching (RGB gain or gamma ramp)
  LaptopWatcher.cs              follow laptop brightness
  Updater.cs                    update check and one-click update from GitHub releases
  Dimmer.cs                     software dimming for screens that can't be controlled
  DisplayTopology.cs, TopologyLayout.cs, Standby.cs  turning screens off and on
  Hotkeys.cs                    global hotkeys
  FlyoutWindow, ScreenCard      the panel (WPF)
  SettingsWindow, TrayMenu.cs   settings and the right-click menu
  Ui.cs, Styles.xaml            shared look, animation and window placement
  App.cs, Program.cs            tray icon, menu, startup; --exit / --uninstall for the installer
packaging/                      MSIX manifest and icons
installer/                      Inno Setup script and wizard images
tests/unit.cs                   unit tests
tools/make-assets.cs            icon generator
docs/                           privacy policy, Store listing, research, screenshots
build.ps1, build-release.ps1, build-installer.ps1, build-msix.ps1   build scripts
```

## License

[MIT](LICENSE)
