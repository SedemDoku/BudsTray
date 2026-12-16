# BudsTray UI redesign — design

Status: approved by the owner on 2026-12-16 ("Looks good, build it") from the Figma file
https://www.figma.com/design/uJ9hu0SPaWxCGFVy75dUUo (screens page; overview in `docs/design/budstray-ui-v1.png`).

## Intent

BudsTray works but its panel is plain WinForms checkboxes and dropdowns on a dark box, and the tray
icon is a bare number. The owner lifted the 1 MB size limit and asked for a properly designed UI:
something that looks like it belongs on Windows 11 and is nicer to use than MiBudsClient.

Goals
- The flyout, touch page, not-connected state, error message and tray icons look like the Figma screens.
- Follows the Windows light/dark app theme and the Windows accent colour, live.
- Every control still writes through `BudsController` and shows the value the buds read back.

Non-goals
- No change to the protocol, session or controller (`BudsTray.Core`) beyond what the UI needs to read.
- No new features: settings are the same nine the app already handles.

Anti-goals
- No Xiaomi images, logos or branding. The bud drawing is our own vector art.
- No network, no catalog, no third-party UI packages.

## Approaches

1. **WPF with .NET 10's built-in Fluent theme (picked).** Rounded corners, real toggle switches,
   sliders and dropdowns that match Windows 11; vector icons and the bud drawing as XAML paths;
   light/dark resource swap. No packages. Costs: the app grows from ~0.3 MB to a few MB and idle
   memory rises (WPF loads more of the runtime) — the owner dropped the size limit.
2. Custom-drawn WinForms. Stays tiny, but every control (segments, switches, rings, tiles, popups)
   would be hand-painted, with poor DPI and accessibility. Rejected: a lot of code for a worse result.
3. WinUI 3 / Windows App SDK. Native Fluent, but needs the Windows App Runtime installed or bundled
   (~50+ MB), and tray support is just as manual. Rejected: heavy for a tray utility.

## Design (as approved in Figma)

Flyout, 368 px wide, 16 px padding, 12 px gaps, 8 px card radius, Segoe UI Variable (Figma used Inter):

1. **Header** — buds name (15 semibold), status dot + text (Connected / Connecting… / Not connected /
   Channel busy), a "…" button with the menu (Start with Windows, Reconnect, Exit).
2. **Hero card** — the buds-and-case drawing (240×120) and three battery rings: Left, Case, Right.
   Ring colour: good ≥ 40 %, low 20–39 %, critical < 20 %, grey when unknown ("--"). A charging part
   shows a small bolt.
3. **Noise control card** — three-way segmented control (Off / Transparency / Noise cancelling, with
   icons); a "Strength" slider under it when the mode has levels; an "Adaptive noise cancelling"
   switch with a sub-line, shown only in noise cancelling mode and only if the buds answered it.
4. **Quick tiles 2×2** — Game mode, Spatial audio, Two devices, Ear detection. A tile is accent-filled
   when on, shows a status line under its name, and is hidden if the buds didn't answer that setting.
5. **Setting rows** — Equalizer (dropdown), Sound scene (dropdown, includes "Off"), Touch controls ›
   (opens the touch page).
6. **Footer** — "Firmware x.y.z.w" and a Reconnect link.

Touch controls page (same flyout): back arrow + title, Left bud / Right bud selector, one row per
gesture the buds reported, each with a dropdown of allowed actions plus whatever the buds report now,
and a note that each change is read back.

Not connected: the drawing dimmed, "Take your buds out of the case", a two-line explanation and a
"Try now" button (reconnect). Channel busy uses the same layout with "Another app is using your buds".

Error message: a red card that slides up above the footer — "<Setting> didn't change" / "The buds
refused it. Your setting is unchanged." (or "…didn't confirm it" for an unconfirmed write) — and
fades after 4 s.

Tray icon: a battery outline with a fill for the lowest bud level, green/yellow/red by the same
thresholds, a bolt when charging, an empty grey outline when not connected; white or black outline to
match the taskbar theme. Tooltip text stays as it is.

## Calls made (the owner can overrule)

- **Ear detection tile is read-only.** The app reads its value (raw `00 00` on these buds) but its
  write format is unknown, so the tile shows "Not confirmed" and does nothing when clicked, until a
  phone capture confirms the format.
- **Strength label** is "Level N" (1–20) for noise cancelling and the name (Standard / Voice /
  Ambient) for transparency. The "Deep · 7" in Figma was placeholder text with no source in the buds'
  data.
- **Spatial audio tile** toggles spatial audio; head tracking moves to the tile's status line
  ("On · head tracking") and is changed from a small menu on the tile's right-click, because the
  Figma tile has no second control.
- **No acrylic/mica backdrop.** The flyout uses the solid `bg/flyout` colour with Windows 11 rounded
  corners and shadow; a translucent backdrop needs a custom window chrome that can misbehave on
  some drivers. Easy to add later.
- **Height**: about 880 px with every setting present; on screens shorter than that the content
  scrolls inside the flyout.
- **Tray host**: WPF has no tray icon, so the WinForms `NotifyIcon` stays and the app runs a WPF
  `Application`.
- **Idle memory**: WPF will raise idle memory (expect roughly 60–90 MB working set, not ~35 MB).
  Measured again after the build.

## Left to the builder

XAML structure, view-model shape, how theme dictionaries are swapped, animation timings (keep them
short: 150–250 ms ease-out), keyboard focus order (header → noise → tiles → rows → footer).
