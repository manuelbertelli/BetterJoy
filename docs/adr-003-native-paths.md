# ADR-003 — Principle: documented native path, without compensations

**Status:** accepted (2026-12-19, proposed by the user and validated 4× in the project)

## Context

Legacy code inherited from BetterJoy (v7.1 and forks) carries layers of compensation
over incorrect accesses to the controller protocol: retries, keepalives,
timers, and wrong decodings. Every "bug" we have fixed so far followed the
same pattern: **the fix was to remove the compensation and use the documented
native path**, not to stack more code.

Examples in the project:

| Symptom | Root cause | Fix |
|---|---|---|
| MAC failed on the 1st connection (required HCI reset + re-enumeration) | Used USB command 0x01, which the controller answers inconsistently | Subcommand 0x02 (device info), as in hid-nintendo — 3/3 connections on the 1st attempt |
| Right stick with impossible ranges (max < min) | Parser with mod-9 rotation + wrong field order | Correct per-slot decoding (dekuNukem) — error ≤4% vs. physical |
| Home LED off/pulsing | Pulsing format that expires (6% intensity, 15 cycles) + 1.25s keepalive to compensate | Permanent 100% format (one command, does not expire) |
| LED did not light without keepalive | Sent during attach (controller still initializing) | Sent **on the Ready event** (1st iteration of the send thread), only once |

## Decision (project rule)

1. **Use the documented native path** (hid-nintendo, dekuNukem, protocol
   notes) as the primary source — not the legacy code.
2. **Commands on transitions/events, not on timers/retries**: one command per
   state change (connect, disconnect, config changed). If a command is
   swallowed, the problem is the *timing*, not the *repetition*.
3. **When encountering a compensation** (retry, keepalive, magic delay, obscure
   fallback): investigate the root cause and remove it; keep the compensation only if
   there is evidence (log/hardware) that the controller requires it.
4. **No "invented parameters"**: controller values are read from the controller
   itself (SPI); adaptation gains (e.g., RumbleStrength) must be explicit,
   configurable, and documented as adaptation, never presented as
   native.
5. Before accepting a fix: ask "am I fixing the bug or
   compensating for a wrong implementation?" — if it is the latter, replace the
   implementation.

## Consequences

- Review the legacy code from this angle (e.g., rumble paths, report
  mode, HCI reset over BT — where the reset turns the controller off, a symptom of the fork's
  issue #18).
- Each removal of a compensation must be validated on real hardware before
  committing.
