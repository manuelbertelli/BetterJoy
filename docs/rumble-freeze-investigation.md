# Rumble-induced input freeze — investigation notes (8.7.0)

Status: implemented (closed — fixed; commit `0d37872`; validated by the user on real
hardware). Reported by the user on the `BJ870-nopled` experiment build (base
`1eb393f`, with the player-LED subcommand disabled). Root cause and fix:
`docs/rumble-audit-vs-hid-nintendo.md`.

## Symptom

With rumble active, the controller input freezes in the last direction /
command ("stuck in the last known input"). Only when rumble starts.
The user's hypothesis: thread concurrency / the pause handshake
(`_pauseSendCommands` / `_sendCommandsPaused` — the send thread sleeps until
the receive thread releases it).

Reproduced on **both transports (Bluetooth and USB cable)** — so it is not a
Bluetooth bandwidth issue; it points at the code path (send thread / pause /
lock).

## Log evidence (`D:\BJ870-queue`, DebugType=all)

- `Pipeline latency (read->submit) ms: avg=0.01..0.06 p95=0.09` — **processing
  a report is near-free**; the virtual pad is not the bottleneck.
- `Report gap` (time between two input reports read by the receive thread) is
  normally ~14 ms but jumps to **200–1425 ms** exactly while the rumble
  feedback floods:
  - `Rumble data Received: XInput` up to **~160/s** (game/ViGEm feedback);
  - `Subcommand 48 sent` (EnableVibration) up to **~80/s** (10 ms gate);
  - big gaps only appear in those seconds; outside them gaps are ~44 ms.
- The controller is on **Bluetooth** in this log (`Using Bluetooth`).

So: the receive thread is NOT slow (it processes in ~0.01 ms); the input
reports simply arrive late while we flood the controller with rumble
subcommands. `SendCommands` / `SetRumble` / `RumbleQueue` are byte-identical
to v8.6.0 (`SendRumbleIntervalMs = 10`), so the flood rate is the same as the
8.6.0 baseline — the lag may pre-exist. Confirmed next by bisect.

## Facts checked (2026-12-19)

- The event-driven rumble pump (`_rumbleSignal` semaphore, `Wait(50)`) is
  **not new**: it exists since v8.6.0 (`5be97b5`, ADR-003).
- `AboveNormal` thread priority was **dropped in the rebase** (`6b07ae8`:
  "drop the unmeasured AboveNormal priority"). No `ThreadPriority` code remains.
- Since v8.6.0 the rumble-related changes are:
  - feedback subscription moved to `ControllerSession` (`SubscribeFeedback` /
    `UnsubscribeFeedback`) — same semantics;
  - rumble suppression fixed from 2 ms to 2 s (Batch 1, `164edf6`) and also
    armed in `ConnectViGEm()`.
  - nothing else in `SendCommands` / `SetRumble` / `RumbleQueue` changed
    between `master` (164edf6) and the branch (`1eb393f`) except the item-2
    lock in `b793242` (not in the nopled build).
- `hidapi` `write_timeout_ms = 1000`: `hid_write` can block up to 1 s
  (`WaitForSingleObject(write_ol.hEvent, 1000)`).
- Upstream has a report with the same wording: "Controller input locks up
  after intense RUMBLE" — the pad "locks up and is stuck in the last known
  input" (Davidobot/BetterJoy issue #1162, 8BitDo N64 modkit, not our pad).
  Possibly a long-standing behaviour, not a 8.6.1 regression.
- The nopled build has the player-LED subcommand (0x30) disabled
  (experiment) → the controller sits in the LED chase animation.

## Bisect with builds already on disk

| Build | Version | Notes |
|---|---|---|
| `D:\BJ860-fresh` | 8.6.0 (v8.6.0) | the "sane" baseline |
| `D:\BJ861-fresh` | 8.6.1 (164edf6) | post-8.6.0 master line |
| `D:\BJ870-fresh` | 8.7.0 (4c19df5) | validated for reconnect/shutdown |
| `D:\BJ870-queue` | 8.7.0 (adcd415) | item 2: `_deviceLock` replaces the pause handshake |
| `D:\BJ870-nopled` | 8.7.0 (1eb393f + LED experiment) | where the freeze was seen |

Test order:
1. `D:\BJ870-queue` — if the freeze is gone, the pause handshake was the
   culprit and item 2 already fixes it.
2. `D:\BJ860-fresh` — if it also freezes there, the bug predates 8.6.1.
3. `D:\BJ861-fresh` / `D:\BJ870-fresh` — narrow the introduction point.

## Log for the next reproduction

Set `DebugType` to `all` (Configuration panel, or `DebugType value="all"` in
`BetterJoy.dll.config` while the app is closed) and reproduce the freeze.
Then look in `LogDebug.txt` for:
- `Rumble data Received` (Rumble) — is the feedback still coming?
- `Report gap: Xms` (Threading) — is the receive loop stalling?
- `Cannot update input.` (UpdateInput exception catch) — is the virtual pad
  update throwing?
- `Dropped` / `Request Shutdown` — did the watchdog fire?
