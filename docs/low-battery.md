# Low battery (#761 / #973) — investigation

Status: implemented (low-battery one-shot; the park/adopt section below is
superseded by ADR-004).

Reports:

- #761: "Whenever I have low battery on my Pro Controller … it spams recentering
  the mouse and opening Game Bar on Windows."
- #973: low-battery notification whenever a button is pressed (Joy-Cons,
  emulator).
- Comments: the notification also appears when fully charged; one commenter
  fixed "the emulator sees a million buttons at once" by switching to
  HIDGuardian (a HID-hiding driver).

## Findings

- Battery parsing follows the documented input-report layout (0x30, byte 2:
  high nibble, bit 0 = charging, bits 1–3 = level → `BatteryLevel`).
  `BatteryChanged()` runs only when the level changes; the notification is
  shown only for Bluetooth, not charging, level ≤ `Critical`.
- "The emulator sees a million buttons at once" is the classic **double input**:
  the physical controller is visible to the emulator/Windows in addition to the
  virtual pad. HIDGuardian/HidHide hides the physical device — this fork
  already defaults to `UseHidHide=true` (HidHide), so this path is covered.
- A `Critical ↔ Low` level flicker re-triggered `BatteryChanged()` (level
  changed) and therefore re-showed the notification on every change.

## Change (low-battery one-shot)

`Joycon.BatteryChanged()` now shows the low-battery notification **once per
low-battery episode**:

- `_lowBatteryNotified` is set when the tooltip is shown;
- it is reset only when charging, on USB, or when the battery recovers above
  `Low` (i.e. a Critical ↔ Low flicker does not re-notify).

Not reproduced on hardware (needs a controller actually at critical battery);
logic verified by inspection, build and the test suite.

## Reconnect storm (reported by the user) — fixed Steam-style

> **Superseded in 8.7.0 by ADR-004** (`ControllerSession`): the park/adopt
> mechanism below was replaced. Kept for history.

At low battery the controller drops and reconnects over and over. Each cycle
re-plugged the virtual pad and re-fired buttons (Home/Guide opens the Game
Bar, stick clicks recenter the mouse, random clicks on screen).

Root cause (architecture, not protocol): `Joycon.Detach()` called
`DisconnectViGEm()` — the virtual pad was unplugged on every physical drop
and re-plugged on the next connect. Steam Input keeps its virtual gamepad
plugged for the session; a reconnect only resumes input.

Fix — Steam-style persistent virtual pad:

- `JoyconManager.OnDeviceDisconnected` parks the outputs of a dropped
  non-Joycon controller (`Joycon.ParkViGEm()` — feedback handlers detached,
  input neutralized) and keeps them connected in `_parkedOutputs` keyed by
  the controller MAC identity; `Detach(keepVirtualPad: true)` skips
  `DisconnectViGEm()`.
- On reconnect, after Attach (MAC known), the new `Joycon` takes over those
  outputs (`Joycon.AdoptOutputs`); `ConnectViGEm()` skips outputs already
  connected. A second connection of the same controller (USB/BT) replaces the
  older one and keeps its slot (`PadId`).
- `JoyconManager.Stop()` disconnects parked outputs at app exit.
- Joycon pairs (joined halves) keep the old behavior.

A first heuristic "reconnect storm" throttle (3 connects/30 s) was removed
again once the pad itself stopped being re-plugged.
