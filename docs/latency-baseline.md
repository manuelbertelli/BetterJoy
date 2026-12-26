# Latency baseline and calibration validation (real hardware)

Status: accepted (measurements; updated with 8.7.0 validation).

Measurements with the user's Pro Controller (USB, official firmware), local
build of the fork with the Phase 3/4 fixes. Clean environment (Steam/RetroArch
closed). Debug log: `BetterJoy.dll.config` with `DebugType=All`.

## 1. Pipeline latency (Phase 2/5)

Instrumentation: timestamp at the start of `ProcessInputReport` (after HID read)
to the end of `UpdateInput` (after submission to ViGEmBus), aggregated every 5s.

The measured interval is only the app's own work, not the controller's report
rate or the driver/game time outside BetterJoy:

```mermaid
flowchart LR
    C[Controller] -->|"report every ~15 ms (BT) / 8-16 ms (USB)"| R[HID read]
    subgraph App["App-measured: t0 -> t1"]
        M["ProcessInputReport (t0)"]
        D["decode -> map -> state diff"]
        U["UpdateInput / submit (t1)"]
    end
    R --> M
    M --> D
    D --> U
    U --> V["ViGEmBus -> game"]
```

| Metric | Measured value |
|---|---|
| Average | **0,01–0,02 ms** |
| p95 | **0,02 ms** |
| Max | 0,2 ms |
| Samples per window | ~350 (≈70 Hz) |
| Report gaps (>2,5× average) | rare, 39–40 ms vs average 14 ms |

**Conclusion:** the latency added by the app is sub-millisecond (target: ≤15 ms
p95 — ~750× headroom). The dominant cost is the controller's report rate
(≈66 Hz BT / 60–120 Hz USB), the same for Steam. The fork's LTS base
(immediate submission per report + state diff + `AutoSubmitReport=false`)
already implemented the lean pipeline; our contribution was to measure and prove it.

## 2. Stick calibration validation (Phase 4)

Raw bytes read from the controller SPI (factory calibration, empty user cal
= `FF...`):

```
Factory stick cal raw: F4 85 64 95 D7 78 57 56 64 CE 17 7E F0 95 63 E6 C5 5C
```

Manual decoding (dekuNukem reference `spi_flash_notes.md`) **matches 100%**
with the corrected parser:

| Slot | Fields (center offsets) |
|---|---|
| Left | XMax=1524, YMax=1608, XCenter=1941, YCenter=1933, XMin=1623, YMin=1605 |
| Right | XCenter=1998, YCenter=2017, XMin=1520, YMin=1593, XMax=1510, YMax=1484 |

Predicted vs measured absolute ranges (full manual deflection, 2606 samples):

| Axis | Measured min. | Predicted min. | Measured max. | Predicted max. | Error |
|---|---|---|---|---|---|
| L-X | 289 | 318 | 3499 | 3465 | ~1% |
| L-Y | 208 | 328 | 3693 | 3541 | ~4% |
| R-X | 548 | 478 | 3526 | 3508 | ~2% |
| R-Y | 367 | 424 | 3564 | 3501 | ~2% |

Center at rest: L=(1850,1929), R=(1994,1989) vs factory center
L=(1941,1933), R=(1998,2017) — deviation ≤91 raw (≈2% of the range), within
the 15% deadzone.

**Conclusion:** the previous parser for the right stick (mod-9 rotation + wrong
field order) produced physically impossible ranges (max < min) — a direct cause
of the "stick stuck to one side". The corrected parser reproduces the controller's
real physics with error ≤4% (expected difference: the mechanical limit goes
beyond the factory-calibrated point).

## 3. Reconnection (Phase 3)

- Full attach **on the 1st attempt** after the fix (handshake first +
  retry on the 2nd post-baud handshake): ~2s from connect to Ready.
- Loop protection: after 3 failures in 30s, the app stops trying and waits
  for the next window (avoids an infinite cycle when another program holds the
  controller — reproduced with RetroArch open).
- The fork's soft-reconnect works (1 occurrence observed, clean recovery).

## 4. Bluetooth validation (beta5 release)

Full BT session (pairing + connect + close), summary via
`scripts/analyze-log.ps1`:

| Metric | Value |
|---|---|
| Attach on the 1st attempt | ✔ (~2s to Ready) |
| Attach failures / drops / soft-reconnects / loop pauses | **0 / 0 / 0 / 0** |
| Errors | 0 |
| Pipeline latency (BT, ~66 Hz) | avg 0,05 ms · p95 0,09 ms · max 0,6 ms |
| Report gaps (>2,5× average) | 1 (44 ms — normal BT jitter) |
| Calibration | same values from the chip via BT ✔ |
| LED off on close | controller ACK confirmed (`Echo 38`) ✔ |

**Resolved (8.7.0):** controller power-off/power-on cycles over BT and USB are
validated (`AutoPowerOff` native shutdown; see `docs/release-notes-8.7.0.md`).

## 5. Observed pending items

- Power off/on cycles over Bluetooth — **validated in 8.7.0**.
- A/B comparison with Steam — rumble feel compared by the user in 8.7.0
  ("same as Steam"); a full latency A/B remains unmeasured.
