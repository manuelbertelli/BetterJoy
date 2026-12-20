# Ranked audit — after rebase onto upstream (2026-12-19)

Status: accepted (audit snapshot of the v8.6.0 line; remaining candidates are
classified in `docs/loop-to-event-audit.md`).

Base: `d3xMachina/master` @ 2a924fa (net11 + "read interrupt") + our
rebased commits (v8.6.0). Scope: the hot path (read → map → submit),
the logger, and the DSU server, compared with the canonical references
(hid-nintendo, dekuNukem, hidapi 0.16).

## Already resolved (with evidence)

| Item | Evidence |
|---|---|
| HID reading | `BlockingRead` (timeout −1) + `InterruptRead` (upstream): thread sleeps until the report; shutdown interrupts the read immediately — zero polling |
| Rumble queue | per-event signal (SemaphoreSlim) instead of `Thread.Sleep(5)` — idle CPU ~0% |
| Dead spins | `while(!TryWrite)` removed (unbounded channels never block) |
| Input pipeline | 0.01–0.05 ms p95 measured on USB and BT |
| LEDs / shutdown | single routine `Shutdown()`, 3 triggers, chained ACKs |
| Calibration | chip parser validated ≤4% + 4 tests |
| Thread priority | removed (no evidence of gain) |

## Remaining opportunities — ranked (impact × effort × risk)

| # | Opportunity | Impact | Effort | Risk | Note |
|---|---|---|---|---|---|
| 1 | ~~UdpServer pinned buffer pooling~~ — **invalid** (corrected 2026-12-19): `GC.AllocateArray` runs **once per loop** (`RunReceive`/`RunSend`), the buffer is reused for every packet — no pooling needed | — | — | — | the real per-report allocation on the DSU path is item 6 (`UdpControllerReport` + its `Motion[3]`) |
| 2 | **Reconnection watchdog** — today it checks `timeSinceError` on every iteration; it could react directly to `ReceiveError` | low (only on error) | medium | medium | touches USB/BT reconnection — requires revalidating the cycles; real gain is small |
| 3 | **Send thread pause loop**: `Thread.Sleep(10)` while paused (use the same semaphore signal) | low | low | low | pauses are rare (LED/power-off) |
| 4 | **`GetControllerIndex`** — `while(true)` with no cap; with 8+ controllers it can yield `PadId` > 7 | very low (does not occur in use) | low | low–medium | touches the JoyCon pairing heuristic |
| 5 | **Logger** — `new LogEntry` per line (channel + async writer) | very low (1 alloc per Info line; debug suppressed in production) | low | low | ObjectPool is already a dependency |
| 6 | **`UdpControllerReport`** allocated per report (with `new Motion[3]`) when a DSU client is connected | low–medium (DSU only) | medium | medium | pool the report or hoist the Motion array |

## Conclusion

The input path does not allocate, does not sleep, and does not poll — the only
candidates incur cost only with a DSU client connected (gyro) or on an error
path. **None justifies delaying the 8.6.0 release.** If a measurable gain beyond
that is wanted, the next step is a CPU profile under load (`dotnet-trace`),
which has not been measured yet.

## Pending updates in the docs — done

- README: the requirement became **.NET 11 Desktop Runtime** (upstream moved from
  net10 → net11 in the rebase). ✅ applied.
- Release notes 8.6.0: mention the rebased base (net11 + read interrupt). ✅
  applied ("## Base" section).
