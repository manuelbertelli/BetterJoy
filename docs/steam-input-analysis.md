# How Steam Input solves BetterJoy's 3 problems

Status: accepted (comparative analysis).

Comparative analysis between the Steam Input architecture and that of BetterJoy v7.1
(Davidobot upstream), focused on the 3 reported problems: asymmetric stick,
disconnect/reconnect loop, and input lag. Sources cited at the end.

## 1. Stick calibration (stick "stuck" to one side)

**BetterJoy v7.1:** applies fixed coefficients per controller type (a set
of scale/offset factors embedded in the code, plus the "user calibration"
coefficient read only once at connection). The result: on many
controllers, XInput values do not reach symmetric ±100% — the exact symptom of
issues [#1063](https://github.com/Davidobot/BetterJoy/issues/1063) (does not reach
the maximum on the positive axis), [#588](https://github.com/Davidobot/BetterJoy/issues/588)
(wrong center), [#754](https://github.com/Davidobot/BetterJoy/issues/754)
(no calibration outside Cemu) and [#630/#954](https://github.com/Davidobot/BetterJoy/issues/630)
(no configurable scale factor).

**Steam:** reads the **factory calibration stored in the controller's own
SPI flash** (the Pro Controller stores center/range per stick; Steam reads it via
the same HID subcommands used by homebrew — over BT, subcommand 0x10 for SPI
reading) and builds a mapping **per controller** (center → deadzone →
min/max range → scale → response curve). Calibration is done by Steam,
not left to the game. Evidence that Steam actively modifies the calibration of
Switch controllers: [bazzite#3442](https://github.com/ublue-os/bazzite/issues/3442)
("Steam messes up the calibration of Nintendo Switch bluetooth controllers").

**Lessons for us:**
- No single coefficient per model: center/min/max **per stick, per
  controller**, read from factory SPI (with software calibration fallback).
- Fixed, testable pipeline: raw 12-bit → normalization → deadzone → symmetric
  scale → optional anti-deadzone/curve → int16 XInput.
- User-exposed configuration (deadzone/range/anti-deadzone), as the LTS fork
  has already started to do.

## 2. Reconnection and device visibility

**BetterJoy v7.1:** opens HID with HIDSharp, scans on a timer, and does not
handle Windows re-enumeration well after each BT reconnection (the old handle
dies and the app does not redo the full handshake). With Steam also active, the
two contend for the device. Symptoms: the loop "Pro controller connected →
Starting poll thread → Dropped → Removed dropped controller" from issues
[#667](https://github.com/Davidobot/BetterJoy/issues/667),
[#643](https://github.com/Davidobot/BetterJoy/issues/643),
[#678](https://github.com/Davidobot/BetterJoy/issues/678),
[#358](https://github.com/Davidobot/BetterJoy/issues/358) and
[#900](https://github.com/Davidobot/BetterJoy/issues/900).

**Steam:** the client **claims the device at the driver level** (its own
HID filter), which guarantees that only it sees the physical controller; games
see only the virtual device. Reconnection is handled with device notifications
and a **full re-handshake** (report mode, IMU, battery, rumble state).
Steam also suffered along the way: reports of client freeze/crash during BT
reconnection of the Pro Controller (e.g.,
[Steam Community thread](https://steamcommunity.com/app/353370/discussions/2/1815422173049294380/)).

**Lessons for us:**
- Do not fight over an exclusive handle (fragile); use **exclusivity through
  visibility**: open in shared mode + **HidHide** hiding the physical
  device from everything except the mapper (replaces the defunct HIDGuardian).
- Device arrival/removal notifications (`RegisterDeviceNotification`
  / hidapi hotplug) instead of timer-based scanning.
- Idempotent, re-executable handshake; keep the virtual XInput slot stable
  while the controller is absent.
- Detect conflict with Steam and guide the user (turn off the Switch
  setting in Steam or let HidHide resolve it), never contend.

## 3. Latency

**BetterJoy v7.1:** user-mode pipeline with its own polling loop +
submission to ViGEmBus; conflicts with Steam (double capture) and spam of events
on low battery cause stutters. Issues:
[#427](https://github.com/Davidobot/BetterJoy/issues/427) (≈2 s of lag),
[#900](https://github.com/Davidobot/BetterJoy/issues/900) (≈300 ms, with "gaps"),
[#761](https://github.com/Davidobot/BetterJoy/issues/761) (spam on low battery).

**Steam:** lean pipeline at the device's native rate; virtual device in
kernel; no double capture because only Steam sees the physical controller. The physical
floor is the same for both: **the Pro Controller reports ≈ 66 Hz over BT** —
there is no way to exceed that in software; what can be eliminated is the latency
**added by the app** (≤ 1 report interval ≈ 15 ms) and the stutters
(conflict, dying threads, spam).

**Lessons for us:**
- Measure before optimizing (timestamps in the pipeline: read → processing →
  submission), with documented A/B testing (Steam vs BetterJoy v7.1 vs our build).
- Polling thread at high priority, immediate submission for each new report,
  no fixed timers, no GC on the hot path.
- Eliminate the causes of "gaps" (reconnection, conflict, low-battery spam).

## References

- Steamworks: [Steam Input gamepad emulation best practices](https://partner.steamgames.com/doc/features/steam_controller/steam_input_gamepad_emulation_bestpractices)
- Steam Input intercepts HID and injects virtual XInput: [Microsoft Q&A](https://learn.microsoft.com/en-gb/answers/questions/4119027/pro-switch-controller-connects-to-bluetooth-but-wi)
- Steam messing up calibration of Switch BT: [bazzite#3442](https://github.com/ublue-os/bazzite/issues/3442)
- BT reconnection hanging the Steam client: [Steam Community thread](https://steamcommunity.com/app/353370/discussions/2/1815422173049294380/)
- BetterJoy issues: #1063, #588, #754, #630, #954, #667, #643, #678, #358,
  #900, #427, #761, #944, #943 (links inline above).
- ViGEmBus EOL (Nov/2023, trademark conflict; successor VirtualPad):
  [Nefarius EOL statement](https://docs.nefarius.at/projects/ViGEm/End-of-Life/)
- HidHide: [nefarius/HidHide](https://github.com/nefarius/HidHide)
