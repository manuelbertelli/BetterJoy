# Development environment (build & test)
Status: accepted

Canonical instructions for building and testing this repository on Windows.

## Prerequisites
- Windows. The projects target `net11.0-windows` + WinForms.
- **.NET SDK 11**: on this machine it lives at `%LOCALAPPDATA%\Microsoft\dotnet\dotnet.exe`
  (11.0.101). The `dotnet` on PATH (`C:\Program Files\dotnet`) has **no SDK** — always
  use the LOCALAPPDATA one.
- **Native binaries + local feeds**: provisioned by `scripts/bootstrap-build.ps1`
  (hidapi x86/x64 **built** from the `thirdparty/hidapi` submodule via MSBuild — needs
  VS Build Tools / VS 2022 with the C++ workload; ViGEmClient x86/x64 from the
  ViGEm.NET fork git history; builds the local ViGEm/WindowsInput feeds).
  Do not substitute the old prebuilt v8.5.0a `hidapi.dll`: it lacks
  `hid_read_interrupt` (→ `EntryPointNotFoundException` on shutdown).
  `HidApiExportsTests` verifies the built DLL exports every imported entry point.

## Baseline (build + test)
```
& "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe" test tests\BetterJoy.Tests\BetterJoy.Tests.csproj -c Release -p:NuGetAudit=false
```
Expected: build 0 warnings / 0 errors; tests **187/187 green**.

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

## Publishing a release (zips)

`dotnet publish` auto-zips the output to `<publish-dir>\BetterJoy.zip` via the
csproj `ZipOutputAfterPublish` target. Two historical bugs are fixed (commit
`b4b21d8`): the `tar -C "$(PublishDir)"` trailing backslash made the command
fail with "no files or directories specified", and `tar -c .` produced
`./`-prefixed entries that Windows Explorer shows as empty. The target now uses
`WorkingDirectory="$(PublishDir)"` + `tar -c *` (standard entries, no `./`,
`BetterJoy.pdb` excluded).

```
# framework-dependent
& "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe" publish BetterJoy\BetterJoy.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=false -p:NuGetAudit=false -o release-fd
# self-contained
& "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe" publish BetterJoy\BetterJoy.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -p:NuGetAudit=false -o release-sc
```

The release artifacts are the two versioned zips (e.g.
`BetterJoy-8.7.1-win-x64.zip` and `BetterJoy-8.7.1-win-x64-selfcontained.zip`),
renamed by hand from the auto-zip `BetterJoy.zip`.

**Always verify the zip before uploading**: list the entries and confirm they are
non-empty and NOT `./`-prefixed.

```
tar -tf BetterJoy-8.7.1-win-x64.zip | Select-Object -First 10
```

Expected top-level entries: `BetterJoy.exe`, `BetterJoy.dll`, `Drivers/`,
`x86/hidapi.dll` — no leading `./`, and no `BetterJoy.pdb`.

## Note
- The bug "`Config` copy constructor did not copy `ShowErrors`" is fixed (the base
  copies the field; `ControllerConfig`/`ProgramConfig`/`MainFormConfig` chain
  `base(config)`). Regression covered by `ControllerConfigTests.CopyConstructor_*`
  and `Clone_*`.
