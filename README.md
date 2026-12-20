# BetterJoy

Community-improved line (v8.6.1) of the **BetterJoy** (MIT) Nintendo Switch
controller mapper for Windows, built on the community LTS line
([s5bug](https://github.com/s5bug/BetterJoy) /
[d3xMachina](https://github.com/d3xMachina/BetterJoy), v8.5 + upstream
commits of Dec/2026), with our own fixes validated on a real Pro Controller.

The goal: **reproduce the controller's native behavior on the virtual XInput
device, reading the parameters straight from the chip** (factory calibration,
deadzone, range) — the same approach as Steam Input — with no artificial
recalibration.

## Fixes in this line

| Area | Problem | Fix |
|---|---|---|
| USB attach | Failed on the 1st connection (ACKs lost among stale reports; wrong init order and MAC read) | Handshake first (0x80 0x02) + delayed retry of the 2nd handshake after the baud switch + **MAC via subcommand 0x02 (device info, like hid-nintendo)** + real deadline (1s) instead of 10 fixed tries |
| Reconnection | Infinite connect→drop loop when another app holds the controller (e.g. RetroArch) | Protection: 3 failures within 30s pause attempts until the next window |
| Right stick | Physically impossible calibration ranges (max < min) from a rotated/wrong parser | Correct 9-byte-per-slot decoding per the documented chip layout (left: max/max/center/center/min/min; right: center/center/min/min/max/max) + right-stick deadzone using the right stick itself |
| Home LED | Pulsed dimly (6% intensity, 15 cycles); stayed on at close; no clean shutdown | **Steady 100%** LED set once on the Ready event; shutdown is only the native **`SetHCIState 0x00`** (subcommand 0x06 — same as the console/sync button), which powers the controller off and turns the LEDs dark by themselves; triggered by: closing the app (`AutoPowerOff`, now USB and BT), **holding Home for 1.5s**, or **inactivity** (`PowerOffInactivity`, default 5 min) |
| Rumble | Much stronger than native; queue polled (200×/s even idle); probe burst on connect | Configurable gain `RumbleStrength` (default 0.5), **event-driven** queue, and suppression of the Windows/ViGEm motor probe in the first 2s — connection and shutdown stay **silent** |
| Latency | — | Pipeline instrumentation: read→submit ≈ **0.02 ms** (p95); see `docs/latency-baseline.md` |
| Drivers | HIDGuardian dead (broke Bluetooth, #943) | HidHide (replacement already in the LTS base; kept) |

Calibration validation on real hardware: measured min/max vs the chip's
prediction with ≤4% error (see `docs/latency-baseline.md`).

## Installation (user)

1. Install the drivers from the `Drivers\` folder (admin required):
   - `ViGEmBus_1.22.0_x64_x86_arm64.exe`
   - `HidHide_1.5.230_x64.exe` (recommended: hides the physical controller from games)
2. Reboot (the HidHide installer reboots silently on its own).
3. Install the **.NET 11 Desktop Runtime** (the framework-dependent build is
   what makes it compatible with Windows Smart App Control):
   `winget install Microsoft.DotNet.DesktopRuntime.11`
4. Run `BetterJoy.exe`.
5. Connect the controller (USB or Bluetooth).
6. **Steam:** if Steam has "Switch Pro Configuration Support" enabled, turn it
   off or let HidHide handle it — two owners of the same controller cause
   disconnects.

## Configuration

`BetterJoy.dll.config` (defaults):

- `RumbleStrength` (0.5): rumble gain (0–1) — increase for more strength.
- `HomeLEDOn` (true): Home LED steady at 100% (native).
- `StickLeft/RightDeadzone` (0.15), `StickLeft/RightRange` (0.90),
  `StickLeft/RightAntiDeadzone` (0): per-stick controls.
- `UseHidHide` (true): visibility exclusivity (Model C — see
  `docs/hid-access-models.md`).
- `MotionServer`/`IP`/`Port` (true / 127.0.0.1 / 26760): DSU/Cemuhook server
  for gyro — **keep it on 127.0.0.1** unless you know what you are doing.
- `DebugType` (none): `All` for diagnostics.
- `PowerOffInactivity` (5): auto power-off after N minutes of inactivity; -1
  disables.

## Build (developer)

```powershell
# dependencies: git, .NET SDK 11 (scripts/bootstrap-build.ps1 uses
# %LOCALAPPDATA%\Microsoft\dotnet if installed via dotnet-install)
pwsh -File scripts\bootstrap-build.ps1        # baseline build
& "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe" test tests\BetterJoy.Tests\BetterJoy.Tests.csproj -c Release
& "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe" publish BetterJoy\BetterJoy.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=false -o release-fd
& "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe" publish BetterJoy\BetterJoy.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -o release-sc
pwsh -File scripts\analyze-log.ps1 -Path release\LogDebug.txt   # summarize a debug session
```

Native binaries: the hidapi x86/x64 DLLs are built from the `thirdparty/hidapi`
submodule (0.16, with `hid_read_interrupt`) using the VS Build Tools (workload
C++), via `thirdparty\hidapi\windows\hidapi.vcxproj`; the ViGEmClient native
DLLs come from the ViGEm.NET fork's history (hashes in
`docs/security-audit.md`); the local NuGet feeds (ViGEm.Client 2.0.2,
WindowsInput 6.6.0) are built from the submodules.

## Documentation

- `docs/steam-input-analysis.md` — how Steam handles calibration/visibility/reconnection/latency
- `docs/hid-access-models.md` — exclusive vs shared vs hybrid (Model C)
- `docs/issue-triage.md` — bug → upstream/fork issue map
- `docs/latency-baseline.md` — measurements and real-hardware validation
- `docs/security-audit.md` — audit of every component used
- `docs/polling-audit.md` — polling/spin sweep (fixed + candidates)
- `docs/audit-ranked-8.6.md` — ranked remaining opportunities
- `docs/issue-sweep.md` — old BetterJoy issues vs our fixes (coverage map)
- `docs/gyro-calibration.md` — gyro centering (#374) investigation
- `docs/low-battery.md` — low battery / reconnect storm investigation
- `docs/virtual-pad-persistence.md` — Steam-style virtual pad persistence + USB/BT dedupe
- `docs/mapping-optimization.md` — mapping pipeline simplification candidates
- docs/issue-sweep.md — old BetterJoy issues vs our fixes (coverage map)
- docs/gyro-calibration.md — gyro centering (#374) investigation
- docs/low-battery.md — low battery / reconnect storm investigation
- docs/virtual-pad-persistence.md — Steam-style virtual pad persistence + USB/BT dedupe
- docs/mapping-optimization.md — mapping pipeline simplification candidates
- `docs/adr-001-base-fork.md`, `docs/adr-002-driver-layer.md`, `docs/adr-003-native-paths.md` — decisions
- `AGENTS.md` — working agreement for contributors/agents

## Smart App Control (Windows 11)

The binaries of this project **are not signed**. On machines with **Smart App
Control enabled**, Windows may block the executable or `BetterJoy.dll`
("can't confirm who published it"). On machines without SAC (the majority),
everything works normally.

Options on a machine with SAC enabled:
- turn SAC off (Settings → Windows Security → App & browser control → Smart
  App Control) — the user's decision; not reversible without a Windows reset;
- or use a build already approved by SAC (the development build via the dotnet
  host is accepted), running: `"C:\Program Files\dotnet\dotnet.exe" BetterJoy.dll`;
- the definitive distribution solution is **code signing** (certificate).

**Future signing plan:** when the project grows, the free path for open source
is the **SignPath Foundation** — it signs the exe and the DLL in GitHub Actions
(build → SignPath → signed release), which removes the SAC block. Reference
tools: `SignPath` (signpath.org) and the
`signpath/github-action-submit-signing-request` action. Until then the guidance
is the same as the official projects: unsigned binary + turn SAC off on
machines that have it on.

## Known caveats

- **Cemu/gyro:** the controller MAC is now the canonical one (same as the Linux
  kernel, `1E:32:BE:09:55:D0` on the test controller) — if Cemu was paired
  with the old (reversed) MAC, just select the controller again.
- In-game validation: **approved by the user** (precision, response,
  connection and rumble — "feels like the console").

## License

MIT (BetterJoy, © David Khachaturov) — fork with improvements, same license.
Full credits in `NOTICE` and file headers.
