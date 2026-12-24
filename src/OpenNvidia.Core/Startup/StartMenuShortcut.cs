using System.Runtime.InteropServices;

namespace OpenNvidia.Core.Startup;

/// <summary>
/// Creates the per-user Start Menu shortcut for Open NVIDIA App using the
/// Windows Shell Link COM object. No installer or elevation required.
/// </summary>
public static class StartMenuShortcut
{
    public const string ShortcutFileName = "Open NVIDIA App.lnk";

    public static string ShortcutPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.Programs),
        ShortcutFileName);

    public static bool Exists() => File.Exists(ShortcutPath);

    /// <summary>
    /// Creates (or replaces) the Start Menu shortcut. Returns the .lnk path.
    /// Optional parameters exist for isolated testing.
    /// </summary>
    public static string Create(
        string? shortcutPath = null,
        string? executablePath = null,
        string? arguments = null,
        string? description = "Open NVIDIA App")
    {
        string target = executablePath ?? Environment.ProcessPath
            ?? throw new InvalidOperationException("Could not determine the application executable path.");
        if (string.IsNullOrWhiteSpace(target) || !File.Exists(target))
            throw new FileNotFoundException("The application executable was not found.", target);

        string linkPath = shortcutPath ?? ShortcutPath;
        string? directory = Path.GetDirectoryName(linkPath);
        if (!string.IsNullOrWhiteSpace(directory))
            Directory.CreateDirectory(directory);

        var shellLink = (IShellLinkW)new ShellLink();
        try
        {
            shellLink.SetPath(target);
            shellLink.SetWorkingDirectory(Path.GetDirectoryName(target) ?? string.Empty);
            shellLink.SetDescription(description ?? "Open NVIDIA App");
            shellLink.SetIconLocation(target, 0);
            if (!string.IsNullOrWhiteSpace(arguments))
                shellLink.SetArguments(arguments);

            ((IPersistFile)shellLink).Save(linkPath, true);
        }
        finally
        {
            Marshal.FinalReleaseComObject(shellLink);
        }

        return linkPath;
    }

    [ComImport]
    [Guid("00021401-0000-0000-C000-000000000046")]
    private class ShellLink
    {
    }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("000214F9-0000-0000-C000-000000000046")]
    private interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder pszFile, int cchMaxPath, IntPtr pfd, uint fFlags);
        void GetIDList(out IntPtr ppidl);
        void SetIDList(IntPtr pidl);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder pszName, int cchMaxName);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder pszDir, int cchMaxPath);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder pszArgs, int cchMaxPath);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
        void GetHotkey(out short pwHotkey);
        void SetHotkey(short wHotkey);
        void GetShowCmd(out int iShowCmd);
        void SetShowCmd(int iShowCmd);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder pszIconPath, int cchIconPath, out int iIcon);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, uint dwReserved);
        void Resolve(IntPtr hwnd, uint fFlags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
    }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("0000010b-0000-0000-C000-000000000046")]
    private interface IPersistFile
    {
        void GetClassID(out Guid pClassID);
        [PreserveSig]
        int IsDirty();
        void Load([MarshalAs(UnmanagedType.LPWStr)] string pszFileName, uint dwMode);
        void Save([MarshalAs(UnmanagedType.LPWStr)] string pszFileName, [MarshalAs(UnmanagedType.Bool)] bool fRemember);
        void SaveCompleted([MarshalAs(UnmanagedType.LPWStr)] string pszFileName);
        void GetCurFile([MarshalAs(UnmanagedType.LPWStr)] string ppszFileName);
    }
}
