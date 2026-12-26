# ADR-004 — Event-driven controller lifecycle (transport vs logical controller)

Status: implemented (8.7.0, branch `8.7.0`, validated on hardware over USB and Bluetooth)
- Date: 2026-12-19
- Applies to: BetterJoy 8.7.0

## Context

`Joycon` currently conflates two distinct concepts:

1. **Transport** — a single HID device connection (USB or Bluetooth), with a
   device path and a hidapi handle. The same physical Pro Controller can be
   exposed by Windows as **two** HID devices at once (one `USB\...`, one
   `BTHENUM\...`).
2. **Logical controller** — the physical controller, identified by its MAC. It
   owns the virtual pad, the player slot (`PadId`) and the per-controller
   settings/calibration.

Because these are conflated (one `Joycon` per HID device), the manager had to
add state to compensate:

- `_parkedOutputs` + `ParkViGEm()` / `AdoptOutputs()` — keep the virtual pad
  alive and hand it between `Joycon` instances across a reconnect.
- dedupe/replace — when the same MAC appears on a second transport, tear down
  the older `Joycon` and "replace" it.
- `PadId` was made mutable so the replacement inherits the previous slot.

This state proved fragile (see the 8.6.x reconnect regression: replacing the
Bluetooth connection while its Windows device stays present left the controller
dead after the USB cable was removed). It is also contrary to the ADR-003
principle: work on events, not on bookkeeping.

## Decision

Split **transport** from **logical controller**, and drive the whole lifecycle
from two events:

- `TransportArrived(DeviceInfo)` — a HID device appeared.
- `TransportLeft(path)` — a HID device disappeared.

### `Transport`

The current `Joycon` hardware/input half. One per HID device. It is responsible
for:

- opening the hidapi device and doing the attach handshake,
- running the receive/send threads,
- parsing reports and producing the mapped input,
- forwarding rumble/feedback.

It **no longer owns**: the virtual pad, the `PadId`, or the controller identity.

### `Controller` (logical)

One per controller MAC. It owns:

- `MacAddress` (identity),
- `PadId` (stable slot),
- the virtual pad (`OutputControllerXbox360` / `OutputControllerDualShock4`),
- the set of transports (`USB`, `BT`) and which one is active.

The virtual pad is created once per `Controller` and stays plugged for the
session; when no transport is active it is neutralized, never unplugged.

### Reactions

- `TransportArrived`:
  - MAC unknown → create a `Controller`, assign the next free `PadId`, start the
    transport as active.
  - MAC known → add the transport to the controller; if it is better than the
    current one (USB beats Bluetooth), switch the active transport to it.
- `TransportLeft`:
  - If it was the active transport → deactivate it and switch to the best
    remaining transport, if any.
  - If no transport remains → neutralize the virtual pad and mark the
    controller disconnected (the pad stays plugged).

Switching the active transport stops the old transport's threads and starts the
new one; it never recreates the virtual pad or the `Controller`.

## Transport-switch flow (same session, same pad)

```mermaid
sequenceDiagram
    autonumber
    participant HID as HID hotplug events
    participant MGR as JoyconManager
    participant S as ControllerSession
    participant BT as BT transport
    participant USB as USB transport
    participant PAD as Virtual pad

    HID->>MGR: TransportArrived(BT, MAC)
    MGR->>S: create session (MAC, PadId, pad)
    S->>PAD: plug once
    S->>BT: activate
    BT->>PAD: input reports

    HID->>MGR: TransportArrived(USB, same MAC)
    MGR->>S: USB beats BT -> switch active
    S->>BT: stop (do not power off)
    S->>USB: activate
    USB->>PAD: input reports

    HID->>MGR: TransportLeft(USB)
    MGR->>S: fall back to best remaining transport
    S->>USB: stop
    S->>BT: reopen + activate (re-enumerates)
    BT->>PAD: input reports

    Note over MGR, PAD: same ControllerSession, same PadId, same virtual pad
    throughout - no phantom second player slot.
```

## Consequences

**Removed** (state bookkeeping no longer needed):

- `_parkedOutputs`, `ParkViGEm()`, `AdoptOutputs()`,
- the dedupe/replace block and its `PadId` inheritance,
- mutable `PadId`.

**Kept/strengthened:**

- single virtual pad per controller (Steam-style: pad survives reconnects),
- stable slot across USB/BT switches,
- one controller listed even when both transports are present,
- USB preferred, Bluetooth as fallback — with no dead state.

**Trade-off:** `Joycon` needs to be refactored (it is the largest class), and
the manager must route input from the active transport into the controller's
single pad.

## Migration stages

1. Introduce `Controller` and make `Joycon` a transport (move pad/identity/slot
   out of `Joycon`).
2. Rewrite `JoyconManager` to react to `Arrived`/`Left` and own the
   `Controller`s.
3. Delete the removed machinery (park/adopt/dedupe/replace).
4. Validate: USB↔BT swap and drop, DS4 mode, multiple controllers, rumble,
   calibration; then release 8.7.0.
