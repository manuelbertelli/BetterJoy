# Release notes — BetterJoy 8.6.0 (improved community line)

Status: implemented (released as v8.6.0).

Fork of the LTS line ([s5bug](https://github.com/s5bug/BetterJoy) /
[d3xMachina](https://github.com/d3xMachina/BetterJoy), v8.5) with fixes
validated on real hardware (official Pro Controller, USB and Bluetooth).

## Fixes

**Reconnection (USB and BT)**
- USB attach on the 1st attempt: handshake first (0x80 0x02), retry on the 2nd
  post-baud handshake, and **MAC via subcommand 0x02 (device info)**, the same
  path as the hid-nintendo driver (the legacy 0x01 command answered
  inconsistently and forced a reset + re-enumeration).
- Reconnection loop protection: 3 failures in 30s pause the attempts
  (reproduced with another app holding the controller).
- No HCI reset on Bluetooth attach (it turned the controller off — symptom of
  LTS issue #18).
- Real deadline (1s) instead of 10 fixed attempts for command responses.

**Analog stick calibration**
- Chip factory calibration parser fixed: per-slot layout according to the
  protocol documentation (left: max/max/center/center/min/min;
  right: center/center/min/min/max/max), without the wrong inherited rotation.
- Right stick deadzone now uses the stick itself.
- Hardware validation: min/max measured vs. chip with error ≤4%.
- 4 parser regression unit tests.

**Home LED**
- LED **steady at 100%** (like native/Steam), sent only once on the Ready
  event — the old format pulsed at 6% with continuous keepalive.
- Single `Shutdown()` routine (home light → player LEDs → native HCI 0x00
  power-off, chained on the controller's ACKs) shared by three triggers:
  closing the app, **holding Home for 1.5s**, and **inactivity**
  (`PowerOffInactivity`, default 5 min).

**Rumble**
- Configurable gain `RumbleStrength` (default 0.5) — the fork's overall gain
  was much stronger than native.
- Event-driven queue (wakes on enqueue; idle CPU ~0%).
- Suppression of the Windows/ViGEm probing burst during the first 2s — silent
  connection and shutdown.

**Latency**
- Event-driven report reading (blocking in the kernel instead of
  non-blocking + sleep 5ms). The unmeasured `AboveNormal` receive-thread
  priority was dropped in the rebase.
- Measured pipeline: **0.01–0.05 ms p95** (the floor is the controller's rate:
  ~15 ms/report on BT, ~8–16 ms on USB — same as Steam).

**Security and maintainability**
- Security audit of all components (forks, binaries, drivers):
  verdict CLEAN, hashes documented in `docs/security-audit.md`.
- ADR-003 project rule: documented native path, no compensations —
  every fix removed code instead of stacking it.
- Polling/spin scan in `docs/polling-audit.md`.

## Distribution

Two formats (choose as appropriate):

| File | Requirement | When to use |
|---|---|---|
| `BetterJoy-8.6.0-win-x64.zip` (~10.6 MB) | .NET 11 Desktop Runtime (`winget install Microsoft.DotNet.DesktopRuntime.11`) | Recommended: compatible with Smart App Control |
| `BetterJoy-8.6.0-win-x64-selfcontained.zip` (~85.8 MB) | none | "Download and run" on machines without SAC |

Both include the drivers (`Drivers\ViGEmBus...` and `Drivers\HidHide...`) and
the `NOTICE`. Full installation in `README.md`.

## Credits

Base: BetterJoy © David Khachaturov (MIT) and the community LTS line
(d3xMachina, s5bug and contributors). Fixes in this version were validated with
the user's Pro Controller, following the rule "controller parameters read
directly from the chip, without artificial recalibrations".

## Base

Rebased onto the upstream from 19/12/2026 (d3xMachina 2a924fa): .NET 11 +
blocking HID reading with interrupt (hidapi 0.16). The framework-dependent zip
requires .NET 11 Desktop Runtime; the self-contained one does not need a runtime.
