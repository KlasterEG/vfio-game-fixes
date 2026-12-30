// Separate entry point compiled only by Build.ps1 -Test. No Steam client, game, game data
// or live GPU workload required. The fixture's five files are manufactured in this directory.
using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

internal static class Tests
{
    private static int passed;
    private static void Assert(bool condition, string name)
    {
        if (!condition) throw new Exception("FAIL " + name);
        Console.WriteLine("OK  " + name);
        passed++;
    }

    private static void Reject(Action action, string name)
    {
        try { action(); }
        catch (InvalidOperationException) { Assert(true, name); return; }
        catch (ArgumentException) { Assert(true, name); return; }
        throw new Exception("Unexpected success " + name);
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr LoadLibraryEx(string path, IntPtr file, uint flags);
    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern IntPtr GetProcAddress(IntPtr library, string name);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate uint CreateDevice(IntPtr adapter, uint type, IntPtr software, uint flags, IntPtr levels,
        uint count, uint sdk, IntPtr device, IntPtr level, IntPtr context);

    // Probe the module from a short-lived copy of this test program. An invalid SDK number
    // exercises the path/ticket handshake without creating a graphics device or drawing frames.
    private static int Probe(bool expected)
    {
        var path = Path.Combine(Path.GetDirectoryName(GameFiles.Self), GameFiles.DllName);
        if (GameFiles.HashFile(path) != Embedded.Sha256) return 20;
        var lib = LoadLibraryEx(path, IntPtr.Zero, 0x800);
        if (lib == IntPtr.Zero) return 21;
        if (GetProcAddress(lib, "LabControl") != IntPtr.Zero) return 22;
        var entry = GetProcAddress(lib, "D3D11CreateDevice");
        if (entry == IntPtr.Zero) return 23;
        IntPtr z = IntPtr.Zero;
        var call = Marshal.GetDelegateForFunctionPointer<CreateDevice>(entry);
        if (call(z, 0, z, 0, z, 0, 0, z, z, z) == 0) return 24;
        try
        {
            using var stats = MemoryMappedFile.OpenExisting(Deployment.Stats, MemoryMappedFileRights.Read);
            using var view = stats.CreateViewAccessor(0, 256, MemoryMappedFileAccess.Read);
            if (!expected || view.ReadInt64(16) != 261232 ||
                view.ReadInt64(24) != Process.GetCurrentProcess().Id || view.ReadInt64(0) != 256 ||
                view.ReadInt64(8) <= Native.Tick()) return 25;
            return 0;
        }
        catch (FileNotFoundException) { return expected ? 26 : 0; }
    }

    private static void ProbeChild(GameFiles game, bool ticket, string name)
    {
        if (GameFiles.HashFile(game.Image) != GameFiles.HashFile(GameFiles.Self)) throw new Exception("Invalid fixture.");
        var info = new ProcessStartInfo(game.Image, ticket ? "--probe-on" : "--probe-off")
        {
            UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden,
            WorkingDirectory = game.Dir
        };
        using var child = Process.Start(info);
        if (!child.WaitForExit(15000)) throw new TimeoutException("Test probe is still running.");
        Assert(child.ExitCode == 0, name + " (code " + child.ExitCode + ")");
    }

    private static void CheckMonitor()
    {
        using var memory = MemoryMappedFile.CreateNew(null, 47200L * 8);
        using var m = memory.CreateViewAccessor();
        const int pid = 1234;
        m.Write(16L, 261232L);
        m.Write(24L, (long)pid);
        m.Write(32L, 1L);
        m.Write(48L, 1L);
        m.Write(8L * (11200 + 9000 + 13), 1L);
        Reject(() => Session.Renew(m, pid + 1), "different PID refused");
        Assert(m.ReadInt64(0) == 0, "failed renewal leaves control unchanged");
        Session.Renew(m, pid);
        Assert(m.ReadInt64(0) == 256 && m.ReadInt64(29*8) == 39 &&
            m.ReadInt64(8) - Native.Tick() > 175000, "profile 39, 256 B threshold and bounded lease");
        m.Write(8L * (11200 + 9000 * 3 + 8726), 1L);
        Reject(() => Session.Renew(m, pid), "per-device error refused");
    }

    private static void Fixture(string root)
    {
        Assert(Options.Parse(Array.Empty<string>()).Action == "start", "double-click entry");
        Reject(() => Options.Parse(new[]{"--measure","--check"}), "conflicting modes refused");
        Reject(() => Options.Parse(new[]{"--game-dir"}), "missing path refused");
        Reject(() => Options.Parse(new[]{"--cleanup","--game-dir",root}), "no user-supplied cleanup target");
        Reject(() => Options.Parse(new[]{"--other"}), "no arbitrary arguments passed to Steam");
        Reject(() => new GameFiles(root), "non-Steam layout refused");
        Deployment.VerifyPayload();
        var library = Path.Combine(root, "Библиотека №1");
        string dir = Path.Combine(library, "steamapps", "common", GameFiles.FolderName);
        Directory.CreateDirectory(dir);
        var game = new GameFiles(dir);
        string launcher = Path.Combine(dir, "Мой фикс.exe");
        File.Copy(GameFiles.Self, launcher);
        var client = Path.Combine(root, "Steam", "steam.exe");
        string vdf = Path.Combine(root, "Steam", "steamapps", "libraryfolders.vdf");
        Directory.CreateDirectory(Path.GetDirectoryName(vdf));
        File.WriteAllText(vdf, "\"libraryfolders\"\r\n{\r\n\t\"1\"\r\n\t{\r\n\t\t\"path\"\t\"" +
            library.Replace(@"\", @"\\") + "\"\r\n\t}\r\n}");
        string manifest = "\"AppState\"\n{\n \"appid\" \"5279840\"\n \"installdir\" \"SCRAPSCRAP\"\n \"buildid\" \"27323992\"\n}";
        File.WriteAllText(game.Acf, manifest);
        // Only this test process uses fixture digests. The EXE built for release has no test entry point.
        foreach (var name in GameFiles.Original.Keys.ToArray())
        {
            string file = Path.Combine(dir, name);
            if (name == GameFiles.ImageName) File.Copy(GameFiles.Self, file);
            else File.WriteAllText(file, "fixture " + name);
            GameFiles.Original[name] = GameFiles.HashFile(file);
        }
        Assert(GameFiles.Locate(null, launcher, null, false).Dir == dir, "renamed launcher beside game");
        Assert(GameFiles.Locate(null, GameFiles.Self, client, true).Dir == dir, "secondary library with spaces and Unicode");
        Assert(GameFiles.Locate(dir, GameFiles.Self, null, false).Dir == dir, "explicit directory, no Steam needed for check");
        Reject(() => GameFiles.Locate(dir + "2", GameFiles.Self, client, true), "other install refused");
        game.Verify(launcher);
        File.WriteAllText(game.Acf, manifest.Replace("27323992", "99999999"));
        Reject(() => game.Verify(launcher), "different Steam build refused");
        File.WriteAllText(game.Acf, manifest);
        string sample = Path.Combine(dir, "baselib.dll");
        File.WriteAllText(sample, "changed");
        Reject(() => game.Verify(launcher), "different game file refused");
        File.WriteAllText(sample, "fixture baselib.dll");
        File.Delete(launcher);
        File.WriteAllText(Path.Combine(dir,"third.dll"), "other");
        Reject(() => game.Verify(GameFiles.Self), "conflicting module refused");
        File.Delete(Path.Combine(dir,"third.dll"));
        var data = Path.Combine(root, "state");
        var d = new Deployment(data);
        File.WriteAllText(game.Proxy, "keep this");
        Reject(() => d.Install(game).Dispose(), "existing d3d11.dll refused");
        d.Cleanup();
        Assert(File.ReadAllText(game.Proxy) == "keep this" && !d.Pending, "cleanup without a receipt preserves unrelated DLL");
        File.Delete(game.Proxy);
        using (var staged = d.Install(game))
        {
            Assert(d.Pending && GameFiles.HashFile(game.Proxy) == Embedded.Sha256, "staged embedded resource verified");
            ProbeChild(game, false, "orphan cannot activate");
            using (var other = Deployment.StartTicket(new GameFiles(Path.Combine(root,"other","steamapps","common","SCRAPSCRAP"))))
                ProbeChild(game, false, "different full path cannot activate");
            using (var ticket = Deployment.StartTicket(game))
                ProbeChild(game, true, "native session ticket handshake");
        }
        d.Cleanup();
        Assert(!File.Exists(game.Proxy) && !d.Pending, "normal cleanup");
        d.Install(game).Dispose();
        new Deployment(data).Cleanup();
        Assert(!File.Exists(game.Proxy) && !d.Pending, "interrupted session recovery");
        d.Install(game).Dispose();
        string keep = Path.Combine(dir, "owned.tmp");
        File.Move(game.Proxy, keep);
        File.Copy(keep, game.Proxy);
        Reject(() => d.Cleanup(), "identical bytes with a different file identity preserved");
        Assert(File.Exists(game.Proxy) && d.Pending, "refusal retains receipt");
        File.Delete(game.Proxy);
        File.Move(keep, game.Proxy);
        byte[] saved = File.ReadAllBytes(game.Proxy);
        File.WriteAllText(game.Proxy, "modified");
        Reject(() => d.Cleanup(), "changed contents preserved");
        Assert(File.ReadAllText(game.Proxy) == "modified", "altered file still there");
        File.WriteAllBytes(game.Proxy, saved);
        d.Cleanup();
        d.Install(game).Dispose();
        File.Delete(game.Proxy);
        d.Cleanup();
        Assert(!d.Pending && !File.Exists(game.Proxy), "stale session, file already absent");
        CheckMonitor();
    }

    public static int Main(string[] args)
    {
        try
        {
            if (args.Length != 0) return Probe(args[0] == "--probe-on");
            using var unique = new Mutex(false, @"Local\WorkPC_SCRAPSCRAP_Menu_27323992");
            if (!unique.WaitOne(0) || GameFiles.Running()) throw new Exception("Close the game and launcher before running tests.");
            string parent = Path.GetDirectoryName(GameFiles.Self);
            GameFiles.PlainTree(parent);
            string token = "fixture-" + Guid.NewGuid().ToString("N");
            string root = Path.GetFullPath(Path.Combine(parent, token));
            if (Directory.Exists(root) || Path.GetDirectoryName(root) != parent || Path.GetFileName(root) != token)
                throw new Exception("Unsafe test directory.");
            Directory.CreateDirectory(root);
            try { Fixture(root); }
            finally
            {
                GameFiles.PlainTree(root);
                if (Path.GetFullPath(root) == Path.Combine(parent, token)) Directory.Delete(root, true);
                unique.ReleaseMutex();
            }
            Console.WriteLine("PASS  " + passed + " checks. No Steam request, gameplay or rendering workload.");
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
    }
}
