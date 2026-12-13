using System;
using System.Collections.Generic;
using System.IO;

namespace ZeroTrace.Core.Safety
{
    public static class SystemGuard
    {
        private static readonly HashSet<string> ProtectedPaths = new(StringComparer.OrdinalIgnoreCase)
        {
            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            Environment.GetFolderPath(Environment.SpecialFolder.System),
            Environment.GetFolderPath(Environment.SpecialFolder.SystemX86),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            @"C:\",
            @"C:\Users",
            @"C:\ProgramData",
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "WinSxS"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "SysWOW64"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "WindowsApps"),
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            Environment.GetFolderPath(Environment.SpecialFolder.MyMusic),
            Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
            Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads")
        };

        private static readonly string[] ProtectedRegistryKeys =
        {
            @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT",
            @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer",
            @"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control",
            @"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\Tcpip",
            @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer"
        };

        public static bool IsSafeToDeletePath(string targetPath)
        {
            if (string.IsNullOrWhiteSpace(targetPath)) return false;

            try
            {
                string normalizedPath = Path.GetFullPath(targetPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

                if (ProtectedPaths.Contains(normalizedPath))
                    return false;

                if (Directory.GetDirectoryRoot(normalizedPath).TrimEnd('\\').Equals(normalizedPath, StringComparison.OrdinalIgnoreCase))
                    return false;

                string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                if (normalizedPath.StartsWith(Path.Combine(winDir, "System32"), StringComparison.OrdinalIgnoreCase) ||
                    normalizedPath.StartsWith(Path.Combine(winDir, "SysWOW64"), StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }

                return true;
            }
            catch
            {
                return false;
            }
        }

        public static bool IsSafeToDeleteRegistry(string registryPath)
        {
            if (string.IsNullOrWhiteSpace(registryPath)) return false;

            foreach (var protectedKey in ProtectedRegistryKeys)
            {
                if (registryPath.Equals(protectedKey, StringComparison.OrdinalIgnoreCase) ||
                    protectedKey.StartsWith(registryPath + "\\", StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
            }

            if (!registryPath.Contains('\\')) return false;

            return true;
        }
    }
}

