# Feature Specification: Home LED battery indicator

Status: implemented (code + tests green; hardware-validated on an official Pro Controller, USB + Bluetooth — see `tasks.md` Phase 8)

- **Feature Branch**: off `develop` (created when implementation starts)
- **Milestone**: 8.10.0
- **Issue**: #11 — https://github.com/manuelbertelli/BetterJoy/issues/11
- **Created**: 2026-12-22
- **Input**: "Battery indicator on the Home LED ring — slow blink when low, fast
  blink when critical, breathing while charging; configurable intensity
  (default 100%) and a toggle for the indicator."

> Spec Kit role: **spec** (WHAT / WHY). Implementation detail lives in
> `design.md` (plan) and `tasks.md` (steps). Nothing here prescribes how.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Default behavior is unchanged (Priority: P1)

The Home LED stays steady at 100% for users who change nothing.

**Why this priority**: it is the no-regression guarantee; if it breaks, every
existing user is affected.

**Independent Test**: connect a Pro Controller with a fresh config and observe
the LED on the Ready event.

**Acceptance Scenarios**:
1. **Given** a fresh config (no new keys), **when** the controller connects,
   **then** the LED is steady at 100%.

### User Story 2 - Low battery blinks slowly (Priority: P1)

The LED blinks slowly while the battery is low and not charging.

**Why this priority**: it is the primary value of the feature — a persistent,
glanceable low-battery signal.

**Independent Test**: with the indicator enabled, bring the battery to Low (not
charging) and observe the blink rate.

**Acceptance Scenarios**:
1. **Given** the indicator is enabled and the battery is Low (not charging),
   **when** the level becomes Low, **then** the LED blinks slowly.

### User Story 3 - Critical battery blinks fast (Priority: P1)

The LED blinks faster when the battery is critical.

**Why this priority**: urgency must be distinguishable from "low".

**Independent Test**: with the indicator enabled, bring the battery to Critical
(not charging) and compare the blink rate against Low.

**Acceptance Scenarios**:
1. **Given** the indicator is enabled and the battery is Critical (not
   charging), **when** the level becomes Critical, **then** the LED blinks fast.

### User Story 4 - Charging breathes (Priority: P1)

While charging, the LED "breathes" (stays lit, fades out, fades in, repeats).

**Why this priority**: it completes the state coverage and is the one smooth
animation, so it is worth getting right early.

**Independent Test**: plug the controller in and observe the breathing pattern.

**Acceptance Scenarios**:
1. **Given** the controller is charging, **when** charging begins, **then** the
   LED breathes.

### User Story 5 - Brightness is configurable (Priority: P2)

The user can set the LED brightness as a percentage, default 100%.

**Why this priority**: comfort in dark rooms; cosmetic, not safety-critical.

**Independent Test**: set the intensity key to a non-default value and confirm
the LED dims (steady and blink/breathe lit phase).

**Acceptance Scenarios**:
1. **Given** the intensity is set to 40, **when** the value is applied, **then**
   the LED lights at roughly 40% brightness.

### User Story 6 - Indicator can be disabled (Priority: P2)

The user can turn off only the battery indicator, keeping a steady light.

**Why this priority**: some users want a plain light, not a signal.

**Independent Test**: disable the indicator and observe the LED stays steady
even at Critical.

**Acceptance Scenarios**:
1. **Given** the indicator is disabled and the battery is Critical, **when** the
   level changes, **then** the LED stays steady at the configured intensity.

### User Story 7 - Light can be turned off (Priority: P2)

The user can turn the Home LED off entirely.

**Why this priority**: some users do not want the light at all.

**Independent Test**: turn the light off and confirm it stays dark across
battery/charging changes.

**Acceptance Scenarios**:
1. **Given** the light is off, **when** battery/charging changes, **then** the
   LED stays off.

### User Story 8 - Unsupported controllers are unaffected (Priority: P3)

Controllers without a Home ring (left Joy-Con, third-party) behave as today.

**Why this priority**: must not regress devices that lack the LED.

**Independent Test**: connect an unsupported controller and confirm no LED write
and no error.

**Acceptance Scenarios**:
1. **Given** a controller without a Home ring, **when** battery/charging
   changes, **then** no LED command is sent and nothing errors.

### Edge Cases

| # | Scenario | Expected |
|---|---|---|
| E1 | Light off but indicator on | The light stays off (off wins). |
| E2 | Intensity set to 0 | Equivalent to off. |
| E3 | Critical ↔ Low flicker | Correct blink re-applied only on a real level change; no extra writes otherwise. |
| E4 | Charging while Critical | Charging (breathe) takes precedence over blink. |
| E5 | Full battery on USB while still charging (controller reports level Full, raw `0x09`) | Breathe until the charging bit clears, then steady. |
| E6 | Unknown battery level | Steady (safe default). |
| E7 | Out-of-range intensity value | Clamped to 0–100; invalid value falls back to 100 with a warning. |
| E8 | Multiple controllers | Each controller's LED reflects its own state independently. |
| E9 | App suspend/resume | Pattern persists; re-applied only if the state changed while suspended. |
| E10 | Intensity changed to a lower value | LED settles directly at the new intensity; no full-brightness flash first. |
| E11 | USB unplug while charging | The controller keeps the last (breathe) pattern on its own until it reconnects over Bluetooth; the app then sends the not-charging pattern (one write). No command can be delivered during the transport gap. |

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: The Home LED master switch (`HomeLEDOn`) keeps its current meaning (default on).
- **FR-002**: The user can set LED brightness (`HomeLEDIntensity`) from 0 to 100%, default 100.
- **FR-003**: Brightness 0 turns the light off (equivalent to the master switch off).
- **FR-004**: A toggle (`BatteryIndicatorEnabled`, default on) enables the battery-aware patterns.
- **FR-005**: When none of low/critical/charging applies, the LED is steady at the configured intensity.
- **FR-006**: At battery Low (not charging) the LED blinks slowly.
- **FR-007**: At battery Critical (not charging) the LED blinks fast.
- **FR-008**: While charging, the LED breathes.
- **FR-009**: Pattern priority is fixed: off → charging → critical → low → steady. The charging bit clearing (the firmware's signal that charging finished) ends the breathe.
- **FR-010**: With the indicator disabled, the LED is steady at the configured
  intensity for every battery level (charging still breathes, per FR-008/FR-009).
- **FR-011**: The LED runs its pattern on the controller itself; the app re-sends only when the desired pattern changes.
- **FR-012**: Controllers without a Home ring are never sent LED commands.
- **FR-013**: Unknown battery level shows steady.
- **FR-014**: Config changes apply without restarting the app.
- **FR-015**: Player LEDs, the low-battery notification, and shutdown behavior are unchanged.
- **FR-016**: The blink/breathe "lit" phase uses the configured intensity (not always 100%).

### Config surface (user-facing keys)

| Key | Meaning | Default |
|---|---|---|
| `HomeLEDOn` | Master switch for the Home LED. | `true` |
| `HomeLEDIntensity` | Brightness 0–100%; 0 = off. | `100` |
| `BatteryIndicatorEnabled` | Enables blink/breathe by battery state. | `true` |

Pulse/fade timings are fixed constants for v1 (not configurable).

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: With default config the LED is steady at 100% (regression-free).
- **SC-002**: `HomeLEDOn=false` or `HomeLEDIntensity=0` leaves the LED dark.
- **SC-003**: Intensity maps monotonically to brightness (0→off, 100→full).
- **SC-004**: Low → slow blink; Critical → fast blink; Charging → breathe; not charging at Medium/Full → steady.
- **SC-005**: `BatteryIndicatorEnabled=false` → steady at intensity regardless of level (charging still breathes).
- **SC-006**: The LED command is sent only on transitions (verified in the comms log; no flood).
- **SC-007**: Full build and test suite pass with no regression.
- **SC-008**: Charging breathe has a shorter, stronger eased inhale (~1.5 s) and a longer, gentler exhale (~2.6 s) — a ~4.1 s cycle approximating a natural breath (no visible 3-level staircase).

### Assumptions

- "Charging" is the controller's own charging bit (report byte 2, bit 4), which
  the firmware clears once the battery is full; the LED breathes while it is set.
  On USB the level field reports "Full" the whole time the controller is
  host-powered, so the level is not used to detect the end of charging.
- ~7% granularity per brightness step is acceptable.
- The controller loops the pattern autonomously on USB and Bluetooth; if USB
  does not animate, the USB path degrades to steady (see design risks).

## Out of Scope

- Configurable pulse/fade timings (fixed constants).
- A settings UI (config file only).
- Changes to the player LEDs or the low-battery notification.
- Per-pattern colors (the ring is monochrome).
