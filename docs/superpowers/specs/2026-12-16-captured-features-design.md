# Captured features: design (short)

**What and why:** add the six features the phone capture of 2026-12-16 decoded, so BudsTray covers what Xiaomi's
own settings page does. Approved by the owner ("Add them") from this list: working Ear detection, Auto-answer,
Adaptive sound and Personalized noise cancelling switches, plus Find my buds and Fit test.

## Protocol (from the capture, phone → REDMI Buds 6 Pro, firmware 1.1.9.9)

| Feature | Write | Read / result | Notes |
|---|---|---|---|
| Ear detection | opcode `0x08`, payload `[02, 06, v]` (v: 00 on, 01 off) | opcode `0x09` with `FF FF FF FF` → TLV list `[len, type, value…]`, **type 0x0A** (00 on, 01 off) | Same command family as noise mode (`[02, 04, mode]`). Set as type 6 but reported as type 0x0A: type 6 never changes (seen on the real buds with a traffic log, 16 Dec). |
| Auto-answer calls | config `0x0003` = 01 on / 00 off | config read `0x0003` | Phone reads it on page open. |
| Adaptive sound | config `0x0029` = 01 on / 00 off | config read `0x0029` (unconfirmed) | Phone didn't read it on page open; shown only if the buds answer the read. |
| Personalized noise cancelling | config `0x003B` = 01 on / 00 off | config read `0x003B` | Likely; owner only opened that page. Labelled as such. |
| Find my buds | config `0x0009` = `[on, side]` (side 01 left, 02 right, 03 both; on 01 start, 00 stop) | notice `0x0009` echoes it | Matches owner's right → left → both exactly. |
| Fit test | config `0x0005` = 01 starts it | notices `0x0006` = `[left, right]`: 03 testing, 01 good; other values shown as "check the fit" | `0x0006` was mislabelled "ear detection" before; it is the fit result. |

## UI (calls I made)

- **Ear detection** tile becomes a real switch (it was read-only, reading the fit result by mistake).
- A new **"More settings"** card under Sound scene with three switch rows: Auto-answer calls, Adaptive sound,
  Personalized noise cancelling. Each row appears only when the buds answer its read: no catalog, same rule as the rest.
- A **"Find & fit"** card: Find my buds with Left / Right / Both buttons that turn into Stop while beeping, and a
  warning line ("Take them out of your ears first: they beep loudly"); Fit test with a Run button and a per-bud
  result ("Good seal" / "Check the fit" / "Testing…").
- To keep the main page within 840 DIP on the owner's 1080p screen at 125 %, the two new cards go on a second page
  reached from a "More settings ›" row (like Touch controls), not on the main page.
- Beeping stops automatically when the flyout closes or after 30 s, so the buds can't be left beeping.

## Rules kept

- Every write is from a user action and is read back where a read exists; Find my buds and Fit test have no stored
  value to read back, so the buds' acknowledgement is the confirmation.
- No new dependencies. Core keeps the same write-then-read-back pattern.

## Approaches considered

1. **Second page for the new controls (picked):** main page stays as designed and fits the screen.
2. Add everything to the main page: simplest, but the page would scroll on the owner's screen.
3. Put them in the tray's right-click menu: hides the fit-test result, which needs room to show.
