# Runtime and concurrency map

Status: accepted (living view of the BetterJoy 8.10.0 execution model)

This page is the canonical map of **what runs** and **how it communicates**. The
static component/port split (domain vs hidapi/ViGEm/WinForms) is covered by the
architecture overview and ADR-005/006; this page covers processes, drivers,
threads/tasks, and the queues/locks between them.

## 1. Runtime topology

BetterJoy is a single Windows process. The concurrency that matters is mostly
inside `BetterJoy.exe`, plus two kernel drivers and a few external consumers.

```mermaid
flowchart LR
    subgraph Physical
        Ctrl["Nintendo controller<br/>USB / Bluetooth"]
    end

    subgraph Windows
        BJ["BetterJoy.exe<br/>WinForms UI + controller core"]
        HidHide["HidHide<br/>kernel filter"]
        ViGEm["ViGEmBus<br/>virtual pad"]
        Log["LogDebug.txt"]
    end

    subgraph Consumers
        Game["Game"]
        Steam["Steam / other HID owner"]
        DSU["Cemu / DSU client"]
    end

    Ctrl -->|"HID reports (hidapi)"| BJ
    BJ -->|"hides raw device from others"| HidHide
    BJ -->|"creates virtual Xbox 360 / DS4"| ViGEm
    ViGEm -->|"XInput / DS4 state"| Game
    Game -->|"rumble feedback"| ViGEm
    Steam -.->|"may also claim the physical controller"| Ctrl
    DSU -->|"UDP 127.0.0.1:26760"| BJ
    BJ -->|"writes"| Log
```

## 2. In-process actors

| Actor | Kind | Started by | Wakes on / reads | Writes / talks to |
|---|---|---|---|---|
| WinForms UI | thread (message loop) | `Program.Main` | user events, config handlers | `MainForm`, calibration timers, `Program.ApplyConfig` |
| Logger writer | `Task.Run` | `Logger` constructor | `_logChannel` reader | `LogDebug.txt` |
| Device-notification loop | `Task.Run` | `JoyconManager.Start` | hotplug callback writes `_channelDeviceNotifications` | `HandleDeviceNotification`, controller list |
| Per-transport receive thread | `new Thread` | `Joycon.Begin` | blocking HID read, `_requests` queue, soft reconnect | decodes/maps and submits to virtual pad; writes ACK-waiting subcommands under `_transport.Lock` |
| Per-transport send thread | `new Thread` | `Joycon.Begin` | `_rumbleSignal` (<= 50 ms), `_batteryReported` | rumble-only `0x10`, Home LED `0x38`, under `_transport.Lock` |
| UDP receive / send | `Task.Run` x2 | `UdpServer` | socket reads, `_channelSendData` | DSU datagrams, controller data |
| Third-party enumeration | `Task.Run` (short-lived) | `ThirdpartyControllers` | UI refresh | HID enumeration -> list |
| Keyboard/mouse hooks | OS hook callback | `WindowsInput` | global input events | simulated input, config toggles |

## 3. Key synchronization primitives

- **`ControllerTransport.Lock`** (`System.Threading.Lock`) — serializes device
  writes. The receive thread and the send thread both take it before touching
  the controller. (`BetterJoy/Controller/ControllerTransport.cs`,
  `BetterJoy/Controller/Joycon.cs`)
- **`ConcurrentQueue<SendRequest> _requests`** — shutdown and player-LED
  requests, drained by the single-reader receive thread.
- **`RumbleSignal`** (`SemaphoreSlim(0, 1)`) — rumble enqueue releases it; the
  send thread waits at most 50 ms when idle. (`BetterJoy/Controller/RumbleSignal.cs`)
- **`_batteryReported`** (`ManualResetEventSlim`) — the first battery report
  gates the first Home LED decision, so the Ready event does not write a
  default pattern and then immediately overwrite it.
- **Channels** — device notifications (unbounded, single reader), logger
  (unbounded, single reader), UDP send data (bounded 100, `DropOldest`).
- **`Program.ApplyConfig` single-flight** — a `Lock` plus pending flag coalesces
  concurrent config applies into one pass. (`BetterJoy/Program.cs`)

## 4. Ownership rule (resolve the old ambiguity)

The receive thread is the single HID reader **and** the writer of ACK-waiting
subcommands (shutdown, player LED). The send thread is the writer of the
steady-state rumble-only report (`0x10`) and the Home LED command (`0x38`).
Both acquire `_transport.Lock` before writing to the device.

```mermaid
sequenceDiagram
    autonumber
    participant HID as Controller (hidapi)
    participant RX as ReceiveReports thread
    participant TX as SendCommands thread
    participant FB as ViGEm feedback callback
    participant PAD as Virtual pad (ViGEmBus)
    participant LK as _transport.Lock

    RX->>HID: blocking read (wakes on report / timeout)
    HID-->>RX: input report
    RX->>PAD: decode -> map -> state diff -> SubmitReport

    FB-->>TX: _rumbles.Enqueue + _rumbleSignal.Release()
    TX->>TX: wait on _rumbleSignal (<= 50 ms)
    TX->>LK: acquire
    TX->>HID: rumble-only 0x10 / Home LED 0x38
    TX->>LK: release

    Note over RX, LK: Receive thread also acquires _transport.Lock to write
    ACK-waiting subcommands (shutdown / player LED), handle requests, and
    soft-reconnect.
```

## 5. Thread-boundary protection

Thread and task entry points are wrapped by `ThreadBoundary.SafeRun` /
`SafeRunAsync`, so an unhandled exception logs and drops instead of killing the
process. (`BetterJoy/Threading/ThreadBoundary.cs`). This is a deliberate
hardening boundary, not part of the normal control flow.
