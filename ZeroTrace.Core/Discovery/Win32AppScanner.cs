using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using ZeroTrace.Core.Models;

namespace ZeroTrace.Core.Discovery
{
    public static class Win32AppScanner
    {
        private static readonly (RegistryHive Hive, RegistryView View, string SubKey)[] RegistryLocations =
        {
            (RegistryHive.LocalMachine, RegistryView.Registry64, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"),
            (RegistryHive.LocalMachine, RegistryView.Registry32, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"),
            (RegistryHive.CurrentUser, RegistryView.Registry64, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"),
            (RegistryHive.CurrentUser, RegistryView.Registry32, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall")
        };

        // উইন্ডোজের কোর প্রাইমারি কম্পোনেন্ট যেগুলো ডিলিট করা উচিত নয়
        private static readonly string[] ProtectedSystemKeywords =
        {
            "Microsoft Visual C++",
            "Microsoft .NET",
            "Windows SDK",
            "Windows Driver Package",
            "Microsoft Update Health Tools",
            "Microsoft Edge WebView2"
        };

        public static List<InstalledApp> ScanWin32Apps()
        {
            var apps = new List<InstalledApp>();
            var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var (hive, view, subKeyPath) in RegistryLocations)
            {
                try
                {
                    using var baseKey = RegistryKey.OpenBaseKey(hive, view);
                    using var uninstallKey = baseKey.OpenSubKey(subKeyPath);
                    if (uninstallKey == null) continue;

                    foreach (string keyName in uninstallKey.GetSubKeyNames())
                    {
                        using var appKey = uninstallKey.OpenSubKey(keyName);
                        if (appKey == null) continue;

                        // হিডেন সিস্টেম কম্পোনেন্ট ও উইন্ডোজ আপডেট বাদ দেওয়া
                        object? sysComp = appKey.GetValue("SystemComponent");
                        if (sysComp is int intVal && intVal == 1) continue;

                        string? releaseType = appKey.GetValue("ReleaseType")?.ToString();
                        if (!string.IsNullOrEmpty(releaseType) &&
                            (releaseType.Equals("Update", StringComparison.OrdinalIgnoreCase) ||
                             releaseType.Equals("Hotfix", StringComparison.OrdinalIgnoreCase) ||
                             releaseType.Equals("Security Update", StringComparison.OrdinalIgnoreCase)))
                        {
                            continue;
                        }

                        string? displayName = appKey.GetValue("DisplayName")?.ToString()?.Trim();
                        if (string.IsNullOrWhiteSpace(displayName)) continue;

                        string? uninstallString = appKey.GetValue("UninstallString")?.ToString()?.Trim();
                        if (string.IsNullOrWhiteSpace(uninstallString)) continue;

                        // ডুপ্লিকেট প্রতিরোধ
                        string uniqueKey = $"{displayName}_{appKey.GetValue("DisplayVersion")}";
                        if (seenIds.Contains(uniqueKey)) continue;
                        seenIds.Add(uniqueKey);

                        string publisher = appKey.GetValue("Publisher")?.ToString()?.Trim() ?? "Unknown Publisher";
                        string installLocation = CleanPath(appKey.GetValue("InstallLocation")?.ToString());
                        string displayIcon = CleanPath(appKey.GetValue("DisplayIcon")?.ToString());

                        // InstallLocation খালি থাকলে DisplayIcon থেকে ফোল্ডার অনুমান করা
                        if (string.IsNullOrEmpty(installLocation) && !string.IsNullOrEmpty(displayIcon) && File.Exists(displayIcon))
                        {
                            string? parentDir = Path.GetDirectoryName(displayIcon);
                            if (!string.IsNullOrEmpty(parentDir) && !parentDir.Contains("Windows\\Installer", StringComparison.OrdinalIgnoreCase))
                            {
                                installLocation = parentDir;
                            }
                        }

                        // সাইজ ক্যালকুলেশন (রেজিস্ট্রির EstimatedSize KB-তে থাকে)
                        long sizeBytes = 0;
                        if (appKey.GetValue("EstimatedSize") is int sizeKb && sizeKb > 0)
                        {
                            sizeBytes = (long)sizeKb * 1024;
                        }

                        // MSI GUID শনাক্তকরণ
                        string guid = ExtractGuid(keyName) ?? ExtractGuid(uninstallString) ?? string.Empty;
                        bool isMsi = !string.IsNullOrEmpty(guid) || uninstallString.Contains("msiexec", StringComparison.OrdinalIgnoreCase);

                        string hivePrefix = hive == RegistryHive.LocalMachine ? "HKEY_LOCAL_MACHINE" : "HKEY_CURRENT_USER";
                        string fullRegPath = $@"{hivePrefix}\{subKeyPath}\{keyName}";

                        apps.Add(new InstalledApp
                        {
                            Id = keyName,
                            DisplayName = displayName,
                            Publisher = publisher,
                            DisplayVersion = appKey.GetValue("DisplayVersion")?.ToString() ?? string.Empty,
                            InstallDate = FormatInstallDate(appKey.GetValue("InstallDate")?.ToString()),
                            InstallLocation = installLocation,
                            UninstallString = uninstallString,
                            QuietUninstallString = appKey.GetValue("QuietUninstallString")?.ToString() ?? string.Empty,
                            DisplayIcon = displayIcon,
                            RegistryKeyPath = fullRegPath,
                            ProductGuid = guid,
                            EstimatedSizeBytes = sizeBytes,
                            AppType = isMsi ? AppArchitectureType.WindowsInstallerMsi : AppArchitectureType.Win32Exe,
                            IsSystemOrPrimaryApp = IsPrimarySystemComponent(displayName, publisher)
                        });
                    }
                }
                catch
                {
                    // এক্সেস ডিনাইড হলে পরবর্তী হাইভ স্ক্যান করবে
                }
            }

            return apps;
        }

        private static bool IsPrimarySystemComponent(string displayName, string publisher)
        {
            foreach (var keyword in ProtectedSystemKeywords)
            {
                if (displayName.StartsWith(keyword, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private static string CleanPath(string? rawPath)
        {
            if (string.IsNullOrWhiteSpace(rawPath)) return string.Empty;
            string cleaned = rawPath.Trim().Trim('"');
            int commaIndex = cleaned.IndexOf(',');
            if (commaIndex > 0)
                cleaned = cleaned[..commaIndex];
            return cleaned.Trim().Trim('"');
        }

        private static string? ExtractGuid(string input)
        {
            var match = Regex.Match(input, @"\{[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}\}");
            return match.Success ? match.Value : null;
        }

        private static string FormatInstallDate(string? rawDate)
        {
            if (string.IsNullOrWhiteSpace(rawDate) || rawDate.Length != 8) return string.Empty;
            return $"{rawDate[6..8]}/{rawDate[4..6]}/{rawDate[0..4]}";
        }
    }
}
