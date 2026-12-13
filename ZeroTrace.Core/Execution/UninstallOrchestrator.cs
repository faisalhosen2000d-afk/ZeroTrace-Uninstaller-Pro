using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Win32;
using ZeroTrace.Core.Models;
using ZeroTrace.Core.Safety;

namespace ZeroTrace.Core.Execution
{
    public class CleanupResult
    {
        public int DeletedCount { get; set; }
        public int ScheduledForRebootCount { get; set; }
        public int FailedCount { get; set; }
        public long FreedSpaceBytes { get; set; }
        public List<string> Logs { get; set; } = new();
    }

    public class UninstallOrchestrator
    {
        /// <summary>
        /// ধাপ ১: অ্যাপের নিজস্ব অফিসিয়াল আনইনস্টলার চালানো (যদি ফোর্স মোড না হয়)।
        /// </summary>
        public async Task<(bool Success, string Message)> RunOfficialUninstallerAsync(InstalledApp app, bool silentMode = false)
        {
            return await Task.Run(() =>
            {
                try
                {
                    // ক. অ্যাপের চলমান প্রসেস আগে বন্ধ করা
                    ProcessUnlocker.TerminateAppProcesses(app.InstallLocation, app.DisplayName);

                    // খ. Modern Store App (AppX) হলে PowerShell দিয়ে রিমুভ করা
                    if (app.AppType == AppArchitectureType.ModernStoreAppx)
                    {
                        var psiAppx = new ProcessStartInfo
                        {
                            FileName = "powershell.exe",
                            Arguments = $"-NoProfile -Command \"Remove-AppxPackage -Package '{app.Id}'\"",
                            UseShellExecute = false,
                            CreateNoWindow = true
                        };
                        using var p = Process.Start(psiAppx);
                        p?.WaitForExit(30000);
                        return (true, "Store App package removed.");
                    }

                    // গ. MSI প্যাকেজ হলে msiexec দিয়ে আনইনস্টল করা
                    if (app.AppType == AppArchitectureType.WindowsInstallerMsi && !string.IsNullOrWhiteSpace(app.ProductGuid))
                    {
                        string modeFlag = silentMode ? "/qn" : "/qb";
                        var psiMsi = new ProcessStartInfo
                        {
                            FileName = "msiexec.exe",
                            Arguments = $"/x {app.ProductGuid} {modeFlag} /norestart",
                            UseShellExecute = true
                        };
                        using var p = Process.Start(psiMsi);
                        p?.WaitForExit();
                        return (true, "MSI Uninstaller completed.");
                    }

                    // ঘ. সাধারণ Win32 EXE আনইনস্টলার চালানো
                    string cmd = silentMode && !string.IsNullOrWhiteSpace(app.QuietUninstallString)
                        ? app.QuietUninstallString
                        : app.UninstallString;

                    if (string.IsNullOrWhiteSpace(cmd))
                        return (false, "No uninstall command found. Proceeding directly to Force Deep Clean.");

                    var (exe, args) = ParseCommandLine(cmd);
                    var psi = new ProcessStartInfo
                    {
                        FileName = exe,
                        Arguments = args,
                        UseShellExecute = true
                    };

                    using var proc = Process.Start(psi);
                    proc?.WaitForExit();
                    return (true, "Standard uninstaller finished.");
                }
                catch (Exception ex)
                {
                    return (false, $"Standard uninstaller warning: {ex.Message}");
                }
            });
        }

        /// <summary>
        /// ধাপ ২: সিলেক্ট করা সব অবশিষ্ট ফাইল, ফোল্ডার, রেজিস্ট্রি এবং সার্ভিস চিরতরে মুছে ফেলা।
        /// </summary>
        public async Task<CleanupResult> ExecuteZeroTraceCleanupAsync(InstalledApp app, IEnumerable<LeftoverItem> selectedItems, bool createBackup = true)
        {
            return await Task.Run(() =>
            {
                var result = new CleanupResult();

                foreach (var item in selectedItems)
                {
                    if (!item.IsSelected) continue;

                    try
                    {
                        if (item.Type == LeftoverType.Directory)
                        {
                            if (!SystemGuard.IsSafeToDeletePath(item.Path))
                            {
                                result.Logs.Add($"[BLOCKED BY GUARD] Protected path skipped: {item.Path}");
                                continue;
                            }

                            if (Directory.Exists(item.Path))
                            {
                                DeleteDirectoryForcefully(item.Path, result);
                            }
                        }
                        else if (item.Type == LeftoverType.File || item.Type == LeftoverType.PrefetchTrace || item.Type == LeftoverType.Shortcut)
                        {
                            if (!SystemGuard.IsSafeToDeletePath(item.Path)) continue;

                            if (File.Exists(item.Path))
                            {
                                DeleteFileForcefully(item.Path, item.SizeBytes, result);
                            }
                        }
                        else if (item.Type == LeftoverType.WindowsService)
                        {
                            ProcessUnlocker.StopAndDeleteWindowsService(item.Name);
                            result.DeletedCount++;
                            result.Logs.Add($"[SERVICE REMOVED] {item.Name}");
                        }
                        else if (item.Type == LeftoverType.RegistryKey)
                        {
                            if (!SystemGuard.IsSafeToDeleteRegistry(item.Path)) continue;
                            if (createBackup) RestoreManager.ExportRegistryKeyBackup(item.Path, app.DisplayName);

                            if (DeleteRegistryKey(item.Path))
                            {
                                result.DeletedCount++;
                                result.Logs.Add($"[REGISTRY DELETED] {item.Path}");
                            }
                            else
                            {
                                result.FailedCount++;
                            }
                        }
                        else if (item.Type == LeftoverType.RegistryValue)
                        {
                            if (DeleteRegistryValue(item.Path))
                            {
                                result.DeletedCount++;
                                result.Logs.Add($"[AUTORUN VALUE REMOVED] {item.Path}");
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        result.FailedCount++;
                        result.Logs.Add($"[ERROR] {item.Path} -> {ex.Message}");
                    }
                }

                return result;
            });
        }

        private static void DeleteDirectoryForcefully(string dirPath, CleanupResult result)
        {
            // ভেতরের সব ফাইলের ReadOnly অ্যাট্রিবিউট সরিয়ে ডিলিট করা
            foreach (var file in Directory.EnumerateFiles(dirPath, "*", SearchOption.AllDirectories))
            {
                try
                {
                    long size = new FileInfo(file).Length;
                    File.SetAttributes(file, FileAttributes.Normal);
                    File.Delete(file);
                    result.FreedSpaceBytes += size;
                }
                catch
                {
                    // লকড ফাইল হলে Restart Manager দিয়ে আনলক করে আবার চেষ্টা করা
                    ProcessUnlocker.UnlockFile(file);
                    try
                    {
                        long size = new FileInfo(file).Length;
                        File.SetAttributes(file, FileAttributes.Normal);
                        File.Delete(file);
                        result.FreedSpaceBytes += size;
                    }
                    catch
                    {
                        // তাও লক থাকলে রিবুটে ডিলিট সিডিউল করা
                        if (BootTimeDeleter.ScheduleDeleteOnReboot(file))
                        {
                            result.ScheduledForRebootCount++;
                            result.Logs.Add($"[REBOOT SCHEDULED] Locked file queued for boot deletion: {file}");
                        }
                    }
                }
            }

            try
            {
                Directory.Delete(dirPath, recursive: true);
                result.DeletedCount++;
                result.Logs.Add($"[FOLDER DELETED] {dirPath}");
            }
            catch
            {
                if (BootTimeDeleter.ScheduleDeleteOnReboot(dirPath))
                {
                    result.ScheduledForRebootCount++;
                    result.Logs.Add($"[REBOOT SCHEDULED] Folder queued for boot deletion: {dirPath}");
                }
                else
                {
                    result.FailedCount++;
                }
            }
        }

        private static void DeleteFileForcefully(string filePath, long size, CleanupResult result)
        {
            try
            {
                File.SetAttributes(filePath, FileAttributes.Normal);
                File.Delete(filePath);
                result.DeletedCount++;
                result.FreedSpaceBytes += size;
                result.Logs.Add($"[FILE DELETED] {filePath}");
            }
            catch
            {
                ProcessUnlocker.UnlockFile(filePath);
                try
                {
                    File.SetAttributes(filePath, FileAttributes.Normal);
                    File.Delete(filePath);
                    result.DeletedCount++;
                    result.FreedSpaceBytes += size;
                    result.Logs.Add($"[UNLOCKED & DELETED] {filePath}");
                }
                catch
                {
                    if (BootTimeDeleter.ScheduleDeleteOnReboot(filePath))
                    {
                        result.ScheduledForRebootCount++;
                        result.Logs.Add($"[REBOOT SCHEDULED] {filePath}");
                    }
                    else
                    {
                        result.FailedCount++;
                    }
                }
            }
        }

        private static bool DeleteRegistryKey(string fullRegistryPath)
        {
            try
            {
                int firstSlash = fullRegistryPath.IndexOf('\\');
                if (firstSlash <= 0) return false;

                string hiveName = fullRegistryPath[..firstSlash];
                string subKeyPath = fullRegistryPath[(firstSlash + 1)..];

                RegistryHive hive = hiveName.Equals("HKEY_LOCAL_MACHINE", StringComparison.OrdinalIgnoreCase)
                    ? RegistryHive.LocalMachine
                    : RegistryHive.CurrentUser;

                using var base64 = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
                base64.DeleteSubKeyTree(subKeyPath, throwOnMissingSubKey: false);

                using var base32 = RegistryKey.OpenBaseKey(hive, RegistryView.Registry32);
                base32.DeleteSubKeyTree(subKeyPath, throwOnMissingSubKey: false);

                return true;
            }
            catch
            {
                return false;
            }
        }

        private static bool DeleteRegistryValue(string fullValuePath)
        {
            try
            {
                // ফরম্যাট: HKEY_CURRENT_USER\Software\...\Run\[ValueName]
                int bracketStart = fullValuePath.LastIndexOf(@"\[", StringComparison.Ordinal);
                if (bracketStart <= 0 || !fullValuePath.EndsWith(']')) return false;

                string keyPath = fullValuePath[..bracketStart];
                string valueName = fullValuePath[(bracketStart + 2)..^1];

                int firstSlash = keyPath.IndexOf('\\');
                string hiveName = keyPath[..firstSlash];
                string subKeyPath = keyPath[(firstSlash + 1)..];

                RegistryHive hive = hiveName.Equals("HKEY_LOCAL_MACHINE", StringComparison.OrdinalIgnoreCase)
                    ? RegistryHive.LocalMachine
                    : RegistryHive.CurrentUser;

                using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
                using var subKey = baseKey.OpenSubKey(subKeyPath, writable: true);
                subKey?.DeleteValue(valueName, throwOnMissingValue: false);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static (string Exe, string Args) ParseCommandLine(string commandLine)
        {
            commandLine = commandLine.Trim();
            if (commandLine.StartsWith('"'))
            {
                int endQuote = commandLine.IndexOf('"', 1);
                if (endQuote > 1)
                {
                    string exe = commandLine[1..endQuote];
                    string args = commandLine[(endQuote + 1)..].Trim();
                    return (exe, args);
                }
            }
            int firstSpace = commandLine.IndexOf(' ');
            if (firstSpace > 0 && File.Exists(commandLine[..firstSpace]))
            {
                return (commandLine[..firstSpace], commandLine[(firstSpace + 1)..].Trim());
            }
            return (commandLine, string.Empty);
        }
    }
}
