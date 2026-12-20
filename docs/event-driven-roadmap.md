# Event-driven roadmap

Moving BetterJoy to an event-driven design. Priorities tie back to the
2026-12-19 adversarial code review.

Status for 8.7.0: items **1** and **6** are done and validated on hardware
(see `docs/release-notes-8.7.0.md`). Items 2–5 are still pending.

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

## 2. Send thread: single request queue instead of flags + pause handshake

`SendCommands` currently polls `_requestPowerOff`, `_requestSetLEDByPadID`,
`_pauseSendCommands`/`_sendCommandsPaused` and sleeps in the pause branch. Plan:
one bounded request channel (LED off, player LED, power off, rumble packet,
pause/resume); the send thread only drains it. Removes several volatile flags
and the pause handshake.

Note: requests that wait for a controller ACK (`SubcommandWithResponse`) are
currently executed by the receive thread, which is also the reader; the send
thread only writes. Any move of these requests to the send thread has to deal
with that (single reader).

## 3. Reconnect/watchdog: events instead of `timeSinceError` + window

Replace the `Stopwatch` error-window polling in `ReceiveReports` and the
`_attachFailures` 30s window with `AttachFailed` / `AttachSucceeded` /
`DeviceDropped` events. The delayed retry is already `Task.Delay` → channel.

## 4. Config/ApplyConfig: single-flight event

The `async void` config handlers race (old `UdpServer.Stop()` disposes the new
CTS). Route "config changed" through one channel with single-flight
(coalesce + apply once).

## 5. HID discovery UI: off the UI thread / event-based

`ThirdpartyControllers` enumerates HID synchronously on the UI thread. Move
enumeration off-thread, or subscribe to device arrival/removal events.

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

Already event-driven: input read (blocking read wakes on report), rumble pump
(semaphore), HID notification loop (channel), DSU server (async/channels).
