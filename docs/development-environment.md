# Development environment (build & test)
Status: accepted

Canonical instructions for building and testing this repository on Windows.

## Prerequisites
- Windows. The projects target `net11.0-windows` + WinForms.
- **.NET SDK 11**: on this machine it lives at `%LOCALAPPDATA%\Microsoft\dotnet\dotnet.exe`
  (11.0.101). The `dotnet` on PATH (`C:\Program Files\dotnet`) has **no SDK** — always
  use the LOCALAPPDATA one.
- **Native binaries + local feeds**: provisioned by `scripts/bootstrap-build.ps1`
  (hidapi x86/x64 from the d3xMachina release; ViGEmClient x86/x64 from the ViGEm.NET
  fork git history; builds the local ViGEm/WindowsInput feeds).

## Baseline (build + test)
```
& "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe" test tests\BetterJoy.Tests\BetterJoy.Tests.csproj -c Release -p:NuGetAudit=false
```
Expected: build 0 warnings / 0 errors; tests **45/45 green**.

## Gotchas (observed on this machine / environment)
- **`dotnet test` needs an elevated (admin) terminal.** Without elevation, the VSTest
  `testhost.exe` fails to open the parent process handle: `OpenProcess` →
  `Win32Exception (5): Access denied`. Reproduced inside and outside DSH.
- **Running inside DSH:** the session must be `danger-full-access` **and** DSH must be
  **elevated (admin)**. Otherwise the build fails on the compiler named pipe
  (`\\.\pipe\LOCAL\dotnet_*` denied) and/or the MSBuild temp cache under
  `%LOCALAPPDATA%\Temp`.
- **`-p:NuGetAudit=false`** avoids the NuGet vulnerability audit, which requires
  nuget.org and fails offline (`NU1900`).

## Note
- The bug "`Config` copy constructor did not copy `ShowErrors`" is fixed (the base
  copies the field; `ControllerConfig`/`ProgramConfig`/`MainFormConfig` chain
  `base(config)`). Regression covered by `ControllerConfigTests.CopyConstructor_*`
  and `Clone_*`.
