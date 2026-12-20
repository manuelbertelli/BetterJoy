# Steam-style virtual pad persistence (and USB/BT dedupe)

Status: superseded (by ADR-004 in 8.7.0).

> **Superseded in 8.7.0 by ADR-004.** The park/adopt mechanism described here
> (`_parkedOutputs`, `ParkViGEm`, `AdoptOutputs`) was replaced by
> `ControllerSession` (one pad per MAC, owned by the session across
> transports). Kept for history.

## Context

At low battery the controller drops and reconnects over and over. Every cycle
re-plugged the virtual pad and re-fired buttons (Home/Guide → Game Bar, stick
clicks → mouse recenter). The same happened when the controller was reachable
on both transports (USB unplugged → Bluetooth connects → USB comes back).

Root cause was architectural, not protocol: `Joycon.Detach()` called
`DisconnectViGEm()`, so the virtual pad was unplugged on every physical drop
and plugged again on the next connect. Steam Input keeps its virtual gamepad
plugged for the session; a reconnect only resumes input.

## Change

- `JoyconManager._parkedOutputs` (keyed by controller identity) keeps the
  outputs of a dropped **non-Joycon** controller connected.
- On drop: `Joycon.ParkViGEm()` detaches the old feedback handlers and
  neutralizes the input (`UpdateInput(default)`); `Detach(keepVirtualPad: true)`
  skips `DisconnectViGEm()`.
- On reconnect: the new `Joycon` takes over those same outputs
  (`Joycon.AdoptOutputs`) — the fresh, still unconnected pair is discarded.
- `Joycon.ConnectViGEm()` is idempotent (skips an output that is connected).
- `JoyconManager.Stop()` disconnects parked outputs at app exit.
- Joycon pairs (joined halves) keep the old behavior.

## Identity: the controller MAC (bug found while testing)

The same physical controller has **different device paths and different HID
serial numbers** per transport:

- USB path `USB\VID_057E&PID_2009\000000000001`, serial `000000000001`
- Bluetooth `BTHENUM\DEV_D05509BE321E...`

The MAC is the same, but byte order is not: USB (device-info subcommand)
gives `1e32be0955d0`; Bluetooth derives it from the HID serial as
`d05509be321e` (the reverse). Fix at the source: the Bluetooth `GetMAC()`
reverses the parsed serial — both transports now expose the same canonical
MAC (and `SerialOrMac`), so `IdentityOf()` is just `MacAddress.ToString()`
(falls back to the device path when the MAC is zero).
With the identity, a second connection of the same controller **replaces** the
older one instead of listing the controller twice:
`"Pro controller replaced by a new connection of the same controller."`
(the older one is parked first, so its pad is the one adopted).

## Validation (2026-12-19, Pro Controller)

Log after the fix (app started with USB):

```
18:15:17 Connect virtual xbox controller.   ← only one, for the USB session
18:15:21 Pro controller disconnected.       ← cable pulled
18:15:24 Pro controller connected. Using Bluetooth.   (no new pad: adopted)
18:15:31 Pro controller connected. Using USB.
18:15:32 [P1] Pro controller replaced by a new connection of the same controller.
```

Only **one** `USB\VID_045E&PID_028E\01` virtual pad present during the whole
BTC/USB swap (was 2 before).

## Not changed

- `MacAddress` is now canonical on both transports (Bluetooth MAC changed: a Cemu/DSU client paired by the old reversed MAC needs to select the controller again). (was: the normalization is
- The Joycon joined-pair flow is untouched.

## Slot after replacement

The new connection is created while the previous one is still in
`Controllers`, so it gets the next free `PadId` (e.g. "P2"). After
`OnDeviceDisconnected(previous)` the new Joycon inherits `previous.PadId`
(`PadId` is no longer readonly) and requests its player LED again —
the controller stays in the same slot ("P1").
