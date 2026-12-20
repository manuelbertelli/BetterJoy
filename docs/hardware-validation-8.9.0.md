# Hardware validation — 8.9.0 (hexagonal refactor, issue #5)

Status: draft (checklist ready; awaiting Pro Controller USB + Bluetooth validation)

Coverage record for the hexagonal refactor shipped in 8.9.0 (#5). The refactor
is behavior-preserving (verbatim moves) and covered by 121 characterization
tests, but per the working agreement a path is only claimed to work with
evidence: a log, a test, or real hardware (official Pro Controller, USB and
Bluetooth).

## Coverage matrix

| Path | Validation |
|---|---|
| Pro Controller — USB | pending hardware |
| Pro Controller — Bluetooth | pending hardware |
| Pro Controller — USB↔BT switch | pending hardware |
| Joy-Con — join/split, single-horizontal | test-only (no hardware available) |
| N64 / SNES / NES / Famicom | test-only (no hardware available) |
| Third-party (custom VID/PID) | test-only (no hardware available) |

## Gate checklist (Pro Controller, USB + Bluetooth)

Run in order; note `ok` or the failure + the last log block for each.

1. **USB↔BT switch** (ADR-004): pair over Bluetooth, then plug USB → one entry,
   same slot/LED, no phantom slot; unplug USB → falls back to Bluetooth (the
   re-open is what makes the controller re-enumerate and answer).
2. **Rumble** (`ControllerTransport` dedupe): no "connect burst" in the first 2s;
   in-game rumble works on both transports.
3. **Attach** (subcommand + ACK + SPI): calibration dump succeeds on connect;
   player LED, report mode and Home light apply.
4. **Power-off + watchdog**: Home-hold (~1.5s), inactivity (`PowerOffInactivityMins`)
   and app-close power the controller off natively (HCI 0x00); unplug/replug
   reconnects without a drop loop.
5. **Smoke**: buttons/sticks/triggers/dpad, gyro-mouse + `reset_mouse`,
   battery/charging/tooltip, controller list add/remove, DS4 and XInput output.

## Result

- All items green → set this doc `Status: implemented` and record the log.
- Any failure → set this doc `Status: blocked` and record the failing item + log.

## Build / test (for reference)

```
& "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe" test tests\BetterJoy.Tests\BetterJoy.Tests.csproj -c Release -p:NuGetAudit=false
```

## Evidence

- (to be filled after the hardware run — log excerpt or link to the release note)
