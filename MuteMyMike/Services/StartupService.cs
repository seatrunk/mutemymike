using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace MuteMyMike.Services;

public sealed class StartupService
{
    private const string ShortcutName = "MuteMyMike.lnk";
    private readonly LogService _log;

    public StartupService(LogService log)
    {
        _log = log;
    }

    private static string StartupFolder =>
        Environment.GetFolderPath(Environment.SpecialFolder.Startup);

    private static string ShortcutPath => Path.Combine(StartupFolder, ShortcutName);

    public bool IsEnabled() => File.Exists(ShortcutPath);

    public void SetEnabled(bool enabled)
    {
        try
        {
            if (enabled)
            {
                CreateShortcut();
                _log.Info("Startup shortcut created");
            }
            else if (File.Exists(ShortcutPath))
            {
                File.Delete(ShortcutPath);
                _log.Info("Startup shortcut removed");
            }
        }
        catch (Exception ex)
        {
            _log.Error("Failed to update startup shortcut", ex);
            throw;
        }
    }

    private void CreateShortcut()
    {
        var exePath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(exePath))
        {
            exePath = Path.Combine(AppContext.BaseDirectory, "MuteMyMike.exe");
        }

        object? linkObj = null;
        try
        {
            linkObj = new ShellLink();
            var link = (IShellLinkW)linkObj;
            link.SetPath(exePath);
            link.SetWorkingDirectory(Path.GetDirectoryName(exePath) ?? AppContext.BaseDirectory);
            link.SetDescription("MuteMyMike push-to-talk");

            var file = (IPersistFile)link;
            file.Save(ShortcutPath, true);
        }
        finally
        {
            if (linkObj is not null && Marshal.IsComObject(linkObj))
            {
                Marshal.FinalReleaseComObject(linkObj);
            }
        }
    }

    [ComImport]
    [Guid("00021401-0000-0000-C000-000000000046")]
    private class ShellLink;

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("000214F9-0000-0000-C000-000000000046")]
    private interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cchMaxPath, IntPtr pfd, int fFlags);
        void GetIDList(out IntPtr ppidl);
        void SetIDList(IntPtr pidl);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cchMaxName);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cchMaxPath);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cchMaxPath);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
        void GetHotkey(out short pwHotkey);
        void SetHotkey(short wHotkey);
        void GetShowCmd(out int piShowCmd);
        void SetShowCmd(int iShowCmd);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cchIconPath, out int piIcon);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, int dwReserved);
        void Resolve(IntPtr hwnd, int fFlags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
    }
}
