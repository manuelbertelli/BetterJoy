# Polling and spin pattern scan (ADR-003)

Status: accepted (fixed items implemented; remaining candidates classified in
`docs/loop-to-event-audit.md`).

Audit of the legacy code for unnecessary polling, spins, and compensations —
following the rule in `docs/adr-003-native-paths.md`. Status as of 2026-12-19.

## Fixed

| Location | Before | After |
|---|---|---|
| `Joycon.SendCommands` (rumble queue) | `Thread.Sleep(5)` — woke up **200×/s** per controller even when idle | `SemaphoreSlim` signaled in `SetRumble` (enqueue): wakes immediately with new rumble (less latency) and falls to 20 wake-ups/s when idle |
| `JoyconManager` (4×), `Logger`, `UdpServer` | `while (!channel.Writer.TryWrite(x)) { }` — **unbounded** channels never block: dead loops | `TryWrite` directly |

## Mapped candidates (not yet applied)

1. **Reconnection watchdog** (`ReceiveReports`): detects a "prolonged error" by
   polling the `timeSinceError` timer on every iteration. Ideally, it would react
   directly to read/write error events (return code < 0). Higher-risk change —
   requires reconnection tests over BT/USB.
2. **Pause loop** in the send thread: `Thread.Sleep(10)` while paused
   (100/s during short pauses). It could use the same queue signal; small gain
   because pauses are rare (LED/power-off requests).
3. **`GetControllerIndex`**: `while(true)` with no cap — with 8+ simultaneous
   controllers it can assign PadId > 7 (the fork documents a limit of 8).
   Cheap hardening: limit the search to `NbControllersMax`.
4. **UdpServer**: `GC.AllocateArray(byte, 100, pinned: true)` per motion packet
   (only with DSU clients connected). A buffer pool would eliminate the
   pinned allocations.
5. **Logger**: allocates one `LogEntry` object per line. Pooling (ObjectPool is
   already a project dependency) would reduce GC — low priority.

## No-change decisions (justified)

- `ReceiveReports` is an HID read loop with `ReadTimeout(100ms)` — a blocking
  read by nature, not polling: it returns as soon as data is available.
- `Thread.Sleep(250)` in the handshake/GetMAC retries: deliberate backoff with
  evidence of necessity (the controller takes time to settle after the baud change).
- UI refresh (battery, status) is event-driven (`BatteryChanged`,
  `ChargingChanged`) — no timer.
