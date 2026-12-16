# BudsTray

A small Windows tray app for **REDMI Buds 6 Pro** (China model o76cn, PID 509D; also expected to work on the global 509E).
It shows the battery in the tray and controls every setting the buds answer to: noise control and level, adaptive ANC,
Game Mode (low latency), EQ preset, spatial audio and head tracking, sound scene, two-device connection, and touch controls.
There's no catalog and no network: the app asks the buds what they support and shows only those controls.

## Requirements

- Windows 10/11 with the buds paired and connected.
- [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) (the app is a framework-dependent build, about 300 KB).
- Close MiBudsClient while BudsTray runs: only one app can hold the buds' control channel.

## Build

```powershell
.\publish.ps1
```

This writes `out\app\BudsTray.exe` (the tray app) and `out\cli\BudsTray.Cli.exe` (probe and capture decoder).
Run the tests with `dotnet test tests\BudsTray.Tests`.

## Use

- **Tray icon:** the lowest bud's battery. Hover for left, right and case.
- **Left-click:** the panel. "More ▸" opens touch controls (marked unconfirmed until a phone capture confirms the action list).
- **Right-click:** Game Mode, noise mode, Open panel, Start with Windows, Reconnect, Exit.
- Every change is read back from the buds. If they refuse it you see "Buds didn't accept that"; if they acknowledge it but
  the read-back still shows the old value you see "Buds didn't apply that".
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

## Credit and license

The wire protocol (RCSP frames, SAFER+ handshake, setting IDs and value formats) is ported from
[MiBudsClient](https://github.com/CesurPolat/MiBudsClient) by CesurPolat, which is GPL-3.0. This port is a derivative work:
if you share it, share it under GPL-3.0 with this credit. Model and firmware facts were cross-checked against public
listings in [MiBudsM8](https://github.com/BurgerZ/MiBudsM8); no code or images from it are used.
