# AGENTS.md — Working agreement for this repository

Standing rules for any agent working in this repo (BetterJoy 8.6+, community
line on top of the d3xMachina/s5bug LTS). The user asked that these rules be
followed proactively, without having to ask one by one.

## Before ANY release, push or tag
1. `git fetch --all` and compare with upstream (`d3xmachina/master`,
   `s5bug/master`, `upstream/master`). If upstream moved, rebase/integrate
   BEFORE publishing.
2. Run build + tests (`dotnet test tests/BetterJoy.Tests`).
3. Make sure the artifacts (zips) were produced from the committed code.

## Before claiming an optimization or "there is nothing else to improve"
1. Cross-check against the canonical references: `hid-nintendo` (Linux
   kernel), dekuNukem (spi_flash_notes, bluetooth_hid_notes), the upstream
   itself.
2. Measure before/after (latency logs, gaps, CPU) and report the number.
3. Never change a parameter without evidence (thread priority, timeouts,
   gains): the ADR-003 rule is to **remove compensations**, not to stack them.
4. Deliver a **ranked list** of the remaining opportunities (impact, effort,
   risk) instead of stopping at the first "it works".

## Code principles (ADR-003)
- Documented native path > compensation (retry/keepalive/timer).
- Commands on **events/transitions**, not timers.
- Controller parameters (calibration, deadzone, range) are **read from the
  chip**; adaptation gains (e.g. RumbleStrength) are explicit and configurable.
- `Shutdown(reason)` is the shutdown event (app close via `AutoPowerOff`, Home
  1.5s, inactivity): it logs the reason and calls `PowerOff()` — the native
  `SetHCIState 0x00` command. No manual LED clearing.
- Every protocol bug fix gets a regression test when possible.

## Validation
- Only claim something works with evidence: log, test, or the user on real
  hardware (official Pro Controller, USB and BT).
- At the end of each phase, update `docs/` (ADR, latency, audit) and the
  README; record real pending items.

## Publishing
- Builds stay out of git (Release assets); the repo keeps source + docs.
- Version and notes in `docs/release-notes-*.md`; annotated tag `vX.Y.Z`.
- SAC: binaries are unsigned; the future signing plan is the SignPath
  Foundation (see README).
