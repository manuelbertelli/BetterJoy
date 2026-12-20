# Issue sweep — old BetterJoy issues vs our fixes

Status: accepted (triage snapshot, 2026-12-19).

Snapshot via GitHub API on 2026-12-19 (open issues only), first-pass triage by
title/keyword — not an individual reproduction of each issue.

- **Davidobot/BetterJoy (upstream, 597 open):** keyword counts —
  bluetooth 189 · usb 175 · stick 81 · detect 81 · disconnect 69 · crash 58 ·
  reconnect 55 · rumble 38 · calibration 37 · lag 28 · led 16 · drift 15 ·
  deadzone 9 · latency 7 · freeze 4 · sleep 4.
- **d3xMachina/BetterJoy (LTS, 13 open):** #74 (odd Pro Controllers PR, content
  taken), #73 per-controller configs, #72 stick drift, #68 DS4 buttons,
  #52 Switch 2, #41 Famicom mic, #36 no USB connection, #35 joycon input delay,
  #33 left joystick, #32 undetected after timeout, #30 remove HIDHide
  dependency, #18 re-pair needed after BT drop, #2 minus→share (taken in s5bug).

## Most-commented open upstream issues (top 20)

#419 unofficial controllers · #268 PowerA · #198 gyro→mouse · #513 crash on
read · #866 N64 · #588 sticks point top-right · #374 gyro not centered · #761
low battery · #758 endless Joy-Con reconnect · #552 not recognized when paired
· #423 SENZE · #244 stick not full range · #590 knock-off sticks up-right ·
#973 low battery notification · #691 NES · #571 two BT controllers delay ·
#389 axis issues · #662 dropped within a second · #536 2–3 s lag in CEMU ·
#524 analog ranging · #427 high input lag · #943 HIDGuardian breaks BT · #900
lag/Steam/crashes · #667 keeps dropping · #646 knock-off Joy-Cons.

## Coverage map (symptom → our fix)

| Issue group | Status | Fix / evidence |
|---|---|---|
| Stick range/center: #588, #244, #524, #389, #590, LTS #72 | **covered (calibration)** | chip parser fix (per-slot layout) + deadzone/range; measured ≤4% vs chip (`docs/latency-baseline.md`); drift partly = deadzone config |
| Disconnect/reconnect/drop: #758, #662, #36, #33, #32, #18, #667, #900 | **covered** | first-try USB attach (handshake + device-info MAC), no HCI reset on BT, reconnect loop protection — validated USB + BT cycles |
| Lag: #427, #536, #900, #35 | **covered**. #571 (2 BT controllers), #35 (JoyCons) **not verified** | pipeline 0.01–0.05 ms p95; latency floor = controller report rate |
| Driver/BT breakage: #943 | **covered** | HidHide replaces dead HIDGuardian |
| Rumble strength / low-battery: #761, #973 | **partly** | RumbleStrength + silent shutdown; low-battery tooltip now once per episode; double input addressed by HidHide (docs/low-battery.md) |
| Crash on read: #513 | **not investigated** | upstream refactors may have fixed it; needs a report |
| Gyro centering: #374 | **investigated — no code bug** | calibration applied correctly; residual ≈0.33 °/s (X) is hardware (docs/gyro-calibration.md) |
| Features not done: #419/#268/#423 third-party pads, #198 gyro→mouse (fork has `ExtraGyroFeature`), #691 NES (fork has), #866 N64 (upstream added + fork has), #73 per-controller configs, #30 remove HIDHide, #52 Switch 2, #41 Famicom mic, #68 DS4 buttons, #2 (done in s5bug) | — | out of scope / upstream already has some |

## Opportunities not yet seen in our fixes

1. ~~**Low-battery behavior** (#761, #973)~~ — investigated 2026-12-19 (docs/low-battery.md): HidHide double input + one-shot notification.

2. **Two Bluetooth controllers delay** (#571) — not reproducible here (one pad).
3. **#513 crash on read** — check if still possible with the new blocking read.

(#374 gyro centering: investigated 2026-12-19 — no code bug; see
`docs/gyro-calibration.md`.)

Classification is by symptom match to our fixes, not individual reproduction.
