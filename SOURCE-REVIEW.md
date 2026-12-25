# Source review — v1.4.1

Copyright (c) 2026 Marller. All rights reserved.

The application source in this repository is made available for inspection,
security review and local compilation solely for verifying the released
application. No additional permission is granted to distribute, modify for
distribution, or commercially reuse this application's source or derivative works.
Rights provided by applicable law and GitHub's terms are not restricted by this
notice. The bundled Microsoft .NET runtime and any other third-party materials
remain subject to their own licenses.

This is **source-available for review**, not an open-source license. The
existing free binary distribution is unchanged.

## What is included

- `src/`: complete v1.4.1 application source, project, manifest, theme and icon.
- `tests/`: functional test source.
- `global.json`: .NET SDK 9.0.321.
- `build.ps1`: original portable packaging script; it uses an adjacent
  offline NuGetPackages directory if available and installed .NET 10 x64
  Core and Windows Desktop runtimes. The release used 10.0.16.
- No personal launcher settings, registered apps, logs, compiled binaries or
  private development configuration are included in these source files.

## Rebuild for verification (Windows x64)

Use the official [.NET SDK download](https://dotnet.microsoft.com/download/dotnet/9)
and .NET 10.0.16 x64 Core/Windows Desktop runtimes for the packaged application.
The project targets `net9.0-windows` and uses WPF/WinForms. No third-party
application NuGet package references are declared.

From the repository root in PowerShell, with SDK 9.0.321:

```powershell
dotnet publish src/MarllersShakeNLaunch.csproj -c Release -r win-x64 --self-contained false -p:AppHostDotNetSearch=AppRelative -p:AppHostRelativeDotNet=runtime -p:IncludeSourceRevisionInInformationalVersion=false -p:EnableSourceControlManagerQueries=false -o .build/review-bin
Get-FileHash .build/review-bin/MarllersShakeNLaunch.dll -Algorithm SHA256
Get-FileHash .build/review-bin/MarllersShakeNLaunch.exe -Algorithm SHA256
```

The two properties suppress automatically embedded Git revision metadata to
match the original build outside a Git checkout. Use the same SDK and reference
pack versions for a byte-for-byte comparison; different toolchains may produce
different hashes. The command verifies the application's two native/managed
entry files rather than recreating the whole portable ZIP, which also
contains the private .NET runtime. The EXE is the generated .NET app host;
the distributed copy is renamed for display.

## Known release hashes (SHA-256)

| File | SHA-256 |
| --- | --- |
| [Marllers-Shake-n-Launch-v1.4.1-win-x64.zip](../../releases/tag/v1.4.1) | `2f3e5f55356d3429972b6ee5f99d6c673d1763b9c48605e1f0936671f0b3ad58` |
| MarllersShakeNLaunch.dll | `cc2268d6bcc11885c963f44828a818dd07c2a12a20facc66aa41606e9e9a7c92` |
| Marller's Shake'n'Launch.exe | `828915543aa3452d0d7ee4123052b35e9ffa30b6783f901ee62d472206996df0` |

Verification performed 2026-12-26: both rebuilt application files matched
the hashes of the exact published ZIP on the original Windows build environment.
The ZIP contents were verified against the packaged files, and the portable self-check passed. No assertion is
made that this constitutes an independent security audit or security guarantee.

## Security review pointers

- `Native.cs`: Windows APIs used for pointer/window behavior.
- `Features.cs`: local shortcut discovery.
- Model.cs: launcher settings and data handling.
- StartMenuItems.cs: installed-app catalog and bounded Windows Shell drop data validation.
- `ShellItems.cs`: user-selected program/file launching, optional current-user
  startup registration and migration of the existing entry.
- `app.manifest`: execution as the invoking user, without requested elevation.

Please report unexpected behavior via GitHub Issues. Do not post credentials
or other private data in reports.
