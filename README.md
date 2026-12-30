# VFIO Game Fixes

**English** · [Русский](README.ru.md)

Game-specific fixes for Windows virtual machines with GPU passthrough. This collection starts with SCRAPSCRAP on a Radeon PRO W5700. Future fixes will have their own directories, each with a tested configuration, source code, build instructions, measurements and a way to undo the change.

| Game | Tested setup | Scope | Download |
| --- | --- | --- | --- |
| [SCRAPSCRAP](fixes/scrapscrap-w5700/README.md) | Steam `27323992` · Windows 11 x64 · Radeon PRO W5700 · D3D11 | Experimental, offline main menu | [v1.0.0 and SHA-256](https://github.com/KlasterEG/vfio-game-fixes/releases/tag/scrapscrap-w5700-v1.0.0) |

## SCRAPSCRAP on a W5700

The menu advanced at about two frames per second on the test PC. In two early sessions, switching the buffer write path raised the average from **2.17 to 19.92 FPS**. A later profile with additional changes reached **59.52 FPS** over 80 seconds.

[![Main menu frame submissions on a W5700. Original game 2.32 FPS, direct writes 2.17, RAM staging 19.92, profile 39 59.52.](fixes/scrapscrap-w5700/benchmarks/charts/overview.en.svg)](fixes/scrapscrap-w5700/benchmarks/README.md)

The original and final sessions used different display settings and launch flags. Only the earlier direct/staged comparison switched paths within the same game sessions. All rates count frame submissions in the menu. Gameplay remains untested.

[Run or build the launcher](fixes/scrapscrap-w5700/README.md) · [Notes for the game developer](fixes/scrapscrap-w5700/ENGINE.md) · [Measurements](fixes/scrapscrap-w5700/benchmarks/README.md) · [Releases](https://github.com/KlasterEG/vfio-game-fixes/releases)

## Using this collection

Read the guide for the specific game and build before running a fix. No game files or GPU drivers are distributed here. Keep experimental modules out of online or anti-cheat sessions. When reporting a result, include the game build, GPU, driver, rendering API and test scene. Remove personal data from logs first.

[Apache License 2.0](LICENSE)
