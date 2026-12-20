# ADR-006 — Hexagonal architecture, slice 4: controller lifecycle domain

Status: implemented (8.9.0, issue #5; slice 4 — state machine + pairing rules)
- Date: 2026-12-20
- Applies to: BetterJoy 8.9.0

## Context

`Joycon` still owns the controller **lifecycle** inline: the `Status` enum, the
`State` property and its `StateChanged` event, the `IsDeviceReady`/`IsDeviceError`
derived flags, and (in `JoyconManager`) the joy-con join/split rules. These are
pure domain concerns — they describe *what state a controller is in* and *which
pairs are joinable* — but they are entangled with the HID/ViGEm/WinForms
orchestration, so they cannot be reasoned about or tested in isolation.

## Decision

Slice 4 moves the lifecycle *rules* into the domain while keeping the *effects*
(attach/detach, ViGEm connect/disconnect, WinForms notifications) in the adapter.
The seam is drawn so the domain owns the state and the adapter owns the reactions.

### 1. `ControllerStateMachine` (domain)

- `ControllerStatus` — the `Status` enum moves out of `Joycon` to the domain
  (`NotAttached`, `AttachError`, `Errored`, `Dropped`, `Attached`, `MotionDataOk`).
- `ControllerStateMachine` owns the current status, exposes the derived
  `IsDeviceReady` / `IsDeviceError` flags, and provides `TryTransition(next)`
  (no-op + `false` when unchanged). It has **no event**: the adapter (`Joycon`)
  keeps the `StateChanged` event so the `sender` stays the `Joycon`, preserving
  the manager's teardown wiring unchanged.

`Joycon` keeps a `State` property whose getter reads `_state.Current` and whose
private setter fires `StateChanged` only when `TryTransition` returns `true`.

### 2. Join/split rules (domain)

The join eligibility predicate (the head of `JoyconManager.TryJoinJoycon`) and
the existing `CanEnableOutput` predicate move to the pure static
`ControllerPairing` (`CanJoin`, `CanEnableOutput`), so the pairing rules are
testable without a live controller.

## Consequences

- The state machine and its derived flags are unit-testable in isolation.
- `Joycon` no longer owns the status semantics, only the reaction to changes.
- No runtime behavior change: the transition guard and flags are moved verbatim,
  and the `StateChanged` sender remains the `Joycon`.

## Validation

- `ControllerStateMachineTests` lock the status ordering, the `IsDeviceReady` /
  `IsDeviceError` flags and the `TryTransition` no-op/change behavior.
- `ControllerPairingTests` lock the join-eligibility and output-enable rules.
- Full build + test suite stays green (refactor slice; no hardware claim).
