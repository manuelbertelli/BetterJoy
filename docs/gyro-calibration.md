# Gyro centering (#374) — investigation

Status: accepted (investigation; no code bug found).

Report: gyro "fails to center" — diagonal movement when spinning the controller
flat on a table, slow horizontal drift when static (original and third-party,
Bluetooth and USB).

## What the code does

- Motion calibration is read from the controller flash: user block at `0x8026`
  (magic `0xB2 0xA1` + 24 bytes) and factory block at `0x6020`. The parsed
  fields (per the dekuNukem layout / hid-nintendo) are accel neutral, accel
  sensitivity, gyro neutral, gyro sensitivity.
- Conversion (already correct since upstream `8cbdc37`):
  `gyro = (raw − neutral) × 816 / (sensitivity − neutral)` per axis; the
  accelerometer uses `× 4 / (sensitivity − neutral)`.
- No runtime bias estimator/auto-zero exists. `reset_mouse` ("Re-Centre Gyro")
  only moves the pointer to the screen center (gyro-mouse feature).

## Measurements on the test Pro Controller (USB, 2026-12-19)

Calibration dump (`[MOTION]` log):

- AccelerometerNeutral `416 / −100 / −54`, AccelerometerSensitivity `16384` ×3
- GyroscopeNeutral `7 / −28 / −19`, GyroscopeSensitivity `13371` ×3
- "user sensors calibration data" (flash block) is present and used.

Static averages (300 IMU samples each, repeated):

| axis | mean (°/s) |
|---|---|
| X | +0.33 |
| Y | 0.00 |
| Z | +0.07 |

→ calibration works (Y and Z ≈ 0); residual bias ≈ 0.33 °/s on X is normal
MEMS bias (≈1° per 3 s), i.e. hardware, not a code bug.

## Conclusion

- There is **no centering bug to fix** in the probe: the documented calibration
  is applied (offsets subtracted from the reading and from the scale divisor).
- A `sensitivity` vs `sensitivity − offset` mix-up, if it existed, would only
  be a 0.05–0.21% gain error here — the current code already uses the correct
  divisor, so nothing to change.
- The native remedy is the Switch "Calibrate Motion Controls" routine, which
  writes the user motion calibration (block `0x8026`) that the app already
  reads.
- A convenience "capture current bias while still" button would be an
  artificial compensation (ADR-003): not added. Games provide their own
  recenter (e.g. Splatoon's Y).
