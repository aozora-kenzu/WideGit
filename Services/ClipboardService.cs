using System.Runtime.InteropServices;
using System.Text;

namespace WideGit.Services;

/// <summary>
/// Salin teks ke clipboard Windows lewat Win32 (API clipboard Avalonia 12
/// berubah dan tidak stabil di versi ini, jadi pakai Win32 langsung).
/// Harus dipanggil dari UI thread (STA), seperti semua RelayCommand.
/// </summary>
public static partial class ClipboardService
{
    private const uint CfUnicodeText = 13;
    private const uint GmemMoveable = 0x0002;
    private const int OpenRetryCount = 5;
    private const int OpenRetryDelayMs = 15;

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool OpenClipboard(IntPtr hWndNewOwner);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseClipboard();

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool EmptyClipboard();

    [LibraryImport("user32.dll", SetLastError = true)]
    private static partial IntPtr SetClipboardData(uint uFormat, IntPtr hMem);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial IntPtr GlobalAlloc(uint uFlags, nuint dwBytes);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial IntPtr GlobalLock(IntPtr hMem);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GlobalUnlock(IntPtr hMem);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial IntPtr GlobalFree(IntPtr hMem);

    public static bool TrySetText(string text)
    {
        try
        {
            if (!TryOpenClipboard())
            {
                return false;
            }

            try
            {
                _ = EmptyClipboard();
                var bytes = Encoding.Unicode.GetBytes(text + "\0");
                var hMem = GlobalAlloc(GmemMoveable, (nuint)bytes.Length);
                if (hMem == IntPtr.Zero)
                {
                    return false;
                }

                var ptr = GlobalLock(hMem);
                if (ptr == IntPtr.Zero)
                {
                    _ = GlobalFree(hMem);
                    return false;
                }

                try
                {
                    Marshal.Copy(bytes, 0, ptr, bytes.Length);
                }
                finally
                {
                    _ = GlobalUnlock(hMem);
                }

                if (SetClipboardData(CfUnicodeText, hMem) == IntPtr.Zero)
                {
                    // SetClipboardData gagal: kepemilikan tetap di kita, wajib di-free.
                    _ = GlobalFree(hMem);
                    return false;
                }

                // Kepemilikan hMem pindah ke sistem; jangan di-free.
                return true;
            }
            finally
            {
                _ = CloseClipboard();
            }
        }
        catch
        {
            return false;
        }
    }

    private static bool TryOpenClipboard()
    {
        for (var i = 0; i < OpenRetryCount; i++)
        {
            if (OpenClipboard(IntPtr.Zero))
            {
                return true;
            }

            if (i + 1 < OpenRetryCount)
            {
                Thread.Sleep(OpenRetryDelayMs);
            }
        }

        return false;
    }
}
