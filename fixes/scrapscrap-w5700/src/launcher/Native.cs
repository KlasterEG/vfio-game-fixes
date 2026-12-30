using System;
using System.IO;
using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using static Messages;

internal static class Native
{
    [DllImport("kernel32.dll", EntryPoint="GetTickCount64")]
    internal static extern long Tick();

    [DllImport("kernel32.dll")]
    internal static extern bool IsProcessorFeaturePresent(uint feature);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Display
    {
        internal int size;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] internal string name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] internal string model;
        internal uint flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] internal string id;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] internal string key;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool EnumDisplayDevices(string name, uint index, ref Display data, uint flags);

    internal static string Adapter()
    {
        for (uint i = 0; i < 128; i++)
        {
            var display = new Display { size = Marshal.SizeOf(typeof(Display)) };
            if (!EnumDisplayDevices(null, i, ref display, 0)) break;
            if ((display.flags & 1) != 0 &&
                display.id.IndexOf(@"PCI\VEN_1002&DEV_7312", StringComparison.OrdinalIgnoreCase) == 0 &&
                Array.Exists(display.model.Split(' '), x => GameFiles.Same(x, "W5700"))) return display.model;
        }
        return null;
    }

    [DllImport("kernel32.dll")]
    private static extern uint GetConsoleProcessList([Out] uint[] ids, uint count);

    internal static bool OwnConsole()
    {
        return !Console.IsInputRedirected && !Console.IsOutputRedirected && !Console.IsErrorRedirected &&
            GetConsoleProcessList(new uint[2], 2) == 1;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FileInfo32
    {
        internal uint attributes, creationLo, creationHi, accessLo, accessHi, writeLo, writeHi;
        internal uint volume, sizeHi, sizeLo, links, indexHi, indexLo;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle file, out FileInfo32 data);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern SafeFileHandle CreateFile(string path, uint access, uint share, IntPtr security,
                                                    uint creation, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetFileInformationByHandle(SafeFileHandle file, uint type, ref uint remove, uint size);

    internal static string Identity(SafeFileHandle file)
    {
        if (!GetFileInformationByHandle(file, out var i)) throw new Win32Exception(Marshal.GetLastWin32Error());
        Require((i.attributes & ((uint)FileAttributes.ReparsePoint | (uint)FileAttributes.Directory)) == 0 &&
                i.links == 1 && (i.indexLo != 0 || i.indexHi != 0),
                T("Expected a regular file with one link.", "Нужен обычный файл без дополнительных ссылок."));
        return $"{i.volume:X8}-{i.indexHi:X8}{i.indexLo:X8}-{i.creationHi:X8}{i.creationLo:X8}";
    }

    // Open the file itself exclusively (do not follow a reparse point). Check and remove by
    // the same handle. A renamed replacement with identical bytes still fails the identity test.
    internal static void RemoveMatching(string path, string identity, string hash)
    {
        const uint readDelete = 0x80010000, openExisting = 3, openReparsePoint = 0x00200000;
        using var handle = CreateFile(path, readDelete, 0, IntPtr.Zero, openExisting, openReparsePoint, IntPtr.Zero);
        if (handle.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error(), "Cannot open exclusively " + path);
        using var stream = new FileStream(handle, FileAccess.Read);
        Require(Identity(handle) == identity && GameFiles.Hash(stream) == hash,
            T("File identity or SHA-256 changed. Keeping ", "Идентификатор или SHA-256 изменился. Оставляю ") + path);
        Require(!GameFiles.Running(), T("Close the game first.", "Сначала закрой игру."));
        uint remove = 1;
        if (!SetFileInformationByHandle(handle, 4, ref remove, 4)) throw new Win32Exception(Marshal.GetLastWin32Error());
    }
}
