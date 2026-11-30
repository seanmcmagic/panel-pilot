# Panel Pilot

A small Windows tray app for the **ASUS ROG Swift PG42UQ** monitor. It changes the monitor's settings from the desktop over DDC/CI, so you don't have to use the joystick menu.

- **Input:** switch between DisplayPort and HDMI 1 to 4.
- **Picture mode:** all 8 GameVisual modes: Scenery, Racing, Cinema, RTS/RPG, FPS, sRGB, MOBA, User.
- **Brightness and contrast:** adjust each one.
- **Sound:** volume and mute.
- **GamePlus:** crosshair, FPS counter and timer.
- **Deskflow switch (optional):** turns keyboard and mouse sharing on or off. With Deskflow's enter/exit commands, the monitor input follows the mouse between two computers.

Left-click the tray icon to open the panel. Right-click it for quick input switching.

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

The app writes only to an allow-list of VCP codes: `10 12 60 62 8D DC EC EE F6` (see `Ddc.cs`). It never writes the factory, flash or EEPROM codes (`FE`, `F1`, `EF`, `0C`). The firmware research linked below calls those codes risky to the panel.

## VCP codes measured on the PG42UQ (firmware V040)

| Code | What | Values |
|---|---|---|
| 60 | Input | DP 0F, HDMI1 11, HDMI2 12, HDMI3 53, HDMI4 54 |
| DC | GameVisual | Scenery 0B, Racing 11, Cinema 03, RTS/RPG 12, FPS 13, sRGB 0D, MOBA 14, User 0E (reads 20 in PIP/PBP) |
| 10 / 12 | Brightness / contrast | 0-100 |
| 62 / 8D | Volume / mute | 0-100 / 1 mute, 2 unmute |
| EC | Crosshair | 0 off, 06-0B styles 1-6 |
| F6 | FPS counter | 0 off, 1, 2 |
| EE | Timer | 00 off, 1E/28/32/3C/5A = 30/40/50/60/90 min |

Picture modes are locked while PIP/PBP is on; the panel says so. Each mode keeps its own brightness.

## Credits

Thanks to [schlarpc/asus-pg42uq-firmware-re](https://github.com/schlarpc/asus-pg42uq-firmware-re). Its notes on this monitor's DDC/CI behaviour and on the codes to avoid were the starting point.

Not affiliated with ASUS.

## License

MIT
