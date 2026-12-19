# ADR-001 — Code base: fork of the LTS line (s5bug → d3xMachina)

**Status:** accepted (2026-12-19)
**Context:** we need a modernizable Switch mapper, under a permissive
license, with fewer bugs than the official BetterJoy v7.1 (stagnant since 2019,
597 open issues).

## Decision

Fork of BetterJoy based on **s5bug/master** (`be4af07`), which is a
superset of **d3xMachina/master** (`1b13a1a7`, LTS v8.5 line with releases
and tracker) + 2 own commits (merge of the LTS line + "Minus → Share" option).
The chosen base is `net10.0-windows`, uses hidapi (fork with hotplug),
ViGEmBus via Nefarius.ViGEm.Client 2.0.1 (local fork) and HidHide.

## Criteria considered

| Criterion | Davidobot upstream | d3xMachina | s5bug |
|---|---|---|---|
| Last activity | Jul/2024 (3 isolated commits) | Jun/2026 | Aug/2026 |
| .NET | Framework 4.6.1 | 10 | 10 |
| Reconnection via hotplug | no | yes | yes |
| HidHide (replaces HIDGuardian) | no | yes | yes |
| Factory calibration (SPI) | partial | yes | yes |
| Deadzone/range/anti-deadzone | no | yes | yes |
| Releases + issue tracker | v7.1/2019 | v8.5.0a + 13 issues | no own releases |
| Auditable history | — | 439 commits above upstream | +2 |

## Consequences

- We keep the 3 remotes (`upstream`, `d3xmachina`, `s5bug`) to port fixes:
  **mandatory**: `b671563` (#1145, crash with rumble off) and, if applicable,
  `461f5f8` (#954, StickScalingFactor — check overlap with the new
  deadzone/range controls) and `8890b05` (#1138, N64 — the fork claims to
  already support N64; validate).
- Build without Visual Studio: native DLLs via official release (hidapi) and via
  the ViGEm.NET fork history (ViGEmClient); see `scripts/bootstrap-build.ps1`.
- All MIT credits preserved (`NOTICE`, license headers).
- The security audit of the diffs is in `docs/security-audit.md`.

## Rejected alternatives

- **Project from scratch:** would reimplement 8 years of protocol (JoyCons, pairing,
  gyro/DSU, rumble, SNES/N64) with no functional gain; it would only make sense to
  change stacks (e.g., Rust) — cost not justified by the objective.
- **d3xMachina as direct base:** identical to s5bug minus 2 useful commits;
  keeping s5bug gives the same content with fewer ports.
