# Release notes — BetterJoy 8.7.1

Status: draft — code and unit tests complete (49/49); full hardware gate
validated (USB↔BT, cold BT, fallback, rumble, gyro/calibration); ready to tag
v8.7.1 and publish.

This is the pre-release record for 8.7.1. It is not tagged/published until the
official Pro Controller gate (USB and Bluetooth) is signed off.

## Transport polish

- **Identify-first (T1, task 010):** `Joycon.Attach()` is split into
  `Identify()` (USB handshake + MAC) and `FinishAttach()` (report mode ACK,
  calibration, LED, features). The manager resolves/registers the
  `ControllerSession` and its `PadId` between the two, so the secondary
  transport no longer logs or lights a transient wrong slot. The Bluetooth
  serial identity now rejects short/invalid serials.
  Unit tests: `JoyconManagerIdentityTests` (red → green). Hardware USB↔BT swap:
  **pending** (task 032 gate).
- **SetReportMode ACK + bounded first-report wait (task 011, issue #8):**
  `FinishAttach()` waits for the native `SetReportMode(StandardFull)` ACK, then
  waits (bounded) for the first `StandardFull` report before SPI calibration. On
  the USB→BT fallback the just-re-opened BT handle is stale until the controller
  re-enumerates — `Write` fails with "Device not connected" forever on that
  handle — so `FinishAttach` fails fast on a missing ACK and the manager's
  reconnect retry re-opens with a fresh handle. `TransportReadyTests` cover the
  report-readiness state machine. Hardware validated: cold BT and the USB→BT
  fallback both reach `Ready` cleanly (no `ReadSPI error`, no timeout loop).

## Hardening from the 8.6.1 adversarial review (P1 subset)

All findings below were reproduced by a failing test before the fix, except
where noted.

| Finding | Reproduced? | 8.7.1 fix / evidence |
|---|---|---|
| P1-1 `MacAddress` (`InlineArray`) as dictionary key | Yes — `NotSupportedException` in `MacAddressTests.Dictionary_UsesMacAddressAsKey_WithoutThrowing` | `IEquatable<MacAddress>` + `Equals`/`GetHashCode`/`==`/`!=` over the 6 bytes; layout unchanged |
| P1-2 `throw;` in thread/task entry points | Yes — `ThreadBoundaryTests.SafeRun_ThrowingAction_DoesNotRethrow` | Reusable `ThreadBoundary.SafeRun`/`SafeRunAsync`: logs + drops at the UdpServer, Joycon receive/send and manager notification boundaries; installs no process-killing rethrow |
| P1-3 notification handler kills loop / `Stop` skips cleanup | Yes — `ThreadBoundaryTests.NotificationLoop_ThrowingHandler_ContinuesToNext` | Per-item `NotificationLoop.ProcessAsync` via `SafeRun`; `JoyconManager.Stop` cleanup in `try/finally` (detach + pads + HIDApi exit even after a handler error) |
| P1-4 malformed DSU ListPorts datagram kills receive loop | Yes — `UdpServerPacketTests.ProcessIncoming_ShortListPortsPacket_ReturnsNull_NotThrow` (20 and 23 bytes, CRC-valid) | Bounds-check before reading the 4-byte count / PadData payload; per-datagram try/catch in `RunReceive` |
| P1-5 UdpServer startup race (`Running` set after `Task.Run`) | Not deterministic in unit (per `tasks/8.7.1/README.md`); covered by loopback round-trip `UdpServerFunctionalTests.Start_ThenVersionRequest_GetsResponse` | `Running = true` before scheduling receive/send tasks; task wrappers log+drop |
| P1-6 Madgwick `norm == 0` | Already fixed before 8.7.1 | `if (norm == 0f) return;` present; no change |
| P1-7 zeroed/corrupt stick calibration → division by zero/NaN | Yes — `StickLimitsCalibrationTests.FromBytes_ZeroedBytes_DoesNotProduceNaN` | Validate positive travel offsets + centre keeps both ends inside the ADC span; invalid → neutral default (2048), never zero divisors/NaN |
| P1-8 Reassign `int.Parse` on non-numeric value | Yes — `ReassignParseTests.Parse_UnknownValue_ReturnsDefault` | Pure `Reassign.ParseDisplayName`: `int.TryParse` + default `null` (empty text) |
| P1-9 calibration timers survive cancellation | Deferred | Decision: 8.8.0 (Forms seam; see `tasks/8.7.1/README.md`) |
| P1-10 invalid config values persist/crash | Yes — invalid IP (`TargetInvocationException`), overflow (`OverflowException`), bad enum; `ConfigValidationTests` | `TryParse` for enum/IP/convertibles, unwrap/guard reflective Parse, parse arrays into a copy and only commit on success; fallback to previous/default |
| P1-11 ApplyConfig overlap | Resolved in 8.7.0 | Single-flight `Program.ApplyConfig` (release notes 8.7.0) |
| P1-12 rumble wake semaphore double `Release` | Yes — `RumbleSignalTests.RumbleSignal_DoubleRelease_DoesNotThrow` | `RumbleSignal` catches `SemaphoreFullException`; `Joycon.SetRumble` always signals |
| P1-13 ApplyConfig re-enables joined right Joy-Con output | Yes — `OutputEnablePredicateTests.CanEnableOutput_JoinedRight_ReturnsFalse` | Pure predicate `Joycon.CanEnableOutput` = `!IsJoined || IsLeft`; used by `ConnectViGEm`, ApplyConfig enable paths and the manager connect path |

P2/P3 findings remain in the 8.8.0 hardening batch (unless noted elsewhere).

## Upstream sync (task 030)

`git fetch --all --prune` on 2026-12-20; divergence checked against `8.7.0`:

- `d3xmachina/master`: `941729f` (reconnect on no data) — already ported
  functionally in 8.7.0 as `f8e70b7`; no new action.
- `s5bug/master`: `be4af07` (merge of d3xMachina/master) + `fdff16c`
  (minus→Share). `fdff16c` is a feature → **deferred to 8.8.0**.
- `upstream/master`: `b671563` (null rumble when enableRumble=false) —
  **N/A / already null-safe**: our
  `OutputControllerXbox360.FeedbackReceivedRcv` uses `FeedbackReceived?.Invoke(e)`.
  `8890b05` (N64 support) and `461f5f8` (StickScalingFactor) → **deferred to
  8.8.0**, to evaluate against ADR-003.
- `origin/master`: no commits outside 8.7.0.

No upstream crash fix was left unassessed.

## Build and tests (evidence)

- Original 8.7.1 baseline before changes: 30/30 passed. Red run of the new
  tests before implementation: 15 failures (expected). Final for that batch:
  46/46 passed, 0 failed, build 0 errors.
- Final (after issue #8): `dotnet build BetterJoy\BetterJoy.csproj -c Release
  -p:NuGetAudit=false --no-restore` → 0 warnings, 0 errors; `dotnet test
  tests\BetterJoy.Tests\BetterJoy.Tests.csproj -c Release -p:NuGetAudit=false
  --no-restore` → **49/49 passed**, 0 failed (Release, .NET 11).
- Test logs for 8.7.1 are in `.tmp/8.7.1/` during development; task files cite
  the exact commands and results.

## Hardware gate

- USB↔BT swap (same slot/pad, no phantom slot, no wrong-slot LED/log): **validated**.
- First Bluetooth attach (cold): no `ReadSPI error`: **validated**.
- USB→BT fallback (issue #8): reconnects cleanly after the stale-handle fail-fast
  fix (`ceef734`) — fast fail → manager re-open → `Ready`: **validated**.
- Rumble (native, no freeze), calibration (sticks centered) and gyro (IMU
  responds to motion): **validated**.

Do not tag/publish until this gate is signed off; the release artifacts must
be produced from the committed code.
