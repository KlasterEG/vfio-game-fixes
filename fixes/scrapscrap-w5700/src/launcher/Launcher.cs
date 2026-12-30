using System;
using System.IO;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Threading;
using static Messages;

[assembly: AssemblyTitle("SCRAPSCRAP W5700 Launcher")]
[assembly: AssemblyDescription("Experimental D3D11 constant-buffer fix for SCRAPSCRAP build 27323992")]
[assembly: AssemblyProduct("SCRAPSCRAP W5700")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

internal static class Messages
{
    internal static string T(string en, string ru) =>
        CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ru" ? ru : en;
    internal static void Require(bool ok, string error)
    {
        if (!ok) throw new InvalidOperationException(error);
    }
}

internal sealed class Options
{
    internal string Action = "start", Directory;
    internal static Options Parse(string[] args)
    {
        var option = new Options();
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--check": case "--cleanup": case "--measure": case "--help": case "--version":
                    Require(option.Action == "start", T("Choose one action.", "Укажи одно действие."));
                    option.Action = args[i];
                    break;
                case "--game-dir":
                    Require(option.Directory == null && ++i < args.Length && GameFiles.Local(args[i]),
                        T("--game-dir requires a full local path.", "После --game-dir нужен полный путь."));
                    option.Directory = args[i];
                    break;
                default:
                    throw new ArgumentException(T("Unknown argument. Use --help.", "Неизвестный параметр. См. --help."));
            }
        }
        Require(option.Directory == null || option.Action == "start" || option.Action == "--measure" || option.Action == "--check",
            T("Unexpected --game-dir for this action.", "Для этого действия --game-dir не нужен."));
        return option;
    }
}

internal static class Launcher
{
    internal const string Version = "1.0.0";
    private const string MutexName = @"Local\WorkPC_SCRAPSCRAP_Menu_27323992";
    private static void Help()
    {
        string exe = Path.GetFileName(GameFiles.Self);
        Console.WriteLine(exe + " [--check | --measure] [--game-dir \"...\\steamapps\\common\\SCRAPSCRAP\"]");
        Console.WriteLine(exe + " [--cleanup | --version | --help]");
        Console.WriteLine(T(
            "No arguments    Launch through an already running Steam client. Keep this window open.\n" +
            "--check         Verify game, embedded module and hardware without starting the game.\n" +
            "--game-dir      Full path to the registered game directory. Automatic by default.\n" +
            "--measure       Launch and measure 90 seconds after 8 seconds of menu warm-up.\n" +
            "--cleanup       Recover a recorded session after closing the game.\n" +
            "Experimental, offline menu only. No anti-cheat or online support.",
            "Без параметров  Запуск через открытый Steam. Оставь это окно открытым.\n" +
            "--check         Проверка игры, модуля и оборудования без запуска.\n" +
            "--game-dir      Полный путь к игре в Steam. По умолчанию поиск автоматический.\n" +
            "--measure       Запуск и замер на 90 секунд после 8 секунд прогрева меню.\n" +
            "--cleanup       Очистка после прерванного сеанса. Сначала закрой игру.\n" +
            "Эксперимент только для локального меню. Сетевой режим и античит не поддерживаются."));
    }

    private static Process StartGame(GameFiles game, string steam)
    {
        Require(!GameFiles.Running() && GameFiles.Same(GameFiles.SteamClient(true), steam),
            T("Close the game and check Steam.", "Закрой игру и проверь Steam."));
        GameFiles.Plain(steam);
        var start = new ProcessStartInfo(steam)
        {
            UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(steam),
            WindowStyle = ProcessWindowStyle.Hidden,
            Arguments = "-applaunch " + GameFiles.App + " " + string.Join(" ", GameFiles.Flags)
        };
        DateTime begin = DateTime.UtcNow;
        using var request = Process.Start(start);
        var timer = Stopwatch.StartNew();
        while (timer.Elapsed.TotalSeconds < 85)
        {
            var processes = Process.GetProcessesByName("scrapscrap");
            Process result = null;
            try
            {
                Require(processes.Length < 2, T("More than one game process.", "Найдено несколько процессов игры."));
                if (processes.Length == 1)
                {
                    var p = processes[0];
                    string path = GameFiles.ProcessPath(p);
                    if (path != null)
                    {
                        Require(GameFiles.Same(path, game.Image) && p.StartTime.ToUniversalTime() >= begin.AddSeconds(-1),
                                T("Could not verify the new game process.", "Не удалось подтвердить процесс игры."));
                        result = p;
                        return p;
                    }
                }
            }
            finally
            {
                foreach (var p in processes) if (p != result) p.Dispose();
            }
            Thread.Sleep(250);
        }
        throw new TimeoutException(T("Game did not start within 85 seconds.", "Игра не запустилась за 85 секунд."));
    }

    private static void Play(GameFiles game, string steam, Deployment deployment, string data, bool measure)
    {
        var session = new Session();
        Console.WriteLine(T("Experimental offline menu only. Leave this window open until the game exits.",
                            "Только локальное меню. Оставь это окно открытым до выхода из игры."));
        try
        {
            using var ticket = Deployment.StartTicket(game);
            using var lease = deployment.Install(game);
            using var process = StartGame(game, steam);
            Console.WriteLine(T("Game started. Loading, PID ", "Игра запущена. Идёт загрузка, PID ") + process.Id);
            try { session.Monitor(process, data, measure); }
            catch (Exception e)
            {
                Console.Error.WriteLine(e.Message);
                if (!process.HasExited)
                {
                    Console.WriteLine(T("Exit the game normally to finish cleanup.", "Выйди из игры для завершения очистки."));
                    process.WaitForExit();
                }
                throw;
            }
        }
        finally
        {
            if (deployment.Recorded)
            {
                try { deployment.Cleanup(); }
                catch
                {
                    if (deployment.Pending)
                        Console.Error.WriteLine(T("Close the game, then run this EXE with --cleanup.",
                                                  "Закрой игру, затем запусти этот EXE с --cleanup."));
                    throw;
                }
                session.Record("cleanup", new { clock=DateTime.Now.ToString("o"), removed=Embedded.Sha256, intact=5 });
            }
        }
    }

    internal static int Run(Options option)
    {
        Console.WriteLine("SCRAPSCRAP W5700 " + Version + "  |  Steam " + GameFiles.App + "  |  Build " + GameFiles.Build);
        if (option.Action == "--help") { Help(); return 0; }
        if (option.Action == "--version") { Console.WriteLine("D3D11 SHA-256 " + Embedded.Sha256); return 0; }
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        Require(GameFiles.Local(local), "Missing LocalAppData.");
        string data = Path.Combine(local, "SCRAPSCRAP-W5700");
        var deployment = new Deployment(data);
        if (option.Action == "--cleanup") { deployment.Cleanup(); return 0; }
        Require(!deployment.Pending, T("Previous session found. Close the game and run --cleanup.",
                                      "Осталась запись сеанса. Закрой игру и выполни --cleanup."));
        Require(!GameFiles.Running(), T("Exit SCRAPSCRAP first.", "Сначала закрой SCRAPSCRAP."));
        bool launch = option.Action != "--check";
        bool localCheck = !launch && (option.Directory != null || File.Exists(Path.Combine(Path.GetDirectoryName(GameFiles.Self), GameFiles.ImageName)));
        string steam = localCheck ? null : GameFiles.SteamClient(launch);
        var game = GameFiles.Locate(option.Directory, GameFiles.Self, steam, launch);
        Console.WriteLine(game.Dir);
        Deployment.VerifyPayload();
        game.Verify(GameFiles.Self);
        Console.WriteLine(T("Five game hashes and embedded module OK.", "Пять файлов игры и встроенный модуль проверены."));
        Require(Environment.Is64BitProcess && Native.IsProcessorFeaturePresent(39),
                T("AVX and Windows x64 are required.", "Нужны AVX и Windows x64."));
        string adapter = Native.Adapter();
        Require(adapter != null, T("No active W5700 display (1002:7312).", "Активный дисплей на W5700 (1002:7312) не найден."));
        Console.WriteLine(adapter + "  |  AVX  |  x64");
        Console.WriteLine("Steam -applaunch " + GameFiles.App + " " + string.Join(" ", GameFiles.Flags));
        if (launch) Play(game, steam, deployment, data, option.Action == "--measure");
        else Console.WriteLine(T("Check passed. Game not started.", "Проверка пройдена. Игра не запускалась."));
        return 0;
    }

    public static int Main(string[] args)
    {
        try
        {
            Console.OutputEncoding = new UTF8Encoding(false);
            var options = Options.Parse(args);
            using var unique = new Mutex(false, MutexName);
            bool owner = false;
            try
            {
                try { owner = unique.WaitOne(0); } catch (AbandonedMutexException) { owner = true; }
                Require(owner, T("Another session is open.", "Другой сеанс уже запущен."));
                return Run(options);
            }
            finally { if (owner) unique.ReleaseMutex(); }
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(T("Stopped. ", "Остановлено. ") + e.Message);
            if (args.Length == 0 && Native.OwnConsole())
            {
                Console.WriteLine(T("Press Enter to close.", "Для выхода нажми Enter."));
                Console.ReadLine();
            }
            return 1;
        }
    }
}
