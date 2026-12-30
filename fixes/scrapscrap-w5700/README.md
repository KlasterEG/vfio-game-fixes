# SCRAPSCRAP · Radeon PRO W5700

[All fixes](../../README.md) · **English** · [Русский](README.ru.md) · [For the developer](ENGINE.md) · [Release v1.0.0](https://github.com/KlasterEG/vfio-game-fixes/releases/tag/scrapscrap-w5700-v1.0.0)

This experimental Windows launcher targets a specific symptom. The animated main menu ran at roughly two FPS on a Windows 11 guest with an AMD Radeon PRO W5700 passed through from Proxmox. Changing the way the CPU fills Direct3D 11 constant buffers substantially improved frame submission on this machine.

**Use only for an offline main-menu test.** The game is unmodified on disk after successful cleanup. The prototype was tested in the menu. Gameplay, multiplayer, anti-cheat compatibility, image equivalence in every scene and long-term stability have not been established. A graphics error or a crash is possible. Close the game if rendering looks wrong.

![Frame submissions per second for four historical configurations, ranging from 2.17 to 59.52 FPS.](benchmarks/charts/overview.en.svg)

## Quick start

1. Download [SCRAPSCRAP-W5700.exe](https://github.com/KlasterEG/vfio-game-fixes/releases/download/scrapscrap-w5700-v1.0.0/SCRAPSCRAP-W5700.exe) from [Releases](https://github.com/KlasterEG/vfio-game-fixes/releases/tag/scrapscrap-w5700-v1.0.0). Only the EXE is needed to run it. The optional [SHA256SUMS.txt](https://github.com/KlasterEG/vfio-game-fixes/releases/download/scrapscrap-w5700-v1.0.0/SHA256SUMS.txt) is for verification. The EXE is unsigned. Review the source or build locally if preferred.
2. Keep the EXE in a directory of your choice, or place **just that file** next to `scrapscrap.exe`. Never replace or rename the game executable. Keep the build directory and its DLLs outside the game.
3. Open Steam as your normal Windows user. Finish any updates and close SCRAPSCRAP. Check for conflicting Steam launch options. The launcher leaves saved options alone.
4. From the directory containing the launcher, run the preflight below. It checks the supported Steam manifest, five original file hashes, the embedded resource, AVX and the display adapter. It does not write to the game directory or start the game. It cannot test write permissions or rendering.
5. Double-click `SCRAPSCRAP-W5700.exe` or use the second command below. Keep its console open. Wait for **Active profile 39** in the main menu. Leave the game normally and wait for confirmation that the temporary module is gone and the original files were verified.

```powershell
.\SCRAPSCRAP-W5700.exe --check
.\SCRAPSCRAP-W5700.exe
```

To verify the downloaded file with PowerShell, place both release assets together outside the game directory.

```powershell
$expected = ((Get-Content -LiteralPath .\SHA256SUMS.txt -TotalCount 1) -split '\s+')[0]
$actual = (Get-FileHash -LiteralPath .\SCRAPSCRAP-W5700.exe -Algorithm SHA256).Hash
if ($actual -ne $expected) { throw 'SHA-256 mismatch' }
$actual
```

## Compatibility

| Component | Requirement or measured configuration |
| --- | --- |
| Game | Steam app `5279840`, build **27323992**, Unity 6000.0.58f2. Only the exact five [original hashes](src/launcher/GameFiles.cs) are accepted. |
| GPU | Active Windows display on a Radeon PRO W5700, PCI `1002:7312`, model token `W5700`. The module checks the actual DXGI adapter again. Driver tested **32.0.21045.1000**. |
| Environment | Windows 11 x64, AVX, Direct3D 11. Tested on an AMD EPYC 7443 guest with 20 vCPUs and a passed-through 8 GB card. No hypervisor settings are changed. |
| Runtime | The [Windows .NET Framework 4.8 or 4.8.1](https://learn.microsoft.com/en-us/dotnet/framework/install/on-windows-and-server) is sufficient. No separate .NET SDK, runtime pack or VC++ redistributable is needed to run this program. |
| Installation | A single registered Steam installation on a local drive. Use a standard NTFS directory with write access, no junctions or symlinks. Existing D3D11 replacements and unrecognized EXE, DLL or ASI files next to the game are rejected. |

Other Navi 10 cards can have the same PCI ID. Only a W5700 was tested. The hardware checks deliberately require its name too. A new game build needs a fresh compatibility test.

## Finding and launching the game

The launcher checks its own directory, the running Steam client and Steam's `libraryfolders.vdf`, including extra libraries. For preflight it can also use Steam's installation entry in the registry. A game-side EXE takes precedence for lookup. Launch requires a single matching installation in the running client. An explicit path is useful for diagnosing a second library and must still match Steam when launching.

```powershell
# Example only. Replace the directory with your own Steam library.
.\SCRAPSCRAP-W5700.exe --check --game-dir "E:\SteamLibrary\steamapps\common\SCRAPSCRAP"
.\SCRAPSCRAP-W5700.exe --game-dir "E:\SteamLibrary\steamapps\common\SCRAPSCRAP"
```

| Option | Effect |
| --- | --- |
| No arguments | Start the verified game through Steam, monitor it, then clean up. |
| `--check` | Read-only compatibility check. |
| `--game-dir "..."` | Absolute game folder for normal launch, `--check` or `--measure`. |
| `--measure` | Start a session, wait 8 seconds after activation, then collect 90 seconds of frame statistics. Keep the menu in focus for about 100 seconds. |
| `--cleanup` | Recover the recorded module from an interrupted session. Use the same EXE after exiting the game. |
| `--version` / `--help` | Print the version and embedded DLL hash, or show usage. The hash from `--version` identifies the DLL inside the EXE. |

There is one action per invocation. Exit code `0` indicates completion, `1` a rejected or failed operation. New launches pass these arguments once to Steam.

```text
-applaunch 5279840 -force-feature-level-11-0 -force-gfx-jobs legacy -job-worker-count 1
```

The launcher leaves resolution, VSync, render scale, CPU affinity, priority and persistent Steam settings unchanged. For the final historical capture the game settings showed **1920 × 1080 borderless, 85% scale, medium quality, VSync off, unlimited FPS**. The Windows desktop used 3840 × 2160 at 60 Hz.

## What happens during a session

- The EXE contains the native module. The launcher writes a temporary file next to the game, verifies its SHA-256, records ownership in `%LOCALAPPDATA%\SCRAPSCRAP-W5700\active.txt`, and renames the file to `d3d11.dll` without overwriting an existing file.
- The module checks the exact game path against a live launcher ticket and loads the system D3D11 runtime by absolute path. It wraps the device and immediate context used by this build. It begins with a 256-byte staging threshold. After confirming the PID, activity and the `[Load] Revealed at` marker in Unity's `Player.log`, the launcher enables profile 39.
- The launcher refreshes a three-minute lease while monitoring the game. Losing the launcher leaves a file to clean up. Expiration does not unload a DLL from a running game.
- On exit, the launcher verifies the file ID, creation time, link count and hash before removing its own file. It checks the original five hashes again. No system DLLs, drivers or services are installed.
- Measurements are optional and local to `%LOCALAPPDATA%\SCRAPSCRAP-W5700\Logs\<date-time>-<pid>\`. Start with `summary.txt`, `menu.csv`, `menu.csv.txt` and `menu.csv.reuse.csv`. The launcher reads frame counters and the menu marker. It does not upload data. Steam and the game have their own network behavior.

## Recovery and troubleshooting

If the console or PC stopped unexpectedly, **close the game before launching it again** and run the original EXE in PowerShell.

```powershell
.\SCRAPSCRAP-W5700.exe --cleanup
.\SCRAPSCRAP-W5700.exe --check
```

| Symptom | Next step |
| --- | --- |
| Unsupported build or mismatched file | Check Steam's installed version. A legitimate update can change the hashes. Wait for a compatible release. |
| Existing `d3d11.dll` or other extra module | Run `--cleanup` for a previous recorded session. With no matching record, the program leaves the file alone. Identify its owner before changing anything. |
| No game or multiple copies | Open Steam, verify the library in Storage and use `--check --game-dir`. Remove ambiguity in Steam before launching. |
| Access denied or module still in use | Close the game and any second launcher, check permissions and retry cleanup with the same Windows account. Avoid running Steam or the launcher as administrator. |
| No active profile | Check the GPU, D3D11 mode, conflicting launch flags and `%USERPROFILE%\AppData\LocalLow\maisonbap\ScrapScrap\Player.log`. The startup and menu checks have timeouts. Close the game and let cleanup finish. |
| Wrong display source or invalid measurement | The optional meter expects Windows display source 0. Keep the W5700 monitor primary and the game in focus. A failed measurement does not establish an FPS result. |

After successful cleanup, remove the portable EXE if desired. The logs are optional. Keep the recovery record until the module has been accounted for. To run without the fix, start the game normally through Steam after cleanup.

## Build from source

Use a Windows x64 machine with **Visual Studio 2022 or newer** or the matching [Visual Studio Build Tools](https://visualstudio.microsoft.com/downloads/#build-tools-for-visual-studio). Install the MSVC x64/x86 C++ toolset with libraries and MASM, plus **MSBuild** and the **C# Roslyn compiler**. The installer supplies `vswhere.exe`. Build and tests use the .NET Framework assemblies shipped with Windows. The build does not download packages. Steam and the game are only needed for a real preflight or launch.

```powershell
git clone https://github.com/KlasterEG/vfio-game-fixes.git
Set-Location .\vfio-game-fixes
# Optional, to build this release exactly
git switch --detach scrapscrap-w5700-v1.0.0
.\fixes\scrapscrap-w5700\Build.ps1 -Test
```

Alternatively download the [tagged source ZIP](https://github.com/KlasterEG/vfio-game-fixes/archive/refs/tags/scrapscrap-w5700-v1.0.0.zip), extract it and run the last command from its root. Use x64 PowerShell 7 or Windows PowerShell 5.1. If your local policy allows reviewed local scripts but the default shell blocks them, run the following from the root after inspecting the script.

```powershell
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\fixes\scrapscrap-w5700\Build.ps1 -Test
```

This invocation only sets the policy for that process. Follow any organization policy. Omit `-Test` for a build without the test suite. For the normal build, `Build.ps1` assembles the copy routines, compiles the C++17 D3D11 module, and embeds it as a manifest resource in the x64 C# executable.

- **Portable output** — `fixes\scrapscrap-w5700\artifacts\bin\SCRAPSCRAP-W5700.exe`
- **Checksum** — `fixes\scrapscrap-w5700\artifacts\SHA256SUMS.txt`. Compiler versions can affect the hash.
- **Intermediates** — `artifacts\obj`, including a test-only executable when `-Test` is selected. Keep these out of the game directory.

The [tests](tests/Tests.cs) use generated stand-ins in an isolated folder. They cover discovery, game version and hash checks, conflicts, module activation, session counters, recovery and file replacement. They never request a Steam launch. A passing test run does not validate game rendering.

## Measurements

![Z07, 4,762 frames over 80 seconds, 59.52 mean FPS, 53 to 64 per second.](benchmarks/charts/timeline.en.svg)

In early sessions, switching between direct writes and RAM staging produced **2.17 vs 19.92 FPS** across the relevant windows. The early control kept the module loaded. The original-game sample used different settings, including a reported 3840 × 2160 mode. The final session also used different launch arguments. The full spread on the overview chart cannot be attributed to one change.

![Ranges, average FPS, and P95 intervals of all seven Z2 trials.](benchmarks/charts/profiles.en.svg)

Z05 averaged 61.25 FPS for 28 seconds. Z07 used the same policy for 80 seconds and fell below 60 in 41 of them. Windows counts submissions, so actual presented frames may differ. The measurements belong to the **original Z2 prototype**. Version 1.0.0 packages that rendering path with new path and ownership checks. The release EXE passed preflight and isolated tests. It has not been benchmarked in a new game session.

[Raw data and definitions](benchmarks/README.md) · [Interactive viewer in Russian](benchmarks/Menu.html) · [Native source](src/native/WorkPcCB.cpp) · [Launcher](src/launcher/Launcher.cs) · [Apache 2.0](../../LICENSE)
