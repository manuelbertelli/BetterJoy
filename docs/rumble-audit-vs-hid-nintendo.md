# Rumble: audit vs `hid-nintendo` (Linux kernel driver)

Status: implemented (P0 + P1 validated on hardware; commit `0d37872`;
user confirmed rumble no longer freezes input, feels smoother; build
`D:\BJ870-rumble`). Feeds the rumble-freeze investigation.

Canonical reference: Linux kernel `drivers/hid/hid-nintendo.c` (the Nintendo
Pro Controller driver). Key commit: **"HID: nintendo: improve rumble
performance and stability"** — it replaced the EnableVibration subcommand with
the RUMBLE_ONLY output report:

> "Rather than using the enable rumble subcommand for this purpose, the driver
> now employs the RUMBLE_ONLY output report. This has the advantage of not
> needing to receive a subcommand reply (to the major benefit of reducing IMU
> latency) and also seems to make the rumble vibrations more continuous.
> Perhaps most importantly it **reduces disconnects during times of heavy
> rumble**."

That is exactly the symptom we measured (`Report gap` 200–1425 ms while rumble
floods; see `docs/rumble-freeze-investigation.md`).

## What we do today (BetterJoy)

- `SendCommands` (send thread) sends rumble at most every **10 ms**
  (`SendRumbleIntervalMs`).
- Every update calls `SetRumble(true, false)` → `Subcommand(EnableVibration
  0x48)` → output report **`0x01` (rumble + subcommand)** → the controller
  replies with an **ACK `0x21`**, which the receive thread reads and discards
  as `InvalidPacket`.
- `RumbleQueue` holds 15 entries and, when full, **drops the oldest**
  (`ConcurrentSpinQueue.Dequeue`).
- **No dedupe**: the same rumble value is re-sent on every ViGEm feedback tick
  (measured up to ~160/s, sent ~80/s).

## What `hid-nintendo` does (native)

1. **`EnableVibration (0x48)` is sent once at init** (`joycon_enable_rumble`,
   `data[0] = 0x01`), not per update.
2. Rumble updates use the **RUMBLE_ONLY output report `0x10`**
   (`joycon_send_rumble_data`): `{ 0x10, packet_num, rumble_data[8] }` — no
   subcommand, no ACK. Used on both USB and Bluetooth (no branch).
3. Maximum cadence **`JC_RUMBLE_PERIOD_MS = 50`** (20/s), enforced on the input
   report path (`joycon_handle_rumble_report`), plus `joycon_enforce_subcmd_rate`.
4. Circular queue of **8**, with **keep-latest** on overrun ("overwrite the
   prior value ... keep the latest intended rumble state").
5. Stop uses a **zero-countdown** `JC_RUMBLE_ZERO_AMP_PKT_CNT = 5`: send the
   zero-amplitude packet 5×, then stop — "limit number of silent rumble packets
   to reduce traffic".
6. A subcommand (LED, home, etc.) **piggybacks** the current rumble data in its
   rumble field (`joycon_send_subcmd` copies `rumble_data[queue_tail]`).

## Before / after (why this fixes it)

The measured symptom is temporal: input reports stop arriving on time only while
the controller is flooded with `0x48` subcommands and their ACKs.

**Before (subcommand per update):**

```mermaid
sequenceDiagram
    autonumber
    participant G as Game / ViGEm
    participant TX as SendCommands thread
    participant RX as ReceiveReports thread
    participant C as Controller

    G->>TX: feedback tick (~160/s)
    TX->>C: 0x01 subcommand 0x48 (~80/s, 10 ms gate)
    C-->>RX: ACK 0x21 (discarded)
    Note over C, RX: input reports are delayed while this subcommand/ACK flood runs
```

**After (P0 + P1):**

```mermaid
sequenceDiagram
    autonumber
    participant G as Game / ViGEm
    participant FB as Feedback callback
    participant TX as SendCommands thread
    participant RX as ReceiveReports thread
    participant C as Controller

    G->>FB: feedback tick
    FB->>TX: keep-latest enqueue + RumbleSignal.Release
    TX->>C: rumble-only 0x10 (<=20/s, no ACK)
    Note over C, RX: no subcommand reply; input reports keep flowing
```

## Ranked opportunities (impact / effort / risk)

### P0 — Rumble updates via `0x10` rumble-only, not the `0x48` subcommand
- **Impact: high.** Removes the per-update ACK and the subcommand churn — the
  exact thing the kernel changed to stop heavy-rumble disconnects / IMU gaps.
- **Effort: low.** Add a small `SendRumbleOnly()` (~10 lines) and call it from
  `SendCommands` instead of `SetRumble(true, false)`.
- **Risk: medium.** Layout is `{0x10, packet_num, rumble[8]}` padded to
  `_CommandLength` (49 BT / 64 USB); must validate rumble still fires on **both
  transports** on real hardware.

### P1 — Cadence 10 ms → ~50 ms + coalesce (keep-latest) + dedupe
- **Impact: high.** Cuts the measured ~80 sends/s to ≤20/s and stops re-sending
  an unchanged value.
- **Effort: low.** `SendRumbleIntervalMs = 10 → 50`; when the queue is full keep
  the newest instead of dequeuing the oldest; skip send when bytes unchanged.
- **Risk: low.** The kernel runs at 50 ms and rumble still feels continuous.

### P2 — Stop rumble with a 5× zero-countdown instead of indefinite stop
- **Impact: medium.** Less traffic when the game stops rumble (the current code
  keeps sending the stop sequence as long as feedback keeps arriving).
- **Effort: low.**
- **Risk: low.**

### P3 — EnableVibration (0x48) once at init instead of per update
- **Impact: medium (alignment/cleanliness).** Once P0 is in, `0x48` is only the
  one-time "enable" (matching `joycon_enable_rumble`).
- **Effort: low.**
- **Risk: medium.** Confirm `0x10` works without a prior `0x48` (the kernel does
  send `0x48` once at init, so keep that ordering).

## On "micro-management"

The question of what to stop micro-managing has a concrete answer: we can
**remove** the redundant subcommand-per-update, the 10 ms cadence, and the
re-send of identical values — all of which ADD traffic. This is removing work,
not adding control, and it aligns with the native driver path (ADR-003:
"documented native path > compensation").

## Decision gate

Implemented P0 + P1 (P3 was already in place: `SetFeatures()` sends
`EnableVibration` once at init). P2 (zero-countdown stop) left for later.
Validated on the real Pro Controller over USB and Bluetooth: input no longer
freezes/stutters under heavy rumble, and rumble still starts/stops correctly.
