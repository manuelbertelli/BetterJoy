# ADR-007 — joycon-core: extract the controller protocol engine into a standalone project

Status: draft
- Date: 2026-12-21
- Applies to: `joycon-core` (new project) + BetterJoy (consumer)

## Context

The hexagonal refactor (ADR-001..006, shipped in 8.9.0) isolated the HID
boundary (`IControllerDevice`), the report decoder, the output mapper, the
transport protocol, and the lifecycle domain. What remains is `Joycon`
(≈3,100 lines), which still mixes ~10 orchestration concerns: attach/handshake,
the input pipeline, motion/AHRS, button remapping/keyboard-mouse simulation,
the read/send threads, power/watchdog, calibration, ViGEm glue, and rumble
encoding.

We want the reusable protocol "engine" to live in its own open-source project —
`joycon-core` — consumed by BetterJoy, so that:

- the engine is testable and publishable standalone (no Windows, no ViGEm, no
  hidapi, no WinForms dependency);
- other consumers (emulators, input tools) can reuse it;
- the golden-set fixtures and replay harness live with the engine they verify.

## Decision

### 1. `joycon-core` (new project, MIT)

A pure .NET library containing everything protocol/domain with no app or native
dependency:

- decoding (`ControllerReportDecoder`, `ControllerButton`, `ControllerType`);
- output mapping (`ControllerOutputMapper`, `ControllerMappingSnapshot`);
- lifecycle (`ControllerStateMachine`, `ControllerStatus`, `ControllerPairing`);
- transport (`ControllerTransport`, `IControllerDevice`);
- rumble encoding (the encode math currently nested inside `Joycon.RumbleQueue`);
- hardware data/subcommand/calibration (`Hardware/*`).

BetterJoy keeps the adapters (hidapi, ViGEm, WinForms) and consumes
`joycon-core` (a local project reference during extraction; a NuGet package once
published).

### 2. Decompose `Joycon`

`Joycon` becomes a thin facade (or disappears) by moving each concern to a
focused type:

| Concern | Current lines (`Joycon.cs`) | Target type |
|---|---|---|
| Attach/handshake/identity | 455-697, 813-858 | `ControllerAttacher` |
| Input pipeline | 1085-2201 | `InputPipeline` |
| Motion/AHRS | 1256-1290, 1642-1748, 2204-2315 | `MotionProcessor` |
| Remapping/simulation | 1292-1639, 1750-1760 | `InputRemapper` |
| Read/send threads | 1793-2028, 2317-2385 | `CommunicationLoop` |
| Power/watchdog | 877-924 | `ControllerPower` |
| Calibration | 2578-2870 | `CalibrationService` |
| Protocol subcommands | 699-874 | move into `ControllerTransport` |

### 3. Keep six lifecycle states (do not align with hid-nintendo)

`hid-nintendo` has four driver states (`INIT`, `READ`, `REMOVED`, `SUSPENDED`);
we have six (`NotAttached`, `AttachError`, `Errored`, `Dropped`, `Attached`,
`MotionDataOk`). We keep six because the userspace layer must distinguish the
failure modes the kernel folds together — the manager reacts differently to
each (`AttachError`/`Errored` → reconnect, `Dropped` → teardown). Three
cleanups follow:

- rename `MotionDataOk` → `Streaming` (it marks the first input report, not
  motion health);
- review `IsDeviceError` (today `Dropped` counts as "error");
- re-examine the `Attached` vs `Streaming` split (currently only gates rumble).

### 4. Test naming convention

Nested classes express the context (method under test → report mode); each test
method is a short snake_case sentence; `[Fact(DisplayName = "...")]` is optional
when the sentence alone is ambiguous.

```
ControllerReportDecoderTests.DecodeButtons.StandardFullReport
    Pro_controller_released_reports_no_buttons
```

## Consequences

- `Joycon` shrinks to a facade or disappears; each new type is unit-testable.
- `joycon-core` is independently reusable and the golden set (recorder + replay
  + fixtures) lives there.
- Cost: a stable public API (semver), two repos, and cross-repo coordination
  for protocol changes.
- Licensing: MIT, plus a hard clean-room rule — `joycon-core` reimplements the
  protocol *behavior* from the public references (dekuNukem, SwitchBrew), never
  copying GPL `hid-nintendo.c` code.

## Open questions (review 2026-12-26)

This document is still a draft. Before it is accepted, resolve these points.
Tracked in the epic [#31](https://github.com/manuelbertelli/BetterJoy/issues/31).
The repo-wide test naming convention is tracked separately in
[#30](https://github.com/manuelbertelli/BetterJoy/issues/30).

### Boundaries and concurrency — [#25](https://github.com/manuelbertelli/BetterJoy/issues/25)
- [ ] Who owns `ControllerTransport.Lock` after `Joycon` is split? Which target
      types hold the lock, and how do `CommunicationLoop`, `ControllerAttacher`,
      `CalibrationService` and `MotionProcessor` share device access?
- [ ] Which thread/task does each target type run on? The split must preserve the
      receive/send boundary and the ACK-vs-steady-state write rule documented in
      `docs/architecture/runtime-and-concurrency.md`.

### Public API and packaging — [#24](https://github.com/manuelbertelli/BetterJoy/issues/24)
- [ ] Decide the public namespace, package id and the public/internal split for
      `joycon-core`.
- [ ] Decide monorepo vs a separate repository, and how BetterJoy references the
      package during extraction vs release (local project reference -> pinned
      NuGet).
- [ ] Define the semver / breaking-change policy and how protocol changes
      propagate across the two repos.

### Sequencing and acceptance — [#25](https://github.com/manuelbertelli/BetterJoy/issues/25)
- [ ] Turn the three "out of scope" steps into concrete slices with a dependency
      order and a Definition of Done per slice.
- [ ] List the characterization tests that must stay green and the new tests each
      slice must add.

### Recorder and golden set — [#26](https://github.com/manuelbertelli/BetterJoy/issues/26)
- [ ] Design the `IControllerDevice` recorder and the replay harness: where they
      live, fixture format, live vs synthetic capture, and fixture provenance.

### Clean-room and licensing — [#28](https://github.com/manuelbertelli/BetterJoy/issues/28)
- [ ] Fix the exact reference set (dekuNukem, SwitchBrew, ...) and the process
      that proves clean-room reimplementation (commit trail, attribution, fixture
      provenance).

### Lifecycle state cleanups — [#29](https://github.com/manuelbertelli/BetterJoy/issues/29)
- [ ] Decide the `MotionDataOk` -> `Streaming` rename.
- [ ] Decide the `IsDeviceError` semantics (does `Dropped` count as an error?).
- [ ] Decide the `Attached` vs `Streaming` split (today it only gates rumble).

### Re-baseline — [#25](https://github.com/manuelbertelli/BetterJoy/issues/25)
- [ ] Re-measure the `Joycon` line count and re-verify the decomposition table's
      line ranges after the 8.10.0 Home LED work before relying on them.

## Out of scope (sequencing)

1. Finish the extraction inside this repo (threads, calibration, AHRS out of
   `Joycon`) while it is still one project.
2. Split into `joycon-core` and publish (NuGet).
3. Build the recorder at `IControllerDevice` and the golden set.

## Validation

- Characterization tests stay green through the extraction (verbatim moves).
- Hardware paths validated per the working agreement (official Pro Controller,
  USB and Bluetooth).
