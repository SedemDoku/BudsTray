# BudsTray WPF UI Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Replace the WinForms panel and number tray icon with the approved Figma design: a WPF Windows 11 flyout, touch page, not-connected state, error toast and battery tray icons.

**Architecture:** `BudsTray` becomes a WPF app (`UseWPF` + `UseWindowsForms` for `NotifyIcon`). A pure view-model layer (`FlyoutViewModel` and small item VMs, no WPF types) maps `BudsController.State/Status` to display values and runs commands; XAML views bind to it. Theme tokens live in two resource dictionaries (Dark/Light) swapped on Windows theme change; icons and the bud drawing are XAML geometries exported from Figma.

**Tech Stack:** C# / .NET 10 `net10.0-windows`, WPF (Fluent `ThemeMode`), WinForms `NotifyIcon`, xUnit.

**Spec:** `docs/superpowers/specs/2026-12-16-budstray-ui-design.md` (Figma: uJ9hu0SPaWxCGFVy75dUUo)

## Global Constraints

- No NuGet packages in `src/` (tests keep xUnit).
- `BudsTray.Core` unchanged except additive read-only helpers if a task needs one.
- No Xiaomi images/branding; bud drawing and icons are the Figma vectors.
- Every write goes through `BudsController` and the UI shows the read-back state, never the optimistic value, once the command returns.
- Colour tokens (dark / light): bg/flyout #202020/#F3F3F3, bg/card #2B2B2B/#FFFFFF, bg/card-hover #323232/#F9F9F9, bg/control #3A3A3A/#E9E9E9, stroke/card #383838/#E5E5E5, text/primary #FFFFFF/#1B1B1B, text/secondary #C8C8C8/#5C5C5C, text/tertiary #8C8C8C/#8A8A8A, accent (system accent light-2 / dark-1, fallback #4CC2FF/#005FB8), accent/on #000000/#FFFFFF, status/good #6CCB5F/#0F7B0F, status/low #FCE100/#9D5D00, status/critical #FF99A4/#C42B1C, status/error-bg #442726/#FDE7E9, bud/body #2E3440/#D9DCE3, bud/shade #1C2028/#B9BDC7, bud/highlight #5A6272/#F4F5F8.
- Battery thresholds: good ≥ 40, low 20–39, critical < 20, unknown → grey "--".

## Review Focus

1. Settings arriving after the flyout opened (notice mid-view): rows/tiles appear without the flyout jumping or closing an open dropdown.
2. A command that fails while the user already changed another control: toast names the right setting; both controls show read-back values.
3. Disconnect while on the touch page: page returns to the not-connected view, no crash on stale gesture rows.
4. Theme switch (dark↔light) while the flyout is open: colours update live.
5. Very short screens (≤ 768 px work area): flyout fits and scrolls.

---

### Task 1: WPF host and theme

**Files:** Modify `src/BudsTray/BudsTray.csproj`, `Program.cs`, `TrayApp.cs`; Create `src/BudsTray/App.xaml(.cs)`, `Themes/Dark.xaml`, `Themes/Light.xaml`, `Themes/ThemeManager.cs`; Delete `PanelForm.cs`, `tests/.../PanelFormTests.cs`; Modify tests csproj (`UseWPF`).

**Interfaces:** Produces `ThemeManager.Apply(bool dark)` (swaps the token dictionary in `Application.Current.Resources.MergedDictionaries`, sets `ThemeMode`), brush keys named after tokens (`BgFlyout`, `BgCard`, `BgCardHover`, `BgControl`, `StrokeCard`, `TextPrimary`, `TextSecondary`, `TextTertiary`, `Accent`, `AccentOn`, `StatusGood`, `StatusLow`, `StatusCritical`, `StatusErrorBg`, `BudBody`, `BudShade`, `BudHighlight`).

- [ ] Test `ThemeManager_SwapsTokens`: on STA with a fresh `Application`, `Apply(true)` → `Resources["BgFlyout"]` is #202020; `Apply(false)` → #F3F3F3. Run, see it fail (no type).
- [ ] Implement; `Program.Main` keeps the single-instance mutex and runs `new App()` whose startup creates `TrayApp` (no longer an `ApplicationContext`; owns `NotifyIcon`, controller, menu). Exit calls `Application.Shutdown`.
- [ ] Suite green; app launches and shows the tray icon. Commit "WPF host and theme tokens".

### Task 2: Flyout view model

**Files:** Create `src/BudsTray/ViewModels/{Observable.cs, FlyoutViewModel.cs, TileViewModel.cs, BatteryViewModel.cs, GestureRowViewModel.cs}`; Test `tests/BudsTray.Tests/FlyoutViewModelTests.cs`. Keep `PanelRows`/`TrayText` as the pure helpers it reuses.

**Interfaces:**
- `FlyoutViewModel(BudsController controller, Action<Action> post)`; `Refresh()` re-reads state; properties: `Name`, `StatusText`, `IsConnected`, `IsBusyChannel`, `Firmware`, `Left/Case/Right : BatteryViewModel` (`Text` "90"/"--", `Fraction` 0..1, `Level` enum Good/Low/Critical/Unknown, `Charging`), `HasNoise`, `NoiseMode` (byte?), `HasLevel`, `LevelMax`, `LevelIndex`, `LevelText`, `ShowAdaptive`, `AdaptiveOn`, `Tiles : IReadOnlyList<TileViewModel>` (Label, Status, IsOn, IsEnabled, Icon key), `HasEq`, `EqChoices`, `EqSelected`, `HasScene`, `SceneChoices`, `SceneSelected`, `HasTouch`, `TouchSide` (Side), `GestureRows`, `Toast` (string? title, string? detail), `Page` (Main/Touch).
- Commands (async methods the view calls): `SetNoiseModeAsync(byte)`, `CommitLevelAsync(int index)`, `ToggleTileAsync(TileViewModel)`, `SetAdaptiveAsync(bool)`, `SetEqAsync(Choice)`, `SetSceneAsync(Choice)`, `SetGestureAsync(GestureRowViewModel, Choice)`, `SetHeadTrackingAsync(bool)`, `ReconnectAsync()`.

- [ ] Tests (FakeBuds with the PanelFormTests settings, plus a not-connected controller):
  - `Maps_AllSettings`: Name "REDMI Buds 6 Pro"-style from fake, Left.Text "90", Case.Text "--" & Level Unknown, NoiseMode 1, LevelText "Level 8", ShowAdaptive true, tiles = [Game mode On "Low latency", Spatial audio On "On · head tracking", Two devices Off "Off", Ear detection IsEnabled false "Not confirmed"], EqSelected "Bass boost", SceneSelected "Music", HasTouch true.
  - `Battery_Thresholds`: 40→Good, 39→Low, 20→Low, 19→Critical.
  - `Transparency_LevelText_IsName`: noise [2,1] → LevelText "Voice", LevelMax 2.
  - `ToggleGameMode_WritesAndReadsBack`: fake sees F2 write 0x2F=00; tile shows Off after.
  - `RejectedCommand_ShowsToast`: fake rejects 0x2F → Toast title "Game mode didn't change", detail "The buds refused it. Your setting is unchanged."; tile still On.
  - `EarDetectionTile_DoesNothing`: toggling sends no frame.
  - `NotConnected_ShowsStatus`: IsConnected false, StatusText "Not connected", Tiles empty.
  - `Disconnect_OnTouchPage_ReturnsToMain`.
- [ ] Run, fail; implement; green. Commit "Flyout view model".

### Task 3: Battery tray icon

**Files:** Rewrite `src/BudsTray/TrayIconRenderer.cs`; Test `TrayIconRendererTests.cs`.

**Interfaces:** `Icon Render(TrayGlyph glyph, bool darkTaskbar, int sizePx)`; `record TrayGlyph(int? Percent, bool Charging, bool Connected)`; `static Color FillColor(int percent)` (dark-taskbar status colours).

- [ ] Tests: `Render_16And32_HasRequestedSize`; `FillColor_Thresholds` (90 good #6CCB5F, 30 #FCE100, 10 #FF99A4); `NotConnected_HasNoFill` (no pixel of a status colour); `Charging_DrawsBolt` (centre pixel differs from no-charge render).
- [ ] Implement with GDI+: rounded outline (stroke white/black), nub, inner fill width ∝ percent, bolt polygon when charging. Green. Commit "Battery tray icon".

### Task 4: Vector assets

**Files:** Create `src/BudsTray/Themes/Icons.xaml` (19 `Geometry` resources `Icon.NoiseOff` … `Icon.Bluetooth`, path data from Figma), `src/BudsTray/Views/BudsIllustration.xaml` (UserControl, Canvas 320×160 in a Viewbox, fills bound to `BudBody/BudShade/BudHighlight`).

- [ ] Test `Icons_AllParse`: load dictionary on STA, every `Icon.*` key is a non-empty `Geometry`. Fail, implement, green. Commit "Icons and bud illustration".

### Task 5: Flyout window

**Files:** Create `src/BudsTray/Views/FlyoutWindow.xaml(.cs)`, `Views/Controls.xaml` (styles: Card, QuickTile ToggleButton, NoiseSegment RadioButton, SettingRow, BatteryRing control, Toast), `Views/BatteryRing.cs` (arc drawing); Modify `TrayApp.cs` to open/close it.

**Interfaces:** `FlyoutWindow(FlyoutViewModel vm)`; `ShowNearTray(System.Drawing.Point cursor)`; `long HiddenAt`.

- [ ] Test `Flyout_RendersMain` (STA): connected fake → window content contains texts "Noise control", "Game mode", "Equalizer", "Touch controls", "Firmware"; `RenderTargetBitmap` PNG saved to the workspace for an eye check against Figma.
- [ ] Test `Flyout_RendersNotConnected`: texts "Take your buds out of the case", "Try now".
- [ ] Test `Flyout_TouchPage`: after `vm.Page = Touch`, 5 gesture rows and "Left bud"/"Right bud".
- [ ] Implement: borderless, `ShowInTaskbar=false`, `Topmost`, DWM rounded corners (`DWMWA_WINDOW_CORNER_PREFERENCE=2`), deactivate → hide, positioned above the tray clamped to the work area, `MaxHeight` = work area − 16 with ScrollViewer; toast slides up 200 ms and hides after 4 s; page switch slides 150 ms.
- [ ] Green; render PNGs (dark + light) and compare to Figma by eye. Commit "Flyout window".

### Task 6: Publish, measure, real buds

- [ ] `publish.ps1` still works (app size reported; no 1 MB check).
- [ ] Launch against the real buds: every control writes and reads back; the owner restores any setting changed for the check.
- [ ] Idle measurement: 2 min warm-up then 10 min connected — working set, private bytes, CPU seconds; ledger the numbers (Ruling #6 of the previous plan).
- [ ] README: replace the panel description and screenshot. Commit "Publish and docs for the WPF UI".
