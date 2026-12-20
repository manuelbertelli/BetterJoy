# Adversarial code review — pre-8.6.1 (2026-12-19)

Status: implemented (P0 and all P1 implemented by 8.8.1; P2/P3 remain in the
backlog).

Method: five parallel read-only reviewers covered all 63 C# files (~11k lines):
Joycon.cs; lifecycle/config/logging; network/HID/hardware; forms/UI; mapping/
outputs/calibration. Static review only (no hardware run). Severity scale:
High / Medium / Low. **[NEW]** = regression of the unreleased Steam-style
change (must fix before 8.6.1).

## P0 — [NEW] regressions of the recent change (fix before 8.6.1)

1. **DS4 park state is not neutral.** `ParkViGEm()` sends
   `OutDs4.UpdateInput(default)`; DS4 sticks are unsigned bytes with centre
   `128` (`CastStickValueByte(0)`), so `default` = both sticks at 0 (full
   up-left). With ShowAsDS4 enabled the parked pad holds that forever.
   *Fix:* an explicit neutral DS4 state (4 stick bytes = 128, DPad = None,
   triggers 0, buttons false) — e.g. `OutputControllerDualShock4InputState.Neutral`.
2. **Park neutralizes before the receive thread is joined.** `Drop(false,false)`
   only cancels; `ParkViGEm()` then writes neutral, and `Detach` joins later.
   An in-flight `ProcessInputReport` → `UpdateInput()` can land after the
   neutral write and re-press a button on the parked pad (no more reports to
   clear it). *Fix:* join threads first (`Detach(keepVirtualPad: true)` then
   `ParkViGEm()`), or lock both paths.
3. **Config changes while parked are ignored.** `ApplyAllConfigs` iterates
   `Controllers` only; a parked pad whose `ShowAsXInput`/`ShowAsDs4` was turned
   off stays connected, and on reconnect `AdoptOutputs` adopts it anyway
   (`UpdateInput` checks `IsConnected()`, not the config flag).
   *Fix:* after adopt disconnect outputs the current config disables; also
   apply the Show flags to `_parkedOutputs`.
4. **Zero-MAC fallback combines with parking badly.** When the MAC is zero
   (parse failed / some third-party pads) `IdentityOf` returns the device
   path → USB and BT keys differ → the USB-keyed parked pad stays connected
   forever (phantom XInput device) and dedupe never fires. A failed attach
   before `GetMAC` also parks a never-connected pair under a path key that is
   never removed after a later MAC-keyed adoption.
   *Fix:* only park/dedupe when a real MAC is known (otherwise old behavior);
   drop path-keyed parked entries when adopting by MAC.
5. **`_currentState` survives Disconnect/Connect.** If a button was held when
   the output disconnected, the next `UpdateInput` with the same state is
   swallowed by `IsEqual` → the freshly plugged pad shows the old state until
   a field changes. *Fix:* reset `_currentState = default` in `Connect()` (then
   the first real state always submits; for DS4 the 0x80 neutral differs from
   default).
6. **Rumble suppression window is 2 ms, not 2 s.**
   `_rumbleSuppressUntil = GetTimestamp() + 2 * (Frequency / 1000)` →
   `2 * Frequency` is 2 s. *Fix the formula.* (Window is also armed in `Begin`
   after the pad is connected — arm it before `ConnectViGEm` too.)
7. **BT `SerialOrMac` change orphans saved user calibrations** (BT key was the
   raw serial; now the canonical MAC). Old entries are ignored → falls back to
   chip calibration until recalibrated. *Fix:* fallback lookup by the old key,
   or document.

## P1 — existing High-severity, cheap/safe fixes (next batch)

- **`MacAddress` is an `[InlineArray]` used as a Dictionary key** — .NET 9+
  default `ValueType.GetHashCode/Equals` throws `NotSupportedException`; a
  DSU client sending a MAC-registration request kills the UdpServer send task
  (`PadMacsTime[mac] = now`). Fix: implement `IEquatable<MAC>`/`GetHashCode`
  over the 6 bytes (or key by string/ulong).
- **Receive/send thread entry points rethrow** → unhandled exception kills the
  whole process. Reachable from user settings (e.g. `Simulate()` `int.Parse`
  of `key_`/`joy_N`/`mse_` mappings; NaN stick math).
  Fix: log + drop instead of rethrow; validate the parsed settings.
- **Notification loop dies on any exception in a handler**; `Stop()` rethrows
  and skips cleanup (HIDHide left enabled, controllers blocked, window cannot
  close). Fix: per-item try/catch in the loop; try/finally in Stop.
- **Malformed DSU ListPorts datagram kills the UdpServer receive loop**
  (unchecked count read at offset 20; a 20-byte CRC-valid packet throws).
  Fix: bounds checks + per-datagram try/catch.
- **UdpServer startup race:** tasks can see `Running == false` and return
  immediately (Running set after `Task.Run`). Fix: set `Running` first.
- **Madgwick `norm == 0` → NaN quaternion forever** (identity quat + accel
  exactly (0,0,±1) → gradient 0). Fix: `if (norm == 0f) return;`.
- **Stick calibration has no sanity check** → a zeroed user calibration
  (abandoned calibration) gives XMax=XMin=0 → dx/0 → NaN sticks; Square shape
  `Math.Sign(NaN)` throws on the receive thread. Fix: validate limits > 0 and
  centre inside range; reject/fallback.
- **Reassign dialog: middle-click crash** (`int.Parse` on `"home"` etc.).
  Fix: `Assign(control, Settings.GetDefaultValue(key))`; validate values.
- **Calibration timers survive cancellation** → a stale timer drives a later
  calibration (shared `_countDown`/`_count`). Fix: stop/dispose in
  `CancelCalibrate`, identity-check the sender.
- **Invalid config values persist then crash** (IP "not-an-ip",
  `OverflowException`, bad enum → NRE on `SelectedItem!.ToString()`).
  Fix: validate via TryParse before writing; unwrap reflective parse.
- **`ApplyConfig` overlap** (rapid toggles → old `Stop()` disposes the new
  server's CTS). Fix: serialize/coalesce ApplyConfig.
- **Rumble wake semaphore race** (`CurrentCount == 0` then `Release()` from two
  threads → SemaphoreFullException). Fix: catch or bigger max count.
- **ApplyConfig re-enables the output of a joined right Joy-Con** (bypasses
  the joined rule → phantom pad). Fix: go through a helper that enforces
  `!IsJoined || IsLeft`.

## P2 — Medium (backlog)

- Gap poisons motion timing: a long pause goes into the rolling average
  (`_AHRS.SamplePeriod` seconds) for up to 100 reports. Reset on big delta.
- `_AHRS.SamplePeriod` integer division in `RollingAverage.GetAverage()`
  (long/int) → ~4 % low.
- `Other` pairing field mutated without sync (TOCTOU → NRE on receive thread).
- USB Attach failure after a successful reset leaves State NotAttached → no
  retry armed.
- Attach-failure breaker never retries after the 30 s window expires.
- ApplyConfig starts the motion server while `MotionServer=false` (IP/port
  change branch).
- `StopHIDHide` turns HIDHide off system-wide even with `UseHIDHide=false`.
- Config `TryUpdateSetting` catches too few exceptions; arrays mutated before
  failure.
- `_blockedDeviceInstances` HashSet used from two threads.
- Parked pads have no TTL/cap (phantom pads accumulate; XInput 4 slots).
- Logger writer task faults permanently and rethrows on Dispose.
- Settings load/save unguarded I/O and unvalidated parsing (can crash startup
  or delete the settings file when truncated).
- Third-party controller file parsed without validation (throws at startup).
- Start-on-boot writes an unquoted exe path; registry null handling.
- `DisplaySettingsChanged` touches tray icon off the UI thread; never
  unsubscribed.
- Disconnecting a Joy-Con half leaves the survivor's joined icon stale.
- Third-party new item saved with Type 0 (silently ignored later).
- HID enumeration runs synchronously on the UI thread.
- Lead timing etc. (`OnDeviceConnected` duplicates).
- `ConnectViGEm`-bypass paths (ApplyConfig) leave no retry after a throw.

## P3 — Low / cleanup backlog

- N64 octagon `diagonalRadius` not honoured (diagonal max ~0.82/axis).
- Chip deadzone conversion averaged scalar (direction-dependent).
- Stale balloon/tray interplay: `Tooltip` while window open breaks later
  minimize-to-tray.
- Cancel selection leaves `_selectController`.
- Rumble suppression formula (see P0-6).
- Dead code: `_MixedComsLength`, `BTManualPairing`, `BTActivate`,
  SimpleHID parsing branches, `_rawStickLogUntil` temporary diagnostic,
  unused `(vendorId, productId)` ctors, unused `IVirtualController<TState>`.
- DSU: battery never "Charged"; SIO_UDP_CONNRESET set inside handler;
  `Device` length not validated; hidapi callback handle not reset; wrong
  model byte for non-gyro pads; bounded channel can drop protocol replies
  (comment says unbounded); stale motion bytes for zero samples;
  `GetEulerAngles` asin domain / 6-element requirement; client table pruned
  only on report; failure paths leave `Running=true`.

## Suggested order

1. **Batch 1 (before 8.6.1)** — P0-1..P0-6: small fixes inside the code we just
   touched (DS4 neutral, park-after-join, config-while-parked, zero-MAC gate,
   `_currentState` reset, 2 s formula). P0-7 documented.
2. **Batch 2** — P1 subset with high yield/small risk: InlineArray dictionary
   key, Madgwick NaN guard, notification-loop try/catch, thread-rethrow fix,
   malformed DSU packet bounds.
3. Backlog P2/P3 as separate batches with hardware re-validation each.

All findings are static-review hypotheses; each batch must be built, the 4
unit tests run and the controller re-tested (USB/BT swap, low-battery, rumble).

## Status

Batch 1 (P0-1..P0-6) applied 2026-12-19: DS4 `Neutral` state; park after the
thread join; config re-applied to parked and adopted outputs; zero-MAC no
longer parks/dedupes (identity is null); `_currentState` reset in `Connect`;
2 s rumble suppression (also armed in `ConnectViGEm`). P0-7 documented only.

**8.7.1 hardening batch applied** (2026-12-20) for P1-1, P1-2, P1-3, P1-4,
P1-5, P1-7, P1-8, P1-10, P1-12 and P1-13; each has a red→green test (P1-5 is
covered by the loopback round-trip, since its startup race is not
deterministic in unit tests). P1-6 was already fixed before 8.7.1 and P1-11
was resolved by the 8.7.0 single-flight `ApplyConfig`. Per-finding evidence
is in the v8.7.1 GitHub release notes (single source of truth):
https://github.com/manuelbertelli/BetterJoy/releases/tag/v8.7.1.

**Still open:** the P2/P3 findings remain in the backlog (pre-existing
static-review findings, not regressions of the 8.7.x branch). P1-9 was
implemented in 8.8.1 (issue #2: `CalibrationCountdown`, event-driven; hardware
validated).

**P1-9 status (8.8.1):** the calibration countdown is now an event-driven
`CalibrationCountdown` component; `Cancel()` disposes the timer, no shared
state. Validated on hardware (countdown -> motion -> sticks -> completed).
Changelog: https://github.com/manuelbertelli/BetterJoy/releases/tag/v8.8.1.
