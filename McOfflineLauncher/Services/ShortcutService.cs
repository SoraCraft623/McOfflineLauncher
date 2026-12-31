using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace McOfflineLauncher.Services;

public static class ShortcutService
{
    public static string BuildLaunchArguments(
        string versionName,
        string? directConnectServer = null,
        bool demoMode = false)
    {
        var parts = new List<string> { $"--launch \"{EscapeArg(versionName)}\"" };

        if (!string.IsNullOrWhiteSpace(directConnectServer))
        {
            parts.Add($"--server \"{EscapeArg(directConnectServer.Trim())}\"");
        }

        if (demoMode)
        {
            parts.Add("--demo");
        }

        return string.Join(' ', parts);
    }

    public static string SanitizeShortcutFileName(string versionName)
    {
        char[] invalid = Path.GetInvalidFileNameChars();
        string cleaned = new string((versionName ?? string.Empty)
            .Trim()
            .Select(ch => invalid.Contains(ch) ? '_' : ch)
            .ToArray())
            .Trim();

        if (string.IsNullOrWhiteSpace(cleaned))
        {
            cleaned = "Minecraft";
        }

        return $"Minecraft - {cleaned}.lnk";
    }

    public static string CreateDesktopShortcut(
        string versionName,
        string? executablePath = null,
        string? directConnectServer = null,
        bool demoMode = false,
        string? targetDirectoryOverride = null)
    {
        if (string.IsNullOrWhiteSpace(versionName))
        {
            throw new ArgumentException("版本名称不能为空。", nameof(versionName));
        }

        string exePath = string.IsNullOrWhiteSpace(executablePath)
            ? (Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "McOfflineLauncher.exe"))
            : executablePath;

        string targetDir = string.IsNullOrWhiteSpace(targetDirectoryOverride)
            ? Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)
            : targetDirectoryOverride;

        if (string.IsNullOrWhiteSpace(targetDir))
        {
            throw new InvalidOperationException("无法定位 Windows 桌面目录。");
        }

        Directory.CreateDirectory(targetDir);
        string shortcutPath = Path.Combine(targetDir, SanitizeShortcutFileName(versionName));
        string args = BuildLaunchArguments(versionName, directConnectServer, demoMode);
        string workDir = Path.GetDirectoryName(exePath) ?? AppContext.BaseDirectory;

        object shellLink = new ShellLink();
        try
        {
            var link = (IShellLinkW)shellLink;
            link.SetPath(exePath);
            link.SetArguments(args);
            link.SetWorkingDirectory(workDir);
            link.SetIconLocation(exePath, 0);
            link.SetDescription($"直接启动 Minecraft 版本：{versionName}");

            var persistFile = (IPersistFile)shellLink;
            persistFile.Save(shortcutPath, true);
        }
        finally
        {
            if (Marshal.IsComObject(shellLink))
            {
                Marshal.ReleaseComObject(shellLink);
            }
        }

        return shortcutPath;
    }

    public static (string TargetPath, string Arguments) ReadShortcut(string shortcutPath)
    {
        object shellLink = new ShellLink();
        try
        {
            var persistFile = (IPersistFile)shellLink;
            persistFile.Load(shortcutPath, 0);

            var link = (IShellLinkW)shellLink;
            var pathBuf = new StringBuilder(1024);
            var argsBuf = new StringBuilder(1024);
            link.GetPath(pathBuf, pathBuf.Capacity, IntPtr.Zero, 0);
            link.GetArguments(argsBuf, argsBuf.Capacity);
            return (pathBuf.ToString(), argsBuf.ToString());
        }
        finally
        {
            if (Marshal.IsComObject(shellLink))
            {
                Marshal.ReleaseComObject(shellLink);
            }
        }
    }

    private static string EscapeArg(string raw) => raw.Replace("\"", "\\\"");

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
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cchMaxPath, IntPtr pfd, uint fFlags);
        void GetIDList(out IntPtr ppidl);
        void SetIDList(IntPtr pidl);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cchMaxName);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cchMaxPath);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cchMaxPath);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
        void GetHotkey(out ushort pwHotkey);
        void SetHotkey(ushort wHotkey);
        void GetShowCmd(out int piShowCmd);
        void SetShowCmd(int iShowCmd);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cchIconPath, out int piIcon);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, uint dwReserved);
        void Resolve(IntPtr hwnd, uint fFlags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
    }
}
