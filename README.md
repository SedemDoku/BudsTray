# BudsTray

A small Windows tray app for **REDMI Buds 6 Pro** (China model o76cn, PID 509D; also expected to work on the global 509E).
It shows the battery in the tray and controls every setting the buds answer to: noise control and level, adaptive ANC,
Game Mode (low latency), EQ preset, spatial audio and head tracking, sound scene, two-device connection, and touch controls.
There's no catalog and no network: the app asks the buds what they support and shows only those controls.

## Requirements

- Windows 10/11 with the buds paired and connected.
- [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) (the app is a framework-dependent build, under 1 MB; it uses the runtime's WPF).
- Close MiBudsClient while BudsTray runs: only one app can hold the buds' control channel.

## Build

```powershell
.\publish.ps1
```

This writes `out\app\BudsTray.exe` (the tray app) and `out\cli\BudsTray.Cli.exe` (probe and capture decoder).
Run the tests with `dotnet test tests\BudsTray.Tests`.

## Use

![BudsTray flyout](docs/screenshots/flyout-dark.png)

- **Tray icon:** a battery filled to the lowest bud's level (green, yellow under 40 %, red under 20 %; a bolt while charging;
  an empty grey outline when not connected). Hover for left, right and case.
- **Left-click:** the flyout. It follows your Windows light/dark theme and accent colour. From top to bottom: battery rings for
  left, case and right; noise control (off / transparency / noise cancelling) with strength and adaptive noise cancelling;
  tiles for Game mode, Spatial audio (right-click it for head tracking), Two devices and Ear detection (read-only until its
  write format is confirmed); Equalizer and Sound scene; **Touch controls ›** for each gesture on the left and right bud.
- **"…" in the flyout, or right-click the tray icon:** Start with Windows, Reconnect, Exit.
- Every change is read back from the buds and the control shows what they report. If they refuse a change, a red message
  says so ("Game mode didn't change") and the control snaps back.
- `BudsTray.exe --show` opens the flyout at start.
- Settings live in `%APPDATA%\BudsTray\settings.json`. To pin a device, set `"DeviceAddress": "54:84:50:08:C9:F7"`.

## Probe

```powershell
.\out\cli\BudsTray.Cli.exe probe -v
```

Prints identity, battery and the raw value of every known setting. It only reads.

## Capturing features the app doesn't know yet

1. On the phone: Developer options → turn on **Enable Bluetooth HCI snoop log**, then toggle Bluetooth off and on.
2. In Xiaomi's Earbuds app, change one feature at a time, with a few seconds' pause, and note the order.
3. Pull the log: `adb bugreport` (Android platform-tools) or the phone's own bug-report share.
4. Decode it:

   ```powershell
   .\out\cli\BudsTray.Cli.exe decode bugreport.zip --diff
   ```

   `--diff` keeps only the phone's writes and the buds' change notices, for example
   `10:00:00.003  -> F2 #36  write 0x002F LowLatency = 01`. Match those lines to your notes.
5. Add the new setting ID and codec, a test for it, then check it on the buds.

If the decoder says no frames were found, the Earbuds app may be talking over BLE instead; keep the log.

## Release builds

Run `.\release.ps1`. It runs the tests, then builds three zips in `out/release` (each with `LICENSE` and `README.txt`):

- `BudsTray-v<version>-win-x64.zip`: self-contained, runs on any Windows 10/11 x64 PC. The main download.
- `BudsTray-v<version>-win-x64-small.zip`: the same app, for PCs with the .NET 10 Desktop Runtime.
- `BudsTray-Cli-v<version>-win-x64.zip`: the probe and capture decoder.

The version comes from `Directory.Build.props`. The script prints each zip's SHA-256 for the release notes.

## Credit and license

The wire protocol (RCSP frames, SAFER+ handshake, setting IDs and value formats) is ported from
[MiBudsClient](https://github.com/CesurPolat/MiBudsClient) by CesurPolat, which is GPL-3.0. This port is a derivative work:
if you share it, share it under GPL-3.0 with this credit. Model and firmware facts were cross-checked against public
listings in [MiBudsM8](https://github.com/BurgerZ/MiBudsM8); no code or images from it are used.
