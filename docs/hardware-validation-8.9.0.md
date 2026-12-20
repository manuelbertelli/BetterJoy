# Hardware validation — 8.9.0 (hexagonal refactor, issue #5)

Status: implemented (Pro Controller USB + Bluetooth and rumble validated 2026-12-20; gyro/Joy-Con/retro/third-party remain test-only)

Coverage record for the hexagonal refactor shipped in 8.9.0 (#5). The refactor
is behavior-preserving (verbatim moves) and covered by 121 characterization
tests, but per the working agreement a path is only claimed to work with
evidence: a log, a test, or real hardware (official Pro Controller, USB and
Bluetooth).

## Coverage matrix

| Path | Validation |
|---|---|
| Pro Controller — USB | hardware-validated (2026-12-20) |
| Pro Controller — Bluetooth | hardware-validated (2026-12-20) |
| Pro Controller — USB↔BT switch | hardware-validated (2026-12-20) |
| Rumble (XInput + DS4) | hardware-validated (2026-12-20) |
| Gyro (mouse / sliders / reset_mouse) | test-only (not exercised on hardware) |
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

- ✅ **USB↔BT switch** — several cycles OK. `Could not connect. (set report mode)`
  once per USB→BT fallback is the documented ADR-004 fail-fast (not a regression).
- ✅ **Rumble** — no connect burst in the first 2s; in-game rumble OK (XInput + DS4).
- ✅ **Attach** — calibration dump + player LED / report mode / Home light applied
  on every connect.
- ✅ **Power-off + watchdog** — Home-hold power-off (HCI 0x00) and reconnect OK.
- ✅ **Report pipeline** — `LogDebug.txt` (DebugType=all) showed raw sticks
  streaming and `Pipeline latency (read->submit) ms: avg=0.01`.
- ⚠️ **Not exercised:** gyro-mouse / `reset_mouse`, Joy-Con, retro, third-party.

Rapid USB↔BT switching can leave the controller "dead" until an app relaunch:
pre-existing loop-protection (`MaxAttachFailures` 3/30s) plus the ADR-004 "arrived
does not re-fire" behavior. Reproduced and confirmed not a regression of this refactor.

## Build / test (for reference)

```
& "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe" test tests\BetterJoy.Tests\BetterJoy.Tests.csproj -c Release -p:NuGetAudit=false
```

## Evidence

- Manual run 2026-12-20 (official Pro Controller, USB + Bluetooth).
- Verbose log observed in `BetterJoy/bin/Release/net11.0-windows/LogDebug.txt`
  (DebugType=all): raw sticks + `Pipeline latency (read->submit) ms: avg=0.01`.
