using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Diagnostics;
using System.Security.Cryptography;
using Microsoft.Win32;
using static Messages;

// Only the measured Steam app/build is eligible. No binary patching or arbitrary launch commands.
internal sealed class GameFiles
{
    internal const string App = "5279840", Build = "27323992";
    internal const string FolderName = "SCRAPSCRAP", ImageName = "scrapscrap.exe", DllName = "d3d11.dll";
    internal const string Manifest = "appmanifest_" + App + ".acf";
    internal readonly string Dir, Image, Proxy, Acf;
    internal static readonly string Self = Path.GetFullPath(typeof(GameFiles).Assembly.Location);
    internal static readonly string[] Flags = {
        "-force-feature-level-11-0", "-force-gfx-jobs", "legacy", "-job-worker-count", "1"
    };
    internal static readonly Dictionary<string,string> Original=new(StringComparer.OrdinalIgnoreCase) {
        ["baselib.dll"]="368B11FD3E372D938AE3AA0759B1F961D66BF5CB990EA1A573951B5E95ECB4BC",
        ["GameAssembly.dll"]="C68BEA0C61E11FF051856C24CD9B27E61BC6C81BA18F38B987645F8AC1A50E64",
        ["scrapscrap.exe"]="2BA52A4AADFEC9107BAAF6891C2F7CBCBB9FD1C8E59A178F7DCD650CC19D5AD3",
        ["UnityCrashHandler64.exe"]="2A6E9E8D775D8C5DD3A9B89190A152CD1F0537B8812E8603D3D01DB531891813",
        ["UnityPlayer.dll"]="78EC69DAB5574F216863EEC417C8DC3D7AC1916E6922B2B6658EFE78FE185456"
    };

    internal static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    internal static bool Local(string path) => path != null && path.Length >= 3 &&
        ((path[0] >= 'a' && path[0] <= 'z') || (path[0] >= 'A' && path[0] <= 'Z')) &&
        path[1] == ':' && (path[2] == '\\' || path[2] == '/') && path.IndexOf(':', 2) < 0;

    internal static void Plain(string path)
    {
        Require((File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0,
            T("Refusing link or junction ", "Обнаружена ссылка или точка соединения ") + path);
    }

    internal static void PlainTree(string path)
    {
        Require(Local(path), T("Expected a local drive path.", "Нужен локальный путь с буквой диска."));
        for (var dir = new DirectoryInfo(path); dir != null; dir = dir.Parent) Plain(dir.FullName);
    }

    internal static string Hash(Stream stream)
    {
        using var sha = SHA256.Create();
        return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
    }

    internal static string HashFile(string path)
    {
        Plain(path);
        using var file = File.OpenRead(path);
        return Hash(file);
    }

    internal GameFiles(string path)
    {
        Require(Local(path), T("Use a full local game path.", "Укажи полный локальный путь к игре."));
        var dir = new DirectoryInfo(Path.GetFullPath(path).TrimEnd('\\'));
        Require(Same(dir.Name, FolderName) && Same(dir.Parent?.Name, "common") &&
                Same(dir.Parent?.Parent?.Name, "steamapps"),
            T(@"Expected ...\steamapps\common\SCRAPSCRAP.", @"Нужен каталог ...\steamapps\common\SCRAPSCRAP."));
        Dir = dir.FullName;
        Image = Path.Combine(Dir, ImageName);
        Proxy = Path.Combine(Dir, DllName);
        Acf = Path.Combine(dir.Parent.Parent.FullName, Manifest);
    }

    // Only read individual quoted values in Steam's text files. Never execute strings from VDF.
    private static IEnumerable<string> Fields(string path, string field)
    {
        Plain(path);
        Require(new FileInfo(path).Length <= 4194304, "Unexpected Steam metadata size.");
        var pattern = new Regex("^\\s*\"" + Regex.Escape(field) + "\"\\s+\"([^\"\\r\\n]*)\"\\s*$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
        foreach (var line in File.ReadLines(path, Encoding.UTF8))
        {
            var match = pattern.Match(line);
            if (match.Success) yield return match.Groups[1].Value.Replace(@"\\", @"\");
        }
    }

    internal void VerifyOriginals()
    {
        PlainTree(Dir);
        foreach (var pair in Original)
        {
            string file = Path.Combine(Dir, pair.Key);
            Require(File.Exists(file) && HashFile(file) == pair.Value,
                T("Missing or modified game file ", "Отсутствует или изменён файл игры ") + pair.Key +
                T(". Check the game version.", ". Проверь версию игры."));
        }
    }

    internal void Verify(string self)
    {
        PlainTree(Dir);
        Require(File.Exists(Acf), T("Missing Steam manifest ", "Не найден манифест Steam ") + Acf);
        Require(Fields(Acf, "appid").SingleOrDefault() == App &&
                Same(Fields(Acf, "installdir").SingleOrDefault(), FolderName) &&
                Fields(Acf, "buildid").SingleOrDefault() == Build,
                T("Only the Steam build ", "Поддерживается только сборка Steam ") + Build + ".");
        Require(!File.Exists(Proxy) && !Directory.Exists(Proxy),
            T("d3d11.dll already exists. Nothing will be replaced.",
              "В папке уже есть d3d11.dll. Файл останется без изменений."));
        VerifyOriginals();
        foreach (var file in Directory.EnumerateFiles(Dir))
        {
            // The one executable next to the game may be this very launcher, even if renamed.
            if (Original.ContainsKey(Path.GetFileName(file)) || Same(file, self)) continue;
            string ext = Path.GetExtension(file);
            Require(!new[] { ".dll", ".exe", ".asi" }.Contains(ext, StringComparer.OrdinalIgnoreCase),
                T("Unexpected program or module beside the game ", "Посторонняя программа или модуль рядом с игрой ") +
                Path.GetFileName(file));
        }
    }

    internal static string SteamClient(bool active)
    {
        var running = Process.GetProcessesByName("steam");
        try
        {
            foreach (var process in running)
            {
                string path = ProcessPath(process);
                if (Local(path) && Same(Path.GetFileName(path), "steam.exe") && File.Exists(path)) return path;
            }
        }
        finally { foreach (var process in running) process.Dispose(); }
        Require(!active, T("Open Steam under the same Windows account first.", "Сначала открой Steam в той же учётной записи Windows."));
        foreach (var key in new[] { @"HKEY_CURRENT_USER\Software\Valve\Steam",
                                     @"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam",
                                     @"HKEY_LOCAL_MACHINE\SOFTWARE\Valve\Steam" })
        {
            string path;
            try { path = Registry.GetValue(key, key.Contains("CURRENT_USER") ? "SteamPath" : "InstallPath", null) as string; }
            catch (System.Security.SecurityException) { continue; }
            catch (UnauthorizedAccessException) { continue; }
            if (Local(path))
            {
                string client = Path.GetFullPath(Path.Combine(path, "steam.exe"));
                if (File.Exists(client)) return client;
            }
        }
        return null;
    }

    internal static string ProcessPath(Process process)
    {
        try { return process.MainModule?.FileName; }
        catch (System.ComponentModel.Win32Exception) { return null; }
        catch (InvalidOperationException) { return null; }
    }

    internal static string[] Libraries(string client)
    {
        if (string.IsNullOrEmpty(client)) return Array.Empty<string>();
        var root = Path.GetDirectoryName(client);
        var folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { root };
        foreach (string sub in new[] { "steamapps", "config" })
        {
            string vdf = Path.Combine(root, sub, "libraryfolders.vdf");
            if (!File.Exists(vdf)) continue;
            foreach (string path in Fields(vdf, "path"))
                if (Local(path)) folders.Add(Path.GetFullPath(path));
            break;
        }
        return folders.Select(path => Path.GetFullPath(Path.Combine(path, "steamapps", "common", FolderName)))
            .Where(dir => File.Exists(Path.Combine(dir, ImageName)) &&
                          File.Exists(Path.Combine(Directory.GetParent(dir).Parent.FullName, Manifest)))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    internal static GameFiles Locate(string requested, string self, string client, bool launching)
    {
        string adjacent = Path.GetDirectoryName(self);
        string chosen = requested;
        if (chosen == null && File.Exists(Path.Combine(adjacent, ImageName))) chosen = adjacent;
        if (!launching && chosen != null) return new GameFiles(chosen);
        var found = Libraries(client);
        Require(found.Length == 1, found.Length == 0 ?
            T("No registered SCRAPSCRAP installation found. Open Steam and verify your library.",
              "Установка SCRAPSCRAP не найдена. Открой Steam и проверь библиотеку.") :
            T("Multiple installations found. Check a specific copy with --check --game-dir.",
              "Найдено несколько установок. Проверь нужную через --check --game-dir."));
        var result = new GameFiles(chosen ?? found[0]);
        Require(Same(result.Dir, found[0]), T("Steam points to another installation.", "Steam указывает на другую установку."));
        return result;
    }

    internal static bool Running()
    {
        var processes = Process.GetProcessesByName("scrapscrap");
        try { return processes.Length > 0; }
        finally { foreach (var process in processes) process.Dispose(); }
    }
}
