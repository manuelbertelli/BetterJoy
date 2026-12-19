# Low battery (#761 / #973) — investigation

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
