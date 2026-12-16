BudsTray {VERSION}
==================

A small Windows tray app for REDMI Buds 6 Pro: battery, noise control, game mode,
spatial audio, EQ, touch controls, ear detection, find my buds and fit test.

Start
-----
1. Pair and connect the buds in Windows Bluetooth settings.
2. Run BudsTray.exe. It sits in the tray (click ^ by the clock if you don't see it).
3. Click the icon to open the panel. Right-click for the menu, including
   "Start with Windows".

Notes
-----
- Close MiBudsClient or any other buds app first: only one app at a time can
  control the buds.
- Windows may warn that the app is from an unknown publisher, because it isn't
  signed. Choose "More info" then "Run anyway".
- The "-small" download needs the .NET 10 Desktop Runtime:
  https://dotnet.microsoft.com/download/dotnet/10.0
- Settings are kept in %APPDATA%\BudsTray. Nothing is sent over the internet.

License
-------
GPL-3.0, see LICENSE. The wire protocol is ported from MiBudsClient by CesurPolat
(https://github.com/CesurPolat/MiBudsClient). Not affiliated with Xiaomi.
