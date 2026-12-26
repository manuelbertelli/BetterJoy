# Tasks: Home LED battery indicator

Status: implemented (Phases 1–7 green; Phase 8 hardware gate done on an official Pro Controller, USB + Bluetooth)

- **Issue**: #11 — https://github.com/manuelbertelli/BetterJoy/issues/11
- **Input**: `requirements.md` (spec) + `design.md` (plan)
- **Convention**: Spec Kit `tasks.md` — phases in dependency order, `[P]` marks
  parallelizable tasks, every task carries its file path.

> Spec Kit role: **tasks** (steps). Each phase is independently verifiable; the
> hardware gate is deliberately last so it cannot block the earlier phases.

## Sequencing

```
P1 setup ─► P2 domain+adapter ─► P3 config ─► P4 orchestration ─► P5 tests ─► P6 docs ─► P7 build ─► P8 hardware gate
                 (pure, no HW)                                                          (human gate)
```

Pure layers first (zero hardware risk, fully unit-tested) lock the design; the
only invasive change (orchestration) is gated by those tests; the hardware gate
is last because it is the slowest, human-gated step.

## Phase 1 — Setup

**Objective**: prove the tree is green before any change.

- [x] **T1.1** Create the feature branch off `develop` (branch
  `feature/11-home-led-battery-indicator`).
- [x] **T1.2** Run the build and the full `tests/BetterJoy.Tests` suite; confirm
  exit 0 (green baseline before any change).

**Acceptance**: green build + test on the new feature branch.

## Phase 2 — Foundational (pure domain + adapter)

**Objective**: implement the two hardware-free layers and their unit tests.

- [x] **T2.1** `[P]` Add `BetterJoy/Controller/HomeLightIndicator.cs` — the enum
  `HomeLightPattern`, record structs `HomeLightState`/`HomeLightSettings`, and
  `HomeLightIndicator.Compute` per `design.md` §Domain model/Policy.
- [x] **T2.2** `[P]` Add `BetterJoy/Hardware/SubCommand/HomeLightPayload.cs` —
  `IntensityToNibble(int)` and `Write(HomeLightState, Span<byte>)` with the four
  encoders and the timing constants per `design.md` §Wire protocol/Timings.
- [x] **T2.3** Add `tests/BetterJoy.Tests/HomeLightIndicatorTests.cs` — assert
  every row of the truth table.
- [x] **T2.4** Add `tests/BetterJoy.Tests/HomeLightPayloadTests.cs` — golden
  bytes for Off/Steady/BlinkSlow/BlinkFast/Breathe + `IntensityToNibble` mapping.

**Acceptance**: `dotnet test --filter "HomeLightIndicator|HomeLightPayload"` green.

## Phase 3 — Config

**Objective**: expose the two knobs through the existing config mechanism.

- [x] **T3.1** Edit `BetterJoy/Config/ControllerConfig.cs` — add
  `HomeLEDIntensity = 100` and `BatteryIndicatorEnabled = true`; copy in the copy
  ctor; parse + clamp (0–100) in `Update()`.
- [x] **T3.2** Edit `BetterJoy/App.config` — add both keys with comments, next to
  `HomeLEDOn`.
- [x] **T3.3** Extend `tests/BetterJoy.Tests/ControllerConfigTests.cs` (defaults +
  copy/clone + distinct) and `tests/BetterJoy.Tests/ConfigValidationTests.cs`
  (out-of-range/non-numeric → fallback 100 + clamp).

**Acceptance**: config tests green; both keys parse with values present or absent.

## Phase 4 — Orchestration

**Objective**: wire the pure layers into `Joycon` with the smallest change.

- [x] **T4.1** Edit `BetterJoy/Controller/Joycon.cs` — change
  `SetHomeLight(bool, bool)` → `SetHomeLight(HomeLightState, bool checkResponse = false)`;
  build the `HomeLightSettings` snapshot, `Compute`, `Write`, then
  `_transport.Subcommand(SetHomeLight, bytes)`.
- [x] **T4.2** Edit `Joycon.cs` `SendCommands` — add `HomeLightState? _lastHomeLightState`;
  recompute on each wake and apply only when it changed (replaces the
  `oldHomeLEDOn` check).
- [x] **T4.3** Edit `Joycon.cs` — release the send-thread wake signal from
  `BatteryChanged()` and `ChargingChanged()`.

**Acceptance**: compiles; with default config the Ready event still emits exactly
one steady-100% `0x38` (verified in Phase 7 log check).

## Phase 5 — Tests (full suite)

**Objective**: prove no regression.

- [x] **T5.1** Run the whole `tests/BetterJoy.Tests` project; confirm the existing
  characterization tests still pass.
- [x] **T5.2** For any failure: write the failing test first, then the fix (AGENTS.md).

**Acceptance**: full suite green.

## Phase 6 — Docs

**Objective**: single source of truth, feature visible.

- [x] **T6.1** Edit `README.md` — document `HomeLEDIntensity` and
  `BatteryIndicatorEnabled` and the LED behaviors; link this doc set.
- [x] **T6.2** After implementation, mark this doc set `Status: implemented`.

**Acceptance**: README + docs consistent; no duplicated facts.

## Phase 7 — Build & verify (release)

**Objective**: shipped artifact from committed code, green.

- [x] **T7.1** `pwsh -File scripts\bootstrap-build.ps1`.
- [x] **T7.2** `dotnet test ... -c Release`.
- [x] **T7.3** Log check: with `DebugType=comms`, confirm one `0x38` write per
  transition (no flood). Automated in `HomeLightOrchestrationTests`: the real
  `SendCommands` loop runs against the fake HID device with `DebugType=comms`
  and the captured log has one `Subcommand 38 sent` line per transition. The
  physical-controller log is part of Phase 8 (V9).

**Acceptance**: build + tests exit 0; log confirms event-driven writes.

## Phase 8 — Hardware validation gate (human) — done

**Objective**: validate on an official Pro Controller, USB + Bluetooth.

- [x] **T8.1** Run the matrix below on USB.
- [x] **T8.2** Run the matrix below on Bluetooth.
- [x] **T8.3** Record evidence (logs) and post the result as an issue #11 comment.

| # | Check | USB | BT |
|---|---|---|---|
| V1 | Default steady 100% | ☑ | ☑ |
| V2 | Off via `HomeLEDOn=false` | ☑ | ☑ |
| V3 | Off via `HomeLEDIntensity=0` | ☑ | ☑ |
| V4 | Brightness changes | ☑ | ☑ |
| V5 | Slow blink (Low) | ☑ | ☑ |
| V6 | Fast blink (Critical) | ☑ | ☑ |
| V7 | Breathe (Charging) | ☑ | ☑ |
| V8 | Indicator off → steady | ☑ | ☑ |
| V9 | No `0x38` flood in log | ☑ | ☑ |

**Acceptance**: V1–V9 checked on both transports, with evidence.

**Result (2026-12-23 → 2026-12-25, official Pro Controller)**: validated on USB
and Bluetooth — the four patterns, the `HomeLEDOn` / `BatteryIndicatorEnabled`
/ intensity changes, and the reconnect paths (soft reconnect, power-off →
reopen). `DebugType=comms` logs showed one `0x38` write per transition, no
flood. Untested hardware (Joy-Con, retro, third-party, gyro) is out of scope
for this feature.

## Build & test commands

```powershell
pwsh -File scripts\bootstrap-build.ps1
$dotnet = "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe"
& $dotnet test tests\BetterJoy.Tests\BetterJoy.Tests.csproj -c Release
& $dotnet publish BetterJoy\BetterJoy.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=false -o release-fd
```

## Definition of Done

- [x] Phases 1–7 green; Phase 8 matrix complete (USB + BT) with evidence.
- [x] `requirements.md` / `design.md` / `tasks.md` `Status: implemented`.
- [x] `README.md` updated; single source of truth maintained.
- [x] Commits implementing this feature reference `(#11)`.
- [x] Issue #11 `## Status` → `done` and closed.

## Status

implemented — Phases 1–7 green; Phase 8 hardware gate done on an official Pro
Controller (USB + Bluetooth, 2026-12-23 → 2026-12-25). Issue #11 closed; PR #15
merged into `develop` for 8.10.0.

Hardware finding (2026-12-23, Pro Controller, Bluetooth): lowering the intensity
showed a 100% flash for one mini cycle before settling at the configured
brightness. Cause: Steady kept mini cycle 1 at `0xF` while only the start
intensity carried `N`. Fixed (MC1 nibble = `N`), covered by
`Steady_Dim_DoesNotFlashFullBrightnessBeforeSettling`; re-tested and confirmed
by the user.

Hardware finding (2026-12-23, Pro Controller, USB charging): the breathe fade
showed a 3-level staircase (off → intermediate → full). Cause: the fade nibble
is the PWM step count, not a duration multiplier — `2` steps gives 3 levels.
Fixed by using the full 15-step ramp with a 100 ms base (1.5 s per fade, 400 ms
lit hold, 100 ms dark hold), covered by the golden Breathe bytes. Re-test then
showed only the fade-out: the controller re-applies the start intensity at the
start of every full cycle, so `start = N` jumped back to N. Fixed to `start = 0`
(the end of the fade-out); re-tested and confirmed by the user.

Hardware tuning (2026-12-23, Pro Controller, USB charging): the breath was made
more natural — segmented ease-in-out slopes with an asymmetric inhale/exhale.
Second tuning after user feedback ("the two directions look too similar; shorten
it"): 10 chained mini cycles, inhale 1.4 s + 0.1 s hold (stronger mid-slope),
exhale 2.4 s + 0.2 s hold (gentle tail) → ~4.1 s cycle (~15 breaths/min),
down from ~5.4 s. Golden bytes updated; re-test pending.

Hardware finding, corrected (2026-12-24, Pro Controller, USB): the earlier "Full
ends the breathe" reading was wrong. On USB the controller reports level "Full"
(`raw 0x09` = Full + charging) for the whole time it is host-powered, even while
it is actually still charging — the day-before brief USB plug (battery Medium,
`raw 0x07` → `0x09`) was still charging, not "done". The authoritative signal is
the charging bit (byte 2, bit 4), which the firmware clears only when the battery
is full (Linux hid-nintendo reads `battery_charging = bit 4`, `capacity = bits
5-7`). Fix: breathe on `charging` alone; drop the `battery != Full` guard. Re-test
pending (user reported steady-on-USB-plug while the battery was Low).

Hardware tuning (2026-12-23, Pro Controller, temporary blink hook): the fast
blink looked asymmetric and slow had too much dark time. Slow set to on 3 /
off 1 ticks (base `0xF`); fast base `0xC` with 1 / 1 ticks. Tried count nibble
`1` to remove the suspected extra cycle, but the ring then stayed solid on
(1 = one mini cycle on this firmware) → reverted to `2`. The nibble is the
mini-cycle count directly (the libnx "value + 1" note did not match this
firmware). User confirmed the behavior; then asked to make Critical faster:
fast base `0x8` with 1 / 1 ticks (~100 ms on / ~100 ms off, 200 ms cycle).
Then the slow blink was made more spaced with a much longer lit phase: on 8 /
off 2 ticks (base `0xF`) → ~1.5 s on / ~375 ms off (~1.9 s cycle).

Hardware finding (2026-12-25, Pro Controller, Bluetooth, battery Critical): the
fast blink with a 1-tick hold stayed solid at base `0x8` (100 ms) and base `0xC`
(150 ms) — the firmware does not render a 1-tick hold (the reference's
"x0=x1=x1" minimum). 2 ticks renders at any base; the shortest confirmed is
2/2 ticks at the minimum base `0x1` (~25 ms on / ~25 ms off, ~20 Hz strobe).
Chosen: 2/2 ticks at base `0x8` (~200 ms on / ~200 ms off). Golden bytes:
`28 F0 F0 02 02`. Confirmed by the user.

Hardware finding (2026-12-25, Pro Controller, reopen): closing the app with
`AutoPowerOff=true` sends the power-off subcommand and resets the controller; on
reopen the first Home LED mini-cycle command was dropped (steady instead of
blink) because the Ready event wrote a steady pattern and then the real pattern
back-to-back before the first battery report. Fix: `SendCommands` waits on the
`_batteryReported` event (set by `GetBatteryInfos`, bounded by a 1 s timeout)
before the first Home LED write, so the single `0x38` write is the real pattern.
Confirmed by the user, who also reported faster reconnects (BT/USB/reopen).

Hardware observation (2026-12-23, Pro Controller, USB → Bluetooth): after
unplugging the cable the ring kept running the last breathe pattern until the
Bluetooth reconnect delivered the not-charging state. Log check: last USB
write 18:33:35 (`3F 10 10 06 21 10 21`), cable unplugged 18:33:43 (two BT
connect attempts failed), BT write 18:33:47 (`0F 10 10 11`). No `0x38` command
was sent in between — the controller simply kept looping the last pattern.
Expected (E11), not a bug.
