# Architecture overview (C4)

Status: accepted (current-state architecture of BetterJoy 8.10.0)

This page is the static structure reference. For how the pieces run and
communicate at runtime, see `docs/architecture/runtime-and-concurrency.md`.
Decisions live in the ADRs; the future `joycon-core` split in ADR-007 is
intentionally kept out of this current-state view.

## System Context (Level 1)

```mermaid
flowchart LR
    User["User"] --> BJ["BetterJoy<br/>(Windows desktop app)"]
    Ctrl["Nintendo controller<br/>(USB / Bluetooth)"] -->|"HID reports"| BJ
    BJ -->|"virtual XInput / DS4"| ViGEm["ViGEmBus"]
    ViGEm -->|"XInput / DS4"| Game["Game"]
    Game -->|"rumble feedback"| ViGEm
    ViGEm -->|"feedback callback"| BJ
    BJ -->|"hides raw device"| HidHide["HidHide"]
    Steam["Steam / other HID owner"] -.->|"may also claim"| Ctrl
    DSU["Cemu / DSU client"] -->|"UDP motion data"| BJ
```

## Container (Level 2)

`BetterJoy.exe` is the only deployable container in the system. ViGEmBus and
HidHide are installed kernel drivers (external systems), the controller is
hardware, and the game/Steam/DSU client are separate processes.

## Component (Level 3)

The hexagonal refactor (ADR-005/006) drew three seams: physical input
(`IControllerDevice`), virtual output (`IVirtualController`), and the WinForms
surface (`IControllerView`). The pure domain does not depend on hidapi, ViGEm or
WinForms.

```mermaid
flowchart TB
    subgraph Domain["Domain (pure)"]
        Decoder["ControllerReportDecoder"]
        Mapper["ControllerOutputMapper + Snapshot"]
        State["ControllerStateMachine / ControllerPairing"]
        Transport["ControllerTransport"]
        Led["HomeLightIndicator / Choreography"]
    end

    subgraph Orchestration["Orchestration"]
        Joy["Joycon"]
        Mgr["JoyconManager"]
        Sess["ControllerSession"]
    end

    subgraph Ports["Ports (contracts)"]
        P1["IControllerDevice"]
        P2["IVirtualController"]
        P3["IControllerView"]
    end

    subgraph Adapters["Adapters (infrastructure)"]
        Hid["HIDApi.Device"]
        Out["OutputControllerXbox360 / DualShock4"]
        Ui["MainForm"]
    end

    Joy --> Decoder
    Joy --> Mapper
    Joy --> State
    Joy --> Transport
    Joy --> Led
    Mgr --> Sess
    Joy --> Sess

    Transport -->|"depends on"| P1
    Mapper -->|"depends on"| P2
    Joy -->|"depends on"| P3
    Mgr -->|"depends on"| P3

    Hid -->|"implements"| P1
    Out -->|"implements"| P2
    Ui -->|"implements"| P3
```

Arrows are simplified to show the port/adapters boundary; exact call sites live
in the referenced source files.
