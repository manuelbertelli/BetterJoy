# Loop-to-event audit

Status: accepted (classification, 2026-12-20; rules: ADR-003 native paths and
ADR-004 event-driven lifecycle).

Scope: every loop/timer/wait in `BetterJoy/` after the 8.7.1 transport polish.
Class **A** = already event-driven (or a blocking read/one-shot delay, not a
poll), keep as is. Class **B** = a candidate to replace by an event/release
target; none is a correctness blocker for 8.7.1.

## A — already event-driven / not polling

| Component | Mechanism | Note |
|---|---|---|
| `Joycon.ReceiveReports` | Timed blocking HID read (`ReadTimeout(_dropAfterMs)`); wakes on report or timeout | The timeout feeds `NoData` into the watchdog (upstream 941729f); it is not a polling cadence |
| `Joycon.SendCommands` rumble pump | `RumbleSignal.Wait(50, token)` + enqueue wake-up | Wakes immediately on rumble; the 50 ms upper bound is the native `JC_RUMBLE_PERIOD_MS` cadence, not a busy poll |
| `SubcommandWithResponse` / `USBCommandCheck` | Blocking reads until matching ACK or a 1000 ms deadline | Native request/response handshake, not polling |
| `JoyconManager.ProcessDevicesNotifications` | Unbounded channel `WaitToReadAsync` + hotplug callback writer | Per-item `NotificationLoop`/`SafeRun` boundary (8.7.1) |
| `UdpServer.RunReceive` / `RunSend` | Async socket receive + bounded channel `WaitToReadAsync` | Datagrams/reports are work items; per-datagram guard (8.7.1) |
| `Program.ApplyConfig` single-flight | Lock + coalescing `while (true)` state machine | Driven by calls, no timer/poll; one apply in flight, one pending pass |
| `Logger` | Unbounded channel + async single reader | Event-driven writer task |
| Input report path | One HID report → process → submit; battery/charging events | No timer/poll on the hot path; motion only when a consumer exists |
| Reconnect/retry delays | `Task.Delay(...).ContinueWith(...)` one-shot continuations | Delayed one-shot event delivery, not a polling loop |
| UI locate rumble | `await Task.Delay(300)` one-shot | Command pulse duration; user-triggered |
| Calibration countdown timers | `System.Windows.Forms.Timer` ticks | User-facing countdown, but see B1 for the stale-timer ownership bug |
| Startup/file parsing loops (`Settings`, third-party list, HID enumeration) | Synchronous startup I/O / enumeration | Not runtime polling |

## B — candidates with target release

| ID | Candidate | Target | Rationale / gate |
|---|---|---|---|
| B1 | Calibration timers surviving cancellation (P1-9): stale `_countDown`/`_count` can drive a later calibration | 8.8.0 | Decision recorded in `tasks/8.7.1/README.md`; needs a Forms seam; hexagonal restructure is planned for 8.8.0 |
| B2 | Reconnect/watchdog as events instead of `timeSinceError` + `_attachFailures` 30 s window | 8.8.0 | Roadmap item 3: assessment says events would add state; needs hardware validation |
| B3 | `Thread.Sleep(10)` in `SendCommands`/`ReceiveReports` while `Program.IsSuspended` (and read-error backoff) | 8.8.0 | Low impact (only suspension/error); route through the same signal/channel |
| B4 | `JoyconManager.GetControllerIndex` unbounded `while (true)` search | 8.8.0 | P2 hardening: cap the search at `NbControllersMax`; does not occur in normal use |
| B5 | DSU per-report/pinned allocations (`UdpControllerReport`, `Motion[3]`, buffers) | 8.8.0 | Only with a DSU client; needs CPU profile under load before changing (ADR-003: measure first) |
| B6 | `GetControllerIndex`/UI refresh and other P2 findings from `docs/code-review-8.6.1.md` | 8.8.0 | Hardening batch; see the review for the full list |

## Explicitly not a loop problem

`Task.Delay` retry scheduling, `Settings` save/load, HID enumeration and the
calibration snapshot list are I/O or one-shot scheduling, not polling. The
`virtual-pad-persistence.md` park/adopt design was superseded by ADR-004 and
is not reintroduced.
