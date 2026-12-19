# Event-driven roadmap

Moving BetterJoy to an event-driven design. Priorities tie back to the
2026-12-19 adversarial code review.

## 1. Controller lifecycle: transport vs logical controller — **in progress**

See `docs/adr-004-event-driven-controller-lifecycle.md`. React to
`TransportArrived` / `TransportLeft`; one logical `ControllerSession` per MAC
owns the pad, slot and active transport. Removes park/adopt, dedupe/replace and
mutable `PadId`. **Blocks the 8.7.0 release.**

## 2. Send thread: single request queue instead of flags + pause handshake

`SendCommands` currently polls `_requestPowerOff`, `_requestSetLEDByPadID`,
`_pauseSendCommands`/`_sendCommandsPaused` and sleeps in the pause branch. Plan:
one bounded request channel (LED off, player LED, power off, rumble packet,
pause/resume); the send thread only drains it. Removes several volatile flags
and the pause handshake.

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

## 6. `Joycon` state machine: consolidate on `StateChanged`

The manager still calls `Drop`/`Detach` ad hoc. Make every transition an event
and have the manager only react.

Already event-driven: input read (blocking read wakes on report), rumble pump
(semaphore), HID notification loop (channel), DSU server (async/channels).
