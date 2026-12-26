# Event-driven roadmap

Status: accepted (living roadmap; 8.7.0, 8.7.1 and 8.8.1 released and
hardware-validated; 8.10.0 delivered — hexagonal refactor #5 and Home LED
battery indicator #11, Pro Controller USB + Bluetooth hardware-validated).

Moving BetterJoy to an event-driven design. Priorities tie back to the
2026-12-19 adversarial code review.

Status for 8.7.0: items **1, 2, 4, 5 and 6** are done and validated on hardware
(see `docs/release-notes-8.7.0.md`); item **3** was assessed and left as-is.

## 1. Controller lifecycle: transport vs logical controller — **done (8.7.0)**

See `docs/adr-004-event-driven-controller-lifecycle.md`. One logical
`ControllerSession` per MAC owns the pad, slot and transports; `Joycon` is the
transport.

Validated on hardware (official Pro Controller):
- USB arrives while Bluetooth is connected → switch to USB: one entry, same
  slot, same pad; the BT transport is closed without powering the controller
  off.
- The active transport leaves → re-open the other transport. Opening the BT
  HID device is what makes the controller re-enumerate and answer again; the
  "arrived" notification does not fire by itself (verified: without the
  re-open the controller stayed dead).
- Removed park/adopt (`_parkedOutputs`, `ParkViGEm`, `AdoptOutputs`),
  dedupe/replace and the mutable `PadId`.

## 2. Send thread: single request queue instead of flags + pause handshake — **implemented and validated (8.7.0)**

`SendCommands` used to poll `_requestPowerOff`, `_requestSetLEDByPadID`,
`_pauseSendCommands`/`_sendCommandsPaused` and sleeps in the pause branch. Plan:
one bounded request channel (LED off, player LED, power off, rumble packet,
pause/resume); the send thread only drains it. Removes several volatile flags
and the pause handshake.

Note: requests that wait for a controller ACK (`SubcommandWithResponse`) are
currently executed by the receive thread, which is also the reader; the send
thread only writes. Any move of these requests to the send thread has to deal
with that (single reader).

Implemented: `ConcurrentQueue<SendRequest>` (`SetPlayerLED`, `Shutdown(reason)`)
drained by the receive thread under the 500 ms retry gate; the pause handshake
was replaced by `_deviceLock` (a reentrant `Lock`) taken by
`SubcommandWithResponse` / `USBCommandCheck` / `Write` and by the send thread
around its writes (rumble dequeue included). Validated on hardware (USB + BT).

## 3. Reconnect/watchdog: events instead of `timeSinceError` + window

Replace the `Stopwatch` error-window polling in `ReceiveReports` and the
`_attachFailures` 30s window with `AttachFailed` / `AttachSucceeded` /
`DeviceDropped` events. The delayed retry is already `Task.Delay` → channel.

**Assessment (8.7.0): left as-is for now.** `timeSinceError` is a
per-transport time threshold inside the read loop (USB 1.5 s / BT 3 s) and
`_attachFailures` is a 30 s loop-protection window. Converting them to events
would add state rather than remove it, and would need hardware validation;
proposal is to keep it for a later release.

Note: upstream `d3xMachina` `941729f` (ported in 8.7.0) fixed a related bug —
the receive loop used to block forever on a silent controller. It now reads
with the `_dropAfterMs` timeout and feeds `NoData` into the same watchdog. The
"events instead of Stopwatch" refactor itself is still deferred.

## 4. Config/ApplyConfig: single-flight event — **implemented (8.7.0)**

The `async void` config handlers race (old `UdpServer.Stop()` disposes the new
CTS). Route "config changed" through one channel with single-flight
(coalesce + apply once).

Implemented: `Program.ApplyConfig()` is single-flight — a request arriving
while an apply is running sets `_applyConfigPending` and the running loop does
one more pass when done (coalesced).

## 5. HID discovery UI: off the UI thread / event-based — **implemented (8.7.0)**

`ThirdpartyControllers` enumerates HID synchronously on the UI thread. Move
enumeration off-thread, or subscribe to device arrival/removal events.

Implemented: `RefreshControllerListAsync()` enumerates on `Task.Run` and
updates the list back on the UI thread (`Load` + refresh button), with a
re-entry guard and an `IsDisposed` check.

## 6. `Joycon` state machine: consolidate on `StateChanged` — **done (8.7.0)**

- A removed device is marked `Dropped` (`Drop()`); `StateChanged` drives
  `DisconnectController` → `ForceDisconnected` → teardown (no imperative
  detach in the device-removed path).
- `Detach(shutdown:)` replaces the old `Drop` hack in `CloseTransport`
  (`Detach(keepVirtualPad: true, shutdown: false)`).
- `AutoPowerOff`, inactivity and Home-hold now cover USB **and** Bluetooth.
  Shutdown is only the native `SetHCIState 0x00` (`PowerOff()`);
  `RequestShutdown(reason)` → `Shutdown(reason)` logs the reason
  (`app closing`, `inactivity`, `Home held`).

Already event-driven: input read (timed blocking read wakes on report or
timeout), rumble pump (semaphore), HID notification loop (channel), DSU server
(async/channels).

## Future / not scoped to 8.7.0

- **8.7.1 — transport polish (released, hardware-validated):** split `Attach()`
  into identity-first (`Identify()` handshake/MAC, then `FinishAttach()`
  report-mode/calibration/LED) so a second transport shows the correct player
  slot during init (no transient wrong-slot logs/LED), and wait for the native
  `SetReportMode` ACK before SPI subcommands (hid-nintendo pattern). The
  USB->BT fallback fails fast on the stale handle and the manager re-opens.
  Changelog: https://github.com/manuelbertelli/BetterJoy/releases/tag/v8.7.1.
- **8.8.1 — released (2026-12-20):** P1-9 (calibration countdown as the
  event-driven `CalibrationCountdown` component; hardware validated) plus CI
  (`.github/workflows/ci.yml`) and release automation
  (`.github/workflows/release.yml`). P2/P3 remain in the backlog (pre-existing,
  not 8.7.x regressions) — see `docs/code-review-8.6.1.md`. Changelog:
  https://github.com/manuelbertelli/BetterJoy/releases/tag/v8.8.1.
- **Hexagonal architecture** (8.9.0 milestone — done, slices 1–5): extract
  ports/adapters so the domain (controller lifecycle, mapping) stops depending
  directly on HID/ViGEm (hidapi, ViGEm client, WinForms). Makes the HID path
  testable in isolation and eases a future port. Refactor tracked as issue #5.
  - **Slice 1 (domain/HID boundary) — done:** see
    `docs/adr-005-hexagonal-hid-boundary.md`. Introduced the `IControllerDevice`
    port (`HIDApi.Device` is now the hidapi adapter; `Joycon` depends only on
    the port) and the pure `ControllerReportDecoder` (report bytes → buttons and
    raw stick axes), covered by `ControllerReportDecoderTests`.
  - **Slice 2 (output mapping) — done:** extracted `MapToXbox360Input` /
    `MapToDualShock4Input` into the pure `ControllerOutputMapper` +
    `ControllerMappingSnapshot` (`Controller/Mapping/`), covered by
    `ControllerOutputMapperTests`.
  - **Slice 3 (transport protocol) — done:** extracted the Joy-Con HID protocol
    (subcommand/USB-command framing + ACK reads, SPI reads, rumble-only reports
    and rumble dedupe) into `ControllerTransport`, an adapter over the
    `IControllerDevice` port; covered by `ControllerTransportTests` against a
    scripted `FakeControllerDevice`.
  - **Slice 4 (lifecycle domain) — done:** see
    `docs/adr-006-controller-lifecycle-domain.md`. The `ControllerStatus` enum and
    a pure `ControllerStateMachine` (status + `IsDeviceReady`/`IsDeviceError` +
    `TryTransition`) now own the state semantics; the join/split eligibility and
    `CanEnableOutput` moved to `ControllerPairing`. Covered by
    `ControllerStateMachineTests` and `ControllerPairingTests`.
  - **Slice 5 (WinForms port + domain enums) — done:** moved the nested
    `Button`/`ControllerType` enums to top-level `ControllerButton`/
    `ControllerType`, and introduced the `IControllerView` port
    (battery/tooltip/charging/calibration/controller-list/join-split/primary
    screen) implemented by `MainForm`; `Joycon` and `JoyconManager` now depend
    on the port instead of `MainForm`/`Screen`.
- **`AutoPowerOff` default** (decision recorded 2026-12-20, issue #7; backlog):
  coupled to HidHide — AutoPowerOff defaults to `UseHidHide` (power off on close
  when HidHide hides the raw device; keep on when HidHide is off for Steam
  Input; an explicit App.config value still overrides). Implementation deferred.
