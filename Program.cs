using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using Avalonia;

namespace WideGit;

internal static partial class Program
{
    private const string MutexName = "WideGit-SingleInstance";

    // SW_RESTORE: tampilkan lagi jendela yang sedang minimize.
    private const int SwRestore = 9;

    [STAThread]
    public static void Main(string[] args)
    {
        // Single-instance: hanya satu WideGit yang boleh jalan.
        // Mutex dibuat tanpa initiallyOwned agar kasus abandoned mutex
        // (instance sebelumnya crash) bisa ditangani lewat WaitOne.
        using var mutex = new Mutex(initiallyOwned: false, name: MutexName, out _);

        bool acquired;
        try
        {
            acquired = mutex.WaitOne(0);
        }
        catch (AbandonedMutexException)
        {
            // Instance sebelumnya crash tanpa melepas mutex;
            // mutex sudah jadi milik kita sekarang.
            acquired = true;
        }

        if (!acquired)
        {
            // Instance lain sudah jalan: bawa jendelanya ke depan lalu keluar.
            BringExistingWindowToFront();
            return;
        }

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace();

    private static void BringExistingWindowToFront()
    {
        // Cari proses WideGit lain berdasarkan nama proses (bukan judul jendela,
        // supaya tidak keliru membuka jendela Explorer berjudul "WideGit").
        var currentPid = Environment.ProcessId;
        string currentName;
        using (var currentProcess = Process.GetCurrentProcess())
        {
            currentName = currentProcess.ProcessName;
        }

        var hwnd = nint.Zero;

        foreach (var proc in Process.GetProcessesByName(currentName))
        {
            using (proc)
            {
                if (proc.Id == currentPid)
                {
                    continue;
                }

                if (proc.MainWindowHandle != nint.Zero)
                {
                    hwnd = proc.MainWindowHandle;
                    break;
                }
            }
        }

        if (hwnd == nint.Zero)
        {
            return;
        }

        // Hanya restore jika sedang minimize agar jendela Maximized tidak berubah jadi Normal.
        if (IsIconic(hwnd))
        {
            _ = ShowWindow(hwnd, SwRestore);
        }

        _ = SetForegroundWindow(hwnd);
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsIconic(nint hWnd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ShowWindow(nint hWnd, int nCmdShow);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetForegroundWindow(nint hWnd);
}
