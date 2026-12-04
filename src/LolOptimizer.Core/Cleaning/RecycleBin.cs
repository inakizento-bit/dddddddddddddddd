using System.Runtime.InteropServices;

namespace LolOptimizer.Core.Cleaning;

public interface IRecycleBin
{
    (long Bytes, long Items) Query();
    bool Empty();
}

/// <summary>Papelera de reciclaje real de Windows (API shell32).</summary>
public sealed class WindowsRecycleBin : IRecycleBin
{
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct SHQUERYRBINFO
    {
        public uint cbSize;
        public long i64Size;
        public long i64NumItems;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHQueryRecycleBinW(string? pszRootPath, ref SHQUERYRBINFO pSHQueryRBInfo);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHEmptyRecycleBinW(IntPtr hwnd, string? pszRootPath, uint dwFlags);

    private const uint NoConfirmation = 0x1, NoProgressUi = 0x2, NoSound = 0x4;

    public (long Bytes, long Items) Query()
    {
        if (!OperatingSystem.IsWindows()) return (0, 0);
        var info = new SHQUERYRBINFO { cbSize = (uint)Marshal.SizeOf<SHQUERYRBINFO>() };
        return SHQueryRecycleBinW(null, ref info) == 0 ? (info.i64Size, info.i64NumItems) : (0, 0);
    }

    public bool Empty()
    {
        if (!OperatingSystem.IsWindows()) return false;
        return SHEmptyRecycleBinW(IntPtr.Zero, null, NoConfirmation | NoProgressUi | NoSound) >= 0;
    }
}
