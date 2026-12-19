# ADR-002 — Virtual driver layer and HID access (Model C)

**Status:** accepted (2026-12-19)
**Context:** ViGEmBus was archived in Nov 2023 (trademark conflict, see
[EOL statement](https://docs.nefarius.at/projects/ViGEm/End-of-Life/)); its
successor, VirtualPad (Nefarius.VirtualPad.Runtime), is still in pre-release.
HIDGuardian (used by BetterJoy v7.1) is dead and caused the Bluetooth breakage
reported in issue #943; the maintained replacement is HidHide.

## Decision

1. **ViGEmBus 1.22.0 now** (installed and working on this machine), behind a
   dedicated **`IVirtualController`** interface at the mapping layer
   (`Controller/Mapping/`), to allow migrating to **VirtualPad** once it is
   stable — the same strategy as DS4Windows. The current consumers
   (`OutputControllerXbox360`, `OutputControllerDualShock4`) already isolate
   Nefarius.ViGEm.Client; the interface formalizes the contract.
2. **HID access: Model C** (exclusivity through visibility — full analysis
   in `docs/hid-access-models.md`): a handle opened in shared mode
   (cooperative, without `EBUSY` contention) + **HidHide** hiding the
   physical device from all processes except our exe. The fork already
   implements the automatic whitelist (`Program.AddDeviceToBlocklist`) and
   hotplug via hidapi.
3. **Conflict with Steam:** detect and guide, never contend. When Steam has
   "Switch Pro Configuration Support" enabled, the device becomes invisible
   to us (or vice versa); the right UX is to warn with instructions (turn
   off the config in Steam or let HidHide resolve it).

## Consequences

- HidHide 1.5.230 installed (kernel driver running); ViGEmBus 1.22.0 running.
- HIDGuardian present (STOPPED) on this machine: remove in Phase 6 (instruction
  in the README) to avoid leftovers from the old installer.
- Accepted risk: ViGEmBus without updates — mitigated by the abstraction and
  by the fact that the driver is mature and used by DS4Windows to this day.
- Installed drivers require admin/UAC; documented in the README.

## Rejected alternatives

- **VirtualPad now:** pre-release (2.60.0-pre), risk of breakage for the user;
  the abstraction allows swapping without rewriting the mapper.
- **Raw exclusive open (Model A):** fragile on reconnection (cause of the
  v7.1 drop loops); rejected in favor of Model C.
- **Full sharing (Model B):** double input and divergent calibration;
  rejected.
