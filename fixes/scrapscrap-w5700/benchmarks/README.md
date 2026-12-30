# Measurement notes

[English guide](../README.md) · [Руководство](../README.ru.md)

The CSV files describe **frame submissions by the game process** on one Windows display source. They contain no game binaries. The release executable was packaged after these captures. All measurements used Steam build 27323992 on a Radeon PRO W5700, driver 32.0.21045.1000.

| Data set | Capture and scope |
|---|---|
| [stock-vsync.csv](stock-vsync.csv) | No proxy. Two consecutive samples with the VSync toggle at 1 VBlank and Off. The game reported 3840 × 2160. The figure uses the Off sample, 93 submissions over the full 40.0006 s window. |
| [early-modes.csv](early-modes.csv) | Earlier experimental proxy, two processes. M01–M08 and M09–M12 are separate launches. Modes were switched within each process, with four seconds for settling. Direct = original Map pointer, probe = memory query per qualifying write, fast = RAM staging without the per-write query. |
| [Summary.csv](Summary.csv) · [seconds](Summary-seconds.csv) | Seven Z2 captures from one run. Z07_long is the selected 80-second profile 39 trial. In-game settings showed 1920 × 1080, borderless window, 85% scale, medium quality, VSync off and unlimited FPS. Screen output was 3840 × 2160 at 60 Hz. |
| [Z07_long.csv](Z07_long.csv) · [counters](Z07_long.csv.reuse.csv) · [summary](Z07_long.csv.txt) | Per-poll updates, buffer accounting and aggregate statistics. Buffer capacities are logical byte counts. Physical PCIe traffic was not measured. |
| [Rolling.csv](Rolling.csv) · [Load.csv](Load.csv) · [gfx-mode.txt](gfx-mode.txt) | Rolling one-second windows at 100 ms offsets, available process load samples, and the graphics mode. No CPU/GPU utilization sample is available in this subset for Z07. |

The full-window FPS is total submitted frames divided by observation time. For the unmodified Off sample, counting only intervals from the first observed change to the last gives 92 / 39.221637 = 2.346 FPS. The chart uses the full-window definition throughout. Early modes are time weighted. Z07 uses the unrounded duration in [the original summary](Z07_long.csv.txt).

One-second bins are aligned to capture start. Their range is 53–64 FPS, with 39 of 80 at 60 FPS or higher. Shifting that window in 100 ms increments gives 51–65. Intervals are estimated from the midpoint of consecutive polls. A submission does not guarantee a distinct displayed frame. None of these samples measures multiplayer or a full gameplay session.

### Русский

Счётчик Windows показывает кадры, которые процесс подал на вывод. Для игры без модуля взят второй отрезок с выключенной вертикальной синхронизацией, 93 кадра за 40,0006 секунды. В меню тогда отображалось 3840 × 2160. Подсчёт только между первым и последним событием даёт 2,346 FPS. На графике все средние рассчитаны по полному времени наблюдения.

В ранней серии режимы переключались внутри двух запусков. Отрезки M01–M08 относятся к первому, M09–M12 ко второму. Перед каждым отрезком ждали четыре секунды. Средние по режимам взвешены по длительности. В режиме direct модуль передавал исходный указатель. В режиме probe проверял память для отдельных записей, а в режиме fast использовал промежуточную ОЗУ без этой проверки.

Серия Z2 состоит из семи замеров в одном запуске. Для Z07 в настройках игры были указаны 1920 × 1080, окно без рамки, масштаб 85%, среднее качество, VSync выключена, ограничение FPS снято. Монитор работал в режиме 3840 × 2160 при 60 Гц. Различия между сессиями включают графические настройки, аргументы запуска и состояние кэшей.

В Z07 получены 53–64 кадра за полные секунды от старта наблюдения. При сдвиге окна на 100 мс диапазон составляет 51–65. Межкадровые интервалы оценены по серединам промежутков между опросами. Объёмы буферов не показывают реальный трафик PCIe. Измерений загрузки CPU и GPU для Z07 в этой выборке нет.

### Charts / Графики

Run `node .\fixes\scrapscrap-w5700\benchmarks\charts.mjs` from the repository root with Node.js 20+ to validate the series and rebuild both language variants. The script uses only Node built-ins. [Menu.html](Menu.html) is an optional interactive viewer in Russian. Download the folder and open it locally.

Для проверки данных и пересборки графиков на двух языках запусти указанную выше команду из корня репозитория в Node.js 20+. Пакеты npm не требуются. Интерактивный просмотр доступен локально через [Menu.html](Menu.html).
