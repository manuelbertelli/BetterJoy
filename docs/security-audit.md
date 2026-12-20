# Security audit report (2026-12-19)

Status: accepted (audit, 2026-12-19).

Preventive audit of all components used by the project:
fork source code (diffs vs upstream), embedded binaries, drivers and
NuGet packages. Method: full commit-by-commit diffs by independent
subagents (read-only) + pattern scans + signature/hash verification.
**Overall verdict: CLEAN** — no indication of malicious code in any component.

## 1. Main fork (s5bug + d3xMachina vs Davidobot upstream)

- 441 commits audited (433 non-merge + 8 merges), 166 files (+13.735/−6.908).
- **Zero added binaries** (all binary entries in the diff are
  removals of old HIDGuardian/devcon/MSIs, or PNG/ICO/PSD images).
- Network: only the DSU/Cemuhook UDP server, with default `IPAddress.Loopback`
  (127.0.0.1:26760) in `ProgramConfig.cs:13` — local configuration by default.
- Execution: 2 benign `Process.Start` calls (open GitHub link; restart the app).
- Persistence: only HKCU `...\Run` for "start with Windows" (opt-in),
  pointing to the executable itself.
- File writes: only in the app directory (LogDebug.txt, settings,
  third-party controller list). No reading of user data, no upload.
- No obfuscation (zero base64/XOR/char-array). No `.github/workflows` (no
  malicious CI). Dependencies: Microsoft/nefarius packages from nuget.org +
  WindowsInput/ViGEm compiled locally from the audited submodules.
- WindowsInput: global keyboard/mouse hooks enabled **only** when there is
  active remapping (disabled by default) — legitimate app functionality.

## 2. hidapi submodule (d3xMachina/hidapi fork @ a87a87d)

- 49 own commits on top of libusb/hidapi (merge-base 657b9fa, Mar/2026).
- Content = **hotplug/connection-callback** (libusb PRs #299/#645/#646/#647/
  #653/#668/#676/#689/#783), thread-local error messages, `hid_error_code`,
  WinAPI getters, VS2026 toolset. No network, no command execution, no
  committed binaries, no malicious build hooks. `hid_open/read/write`
  unchanged in logic. **CLEAN.**

## 3. ViGEm.NET + ViGEmClient submodules (d3xMachina forks @ 9348d4c / 0e6cd7e)

- C#: error-handling refactor (`CheckError`, `SetLastError=true`), null
  checks in allocations — **hardening**. Standard Costura/Fody. No network/execution.
- C++: conditional `DeleteCriticalSection` fix, preservation of
  `GetLastError`, v145 toolset. Imports: only `KERNEL32.dll` + `SETUPAPI.dll`.
- Native DLLs used (extracted from the fork history, commit b72b608):
  - x86 102912 B — SHA256 `F87B76F82146402744368D1E4A42E152A1748C083277F77F9C75546F0D1A030B`
  - x64 141824 B — SHA256 `7759EF9328B04C450FC8877C1EB26CC46E86D350DD26E7C54853DA01D034B4FE`
  - Strings: zero URLs/IPs/commands; exports = exactly the 30 official
    `vigem_*` symbols. Hashes **byte-identical** across the 5 layers (history →
    index → working tree → `bin\release` → nupkg). **CLEAN.**
- Supply-chain note: the local nupkg uses the official ID `Nefarius.ViGEm.Client`
  with the fork's 2.0.1 version (nuget.org only has up to 1.21.256) — **do not publish**
  without changing the ID.

## 4. WindowsInput submodule (d3xMachina fork @ af80345)

- 7 own commits on top of MediatedCommunications/WindowsInput (merge-base =
  upstream HEAD; history intact). No binaries, no network in the lib (the only
  HttpClient is the `[Explicit]` test), P/Invoke only user32/kernel32
  (SendInput/SetWindowsHookEx — legitimate library functionality). **CLEAN.**
- Functional caveat: `CaptureMovements` defaults to `false` on direct
  instantiation (without a factory) — watch out when consuming it; not malice.

## 5. Downloaded binaries and drivers

| File | Signature | SHA256 |
|---|---|---|
| ViGEmBus_1.22.0_x64_x86_arm64.exe | **Valid** (Nefarius Software Solutions e.U.) | `89220A7865076B342892F98865F3499FB7C4CFD673159E89D352C360FD014C6A` |
| HidHide_1.5.230_x64.exe | **Valid** (Nefarius Software Solutions e.U.) | `F4BBBCB82E6258641B887C74BC81C4C5F66E4AA811808DFC304347687B7605F6` |
| hidapi.dll x86 (official release v8.5.0a) | unsigned (normal) | `9E6E4D4A22CC465C7DB99AB1C5198E746B5EB20B0ACFBB9801063CA9F9019EF5` |
| hidapi.dll x64 (official release v8.5.0a) | unsigned (normal) | `F25D86A52B0026A05C12145045F516284DC63F0B843A4E4EB7AF85C40F5B838B` |

## 6. Residual risks and recommendations

- Keep `IP=127.0.0.1` in App.config (local default of the motion server).
- Pin the zip hash of the bootstrap in `scripts/bootstrap-build.ps1`.
- Do not publish the local package with the official ID `Nefarius.ViGEm.Client`.
- HIDGuardian (dead driver, STOPPED) remains installed on this machine:
  uninstall in Phase 6.
- nuget.org packages (Nefarius.Drivers.HidHide 3.3.0, Microsoft.*) audited
  by identity/version; no additional cryptographic verification (no lock).
- The ViGEm native DLLs were not recompiled from source
  (verification via exports/imports/strings); a reproducible local build
  would remain optional when an MSVC toolchain is available.
