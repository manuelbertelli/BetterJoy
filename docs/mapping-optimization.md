# Mapping pipeline — simplification candidates (ranked)

Status: accepted (done items implemented; remaining candidates deferred, see
`docs/loop-to-event-audit.md`).

Scope: the path `HID report → Joycon processing → MapToXbox360Input/MapToDualShock4Input
→ OutputController* (ViGEm) → SubmitReport`. Goal: fewer indirections and less
work per report, keeping the mapping as direct as possible. Event-driven where
possible (work happens only for a consumer/on a change).

## Done

| Change | Effect |
|---|---|
| `Joycon.UpdateInput` maps **only the connected virtual output** (`OutDs4.IsConnected()` / `OutXbox.IsConnected()`) | Default setup (Xbox only) no longer builds the DS4 state struct every report, and vice versa |

## Candidates (ranked)

| # | Opportunity | Impact | Effort | Risk | Notes |
|---|---|---|---|---|---|
| 1 | **Skip AHRS/Euler when no motion consumer** — `_AHRS.Update` runs 3× per report (one per IMU packet) and `GetEulerAngles` + `DetectShake` run in `DoThingsWithMotionEachController` unconditionally; consumers: gyro mouse/stick (`ExtraGyroFeature`), gyro sliders (`UseGyroAnalogSliders`), shake (`ShakeInputEnabled`), DSU (raw motion — does not use AHRS) | **medium CPU** on the hot path (the motion loop runs before the button/stick submit) | medium | medium — must confirm each consumer and that `DetectShake` keeps working | Gate: compute AHRS only when `UseGyroAnalogSliders() \|\| (IsPrimaryGyro && ExtraGyroFeature != "none") \|\| ShakeInputEnabled` |
| 2 | **Submit buttons/sticks before motion work** — the 3-packet motion loop (+AHRS) runs before `DoThingsWithButtons()`/`UpdateInput()` | low latency (worst case = motion math time) | medium | medium — triggers may read `_sliderVal` (gyro sliders); needs care or a two-phase update | Alternatively only skip motion work (item 1) |
| 3 | **Unify the two mapping functions** into one neutral state (buttons mask, sticks, triggers) filled once + one renderer per output | architecture/low user impact | medium | low | `MapToXbox360Input` and `MapToDualShock4Input` duplicate button layout logic |
| 4 | **Button batch via `SetButtonsFull(ushort)`** — 13 `SetButtonState` calls → 1 write | tiny CPU | low | low | In ViGEm 2.0.2 `SetButtonsFull` is on the internal `Xbox360Controller` partial, not on `IXbox360Controller`; `Xbox360Button` is a value-type class with `.Value` (id), so a ushort mask can be built manually if the API exposes an open path |
| 5 | **Pool `UdpControllerReport` / pinned buffers** (DSU path only) | medium **only with DSU clients** | medium | medium | already listed in `docs/audit-ranked-8.6.md` item 1 |
| 6 | **`CopyInputFromJoinedController`** per report (no-op for a single Pro controller) | negligible | low | low | leave as is |

## Conclusions

- The hot path itself is already direct: one report → one `Map*` call (now only for
  the connected output) → state diff (`IsEqual`) → `SubmitReport`. No allocations,
  no polling.
- The remaining real CPU on the hot path is the **motion/AHRS work** (item 1) —
  the only candidate with a meaningful, measurable effect for the default setup
  (no gyro features enabled).
- Everything else is cosmetic (item 3) or tiny (item 4).
