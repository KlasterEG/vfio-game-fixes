using System;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Diagnostics;
using System.Linq;
using System.Globalization;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using static Messages;

internal sealed class Session
{
    internal const int Mode = 39;
    private static readonly string PlayerLog = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        @"AppData\LocalLow\maisonbap\ScrapScrap\Player.log");
    private string measurePath;

    internal void Record(string name, object value)
    {
        if (measurePath == null) return;
        using var s = new FileStream(Path.Combine(measurePath, name + ".json"), FileMode.CreateNew, FileAccess.Write);
        byte[] bytes = Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(value));
        s.Write(bytes, 0, bytes.Length);
        s.Flush(true);
    }

    private static bool Revealed(DateTime since)
    {
        try
        {
            if (!File.Exists(PlayerLog) || File.GetLastWriteTimeUtc(PlayerLog) < since.AddSeconds(-1)) return false;
            using var f = new FileStream(PlayerLog, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (f.Length > 262144) f.Position = f.Length - 262144;
            using var r = new StreamReader(f);
            while (r.ReadLine() is string line) if (line.Contains("[Load] Revealed at ")) return true;
        }
        catch (IOException) { }
        return false;
    }

    private static MemoryMappedFile Open(Process process)
    {
        var timer = Stopwatch.StartNew();
        while (!process.HasExited && timer.Elapsed.TotalSeconds < 85)
        {
            try { return MemoryMappedFile.OpenExisting(Deployment.Stats, MemoryMappedFileRights.ReadWrite); }
            catch (FileNotFoundException) { Thread.Sleep(250); }
        }
        throw new TimeoutException(T("No contact with the D3D11 module.", "Нет связи с модулем D3D11."));
    }

    static void Results(string folder){
        var info=File.ReadAllText(Path.Combine(folder,"menu.csv.txt")).Trim().Split(' ')
            .Select(t=>t.Split(new[]{'='},2)).Where(t=>t.Length==2).ToDictionary(t=>t[0],t=>t[1]);
        var locale=CultureInfo.CurrentCulture;
        static double Num(string s)=>double.Parse(s,CultureInfo.InvariantCulture);
        string F(double x,string format="F2")=>x.ToString(format,locale);
        var seconds=new int[(int)Math.Floor(Num(info["sec"]))];
        var slow=0;int below=0,steps=0;long frame=-1;
        double previous=-1;
        foreach(string row in File.ReadLines(Path.Combine(folder,"menu.csv")).Skip(1)){
            var fields=row.Split(',');
            long cur=long.Parse(fields[1],CultureInfo.InvariantCulture);
            if(frame<0){frame=cur;continue;}
            if(cur==frame)continue;
            Require(cur>frame, "Frame counter reset.");
            var t=Num(fields[0])-Num(fields[14])*.5;
            int k=(int)Math.Floor(t/1000);
            if(k>=0&&k<seconds.Length)seconds[k]+=checked((int)(cur-frame));
            if(cur==frame+1&&previous>=0){
                steps++;
                if(t-previous<=1000.0/60)below++;
                if(t-previous>1000.0/30)slow++;
            }
            previous=t;frame=cur;
        }
        var good=seconds.Count(n=>n>=60);double fps=Num(info["fps"]);
        bool valid=Num(info["backgroundPolls"])==0&&Num(info["cancelled"])==0&&Num(info["lateErrors"])==0&&Num(info["poolErrors"])==0&&Num(info["poolOps"])>0;
        var summary=string.Join(Environment.NewLine,new[]{
            T("SCRAPSCRAP menu, policy ", "Меню SCRAPSCRAP, профиль ")+Mode,
            F(fps)+" FPS, "+info["frames"]+T(" submitted frames", " поданных кадров"),
            seconds.Min()+"–"+seconds.Max()+" FPS, ≥60 FPS "+good+"/"+seconds.Length+T(" seconds", " с"),
            "P50 "+F(Num(info["p50ms"]))+" ms, P95 "+F(Num(info["p95ms"]))+" ms, P99 "+F(Num(info["p99ms"]))+" ms",
            "≤16.67 ms "+F(100.0*below/Math.Max(1,steps),"F1")+"%, >33.33 ms "+slow,
            T("Multi-frame polls ", "Опросов с несколькими кадрами ")+info["jumps"]+
                T(", focus ", ", фокус ")+F(Num(info["focusPct"]))+"%",
            valid ? T("Focus and counters OK.", "Фокус и счётчики в норме.") :
                T("Invalid run. Check focus, cancellations and errors.", "Замер недействителен. Проверь фокус, отмены и ошибки."),
            T("Windows counts submissions. Keep the menu in focus throughout the test.",
              "Windows считает поданные кадры. Оставь меню в фокусе на весь замер.")
        });
        using(var output=new StreamWriter(new FileStream(Path.Combine(folder,"summary.txt"),FileMode.CreateNew,FileAccess.Write),new UTF8Encoding(true)))
            output.WriteLine(summary);
        Console.WriteLine(summary);
    }

    // Wire format matches Trace in WorkPcCB.cpp. Validate the session before changing any counters.
    internal static long Total(MemoryMappedViewAccessor m, int i)
    {
        long value = m.ReadInt64(i * 8L);
        for (int j = 0; j < 4; j++) value += m.ReadInt64((11200L + 9000L*j + i) * 8);
        return value;
    }

    internal static void Renew(MemoryMappedViewAccessor m, int pid)
    {
        long V(int i) => m.ReadInt64(i*8L);
        long Count(int i) => Total(m, i);
        Require(V(2) == 261232 && V(3) == pid && V(4) == 1 && V(6) > 0 && V(7) == 0 &&
            Count(8705) == 0 && Count(8726) == 0 && Count(18) == 0 && Count(16) == 0 && Count(8737) == 0 &&
            Count(13) > 0, T("W5700 or buffer validation failed. Stopping optimization.",
                             "Сбой проверки W5700 или передачи данных. Оптимизация остановлена."));
        m.Write(29*8L, (long)Mode);
        m.Write(8L, Native.Tick() + 180000L);
        m.Write(0L, 256L);
    }

    internal void Monitor(Process p, string root, bool measure)
    {
        using var shared = Open(p);
        using var m = shared.CreateViewAccessor();
        long V(int i) => m.ReadInt64(i*8L);
        long Count(int i) => Total(m, i);
        bool Own() => V(2) == 261232 && V(3) == p.Id;
        DateTime since = p.StartTime.ToUniversalTime();
        try
        {
            var timer = Stopwatch.StartNew();
            while (!p.HasExited && timer.Elapsed.TotalSeconds < 150)
            {
                if (Own() && V(7) != 0) throw new InvalidOperationException(
                    T("Unsupported graphics device. Close the game.", "Несовместимое видеоустройство. Закрой игру."));
                if (Own() && V(24) > 0 && Revealed(since)) break;
                Thread.Sleep(400);
            }
            if (p.HasExited) throw new InvalidOperationException(T("The game exited before the menu.", "Игра закрылась до появления меню."));
            Require(Own() && V(24) > 0 && Revealed(since),
                T("No confirmed menu in Player.log. Close the game.", "Не удалось подтвердить загрузку меню в Player.log. Закрой игру."));
            Renew(m, p.Id);
            Console.WriteLine(T("Menu ready. Active profile ", "Меню загружено. Активирован профиль ") + Mode + ", PID " + p.Id);
            Exception measureError = null;
            if (measure)
            {
                try
                {
                    var now = DateTime.Now;
                    string path = Path.Combine(root, "Logs", now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + "-" + p.Id);
                    Require(!Directory.Exists(path), "Measurement directory already exists.");
                    Directory.CreateDirectory(path);
                    GameFiles.PlainTree(path);
                    measurePath = path;
                    Record("startup", new { start=p.StartTime.ToString("o"), elapsed_ms=(long)(now-p.StartTime).TotalMilliseconds,
                        pid=p.Id, clock=now.ToString("o"), firstPulse=V(24), relayed=Count(13), source="Player.log" });
                    Record("trial", new { sha256=Embedded.Sha256, gameBuild=GameFiles.Build, arguments=GameFiles.Flags,
                        mode=256, policy=Mode, build=Launcher.Version });
                    Console.WriteLine(T("Keep the menu focused for 100 seconds. Output ", "Оставь меню в фокусе на 100 секунд. Результат ") + path);
                    FrameMeter.Capture(p.Id, m, 90, 8, Path.Combine(path,"menu.csv"), Path.Combine(path,"sizes.csv"));
                    Results(path);
                    Console.WriteLine(T("Measurement finished. Exit normally when ready.", "Замер завершён. Можно выйти из игры."));
                }
                catch (Exception e)
                {
                    measureError = e;
                    Console.Error.WriteLine(T("Measurement failed. ", "Ошибка замера. ") + e.Message);
                }
                if (!p.HasExited) Renew(m, p.Id);
            }
            while (!p.WaitForExit(15000)) Renew(m, p.Id);
            Record("end", new { clock=DateTime.Now.ToString("o"), pid=p.Id, exitCode=p.ExitCode, policy=Mode,
                relay=Count(13), completed=Count(15), busy=Count(16), failMap=Count(18), cacheHits=Count(8702),
                lateErrors=Count(8705), poolMaps=Count(8716), poolErrors=Count(8726), updFallback=Count(8737),
                shadow=Count(8740), extraHits=Count(8744), active=V(6), skippedExpired=V(25) });
            Require(p.ExitCode == 0 && Count(13) == Count(15) && Count(16) == 0 && Count(18) == 0 &&
                    Count(8705) == 0 && Count(8726) == 0 && Count(8737) == 0,
                    T("Review the game exit code and final counters.", "Проверь код завершения и итоговые счётчики."));
            if (measureError != null) throw new InvalidOperationException(T("Incomplete measurement.", "Замер неполный."), measureError);
        }
        finally
        {
            if (!p.HasExited && Own()) { m.Write(0L, 0L); m.Write(8L, 0L); }
        }
    }
}
