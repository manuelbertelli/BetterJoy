# BetterJoy issue triage

Status: accepted (triage snapshot; 8.7.1 and 8.8.1 decisions are recorded in
the GitHub Release notes: https://github.com/manuelbertelli/BetterJoy/releases).

Sources: [Davidobot/BetterJoy](https://github.com/Davidobot/BetterJoy) (597
open issues, last official release v7.1/2019) and
[d3xMachina/BetterJoy](https://github.com/d3xMachina/BetterJoy) (LTS fork, 13
open issues). Mapping to the project's 3 targets.

## Problem 1 — Asymmetric stick / calibration

| Issue | Symptom | Status in the LTS fork |
|---|---|---|
| [#1063](https://github.com/Davidobot/BetterJoy/issues/1063) | Sticks do not reach the maximum on the positive axis (X/Y) | Partial: deadzone/range/anti-deadzone config exists; validate symmetric range |
| [#588](https://github.com/Davidobot/BetterJoy/issues/588) | Center of the 2 sticks pointing up/right | Check user/factory calibration reading |
| [#754](https://github.com/Davidobot/BetterJoy/issues/754) | No calibration outside Cemu | Fork added a "Calibrate" button — audit coverage |
| [#630](https://github.com/Davidobot/BetterJoy/issues/630)/[#954](https://github.com/Davidobot/BetterJoy/pull/954) | Configurable stick scale factor (StickScalingFactor) | Upstream commit 461f5f8 **is not** in the fork's line — evaluated in 8.8.1 (issue #4): rejected (invented parameter; `StickRange` already covers the adaptation) |
| [#1062](https://github.com/Davidobot/BetterJoy/issues/1062) | Stick drift | Configurable deadzone in the fork |

**Action (Phase 4):** factory calibration via SPI (subcommand 0x10) per stick,
normalization center→deadzone→range→symmetric scale, software fallback.

## Problem 2 — Disconnect/reconnect loop

| Issue | Symptom | Status in the LTS fork |
|---|---|---|
| [#667](https://github.com/Davidobot/BetterJoy/issues/667) | "Pro controller connected → Dropped → Removed dropped controller" in a loop | Fork claims to have fixed "connection/disconnection issues" and added "instantly connect/disconnect" — validate with hardware |
| [#643](https://github.com/Davidobot/BetterJoy/issues/643) | Reconnection after power-off does not work (BT) | Validate re-executable handshake |
| [#678](https://github.com/Davidobot/BetterJoy/issues/678)/[#358](https://github.com/Davidobot/BetterJoy/issues/358) | Controller not detected | Fork uses hidapi hotplug + HidHide — validate |
| [#900](https://github.com/Davidobot/BetterJoy/issues/900) | Disconnections when Steam also handles the controller | Conflict of "owners" — implement detection/warning (Model C) |

**Action (Phase 3):** device notifications (hidapi hotplug already present in the fork —
audit robustness), idempotent handshake, stable virtual slot, warning of
conflict with Steam.

## Problem 3 — Input lag / stutters

| Issue | Symptom | Status in the LTS fork |
|---|---|---|
| [#427](https://github.com/Davidobot/BetterJoy/issues/427) | ≈2 s of lag | Likely conflict/dead thread — validate after fixes |
| [#900](https://github.com/Davidobot/BetterJoy/issues/900) | ≈300 ms + "gaps" (USB) | Same |
| [#761](https://github.com/Davidobot/BetterJoy/issues/761) | Low battery spams mouse/Game Bar recentering | Check whether the fork handles it; fix if not |

**Action (Phase 5):** instrument the pipeline (HID read → process → submit),
immediate submission per report, high-priority thread, no GC on the hot path.

## Regressions we must not reintroduce

| Issue | Symptom | Note |
|---|---|---|
| [#944](https://github.com/Davidobot/BetterJoy/issues/944) | Crash with "Enable Rumble" off (Win11) | Upstream fix in b671563 — evaluated in 8.7.1: our `OutputControllerXbox360.FeedbackReceivedRcv` already uses `FeedbackReceived?.Invoke`, so N/A (already null-safe; https://github.com/manuelbertelli/BetterJoy/releases/tag/v8.7.1) |
| [#943](https://github.com/Davidobot/BetterJoy/issues/943) | HIDGuardian breaks Windows Bluetooth | Fork already switched HIDGuardian → HidHide; keep it |
| [#513](https://github.com/Davidobot/BetterJoy/issues/513) | Crash when reading a USB controller | Validate with hardware |

## Out of scope for the first milestone

Support for third-party/knock-off controllers (#419, #646, #557), gyro→mouse
(#198), new controllers (N64 already in the fork; evaluated in 8.8.1, issue #4 —
no port needed), rewriting the UI.
