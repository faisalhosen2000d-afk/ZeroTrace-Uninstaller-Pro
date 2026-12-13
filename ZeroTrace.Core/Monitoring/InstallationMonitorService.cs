using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Win32;
using ZeroTrace.Core.Safety;

namespace ZeroTrace.Core.Monitoring
{
    public class InstallationMonitorService : IDisposable
    {
        private readonly List<FileSystemWatcher> _watchers = new();
        private readonly ConcurrentBag<string> _capturedDirs = new();
        private readonly ConcurrentBag<string> _capturedFiles = new();
        private HashSet<string> _preInstallRegistryKeys = new(StringComparer.OrdinalIgnoreCase);
        private bool _isMonitoring;

        public event Action<string>? OnActivityDetected;

        private static readonly (RegistryHive Hive, RegistryView View, string Path, string Prefix)[] MonitoredRegistryRoots =
        {
            (RegistryHive.CurrentUser, RegistryView.Registry64, @"Software", "HKEY_CURRENT_USER"),
            (RegistryHive.LocalMachine, RegistryView.Registry64, @"SOFTWARE", "HKEY_LOCAL_MACHINE"),
            (RegistryHive.LocalMachine, RegistryView.Registry32, @"SOFTWARE", "HKEY_LOCAL_MACHINE"),
            (RegistryHive.LocalMachine, RegistryView.Registry64, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", "HKEY_LOCAL_MACHINE"),
            (RegistryHive.LocalMachine, RegistryView.Registry32, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", "HKEY_LOCAL_MACHINE"),
            (RegistryHive.CurrentUser, RegistryView.Registry64, @"Software\Microsoft\Windows\CurrentVersion\Uninstall", "HKEY_CURRENT_USER"),
            (RegistryHive.LocalMachine, RegistryView.Registry64, @"SYSTEM\CurrentControlSet\Services", "HKEY_LOCAL_MACHINE")
        };

        /// <summary>
        /// ইনস্টলার রান করে এবং ইনস্টলেশন শেষ হওয়া পর্যন্ত সব ফাইল ও রেজিস্ট্রি পরিবর্তন রেকর্ড করে।
        /// </summary>
        public async Task<InstallationTraceLog> TraceInstallerAsync(string installerExePath, string customAppName = "")
        {
            if (!File.Exists(installerExePath))
                throw new FileNotFoundException("Installer file not found.", installerExePath);

            string appName = string.IsNullOrWhiteSpace(customAppName)
                ? Path.GetFileNameWithoutExtension(installerExePath)
                : customAppName;

            // ১. ইনস্টলেশনের আগের রেজিস্ট্রি স্ন্যাপশট নেওয়া
            _preInstallRegistryKeys = CaptureRegistrySnapshot();

            // ২. রিয়েল-টাইম ফাইল সিস্টেম ওয়াচার চালু করা
            StartFileWatchers();
            _isMonitoring = true;

            try
            {
                // ৩. ইনস্টলার প্রসেস চালু করে শেষ হওয়া পর্যন্ত অপেক্ষা করা
                var psi = new ProcessStartInfo
                {
                    FileName = installerExePath,
                    UseShellExecute = true
                };

                using var proc = Process.Start(psi);
                if (proc != null)
                {
                    await proc.WaitForExitAsync();
                }

                // সাব-ইনস্টলার থাকলে সেগুলো সেটেল হওয়ার জন্য সামান্য বিরতি
                await Task.Delay(2500);
            }
            finally
            {
                StopFileWatchers();
                _isMonitoring = false;
            }

            // ৪. ইনস্টলেশনের পরের রেজিস্ট্রি স্ন্যাপশট নিয়ে পার্থক্য (Diff) বের করা
            var postInstallRegistryKeys = CaptureRegistrySnapshot();
            var newlyCreatedRegistryKeys = postInstallRegistryKeys
                .Except(_preInstallRegistryKeys, StringComparer.OrdinalIgnoreCase)
                .Where(SystemGuard.IsSafeToDeleteRegistry)
                .ToList();

            // ৫. শুধু টপ-লেভেল নতুন ফোল্ডারগুলো ফিল্টার করে লগ তৈরি করা
            var distinctDirs = FilterTopLevelDirectories(_capturedDirs.Distinct(StringComparer.OrdinalIgnoreCase));
            var distinctFiles = _capturedFiles
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Where(f => !distinctDirs.Any(d => f.StartsWith(d + "\\", StringComparison.OrdinalIgnoreCase)))
                .Where(SystemGuard.IsSafeToDeletePath)
                .ToList();

            var traceLog = new InstallationTraceLog
            {
                AppName = appName,
                InstallerPath = installerExePath,
                RecordedAt = DateTime.Now,
                CreatedDirectories = distinctDirs,
                CreatedFiles = distinctFiles,
                CreatedRegistryKeys = newlyCreatedRegistryKeys
            };

            traceLog.SaveToDisk();
            return traceLog;
        }

        private void StartFileWatchers()
        {
            string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string[] watchRoots =
            {
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                Path.Combine(userProfile, "AppData", "Local"),
                Path.Combine(userProfile, "AppData", "LocalLow"),
                Path.Combine(userProfile, "AppData", "Roaming"),
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu)
            };

            foreach (var root in watchRoots)
            {
                if (!Directory.Exists(root)) continue;

                try
                {
                    var watcher = new FileSystemWatcher(root)
                    {
                        IncludeSubdirectories = true,
                        InternalBufferSize = 65536, // 64KB হাই-স্পিড বাফার যাতে কোনো ফাইল মিস না হয়
                        NotifyFilter = NotifyFilters.DirectoryName | NotifyFilters.FileName
                    };

                    watcher.Created += (s, e) =>
                    {
                        if (!_isMonitoring) return;
                        if (IsNoisePath(e.FullPath)) return;

                        if (Directory.Exists(e.FullPath))
                        {
                            _capturedDirs.Add(e.FullPath);
                            OnActivityDetected?.Invoke($"[DIR] {e.FullPath}");
                        }
                        else
                        {
                            _capturedFiles.Add(e.FullPath);
                            OnActivityDetected?.Invoke($"[FILE] {e.FullPath}");
                        }
                    };

                    watcher.EnableRaisingEvents = true;
                    _watchers.Add(watcher);
                }
                catch { }
            }
        }

        private void StopFileWatchers()
        {
            foreach (var w in _watchers)
            {
                try
                {
                    w.EnableRaisingEvents = false;
                    w.Dispose();
                }
                catch { }
            }
            _watchers.Clear();
        }

        private static HashSet<string> CaptureRegistrySnapshot()
        {
            var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var (hive, view, path, prefix) in MonitoredRegistryRoots)
            {
                try
                {
                    using var baseKey = RegistryKey.OpenBaseKey(hive, view);
                    using var subKey = baseKey.OpenSubKey(path);
                    if (subKey == null) continue;

                    foreach (var name in subKey.GetSubKeyNames())
                    {
                        keys.Add($@"{prefix}\{path}\{name}");
                    }
                }
                catch { }
            }

            return keys;
        }

        private static List<string> FilterTopLevelDirectories(IEnumerable<string> dirs)
        {
            var sorted = dirs.Where(SystemGuard.IsSafeToDeletePath).OrderBy(d => d.Length).ToList();
            var topLevel = new List<string>();

            foreach (var dir in sorted)
            {
                if (!topLevel.Any(parent => dir.StartsWith(parent + "\\", StringComparison.OrdinalIgnoreCase)))
                {
                    topLevel.Add(dir);
                }
            }
            return topLevel;
        }

        private static bool IsNoisePath(string path)
        {
            return path.Contains(@"\ZeroTraceUninstaller\", StringComparison.OrdinalIgnoreCase) ||
                   path.Contains(@"\Microsoft\Windows\Explorer\", StringComparison.OrdinalIgnoreCase) ||
                   path.Contains(@"\Packages\Microsoft.", StringComparison.OrdinalIgnoreCase) ||
                   path.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase);
        }

        public void Dispose()
        {
            StopFileWatchers();
        }
    }
}
