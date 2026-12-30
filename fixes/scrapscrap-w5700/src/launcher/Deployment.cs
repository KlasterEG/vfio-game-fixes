using System;
using System.IO;
using System.Text;
using System.Collections.Generic;
using System.IO.MemoryMappedFiles;
using static Messages;

// Only a completed, verified payload is renamed into place. A recovery record is
// durable before that rename. Neither the temporary name nor d3d11.dll is reusable.
internal sealed class Deployment
{
    internal const string Ticket = @"Local\SCRAPSCRAP_W5700_27323992_ticket_v1";
    internal const string Stats = @"Local\SCRAPSCRAP_W5700_27323992_stats_v1";
    private const string Header = "SCRAPSCRAP-W5700/1";
    private readonly string root, receipt;
    internal bool Recorded { get; private set; }
    internal bool Pending => File.Exists(receipt) || Directory.Exists(receipt);
    internal Deployment(string folder)
    {
        root = folder;
        receipt = Path.Combine(root, "active.txt");
    }

    private static Stream Payload() => typeof(Deployment).Assembly.GetManifestResourceStream("SCRAPSCRAP.W5700.Native")
        ?? throw new InvalidDataException("Missing native resource.");

    internal static void VerifyPayload()
    {
        using var module = Payload();
        Require(GameFiles.Hash(module) == Embedded.Sha256, T("Embedded module checksum mismatch.", "Ошибка проверки встроенного модуля."));
    }

    internal static MemoryMappedFile StartTicket(GameFiles game)
    {
        var path = Encoding.Unicode.GetBytes(game.Image + "\0");
        Require(path.Length <= 2048, "Game path too long.");
        var ticket = MemoryMappedFile.CreateNew(Ticket, 2048, MemoryMappedFileAccess.ReadWrite);
        try
        {
            using var view = ticket.CreateViewAccessor();
            view.WriteArray(0, path, 0, path.Length);
            return ticket;
        }
        catch { ticket.Dispose(); throw; }
    }

    private static string TempPath(GameFiles game, string id) =>
        Path.Combine(game.Dir, ".scrapscrap-" + id + ".tmp");

    internal FileStream Install(GameFiles game)
    {
        // Always repeat the preflight at the point of use, including after any user delay.
        VerifyPayload();
        game.Verify(GameFiles.Self);
        Require(!GameFiles.Running(), T("Close the game first.", "Сначала закрой игру."));
        Directory.CreateDirectory(root);
        GameFiles.PlainTree(root);
        Require(!Pending, T("Run --cleanup first.", "Сначала выполни --cleanup."));
        string id = Guid.NewGuid().ToString("N");
        string temporary = TempPath(game, id);
        string identity = null;
        try
        {
            using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
            {
                using var input = Payload();
                input.CopyTo(output);
                output.Flush(true);
                output.Position = 0;
                Require(GameFiles.Hash(output) == Embedded.Sha256, "Staging checksum mismatch.");
                identity = Native.Identity(output.SafeFileHandle);
            }
            string text = string.Join("\n", Header, id, Embedded.Sha256, identity, game.Dir);
            using (var record = new FileStream(receipt, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                byte[] data = Encoding.UTF8.GetBytes(text);
                record.Write(data, 0, data.Length);
                record.Flush(true);
                Recorded = true;
            }
            Require(!GameFiles.Running(), T("The game started during preparation.", "Игра запустилась во время подготовки."));
            File.Move(temporary, game.Proxy); // Same directory, never overwrite.
            var lease = new FileStream(game.Proxy, FileMode.Open, FileAccess.Read, FileShare.Read);
            try
            {
                Require(Native.Identity(lease.SafeFileHandle) == identity && GameFiles.Hash(lease) == Embedded.Sha256,
                    "Installed module verification failed.");
                return lease;
            }
            catch { lease.Dispose(); throw; }
        }
        catch
        {
            if (!Recorded && identity != null && File.Exists(temporary))
                Native.RemoveMatching(temporary, identity, Embedded.Sha256);
            throw;
        }
    }

    internal void Cleanup()
    {
        if (!Pending)
        {
            Console.WriteLine(T("No recorded session. Nothing to remove.", "Нет записи сеанса. Удалять нечего."));
            return;
        }
        Require(!GameFiles.Running(), T("Close SCRAPSCRAP first.", "Сначала закрой SCRAPSCRAP."));
        GameFiles.PlainTree(root);
        GameFiles.Plain(receipt);
        string recordId, recordHash;
        string[] lines;
        using (var file = new FileStream(receipt, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Require(file.Length > 0 && file.Length < 8192, "Invalid recovery record length.");
            recordId = Native.Identity(file.SafeFileHandle);
            recordHash = GameFiles.Hash(file);
            file.Position = 0;
            using var reader = new StreamReader(file, Encoding.UTF8);
            lines = reader.ReadToEnd().Split('\n');
        }
        Require(lines.Length == 5 && lines[0] == Header && Guid.TryParseExact(lines[1], "N", out _) &&
                lines[2] == Embedded.Sha256 && lines[3].Length == 42,
                T("Recovery record mismatch. Use the same EXE that started the session.",
                  "Запись сеанса не совпадает. Запусти очистку тем же EXE, который запускал игру."));
        var game = new GameFiles(lines[4]);
        Require(GameFiles.Same(game.Dir, lines[4]), "Invalid recovery path.");
        GameFiles.PlainTree(game.Dir);

        // A competing DLL can appear between preflight and rename. Prefer our still-staged
        // file, never touch the competitor. Never guess a target when the record is missing.
        string temporary = TempPath(game, lines[1]);
        var files = new HashSet<string>(Directory.EnumerateFileSystemEntries(game.Dir), StringComparer.OrdinalIgnoreCase);
        string target = files.Contains(temporary) ? temporary : game.Proxy;
        if (files.Contains(target))
        {
            GameFiles.Plain(target);
            Native.RemoveMatching(target, lines[3], Embedded.Sha256);
        }
        Native.RemoveMatching(receipt, recordId, recordHash);
        Recorded = false;
        Console.WriteLine(T("Temporary session cleared.", "Временный сеанс очищен."));
        // An update between launch and exit should never strand our exact module.
        game.VerifyOriginals();
        Console.WriteLine(T("All five original files verified.", "Все пять исходных файлов проверены."));
    }
}
