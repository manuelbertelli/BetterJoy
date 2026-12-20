# ADR-005 — Hexagonal architecture, slice 1: the domain/HID boundary

Status: implemented (8.9.0, issue #5; slice 1 — HID port + report decoder)
- Date: 2026-12-20
- Applies to: BetterJoy 8.9.0

## Context

`Joycon` (about 4,000 lines) still mixes four concerns into one class:

1. **HID transport** — the hidapi handle and the raw read/write path
   (`Read`, `Write`, `Subcommand*`, `USBCommand*`, `ReceiveRaw`, `ReceiveReports`).
2. **Domain / lifecycle** — the `State` machine, `Attach`/`Detach`/`Drop`,
   calibration and the input pipeline.
3. **Mapping** — raw report bytes → `_buttons`/`_stick`/`_motion` → virtual
   `OutputControllerXbox360`/`OutputControllerDualShock4` state.
4. **Peripherals** — ViGEm client, WinForms (`MainForm`, `Screen`), WindowsInput.

Because of that, the HID read path cannot be tested in isolation: exercising the
parser requires a real hidapi device, a ViGEm bus and a WinForms form. ADR-002
already isolated the **virtual output** behind `IVirtualController`; this ADR
does the same for the **physical input**.

## Decision

Slice 1 establishes the **domain/HID boundary** only — the seam where raw HID
bytes become domain values. Two artifacts, both owned by the domain
(`BetterJoy.Controller`):

### 1. `IControllerDevice` (port)

An interface that is the *only* thing `Joycon` needs from a transport:

- `bool IsValid`
- `int ReadTimeout(Span<byte> buffer, int length, int milliseconds)`
- `int Write(ReadOnlySpan<byte> data, int length)`
- `void InterruptRead(bool enable)`
- `string GetError()`
- `int GetErrorCode()`
- plus `IDisposable`

`HIDApi.Device` implements it (the hidapi **adapter**). `Joycon` now depends on
the port, not on `HIDApi.Device`; the `HIDApi.Device.ErrorCode` constant moves
onto the port as `IControllerDevice.DeviceNotConnectedErrorCode`, so the domain
no longer references `HIDApi` at all.

### 2. `ControllerReportDecoder` (pure domain)

The byte-parsing half of `Joycon` — `ExtractButtonsValues` and the raw-value half
of `ExtractSticksValues` — moves into a static, dependency-free decoder:

- `DecodeButtons(report, isJoycon, isLeft, buttons)` — fills a 20-slot `bool`
  span from a `StandardFull` or `SimpleHID` report.
- `DecodeSticksRaw(report, isLeft, isPro, stickCal)` — returns the raw
  `TwoAxisUShort` stick axes (before deadzone/range), for both report types.

The decoder takes plain values in, produces domain values out, and has no
hidapi / ViGEm / WinForms / WindowsInput dependency — so it can be unit-tested
with hand-built report bytes.

### What `Joycon` remains

`Joycon` stays the concrete **adapter/orchestrator**: it owns the read/send
threads, the calibration state, the AHRS filter, the deadzone/range math and the
`MapTo*Input` translation. It delegates byte decoding to
`ControllerReportDecoder` and talks to the physical device only through
`IControllerDevice`.

## Out of scope (later slices)

- **Slice 2 (output mapping) — done:** `MapToXbox360Input`/`MapToDualShock4Input`
  moved into the pure `ControllerOutputMapper` + `ControllerMappingSnapshot`
  (see `ControllerOutputMapperTests`).
- **Slice 3 (transport protocol) — done:** the byte-level Joy-Con protocol
  (subcommand/USB-command framing + ACK reads, SPI reads, rumble-only reports,
  rumble dedupe) moved into `ControllerTransport` — an `IControllerDevice`
  adapter (see `ControllerTransportTests` against a scripted `FakeControllerDevice`).
- **Slice 4 (lifecycle domain) — done:** see
  `docs/adr-006-controller-lifecycle-domain.md` (`ControllerStatus` +
  `ControllerStateMachine`, `ControllerPairing`).
- **Slice 5 (WinForms port + domain enums) — done:** the nested `Button`/
  `ControllerType` enums moved to top-level `ControllerButton`/`ControllerType`,
  and `IControllerView` now abstracts `MainForm`/`Screen`/tooltips away from
  `Joycon`/`JoyconManager`.
- **Not yet extracted (follow-up):** the read/send loop threads themselves
  (`ReceiveReports`/`SendCommands`) — the wire protocol is extracted, but the
  thread orchestration still lives in `Joycon`.

## Consequences

- The HID path becomes testable in isolation at its boundary (decode tests run
  without hardware, a bus or a form).
- `Joycon` is smaller and its transport dependency is explicit.
- No runtime behavior change: the decoder copies the existing bit masks
  verbatim, and `HIDApi.Device` already had every port member (the interface
  just names the contract).

## Validation

- `ControllerReportDecoderTests` lock the byte→button/stick semantics for
  `StandardFull` and `SimpleHID` reports across Pro and Joy-Con controllers.
- Full build + test suite stays green (no hardware claim — this is a refactor
  slice, validated by the existing suite plus the new decode tests).
