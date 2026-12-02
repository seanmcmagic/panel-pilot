# Panel Pilot

A small Windows tray app for the **ASUS ROG Swift PG42UQ** monitor. It changes the monitor's settings from the desktop over DDC/CI, so you don't have to use the joystick menu.

- **Input:** switch between DisplayPort and HDMI 1 to 4.
- **Picture mode:** all 8 GameVisual modes: Scenery, Racing, Cinema, RTS/RPG, FPS, sRGB, MOBA, User.
- **Profiles:** one click applies a saved set of picture settings. It comes with Desktop, Accurate (sRGB), Gaming, Movie and Night; "Save current" adds your own, and right-click a profile to update or delete it. Saved in `%APPDATA%\PanelPilot\profiles.json`. Profiles never change the input.
- **Brightness, contrast, color temperature, gamma, saturation, and red/green/blue gain.**
- **Status line:** live refresh rate and panel hours (the monitor's usage counter, useful on an OLED).
- **Monitor switches:** Adaptive-Sync, the power light and Power Saving mode. The panel also shows Shadow Boost and the Blue Light Filter level (read only), and says when brightness is locked by Uniform Brightness or Power Saving. Profiles set the power light (Night turns it off).
- **Sound:** volume and mute.
- **GamePlus:** crosshair, FPS counter and timer.
- **Deskflow switch (optional):** turns keyboard and mouse sharing on or off. With Deskflow's enter/exit commands, the monitor input follows the mouse between two computers.

- **Profile per app:** pick apps from what's running (or "Any Steam game") and give each a profile. When none of them runs, it goes back to the profile under "Otherwise". Nothing changes while the monitor shows another input.
- **OLED care:** dims the panel after a few idle minutes and puts the brightness back when you return. It skips this while a profile-per-app app runs, while a full-screen game or video is in front, or while the monitor shows another input. It also counts panel hours since you last ran pixel cleaning and reminds you at 1,000 h (start pixel cleaning from the monitor's own menu; the app can't).
- **Map settings:** a read-only window that shows which of the monitor's unnamed codes moves when you change an option in its own menu, and saves the names you give them to `%APPDATA%\PanelPilotcp-map.json`.
- **Mac menu-bar switch** (`mac/`): "Switch to PC" and the profiles from the Mac's menu bar, through BetterDisplay's command line over the Mac's HDMI cable. Build with `sh mac/build.sh` on the Mac; copy `profiles.json` to `~/Library/Application Support/PanelPilot/`.

Left-click the tray icon to open the panel. Right-click it to switch inputs and profiles.

To apply a profile from a shortcut or scheduled task, run `PanelPilot.exe --apply "Night"`. The monitor's readback goes to `%TEMP%\PanelPilot-apply.txt`.

For testing: `--snapshot out.png` and `--snapmap out.png` draw the panel or the map window off screen; `--tick 30` runs the automatic engine for 30 seconds and logs to `%TEMP%\PanelPilot-auto.txt`.

## Requirements

- Windows 10 or 11.
- [.NET 9 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/9.0).
- DDC/CI turned on in the monitor's menu (System Setup).

## Build

```
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o dist
```

## Settings (optional)

Copy `settings.example.json` next to `PanelPilot.exe` and rename it `settings.json`. In it you can:

- name the inputs;
- point the app at Deskflow to show the sharing switch.

## Safety

The app writes only to an allow-list of VCP codes: `10 12 14 16 18 1A 60 62 72 8A 8D DC E6 EA EC EE F6 FC` (see `Ddc.cs`). It never writes the factory, flash or EEPROM codes (`FE`, `F1`, `EF`, `0C`). The firmware research linked below calls those codes risky to the panel.

## VCP codes measured on the PG42UQ (firmware V040)

| Code | What | Values |
|---|---|---|
| 60 | Input | DP 0F, HDMI1 11, HDMI2 12, HDMI3 53, HDMI4 54 |
| DC | GameVisual | Scenery 0B, Racing 11, Cinema 03, RTS/RPG 12, FPS 13, sRGB 0D, MOBA 14, User 0E (reads 20 in PIP/PBP) |
| 10 / 12 | Brightness / contrast | 0-100 |
| 14 | Color temperature | 4000K 03, 5000K 04, 6500K 05, 7500K 06, 8200K 07, 9300K 08, 10000K 09, User 0B |
| 72 | Gamma | 1.8 50, 2.0 64, 2.2 78, 2.4 8C, 2.6 A0 |
| 8A | Saturation | 0-100 |
| 16 / 18 / 1A | Red / green / blue gain | 0-100 (setting one switches 14 to User) |
| AE / C0 | Refresh rate / panel hours (read only) | Hz x 100 / hours |
| 62 / 8D | Volume / mute | 0-100 / 1 mute, 2 unmute |
| EC | Crosshair | 0 off, 06-0B styles 1-6 |
| F6 | FPS counter | 0 off, 1, 2 |
| E6 | Adaptive-Sync | 0 off, 1 on |
| EA | Power light | 0 off, 1 on |
| FC | Power setting | 0 Standard, 1 Power Saving (locks brightness 20, 6500K, 120 Hz, Racing) |
| EF | Shadow Boost (read only) | 0 off, 1-3 levels, FF Dynamic |
| F0 | Blue Light Filter (read only) | 0 off, 1, 2 ...; turning it on switches the mode to Racing |
| EE | Timer | 00 off, 1E/28/32/3C/5A = 30/40/50/60/90 min |

No DDC code of their own (MEASURED): Uniform Brightness (brightness then reads 0), Overclocking (shows as the refresh rate, 120 or 138 Hz), Display Color Space, Screen Saver, HDMI CEC, Screen Move, Adjust Logo Brightness.

Picture modes are locked while PIP/PBP is on; the panel says so. Each mode keeps its own brightness. Some modes lock some settings; a profile reports how many it could apply.

The default profiles are sensible starting points, not a calibration: no colorimeter was used.

## Credits

Thanks to [schlarpc/asus-pg42uq-firmware-re](https://github.com/schlarpc/asus-pg42uq-firmware-re). Its notes on this monitor's DDC/CI behaviour and on the codes to avoid were the starting point.

Not affiliated with ASUS.

## License

MIT
