# SCRAPSCRAP renderer investigation

[Launcher guide](README.md) · [Руководство](README.ru.md) · [Measurements](benchmarks/README.md) · [Source](src/native/WorkPcCB.cpp)

## Reproduction on the test PC

The animated menu of Steam build **27323992** with Unity **6000.0.58f2** ran near two FPS on a Windows 11 Pro VM with an EPYC 7443, 20 vCPUs, a passed-through Radeon PRO W5700 8 GB, AMD driver **32.0.21045.1000** and a single 3840 × 2160, 60 Hz display. The player log confirmed Direct3D 11.0. The issue occurred before entering a match.

The useful experiment was to switch the CPU write path **within the same running game**. The first eight observations in [early-modes.csv](benchmarks/early-modes.csv) came from one launch and the remaining four from a second launch. Both used `-force-feature-level-11-0`. Each window started after four seconds of settling.

| Path | Windows | Submitted frames | Aggregate FPS |
| --- | ---: | ---: | ---: |
| Original mapped pointer, proxy in pass-through mode | 3 | 195 | 2.17 |
| RAM staging plus a memory query per qualifying map | 3 | 354 | 3.93 |
| RAM staging without the per-write memory query | 6 | 3,587 | 19.92 |

In the second launch the fast path produced 18.80 FPS, then direct writes produced 2.13 FPS, the probe path produced 3.40 FPS and the fast path returned to 18.79 FPS. This is the strongest evidence here for investigating CPU-side constant-buffer updates. The data cannot isolate a particular Unity, driver or virtualization defect.

## Where to look

- [BeginMap and EndMap](src/native/WorkPcCB.cpp#L992) select dynamic, CPU-writeable D3D11 constant buffers with full `WRITE_DISCARD` updates. The early intervention gave the caller a cacheable CPU scratch buffer and copied the completed payload to the real mapping before consumption. [Transfer.asm](src/native/Transfer.asm) contains the copy routines.
- [finishExisting](src/native/WorkPcCB.cpp#L939) compares the full payload against a private CPU copy tied to that resource. Repeated sizes worth profiling include **24,576**, **24,768**, **528** and **2,192** bytes. A match in size alone is insufficient to skip an upload.
- [pushPrivate](src/native/WorkPcCB.cpp#L580) checks GPU completion before reusing a page. [shadowUpdate](src/native/WorkPcCB.cpp#L762) handles a separate full-buffer update path. These are experimental workarounds for observed patterns. Resource identity, hazard tracking, invalidation and fallback matter.
- Microsoft's [D3D11 Map guidance](https://learn.microsoft.com/en-us/windows/win32/api/d3d11/nf-d3d11-id3d11devicecontext-map) explains the cost of accidentally reading a write-combined mapping. Keep comparisons and read-modify-write work in CPU memory. We have no proof of a specific compiler-generated read or a faulty GPU.

In the later [80-second capture](benchmarks/Z07_long.csv.txt), 4,762 submitted frames involved **14,312,479** relayed updates, about **3,006 per frame**. [The counter snapshot](benchmarks/Z07_long.csv.reuse.csv) records 6,675,496 cache hits and 5,609,636 pool operations. These counters describe different operations and should not be added together. Logical buffer capacities are not PCIe traffic measurements.

## Candidate engine-side experiments

1. Reproduce in a development build. Keep the menu camera, resolution, quality, VSync, launch flags and warmed caches consistent. Capture draw counts, per-draw material changes, constant-buffer sizes, render-thread time, upload time and GPU time. Repeat on bare metal if available.
2. Use Unity's Profiler and Frame Debugger to attribute repeated updates to render passes and materials. Check per-object material changes, batching eligibility and work repeated for unchanged objects. Test fewer redundant updates before changing the backend.
3. If you own the native upload path, prepare the complete payload in normal CPU memory and issue a sequential upload. For genuinely unchanged data, reuse a valid resource only after checking lifetime and visibility. At the Unity project level, a native API detail may require a Unity bug report or a test on another editor patch.
4. Isolate the upload change from `-force-gfx-jobs legacy` and `-job-worker-count 1`. Compare repeated identical scenes, output images, median and tail intervals, device errors and startup milestones. Exercise scene transitions, resize, different GPUs and save/load separately.

The final profile reached **59.52 FPS** in a separate run with additional changes. It used the settings in the [guide](README.md) and is historical menu data. The DLL contains narrow build-specific assumptions, including delayed maps whose failures may only be observable at unmap time. Treat it as a reference for investigation. An engine-level implementation should preserve normal API error semantics and avoid relying on specific buffer sizes or the launcher.

The repository uses [Apache 2.0](../../LICENSE). No assets or proprietary source from the game are included.
