# HID access models: exclusive vs shared vs hybrid

Status: accepted (Model C chosen).

Design decision on how the mapper accesses the physical controller (HID) on
Windows. Context: the Pro Controller/Joy-Cons are HID devices; on Windows,
Raw Input opens HID input collections in exclusive mode by default, and a
`CreateFile` without share flags prevents other processes from opening the same
device.

```mermaid
flowchart LR
    subgraph A["Model A — strict exclusive"]
        M1["Mapper"] --> C1["Controller"]
        O1["Other process"] -.->|"access denied"| C1
    end

    subgraph B["Model B — fully shared"]
        M2["Mapper"] --> C2["Controller"]
        G2["Game"] --> C2
        M2 --> V2["Virtual pad"]
        G2 --> V2
    end

    subgraph C["Model C — shared handle + hidden visibility"]
        M3["Mapper"] -->|"shared open"| C3["Controller"]
        C3 --> Hid["HidHide hides raw device from others"]
        M3 --> V3["Virtual pad"]
        G3["Game"] --> V3
    end
```

## Model A — Strict exclusive (handle without share)

A single process "owns" the device; all others receive
`ERROR_ACCESS_DENIED`.

| Advantages | Drawbacks |
|---|---|
| No double input (in theory) | **Fragile:** whoever opens first wins; the open order decides who works |
| | On reconnection, Windows may hand the new device node to another process before the mapper → "Dropped" loop ([#667](https://github.com/Davidobot/BetterJoy/issues/667), [#643](https://github.com/Davidobot/BetterJoy/issues/643)) |
| | With Steam holding the device, the mapper does not even connect ([#900](https://github.com/Davidobot/BetterJoy/issues/900)) |

## Model B — Fully shared (no exclusivity)

Every process reads the raw HID; the mapper also exposes virtual XInput.

| Advantages | Drawbacks |
|---|---|
| Never fails to open | **Double input:** the game sees the raw controller (DirectInput) + the virtual one (XInput) and can sum/duplicate inputs |
| Zero extra driver (maximum simplicity) | The game reads values **without our calibration** → the asymmetric stick returns even with a perfect mapper |
| | Concurrent reads between processes → jitter; another process opening exclusively can break our reads mid-session |

## Model C — Exclusivity through visibility (hybrid) ← CHOSEN

The mapper opens the handle in **shared mode** (cooperative — never contends
for `EBUSY`), and a **filter driver** (HidHide today; HIDGuardian before) hides the
physical device from all processes **except** the mapper. The game sees
only the virtual XInput.

| Advantages | Drawbacks |
|---|---|
| Robust on reconnection (the filter survives re-enumeration; the mapper only reopens the new node) | Requires installing a kernel filter driver (admin/UAC) |
| No double input: exclusive visibility at driver level | Requires whitelisting our executable in HidHide |
| A single calibration source (ours) | If two "owners" exist (mapper + Steam), one becomes invisible — requires detection/warning |

## What Steam does (and the pain it went through)

Steam uses Model C: the client claims the device at the driver level,
games see only the virtual one, and calibration is applied by Steam. The documented
pain on the path there: client freeze/crash on BT reconnection
([Steam Community](https://steamcommunity.com/app/353370/discussions/2/1815422173049294380/))
and messed-up calibration on Switch BT
([bazzite#3442](https://github.com/ublue-os/bazzite/issues/3442)).
In other words, even Steam does not rely on a raw exclusive open — its exclusivity is one of
**visibility**, with heavy investment in session/reconnection.

## Decision

**Model C.** "Non-exclusive" only at the handle (so it never dies on `EBUSY`
or open order); exclusive in visibility (HidHide), where exclusivity really pays
off. When Steam is configured to handle the Switch
controller, we detect and advise (turn off the Switch config in Steam
or use HidHide) — we never contend for the device.

## Operational notes

- HIDGuardian is dead and the old driver is present (STOPPED) on this
  machine — remove/recommend removal.
- HidHide installed (1.5.230); ViGEmBus installed (1.22.0, EOL but functional).
- The future migration from ViGEmBus → VirtualPad (Nefarius, pre-release) will be
  isolated behind an `IVirtualController` interface.
