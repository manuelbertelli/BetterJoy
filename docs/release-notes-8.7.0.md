# Release notes — BetterJoy 8.7.0

Status: implemented (released as `v8.7.0`, 2026-12-19). Branch `8.7.0`,
built from `master` @ 164edf6. This file records what changed and what was
validated on real hardware.

## Highlights

### Event-driven controller lifecycle (ADR-004)

- New **`ControllerSession`** — the logical controller, one per MAC. It owns
  the virtual pad, the player slot (`PadId`), the MAC and the transports
  (USB / Bluetooth). `Joycon` is now just a transport: it delegates
  `OutXbox`/`OutDs4`/`PadId`/`MacAddress` to its session.
- Lifecycle driven by the HID device events:
  - **USB arrives while Bluetooth is connected** → switch the active
    transport: close the BT transport (without powering the controller off)
    and keep using the same session (same pad, same slot; one entry only).
  - **The active transport leaves** → re-open the other transport. Opening
    the BT HID device is what makes the controller re-enumerate and answer
    again; the "arrived" notification does not fire by itself (verified).
  - **Bluetooth arrives while USB is connected** → the BT transport registers
    as the dormant transport of the same session (no phantom second player
    slot) and is re-opened when the USB leaves.
- Removed the old state bookkeeping: `_parkedOutputs`, `ParkViGEm()`,
  `AdoptOutputs()`, the dedupe/replace block and `PadId` inheritance.
- State machine consolidated on `StateChanged`: a removed device is marked
  `Dropped` and the event drives the teardown (`DisconnectController` →
  `ForceDisconnected`), instead of an imperative detach in the device-removed
  path. `Detach(shutdown:)` replaces the old `Drop` hack in `CloseTransport`.
- Fixed a `NullReferenceException` in the `Joycon` constructor (the session
  must be created before the delegated `PadId` is assigned).

### Native shutdown — USB and Bluetooth

- Shutdown is now only the native **`SetHCIState 0x00`** (subcommand 0x06) —
  the same command the console sends / the sync button performs. The
  controller powers off completely; the LEDs (player and Home) go dark by
  themselves, Home LED last. No manual LED clearing in the shutdown path.
- **`AutoPowerOff`** (app exit) now covers **USB as well as Bluetooth**;
  inactivity (`PowerOffInactivity`) and **holding Home for 1.5 s** also apply
  to both transports (previously all were `!IsUSB` only).
- `RequestShutdown(reason)` → `Shutdown(reason)` logs the reason
  (`app closing`, `inactivity`, `Home held`) and calls `PowerOff()` (the
  command). `RequestPowerOff`/`WaitPowerOff` were renamed to
  `RequestShutdown`/`WaitShutdown`.
- Kept the LED commands the controller does not do by itself (checked with
  experiment builds):
  - `0x30` player LEDs on attach — without it the 4 LEDs chase forever;
  - `0x38` Home LED at 100% on Ready (`HomeLEDOn`, default true) — without it
    the ring stays off.
- `App.config` comments updated ("bluetooth controllers" → "controllers").

### Send thread: request queue + device lock

- The volatile flags `_shutdownRequested` / `_shutdownReason` /
  `_requestSetLEDByPadID` became a `ConcurrentQueue` of requests
  (`SetPlayerLED`, `Shutdown(reason)`) drained by the receive thread (the
  single reader). The `_pauseSendCommands` / `_sendCommandsPaused` handshake
  became a reentrant `Lock` (`_deviceLock`) around `SubcommandWithResponse` /
  `USBCommandCheck` / `Write` and the send thread writes (rumble dequeue
  included). *Validated on hardware (USB + BT).*

### Config apply: single-flight

- `Program.ApplyConfig()` now coalesces concurrent applies (one run in flight;
  a request that arrives meanwhile causes one more pass when it finishes).
  Fixes the `UdpServer.Stop()` / `Start()` race coming from the `async void`
  config handlers.

### Third-party controller discovery off the UI thread

- The third-party controllers list enumerates on `Task.Run` and updates the
  list back on the UI thread (`Load` + refresh button), with a re-entry guard.

### Rumble (hid-nintendo parity)

- Rumble updates now use the native **rumble-only output report `0x10`**
  (no subcommand, no ACK) instead of re-sending `EnableVibration (0x48)` on
  every update — the same change the Linux `hid-nintendo` driver made to stop
  disconnects/IMU gaps under heavy rumble. `EnableVibration` is still sent
  once at init (`SetFeatures`).
- Cadence raised 10 ms → **50 ms** (`JC_RUMBLE_PERIOD_MS`), **dedupe** of
  unchanged values, and **keep-latest** queue coalescing — fixes the input
  freeze/stutter under heavy rumble. *Validated on hardware (USB + BT).*

### Reconnect on silent controller (upstream sync)

- Ported upstream `d3xMachina` `941729f`: the receive loop now reads with the
  drop-after timeout (`_dropAfterMs`, 1500 ms USB / 3000 ms BT) instead of
  blocking forever. A controller that goes silent (stops sending reports)
  now triggers the reconnect/drop watchdog via `ReceiveError.NoData`, instead
  of leaving the receive thread blocked. *Validated on hardware (USB + BT).*

### From the 8.6.x line (since v8.6.0)

- Steam-style persistent virtual pad: the virtual pad survives reconnects and
  is reused by MAC identity.
- Canonical MAC for USB and Bluetooth (the Bluetooth serial is reversed) so
  both transports expose the same identity.
- Stable player slot (`PadId`) across a USB/BT reconnect.
- Reconnect-storm heuristic (3 cycles / 30 s) removed — superseded by the
  persistent virtual pad.
- Low-battery notification once per low-battery episode.
- Mapping: only the connected virtual output is mapped; AHRS/Euler only when
  a consumer exists.
- DS4 neutral park state, park after the thread join, and config applied to
  parked/adopted outputs.

### Tests

- New `tests/BetterJoy.Tests` unit tests (stable cross-version sanity):
  `BitWranglerTests`, `MacAddressTests`, `UdpUtilsCrc32Tests`,
  `ControllerConfigTests`; the existing `StickLimitsCalibrationTests`.
  All projects build with 0 errors.

## Validated on hardware (official Pro Controller)

- BT → plug USB → unplug USB → back on BT, no dead state, no duplicate entry.
- USB↔BT switch is fast and responsive; reopening the app reconnects instantly.
- Close app with `AutoPowerOff` checked → controller powers off, LEDs go dark
  (USB and BT alike).
- `AutoPowerOff` unchecked → controller stays on after close and does not
  interfere; `AutoPowerOff` checked → the raw Switch pad becomes visible to
  Steam (needs Steam Input) until BetterJoy reconnects it as XInput.
- Rumble feels native/Steam-like with no freeze or stutter (USB and BT) after
  the `0x10` rumble-only + 50 ms cadence fix.
- LED experiments: without `0x30` the player LEDs chase forever; without
  `0x38` the Home LED stays off.

## Distribution

Two formats (choose as appropriate):

| File | Requirement | When to use |
|---|---|---|
| `BetterJoy-8.7.0-win-x64.zip` (~10.6 MB) | .NET 11 Desktop Runtime (`winget install Microsoft.DotNet.DesktopRuntime.11`) | Recommended: compatible with Smart App Control |
| `BetterJoy-8.7.0-win-x64-selfcontained.zip` (~85.8 MB) | none | "Download and run" on machines without SAC |

Both include the drivers (`Drivers\ViGEmBus...` and `Drivers\HidHide...`) and
the `NOTICE`. Full installation in `README.md`.
