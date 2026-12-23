# Implementation Plan: Home LED battery indicator

Status: accepted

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
  - `BetterJoy/Hardware/SubCommand/HomeLightPayload.cs` (new) — `0x38` adapter.
  - `BetterJoy/Controller/Joycon.cs` (edit) — orchestration + send-loop.
  - `BetterJoy/Config/ControllerConfig.cs` (edit) — two config keys.
  - `BetterJoy/App.config` (edit) — two config keys + comments.
- **Tests**: `tests/BetterJoy.Tests/HomeLightIndicatorTests.cs`,
  `HomeLightPayloadTests.cs` (new); `ControllerConfigTests.cs`,
  `ConfigValidationTests.cs` (extend).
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

### Wire protocol — `0x38` (SetHomeLight)

Reference: dekuNukem `bluetooth_hid_subcommands_notes.md`, "Subcommand 0x38".

| Byte, nibble | Meaning |
|---|---|
| `x00` high | Number of Mini Cycles (1–15). |
| `x00` low | Global Mini Cycle Duration (8–175 ms; `0` = OFF). |
| `x01` high | LED Start Intensity (`0x0`=0% – `0xF`=100%). |
| `x01` low | Number of Full Cycles (1–15; `0` = repeat forever). |
| `x02` high / low | Mini Cycle 1 / 2 LED Intensity. |
| `x03` high / low | MC1 fade / MC1 duration multiplier. |
| `x04` high / low | MC2 fade / MC2 duration multiplier. |
| `x05` high / low | MC3 / MC4 LED Intensity. |
| `x06` high / low | MC3 fade / MC3 duration multiplier. |

Rules: full cycles `0` = repeat forever; duration = `GlobalDuration_ms ×
multiplier`; multiplier `0` behaves as `1`; fade uses a PWM ramp, `0` = instant.

Let `N = IntensityToNibble(intensityPercent)`.

- **Steady(N)** — today's payload with `0xF` → `N`:

  `[ 0x0F, (N<<4)|0x00, 0xF0, 0x11 ]`

- **Off**:

  `[ 0x0F, 0x00, 0x00, 0x11 ]`

- **Blink(N, onMult, offMult)** — 2 mini cycles:

  `[ 0x2F, (N<<4)|0x00, (N<<4)|0x00, onMult, offMult ]`

- **Breathe(N)** — 3 mini cycles (hold → fade out → fade in):

  `[ 0x3F, (N<<4)|0x00, (N<<4)|0x00, hold, (fade<<4)|dim, (N<<4)|0x00, (fade<<4)|dim ]`

### Timings (named constants, pending hardware tune)

| Pattern | Parameter | Multiplier | ~ms |
|---|---|---|---|
| Blink slow | on / off | 3 / 3 | ~525 / ~525 |
| Blink fast | on / off | 1 / 1 | ~175 / ~175 |
| Breathe | hold | 6 | ~1050 lit |
| Breathe | fade | 2 | ~350 fade |
| Breathe | dim | 1 | ~175 dim |

Global duration = `0xF` (175 ms).

### Hexagonal layering

| Layer | Piece | Namespace | Depends on |
|---|---|---|---|
| Domain (pure policy) | `HomeLightPattern`, `HomeLightState`, `HomeLightSettings`, `HomeLightIndicator` | `BetterJoy.Controller` | `BatteryLevel` |
| Protocol adapter (pure) | `HomeLightPayload` | `BetterJoy.Hardware.SubCommand` | `HomeLightState`, `BitWrangler` |
| Orchestration | `Joycon.SetHomeLight(HomeLightState)` | `BetterJoy.Controller` | domain + adapter + `ControllerTransport` |
| Config | `ControllerConfig`, `App.config` | `BetterJoy.Config` | — |

Call flow (inward): config → `HomeLightSettings` → `HomeLightIndicator.Compute`
→ `HomeLightState` → `HomeLightPayload.Write` → `ControllerTransport.Subcommand(SetHomeLight, bytes)`.

### Threading & event flow

- **Input/receive thread** parses reports → `GetBatteryInfos` →
  `BatteryChanged()` / `ChargingChanged()` (the detection).
- **Send thread** (`SendCommands`) is the only writer of subcommands; it waits on
  a semaphore (≤50 ms idle tick) and recomputes/applies the LED state on wake.
- `BatteryChanged()`/`ChargingChanged()` release the wake signal; the semaphore
  release/acquire is the memory barrier so the send thread sees the new values.
- The fade/blink animation itself runs on the **controller chip** (PWM loop),
  not on any app thread — hence no polling.

Sequence (Low while idle): receive thread sets `Battery=Low` → releases signal →
send thread wakes → `Compute → BlinkSlow` → differs from last → one `0x38` write
→ store state.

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
- **Characterization**: the existing characterization tests must stay green (the
  default path is byte-identical).
- **Hardware gate**: the validation matrix lives in `tasks.md` (final phase),
  executed on an official Pro Controller over USB and Bluetooth with logs.

## Backward compatibility

Default `HomeLEDOn=true` + `HomeLEDIntensity=100` + `BatteryIndicatorEnabled=true`
reproduces today's steady-100% behavior byte-for-byte on the Ready event. New keys
fall back to defaults when absent; no migration.
