# Implementation Plan: Home LED battery indicator

Status: implemented (code + tests green; hardware-validated on an official Pro Controller, USB + Bluetooth — see `tasks.md` Phase 8)

- **Branch**: off `develop` (see `requirements.md`)
- **Issue**: #11 — https://github.com/manuelbertelli/BetterJoy/issues/11
- **Input**: `requirements.md` (feature spec)

> Spec Kit role: **plan** (HOW). The "what" lives in `requirements.md`; the
> executable steps live in `tasks.md`.

## Summary

Add a pure domain policy that decides, from `(settings, battery, charging)`,
which of five LED patterns to show (`Off`, `Steady`, `BlinkSlow`, `BlinkFast`,
`Breathe`), a pure adapter that encodes a pattern into the native `0x38`
subcommand bytes, and a small change to `Joycon` that applies the encoded
pattern only when it changes. Two new config keys feed the policy; `HomeLEDOn`
stays the master switch. No polling: the controller's chip loops the pattern on
its own ("repeat forever"), so the app sends once per transition.

## Technical Context

- **Language / runtime**: C# 11, .NET 11 (Windows desktop).
- **Primary dependencies**: hidapi (HID transport), ViGEm.Client (virtual pad),
  WindowsInput (mapping); existing ports `IControllerDevice` / `IControllerView`.
- **Storage**: none (config via `BetterJoy.dll.config` / `App.config`).
- **Testing**: xUnit (`tests/BetterJoy.Tests`), no hardware needed for the pure layers.
- **Target platform**: Windows 10/11 x64.
- **Performance goal**: zero steady-state work — one subcommand write per pattern
  transition; no per-frame or per-report LED work.
- **Constraints**: event-driven (no polling), hexagonal separation (ADRs 005/006),
  English-only repo content, hardware evidence for any "works" claim.

## Constitution (project rules this design respects)

From `AGENTS.md`:

- Prefer the documented native path; drive commands on events, not polling.
- Read controller parameters from the device; keep gains explicit/configurable.
- Shutdown uses the native power-off command; never hand-clear the LEDs.
- Hexagonal separation (ADRs 005/006): pure domain + adapters.
- Single source of truth; every design doc has a `Status` line.

## Project structure

- **Source**:
  - `BetterJoy/Controller/HomeLightIndicator.cs` (new) — domain policy.
  - `BetterJoy/Controller/HomeLightChoreography.cs` (new) — pure "style" data:
    the eased Breathe frame table, base duration and intensity scaling.
  - `BetterJoy/Hardware/SubCommand/HomeLightPayload.cs` (new) — `0x38` adapter.
  - `BetterJoy/Controller/Joycon.cs` (edit) — orchestration + send-loop.
  - `BetterJoy/Config/ControllerConfig.cs` (edit) — two config keys.
  - `BetterJoy/App.config` (edit) — two config keys + comments.
- **Tests**: `tests/BetterJoy.Tests/HomeLightIndicatorTests.cs`,
  `HomeLightPayloadTests.cs`, `HomeLightOrchestrationTests.cs` (new);
  `ControllerConfigTests.cs`, `ConfigValidationTests.cs` (extend).
- **Docs**: this doc set + `README.md` (Configuration).

## Design

### Domain model (key entities)

All pure, in `BetterJoy.Controller`:

```csharp
public enum HomeLightPattern { Off, Steady, BlinkSlow, BlinkFast, Breathe }

public readonly record struct HomeLightState(HomeLightPattern Pattern, int IntensityPercent);

public readonly record struct HomeLightSettings(bool Enabled, int IntensityPercent, bool BatteryIndicatorEnabled);
```

`HomeLightSettings` is a snapshot of the three config fields (mirrors the
existing `ControllerMappingSnapshot` pattern) so the domain never references
`ControllerConfig`. `BatteryLevel` (`Critical`/`Low`/`Medium`/`Full`/`Unknown`)
is the existing shared value enum the policy consumes.

### Policy — `HomeLightIndicator.Compute`

```csharp
HomeLightState Compute(HomeLightSettings s, BatteryLevel battery, bool charging)
{
    if (!s.Enabled || s.IntensityPercent <= 0) return Off;
    if (charging)                              return Breathe;
    if (s.BatteryIndicatorEnabled && battery == Critical) return BlinkFast;
    if (s.BatteryIndicatorEnabled && battery == Low)      return BlinkSlow;
    return Steady;
}
```

### Truth table (drives the unit test)

`E = Enabled`, `I0 = Intensity==0`, `C = charging`, `L = Low`, `X = Critical`,
`B = BatteryIndicatorEnabled`. First matching row wins.

| # | E | I0 | C | B | battery | Result |
|---|---|----|---|---|---------|--------|
| 1 | ✗ | * | * | * | * | Off |
| 2 | ✓ | ✓ | * | * | * | Off |
| 3 | ✓ | ✗ | ✓ | * | * | Breathe |
| 4 | ✓ | ✗ | ✗ | ✓ | Critical | BlinkFast |
| 5 | ✓ | ✗ | ✗ | ✓ | Low | BlinkSlow |
| 6 | ✓ | ✗ | ✗ | ✓ | Medium/Full/Unknown | Steady |
| 7 | ✓ | ✗ | ✗ | ✗ | * | Steady |

Hardware finding (Phase 8): the charging bit (report byte 2, bit 4) is the
authoritative "still charging" signal — the firmware clears it once the battery
is full. The level cannot be trusted on USB: the controller reports level "Full"
(`raw 0x09` = Full + charging) the whole time it is host-powered, even while it
is actually charging (Linux hid-nintendo reads `battery_charging = bit 4` and
`capacity = bits 5-7` separately). So the policy breathes on `charging` alone and
ends the breathe when the bit clears, never on level == Full.

The `Off` state carries `IntensityPercent = 0` (so an intensity change while off
cannot wake the pattern again); every non-`Off` state carries the configured
intensity clamped to 0–100.

### Wire protocol — `0x38` (SetHomeLight)

Reference: dekuNukem `bluetooth_hid_subcommands_notes.md`, "Subcommand 0x38".

| Byte, nibble | Meaning |
|---|---|
| `x00` high | Number of Mini Cycles (1–15). |
| `x00` low | Global Mini Cycle Duration (8–175 ms; `0` = OFF). |
| `x01` high | LED Start Intensity (`0x0`=0% – `0xF`=100%). |
| `x01` low | Number of Full Cycles (1–15; `0` = repeat forever). |
| `x02` high / low | Mini Cycle 1 / 2 LED Intensity. |
| `x03` high / low | MC1 transition steps / MC1 hold multiplier. |
| `x04` high / low | MC2 transition steps / MC2 hold multiplier. |
| `x05` high / low | MC3 / MC4 LED Intensity. |
| `x06` high / low | MC3 transition steps / MC3 hold multiplier. |

Rules: full cycles `0` = repeat forever. Each fade/duration byte's **high**
nibble is the number of PWM transition steps (`0` = instant), each step lasting
the global mini-cycle duration; its **low** nibble is the hold multiplier
(`0` = 12.5 ms, `n` = `n × global duration`).

Let `N = IntensityToNibble(intensityPercent)`.

- **Steady(N)** — today's payload with `0xF` → `N` in **both** intensity nibbles:

  `[ 0x0F, (N<<4)|0x00, (N<<4)|0x00, 0x11 ]`

  Hardware finding (Phase 8): with 0 mini cycles the controller plays mini
  cycle 1 once and then rests at the start intensity. Leaving MC1 at `0xF`
  made the ring flash 100% for one 175 ms cycle before settling at `N`; MC1
  must carry `N` too.

- **Off**:

  `[ 0x0F, 0x00, 0x00, 0x11 ]`

- **Blink(N, base, onTicks, offTicks)** — 2 mini cycles:

  `[ 0x2F, (N<<4)|0x00, (N<<4)|0x00, 0x08, 0x02 ]` (slow, base `0xF`)

  `[ 0x28, (N<<4)|0x00, (N<<4)|0x00, 0x02, 0x02 ]` (fast, base `0x8`)

Hardware finding (Phase 8): the count nibble is the mini-cycle count directly
— `1` left the ring solid on (one cycle, no blink); `2` blinks. Slow: ~1.5 s
on / ~375 ms off (nominal); fast: ~200 ms / ~200 ms (nominal). A 1-tick hold
stayed solid on hardware at 100 ms and 150 ms (the reference's "x0=x1=x1" hold
minimum); 2 ticks renders at any base, down to the minimum base `0x1` (25 ms, a
20 Hz strobe). Fast uses 2/2 ticks at base `0x8` (200 ms).

- **Breathe(N)** — natural breath: 10 chained mini cycles (base `0x8` ≈ 100 ms)
  with distinct slopes for the shorter, stronger inhale and the longer, softer
  exhale:

  | Frames | Phase | Ticks | Hold | Shape (level of 15) |
  |---|---|---|---|---|
  | 1–5 | Inhale | 14 (~1.4 s) | 1 (~0.1 s) top | 1, 4, 11, 14, 15 |
  | 6–10 | Exhale | 24 (~2.4 s) | 2 (~0.2 s) bottom | 14, 10, 4, 1, 0 |

  Each frame is (level, transitionSteps, holdTicks); levels scale with `N` as
  `round(N × level / 15)`. Cycle = ~4.1 s (~15 breaths/min). Hardware finding
  (Phase 8): the fade nibble is a **step count**, not a duration multiplier —
  `2` gave a visible 3-level staircase; `15` is the maximum per frame. Multiple
  frames with different (level ÷ steps) slopes give the eased curve.

  Golden bytes at N=15: `A8 00 14 20 30 BE 40 30 FE 21 40 A4 60 60 10 50 32`.

  Start intensity must be **0**, the end of the exhale: the controller
  re-applies it at the start of every full cycle. With `start = N` the loop
  snapped back to `N` and only the fade-out was visible. The count nibble
  carries the frame count (10); if the firmware reads it as count−1, the extra
  frame is all-zero and harmless.

### Timings (named constants; tuned on hardware)

| Pattern | Parameter | Value | ~ms |
|---|---|---|---|
| Blink slow | base / on / off | 0xF / 8 / 2 | ~187.5/tick → ~1500 / ~375 |
| Blink fast | base / on / off | 0x8 / 2 / 2 | ~100/tick → ~200 / ~200 |
| Breathe | base duration | 0x8 | ~100 per PWM step |
| Breathe | inhale | 14 ticks | ~1400 + 100 hold |
| Breathe | exhale | 24 ticks | ~2400 + 200 hold |

Blink slow base = `0xF` (~187.5 ms, 8/2 ticks), fast base = `0x8` (~100 ms,
2/2 ticks); Breathe uses the same base `0x8` (~100 ms). The full Breathe frame
list is the table above.

Schematic (not to scale):

```
Steady    ████████████████████████████████
BlinkSlow ████████████____████████████____  (~1.5 s on / ~375 ms off)
BlinkFast ████__████__████__████__████      (~200 ms on / ~200 ms off)
Breathe   ▁▂▄▆█▆▄▂▁▁▂▄▆█▆▄▂▁                (~4.1 s cycle)
```

### Hexagonal layering

| Layer | Piece | Namespace | Depends on |
|---|---|---|---|
| Domain (pure policy) | `HomeLightPattern`, `HomeLightState`, `HomeLightSettings`, `HomeLightIndicator` | `BetterJoy.Controller` | `BatteryLevel` |
| Style (pure) | `HomeLightChoreography` — Breathe frames, base duration, level scaling | `BetterJoy.Controller` | — |
| Protocol adapter (pure) | `HomeLightPayload` | `BetterJoy.Hardware.SubCommand` | `HomeLightState`, `HomeLightChoreography` |
| Orchestration | `Joycon.SetHomeLight(HomeLightState)` | `BetterJoy.Controller` | domain + style + adapter + `ControllerTransport` |
| Config | `ControllerConfig`, `App.config` | `BetterJoy.Config` | — |

Call flow (inward): config → `HomeLightSettings` → `HomeLightIndicator.Compute`
→ `HomeLightState` → `HomeLightChoreography` → `HomeLightPayload.Write` →
`ControllerTransport.Subcommand(SetHomeLight, bytes)`.

The split keeps tuning (how a pattern looks/timing) apart from the wire layout
(how the 0x38 nibbles pack): `HomeLightPayload` only packs frames.

### Threading & event flow

- **Input/receive thread** parses reports → `GetBatteryInfos` →
  `BatteryChanged()` / `ChargingChanged()` (the detection).
- **Send thread** (`SendCommands`) writes the Home LED subcommand (`0x38`) and
  the rumble-only report (`0x10`) on the steady-state path; it waits on a
  semaphore (≤50 ms idle tick) and recomputes/applies the LED state on wake.
  (ACK-waiting subcommands are written by the receive thread under the same
  `_transport.Lock`.)
- `BatteryChanged()`/`ChargingChanged()` release the wake signal; the semaphore
  release/acquire is the memory barrier so the send thread sees the new values.
  `ApplyConfig()` also releases it when one of the three LED config fields changed.
- `_lastHomeLightState` holds the last state applied (null before the Ready
  event, so the first iteration always writes once). Before the first Home LED
  write, `SendCommands` waits on `_batteryReported` (set by `GetBatteryInfos`
  on the receive thread, bounded by a 1 s timeout): the first `0x38` write
  already carries the real battery state, instead of a steady default followed
  by the real pattern back-to-back (which the controller could drop after a
  power-off reconnect).
- The fade/blink animation itself runs on the **controller chip** (PWM loop),
  not on any app thread — hence no polling.

Sequence (Low while idle): receive thread sets `Battery=Low` → releases signal →
send thread wakes → `Compute → BlinkSlow` → differs from last → one `0x38` write
→ store state.

```mermaid
sequenceDiagram
    autonumber
    participant RX as Receive thread
    participant TX as Send thread
    participant LK as _transport.Lock
    participant C as Controller

    RX->>RX: parse report -> detect battery/charging
    RX-->>TX: BatteryChanged / ChargingChanged -> _rumbleSignal.Release
    Note over TX: first iteration waits on _batteryReported (<= 1 s)
    TX->>TX: HomeLightIndicator.Compute(settings, battery, charging)
    alt pattern changed
        TX->>LK: acquire
        TX->>C: SetHomeLight (0x38)
        TX->>LK: release
    else unchanged
        Note over TX: no write (controller keeps looping current pattern)
    end
```

### Config design

```csharp
public int HomeLEDIntensity = 100;          // 0-100, clamped after parse
public bool BatteryIndicatorEnabled = true; // battery-aware blink/breathe
```

`Update()` parses then clamps `HomeLEDIntensity` to 0–100. `IntensityToNibble`
clamps again defensively (0→0, ≥100→`0xF`, else `round(p×15/100)`).

## Risks / trade-offs

| Risk | Mitigation |
|---|---|
| USB may not animate mini cycles (see `0x30` "flashing = always-on" caveat) | Hardware check; fallback to steady on USB if animation does not play. |
| Fade/duration multipliers look wrong on hardware | Constants are named/centralized; tuned during validation. |
| Shorter `0x38` payload ignored by some firmware | Keep the proven 4-byte Steady/Off; only blink/breathe extend it. |
| Regression to current LED behavior | Default path byte-identical to today; SC-001/SC-007 cover it. |
| Cross-thread read of battery/charging | Semaphore barrier (§threading). |

## Alternatives considered

| Alternative | Rejected because |
|---|---|
| Re-send blink on a host timer | Violates "no polling"; the chip already loops the pattern. |
| Expose pulse speeds as config | Scope creep for v1; fixed constants per the user's choice. |
| Reuse `0x30` player lights | Wrong LED (the four green player lights, not the Home ring). |
| Encode inside the domain policy | Leaks `0x38` nibbles into the domain. |
| A settings UI | Out of scope; config-file-only matches the existing pattern. |

## Testing strategy

- **Unit (no hardware)**: policy truth table, `IntensityToNibble`, golden payload
  bytes per pattern, config defaults/clamping.
- **Orchestration (no hardware)**: `HomeLightOrchestrationTests` drives the real
  `Joycon.SendCommands` loop against the fake HID device and asserts exactly one
  `0x38` write per transition (Ready, battery level, charging), none on an
  unchanged state, and none for controllers without a Home ring.
- **Characterization**: the existing characterization tests must stay green (the
  default path is byte-identical).
- **Hardware gate**: the validation matrix lives in `tasks.md` (final phase),
  executed on an official Pro Controller over USB and Bluetooth with logs.

## Backward compatibility

Default `HomeLEDOn=true` + `HomeLEDIntensity=100` + `BatteryIndicatorEnabled=true`
reproduces today's steady-100% behavior byte-for-byte on the Ready event. New keys
fall back to defaults when absent; no migration.
