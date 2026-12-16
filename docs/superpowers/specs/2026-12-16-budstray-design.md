# BudsTray: a lightweight Windows tray app for REDMI Buds 6 Pro

Date: 2026-12-16. Status: draft for approval. Working name "BudsTray" (builder's call, easy to change).

## Intent

The owner has REDMI Buds 6 Pro (China model o76cn, VID 0x2717, PID 0x509D, firmware 1.1.9.9) and uses them on a Windows 11 laptop. The existing option, MiBudsClient (github.com/CesurPolat/MiBudsClient, GPL-3.0, Python + Flet), is heavy (74 MB exe, ~19k lines). It also hides features the buds really have: its downloaded catalog has no entry for PID 509D, so it shows nothing model-specific, and Game Mode is hidden even on the global model.

The owner wants **their own app**: light, always available, and controlling **every feature the buds have**. Features the public projects don't document get reverse-engineered by the owner, who has an Android phone that can run Xiaomi's Earbuds app.

## Goals

1. **Tray app** that starts with Windows and shows battery (left, right, case) at a glance.
2. **Controls for every feature known today**, from MiBudsClient's source plus this session's probe:
   - Game Mode / low latency: config `0x002F`, values 00/01. **Verified on these buds**: read, write, read-back and restore all worked.
   - Noise control: off / ANC / transparency, with levels (`features/noise/` in MiBudsClient).
   - EQ presets: config `0x0007`. The catalog lists effects 0, 5, 6, 1 and 10 for this model: default, bass, treble, vocal, custom.
   - Touch controls: config `0x0002`. Per-side action for single tap, double tap, triple tap, long press and swipe.
    - **Allowed actions (designer's call):** the global o76 lists from the catalog, built into the app as fixed data, since the China model has no catalog entry:
      - single, double and triple tap: actions 8, 2, 3, 4, 5, 1
      - long press: 0, 6
      - swipe: 11, 8
    - **Unconfirmed:** each value the buds currently report (read back from 0x0002) is always offered, even if it's not on the list. The first phone capture must include changing every touch control, to confirm these lists for the China model. Until then, the "More" section labels touch controls "unconfirmed".
   - Spatial audio, head tracking and scene rendering (`features/spatial/`, configs 0x1D/0x1E/0x36 and related).
   - Two-device connection: config `0x0004`. Read on these buds: 01.
   - Ear (wear) detection: config `0x0006`. Read on these buds: 00 00. Its value format still has to be confirmed.
3. **No catalog.** On connect, the app reads each known setting. A setting the buds answer gets a control; one they reject or don't answer is hidden. The probe proved this approach works.
4. **Capture tool** that turns an Android Bluetooth log (btsnoop, from `adb bugreport`) into a readable list of the commands Xiaomi's app sent. The owner can then find the commands for the undocumented features and add them:
   - fit test (3003)
   - find my buds (5001)
   - auto-answer calls (3008)
   - personalized noise cancelling (3012)
   - adaptive sound (2008)
   - anything else the app shows
5. **Auto reconnect** when the buds come back (out of the case, or Windows reconnects them).

## Non-goals

- Other earbud models. The protocol code stays generic, but only this model is tested and supported.
- Firmware updates, account features, Xiaomi cloud, product images.
- Custom EQ curve editor (config 55). Possible later; presets only for now.
- Linux or macOS.

## Anti-goals (a failure even if it works)

- **Heavy:** a web view, Electron, Flutter, or a bundled runtime. Targets:
  - app files under 1 MB, which is why the app uses Winsock rather than WinRT (see "How it's built")
  - idle memory under ~35 MB
  - ~0% CPU when idle
- **Network calls of any kind:** no catalog downloads, telemetry or update checks.
- **Leaving the buds changed without the owner asking.** Every write comes from a click, and failures are shown, never silently retried into a different state.
- **Hiding a feature the buds support** because some list says so.

## Constraints

- Windows 11. The .NET 10 SDK and the WindowsDesktop runtime 8, 9 and 10 are installed, so a framework-dependent build is small and needs nothing installed.
- **Only one app can hold the buds' control channel.** MiBudsClient must be closed while BudsTray runs, and the app must say so clearly when the channel is busy.
- Protocol facts, confirmed on these buds in this session:
  - RFCOMM service UUID `0000fd2d-0000-1000-8000-00805f9b34fb`, found by SDP (Windows gave channel 24).
  - Frames: `FE DC BA <flags> <opcode> <len16 BE> <counter> <payload> EF`. Requests use flags `C4`, responses `04`, notifications have bit 7 set.
  - **Handshake:** SAFER+ challenge-response using opcodes 0x50/0x51 (MiBudsClient `infrastructure/bluetooth/auth/`). It must complete before any other command.
  - **Read a setting:** opcode `F3` with the setting ID. The reply carries records shaped `<len> <id16> <value>`.
  - **Write a setting:** opcode `F2` with `<len> <id16> <value>`. The reply carries the status byte and the echoed counter.
  - **Identity, battery and firmware:** opcode `02`, request `fe dc ba c4 02 00 05 <ctr> ff ff ff ff ef`. The identity reply is in the appendix ("Golden frames").
  - **Change notices:** the buds also push unsolicited notices (seen: `FE DC BA 87 F4 ...` after a write). These have to be parsed and must not be mistaken for replies.
- **Licensing:** a close C# port of MiBudsClient's protocol code is a derivative of GPL-3.0 code. For personal use that's fine. If the app is ever shared, publish it under GPL-3.0 with credit to MiBudsClient. MiBudsM8 has no license; use nothing from it except public facts such as PIDs and firmware versions.

## Approaches considered

| Approach | Trade-off | Decision |
|---|---|---|
| **C# .NET 10 WinForms tray app**, protocol reimplemented from MiBudsClient | Tiny build (runtime already installed), ~25–35 MB memory, native Bluetooth and tray. Costs a rewrite of ~1,500 lines of protocol logic, checked against golden frames from the probe. | **Chosen by the owner** |
| Python tray UI reusing MiBudsClient modules | Fastest start, protocol already works. But it needs Python or a 15–25 MB bundle, ~50 MB memory, and stays tied to MiBudsClient's code. | Rejected: not light enough |
| Rust native | Smallest of all. But Rust isn't installed, iteration is slower, and the gain over .NET is invisible in a tray app. | Rejected |

## What the owner sees

**Tray icon:** a small bud glyph with the lowest bud battery as a number. It's grey while disconnected. The tooltip shows `L 80% · R 75% · Case 40%` (or "Not connected" / "Channel busy: close MiBudsClient").

**Left-click** opens a compact panel above the tray, which closes when it loses focus:

```
 REDMI Buds 6 Pro            L 80%  R 75%  Case 40%
 ───────────────────────────────────────────────
 Noise      [ Off | Transparency | ANC ]
            level  ───●──────  (shown for ANC/transparency)
 Game Mode  [ ON ]
 EQ         [ Default ▾ ]
 Spatial    [ OFF ]   Head tracking [ OFF ]
 ───────────────────────────────────────────────
 More ▸  Touch controls · Two devices · Ear detection
```

"More" expands a second section in the same panel: a per-side action dropdown for each gesture, plus the two toggles. Only controls the buds answered for appear.

**Right-click menu:**
- Game Mode (checkbox)
- Noise ▸ Off / Transparency / ANC
- Open panel
- Start with Windows (checkbox)
- Reconnect
- Exit

**Errors** show as a one-line status in the panel ("Buds didn't accept that"), and the control returns to the state actually read back from the buds.

## How it's built (decided)

- **Language and UI:** C# on .NET 10, WinForms (`NotifyIcon` + a borderless `Form` panel). Framework-dependent single-file publish. No third-party UI libraries.
- **Bluetooth (designer's call, after review):** Winsock `AF_BTH` / `BTHPROTO_RFCOMM` via P/Invoke, target plain `net10.0-windows`. Connect with `SOCKADDR_BTH`, where `btAddr` is the buds' address, `serviceClassId` is the fd2d UUID and `port` is 0. With port 0, Windows does the SDP lookup itself, so no SDP code is needed.
  - **Finding the buds:** the paired-device address comes from `BluetoothFindFirstDevice` (bthprops.cpl) or the registry, matched by name "REDMI Buds 6 Pro". It can be overridden in settings.
  - **Why not WinRT:** it was the first idea, but the WinRT projection DLLs (`Microsoft.Windows.SDK.NET.dll` + `WinRT.Runtime.dll`, ~25 MB) would ship with a framework-dependent build and break the size goal. Use WinRT only if Winsock proves unworkable, and say so before switching.
- **Structure:** one solution, four projects:
  - `BudsTray.Core`: frame codec, stream parser, SAFER+ auth, connection/session, request/response matching by opcode + counter, notification dispatch, and one small class per feature (read, parse, write).
  - `BudsTray`: tray app (WinForms).
  - `BudsTray.Capture`: console tool. Input: a `bugreport-*.zip` or a raw `btsnoop_hci.log`. Output: a timestamped table of RFCOMM frames in both directions, with opcode, counter and decoded setting IDs and values, plus a `--diff` mode that shows only the settings that changed.
  - `BudsTray.Tests`: xUnit.
- **Adding a captured feature** should mean adding one small feature class (setting ID, value format, control type) and a test with the captured frames, without touching transport code.
- **Settings:** the last-used device address and "start with Windows" (HKCU Run key) in a tiny JSON file under `%APPDATA%\BudsTray`.

## Testing

- **Golden frames:** unit tests use the exact bytes from this session's probe:
  - identity reply
  - reads of 0x04 / 0x06 / 0x07 / 0x2F
  - the 0x2F write and its ack
  - the `87 F4` notice
- **Auth tests:** SAFER+ checked against MiBudsClient's own test vectors (`tests/` in the checkout).
- **Fake buds:** an in-memory simulator for connection-level tests: a reply to a read, a rejected read, no answer, a notice arriving between request and reply, and a dropped connection.
- **Real buds:** a manual checklist per release; each control is read, changed, read back and restored.

## Capture workflow (for the owner)

1. On the phone: Developer options → turn on "Enable Bluetooth HCI snoop log", then toggle Bluetooth off and on.
2. In Xiaomi's Earbuds app, change one feature at a time, with a few seconds' pause and a written note of the order.
3. Pull the log: `adb bugreport` (Android platform-tools, to be installed on the laptop), or the phone's own bug-report share.
4. Run `BudsTray.Capture <file> --diff` and match the setting changes to the notes.
5. Add the feature class and a test, then check it on the buds.

## Left to the builder

- Icon art and exact panel layout and colours. It should follow the Windows light/dark theme.
- How often battery refreshes: use notices when the buds send them, with a slow poll as a fallback (suggested: every 5 minutes, plus on panel open).
- Exact value formats for noise levels, spatial and ear detection: take them from MiBudsClient's protocol files and confirm on the buds.
- Retry and backoff details for reconnects.
- Whether the capture tool also handles the BLE/ATT path, if the phone app turns out to use BLE instead of RFCOMM. Check on the first capture.

## Reference files in the MiBudsClient checkout (D:\Downloads\MiBudsClient-main\MiBudsClient-main)

- **Frames and parsing:** `infrastructure/bluetooth/packets/` — `rcsp.py` (frames, parser, identity) and `config_transport.py` (record parsing, request matching)
- **Handshake:** `infrastructure/bluetooth/auth/` — `safer_plus.py`, `auth_session.py`, `auth_codec.py`
- **Connection setup on Windows:** `infrastructure/bluetooth/link/` — connection, discovery, `windows_discovery`
- **Features:** `features/` — `latency/`, `noise/`, `equalizer/`, `gestures/`, `spatial/`, `battery/stream.py`
- **Catalog entry for o76** (gesture action lists, ANC gears, EQ effects): `assets/device_catalog.json`, entry with pid `509e`
- **Probe:** `probe_low_latency.py`, a working minimal client that's useful as a spike reference

## Appendix: golden frames (captured from the owner's buds, 2026-12-16)

Captured after a successful SAFER+ handshake (opcodes 0x50/0x51). `->` is laptop to buds, `<-` is buds to laptop.

```
# identity (opcode 02): name "REDMI Buds 6 Pro", VID 2717, PID 509D, firmware 1.1.9.9
-> fe dc ba c4 02 00 05 31 ff ff ff ff ef
<- FE DC BA 04 02 00 3E 00 31 11 00 52 45 44 4D 49 20 42 75 64 73 20 36 20 50 72 6F 05 01 11 99 11 99 02 02 5A 05 03 27 17 50 9D 02 04 01 02 05 00 03 06 11 99 02 08 01 04 07 5A 5A FF 02 0D 01 02 0E 03 02 0F 01 EF

# read 0x0004 two-device connection -> 01
-> fe dc ba c4 f3 00 03 32 00 04 ef
<- FE DC BA 04 F3 00 06 00 32 03 00 04 01 EF
# read 0x0006 ear detection -> 00 00
-> fe dc ba c4 f3 00 03 33 00 06 ef
<- FE DC BA 04 F3 00 07 00 33 04 00 06 00 00 EF
# read 0x0007 EQ preset -> 00
-> fe dc ba c4 f3 00 03 34 00 07 ef
<- FE DC BA 04 F3 00 06 00 34 03 00 07 00 EF
# read 0x002F low latency -> 00 (off)
-> fe dc ba c4 f3 00 03 35 00 2f ef
<- FE DC BA 04 F3 00 06 00 35 03 00 2F 00 EF
# write 0x002F = 01, ack status 00
-> fe dc ba c4 f2 00 05 36 03 00 2f 01 ef
<- FE DC BA 04 F2 00 02 00 36 EF
# read back: an unsolicited notice arrives before the reply
-> fe dc ba c4 f3 00 03 37 00 2f ef
<- FE DC BA 87 F4 00 05 02 03 00 0C 00 EF
<- FE DC BA 04 F3 00 06 00 37 03 00 2F 01 EF
# restore 0x002F = 00
-> fe dc ba c4 f2 00 05 38 03 00 2f 00 ef
<- FE DC BA 04 F2 00 02 00 38 EF
```

SAFER+ test vectors: `tests/test_command_auth.py` in the MiBudsClient checkout (5 vectors). Battery notices: opcode 0x0E, see `features/battery/stream.py`.
