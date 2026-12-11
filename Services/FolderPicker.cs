using System.Runtime.InteropServices;
using Avalonia.Controls;

namespace WideGit.Services;

/// <summary>
/// Folder picker Win32 (IFileDialog) — dialog pilih folder bawaan Windows,
/// tanpa WinForms. Harus dipanggil dari STA thread (Main sudah [STAThread]).
/// </summary>
public static partial class FolderPicker
{
    // FOS_PICKFOLDERS: hanya folder yang bisa dipilih. FOS_FORCEFILESYSTEM: hasil harus path file system.
    private const uint FosPickFolders = 0x00000020;
    private const uint FosForceFilesystem = 0x00000040;

    // SIGDN_FILESYSPATH: minta path file system dari IShellItem.
    private const uint SigdnFileSysPath = 0x80058000;

    private static readonly Guid IidIShellItem = new("43826D1E-E718-42EE-BC55-A1E261C37BFE");

    /// <summary>Buka dialog pilih folder; kembalikan path yang dipilih, atau null kalau dibatalkan.</summary>
    public static string? PickFolder(Window parent, string initialPath)
    {
        IFileDialog? dialog = null;
        IShellItem? result = null;
        try
        {
            dialog = (IFileDialog)new FileOpenDialog();
            dialog.SetOptions(FosPickFolders | FosForceFilesystem);

            // Folder awal: ubah path jadi IShellItem lalu jadikan folder dialog.
            if (!string.IsNullOrWhiteSpace(initialPath) && Directory.Exists(initialPath))
            {
                var iid = IidIShellItem;
                if (SHCreateItemFromParsingName(initialPath, nint.Zero, ref iid, out var itemPtr) == 0
                    && itemPtr != nint.Zero)
                {
                    try
                    {
                        var folder = (IShellItem)Marshal.GetObjectForIUnknown(itemPtr);
                        dialog.SetFolder(folder);
                        Marshal.ReleaseComObject(folder);
                    }
                    finally
                    {
                        Marshal.Release(itemPtr);
                    }
                }
            }

            var hwnd = parent.TryGetPlatformHandle()?.Handle ?? nint.Zero;
            if (dialog.Show(hwnd) != 0)
            {
                // Dibatalkan atau gagal: kembalikan null.
                return null;
            }

            if (dialog.GetResult(out result) != 0 || result is null)
            {
                return null;
            }

            if (result.GetDisplayName(SigdnFileSysPath, out var path) != 0)
            {
                return null;
            }

            return path;
        }
        catch
        {
            return null;
        }
        finally
        {
            if (result is not null)
            {
                Marshal.ReleaseComObject(result);
            }

            if (dialog is not null)
            {
                Marshal.ReleaseComObject(dialog);
            }
        }
    }

    [LibraryImport("shell32.dll", EntryPoint = "SHCreateItemFromParsingName", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int SHCreateItemFromParsingName(string pszPath, nint pbc, ref Guid riid, out nint ppv);

    // IFileDialog (COM). Urutan method harus sama dengan vtable aslinya;
    // parameter yang tidak dipakai dinyatakan sebagai nint agar layout tetap benar.
    [ComImport]
    [Guid("42F85136-DB7E-439C-85F1-E4075D135FC8")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IFileDialog
    {
        [PreserveSig] int Show(nint parent);
        [PreserveSig] int SetFileTypes(uint cFileTypes, nint rgFilterSpec);
        [PreserveSig] int SetFileTypeIndex(uint iFileType);
        [PreserveSig] int GetFileTypeIndex(out uint piFileType);
        [PreserveSig] int Advise(nint pfde, out uint pdwCookie);
        [PreserveSig] int Unadvise(uint dwCookie);
        [PreserveSig] int SetOptions(uint fos);
        [PreserveSig] int GetOptions(out uint pfos);
        [PreserveSig] int SetDefaultFolder(IShellItem psi);
        [PreserveSig] int SetFolder(IShellItem psi);
        [PreserveSig] int GetFolder(out IShellItem ppsi);
        [PreserveSig] int GetCurrentSelection(out IShellItem ppsi);
        [PreserveSig] int SetFileName([MarshalAs(UnmanagedType.LPWStr)] string pszName);
        [PreserveSig] int GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string pszName);
        [PreserveSig] int SetTitle([MarshalAs(UnmanagedType.LPWStr)] string pszTitle);
        [PreserveSig] int SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string pszText);
        [PreserveSig] int SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string pszLabel);
        [PreserveSig] int GetResult(out IShellItem ppsi);
        [PreserveSig] int AddPlace(IShellItem psi, int fdap);
        [PreserveSig] int SetDefaultExtension([MarshalAs(UnmanagedType.LPWStr)] string pszDefaultExtension);
        [PreserveSig] int Close(int hr);
        [PreserveSig] int SetClientGuid(ref Guid guid);
        [PreserveSig] int ClearClientData();
        [PreserveSig] int SetFilter(nint pFilter);
    }

    // IShellItem (COM). Hanya method yang dipakai dialog yang didefinisikan penuh;
    // sisanya cukup menjaga urutan vtable.
    [ComImport]
    [Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem
    {
        [PreserveSig] int BindToHandler(nint pbc, ref Guid bhid, ref Guid riid, out nint ppv);
        [PreserveSig] int GetParent(out IShellItem ppsi);
        [PreserveSig] int GetDisplayName(uint sigdnName, [MarshalAs(UnmanagedType.LPWStr)] out string ppszName);
        [PreserveSig] int GetAttributes(uint sfgaoMask, out uint psfgaoAttribs);
        [PreserveSig] int Compare(IShellItem psi, uint hint, out int piOrder);
    }

    // Coclass dialog "Open File" bawaan Windows.
    [ComImport]
    [Guid("DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7")]
    private class FileOpenDialog
    {
    }
}
