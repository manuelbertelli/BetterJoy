# Tasks: Home LED battery indicator

Status: accepted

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

- [ ] **T1.1** Create the feature branch off `develop`.
- [ ] **T1.2** Run the build and the full `tests/BetterJoy.Tests` suite; confirm
  exit 0 (green baseline before any change).

**Acceptance**: green build + test on the new feature branch.

## Phase 2 — Foundational (pure domain + adapter)

**Objective**: implement the two hardware-free layers and their unit tests.

- [ ] **T2.1** `[P]` Add `BetterJoy/Controller/HomeLightIndicator.cs` — the enum
  `HomeLightPattern`, record structs `HomeLightState`/`HomeLightSettings`, and
  `HomeLightIndicator.Compute` per `design.md` §Domain model/Policy.
- [ ] **T2.2** `[P]` Add `BetterJoy/Hardware/SubCommand/HomeLightPayload.cs` —
  `IntensityToNibble(int)` and `Write(HomeLightState, Span<byte>)` with the four
  encoders and the timing constants per `design.md` §Wire protocol/Timings.
- [ ] **T2.3** Add `tests/BetterJoy.Tests/HomeLightIndicatorTests.cs` — assert
  every row of the truth table.
- [ ] **T2.4** Add `tests/BetterJoy.Tests/HomeLightPayloadTests.cs` — golden
  bytes for Off/Steady/BlinkSlow/BlinkFast/Breathe + `IntensityToNibble` mapping.

**Acceptance**: `dotnet test --filter "HomeLightIndicator|HomeLightPayload"` green.

## Phase 3 — Config

**Objective**: expose the two knobs through the existing config mechanism.

- [ ] **T3.1** Edit `BetterJoy/Config/ControllerConfig.cs` — add
  `HomeLEDIntensity = 100` and `BatteryIndicatorEnabled = true`; copy in the copy
  ctor; parse + clamp (0–100) in `Update()`.
- [ ] **T3.2** Edit `BetterJoy/App.config` — add both keys with comments, next to
  `HomeLEDOn`.
- [ ] **T3.3** Extend `tests/BetterJoy.Tests/ControllerConfigTests.cs` (defaults +
  copy/clone + distinct) and `tests/BetterJoy.Tests/ConfigValidationTests.cs`
  (out-of-range/non-numeric → fallback 100 + clamp).

**Acceptance**: config tests green; both keys parse with values present or absent.

## Phase 4 — Orchestration

**Objective**: wire the pure layers into `Joycon` with the smallest change.

- [ ] **T4.1** Edit `BetterJoy/Controller/Joycon.cs` — change
  `SetHomeLight(bool, bool)` → `SetHomeLight(HomeLightState, bool checkResponse = false)`;
  build the `HomeLightSettings` snapshot, `Compute`, `Write`, then
  `_transport.Subcommand(SetHomeLight, bytes)`.
- [ ] **T4.2** Edit `Joycon.cs` `SendCommands` — add `HomeLightState? _lastHomeLightState`;
  recompute on each wake and apply only when it changed (replaces the
  `oldHomeLEDOn` check).
- [ ] **T4.3** Edit `Joycon.cs` — release the send-thread wake signal from
  `BatteryChanged()` and `ChargingChanged()`.

**Acceptance**: compiles; with default config the Ready event still emits exactly
one steady-100% `0x38` (verified in Phase 7 log check).

## Phase 5 — Tests (full suite)

**Objective**: prove no regression.

- [ ] **T5.1** Run the whole `tests/BetterJoy.Tests` project; confirm the existing
  characterization tests still pass.
- [ ] **T5.2** For any failure: write the failing test first, then the fix (AGENTS.md).

**Acceptance**: full suite green.

## Phase 6 — Docs

**Objective**: single source of truth, feature visible.

- [ ] **T6.1** Edit `README.md` — document `HomeLEDIntensity` and
  `BatteryIndicatorEnabled` and the LED behaviors; link this doc set.
- [ ] **T6.2** After implementation, mark this doc set `Status: implemented`.

**Acceptance**: README + docs consistent; no duplicated facts.

## Phase 7 — Build & verify (release)

**Objective**: shipped artifact from committed code, green.

- [ ] **T7.1** `pwsh -File scripts\bootstrap-build.ps1`.
- [ ] **T7.2** `dotnet test ... -c Release`.
- [ ] **T7.3** Log check: with `DebugType=comms`, confirm one `0x38` write per
  transition (no flood).

**Acceptance**: build + tests exit 0; log confirms event-driven writes.

## Phase 8 — Hardware validation gate (human)

**Objective**: validate on an official Pro Controller, USB + Bluetooth. This is a
human gate (`blocked` / `needs-hardware-validation`) until done.

- [ ] **T8.1** Run the matrix below on USB.
- [ ] **T8.2** Run the matrix below on Bluetooth.
- [ ] **T8.3** Record evidence (logs) and post the result as an issue #11 comment.

| # | Check | USB | BT |
|---|---|---|---|
| V1 | Default steady 100% | ☐ | ☐ |
| V2 | Off via `HomeLEDOn=false` | ☐ | ☐ |
| V3 | Off via `HomeLEDIntensity=0` | ☐ | ☐ |
| V4 | Brightness changes | ☐ | ☐ |
| V5 | Slow blink (Low) | ☐ | ☐ |
| V6 | Fast blink (Critical) | ☐ | ☐ |
| V7 | Breathe (Charging) | ☐ | ☐ |
| V8 | Indicator off → steady | ☐ | ☐ |
| V9 | No `0x38` flood in log | ☐ | ☐ |

**Acceptance**: V1–V9 checked on both transports, with evidence.

## Build & test commands

```powershell
pwsh -File scripts\bootstrap-build.ps1
$dotnet = "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe"
& $dotnet test tests\BetterJoy.Tests\BetterJoy.Tests.csproj -c Release
& $dotnet publish BetterJoy\BetterJoy.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=false -o release-fd
```

## Definition of Done

- [ ] Phases 1–7 green; Phase 8 matrix complete (USB + BT) with evidence.
- [ ] `requirements.md` / `design.md` / `tasks.md` `Status: implemented`.
- [ ] `README.md` updated; single source of truth maintained.
- [ ] Commits implementing this feature reference `(#11)`.
- [ ] Issue #11 `## Status` → `done` and closed.

## Status

pending
