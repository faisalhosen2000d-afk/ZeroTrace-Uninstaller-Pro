using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using ZeroTrace.Core.Models;

namespace ZeroTrace.Core.Scanner
{
    public static class DeepRegistryScanner
    {
        private static bool IsCriticalSystemRegistry(string fullPath)
        {
            string[] protectedExact =
            {
                "HKCU\\Software",
                "HKLM\\Software",
                "HKLM\\Software\\WOW6432Node",
                "HKCU\\Software\\Microsoft",
                "HKLM\\Software\\Microsoft",
                "HKCU\\Software\\Microsoft\\Windows",
                "HKLM\\Software\\Microsoft\\Windows",
                "HKCU\\Software\\Microsoft\\Windows\\CurrentVersion",
                "HKLM\\Software\\Microsoft\\Windows\\CurrentVersion",
                "HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall",
                "HKLM\\Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall",
                "HKLM\\Software\\WOW6432Node\\Microsoft\\Windows\\CurrentVersion\\Uninstall"
            };

            foreach (var p in protectedExact)
            {
                if (fullPath.Equals(p, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        public static List<LeftoverItem> ScanLeftoverRegistry(InstalledApp app)
        {
            var results = new List<LeftoverItem>();
            var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            string cleanAppName = Regex.Replace(app.DisplayName ?? "", @"\(.*?\)", "").Trim();
            string compactAppName = Regex.Replace(cleanAppName, @"[^a-zA-Z0-9]", "");
            string publisher = (app.CleanPublisher ?? "").Trim();

            void ScanPrimaryUninstallKeys()
            {
                string[] uRoots = { @"Software\Microsoft\Windows\CurrentVersion\Uninstall", @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall" };
                foreach (var uRoot in uRoots)
                {
                    foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
                    {
                        try
                        {
                            using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Default);
                            using var parent = baseKey.OpenSubKey(uRoot);
                            if (parent == null) continue;
                            foreach (var subName in parent.GetSubKeyNames())
                            {
                                using var sub = parent.OpenSubKey(subName);
                                string disp = sub?.GetValue("DisplayName")?.ToString() ?? string.Empty;
                                string loc = sub?.GetValue("InstallLocation")?.ToString() ?? string.Empty;
                                bool matchSub = !string.IsNullOrWhiteSpace(app.DisplayName) &&
                                                (disp.Equals(app.DisplayName, StringComparison.OrdinalIgnoreCase) ||
                                                 subName.Equals(app.DisplayName.Replace(" ", ""), StringComparison.OrdinalIgnoreCase));
                                string normAppLoc = (app.InstallLocation ?? "").TrimEnd('\\');
                                string locFolder = System.IO.Path.GetFileName(normAppLoc);
                                bool isSharedParent = locFolder.Equals("Games", StringComparison.OrdinalIgnoreCase) ||
                                                      locFolder.Equals("Apps", StringComparison.OrdinalIgnoreCase) ||
                                                      locFolder.Equals("Software", StringComparison.OrdinalIgnoreCase) ||
                                                      locFolder.Equals("Programs", StringComparison.OrdinalIgnoreCase);
                                bool matchLoc = !isSharedParent &&
                                                !string.IsNullOrWhiteSpace(normAppLoc) &&
                                                !string.IsNullOrWhiteSpace(loc) &&
                                                loc.TrimEnd('\\').Equals(normAppLoc, StringComparison.OrdinalIgnoreCase) &&
                                                (string.IsNullOrWhiteSpace(disp) || disp.Equals(app.DisplayName, StringComparison.OrdinalIgnoreCase));
                                if (matchSub || matchLoc)
                                {
                                    AddRegCandidate(hive, RegistryView.Default, $@"{uRoot}\{subName}", "Primary Uninstall Registry Entry", ConfidenceLevel.High);
                                }
                            }
                        }
                        catch { }
                    }
                }
            }

            void AddRegCandidate(RegistryHive hive, RegistryView view, string subKeyPath, string reason, ConfidenceLevel conf)
            {
                string hivePrefix = hive == RegistryHive.LocalMachine ? "HKLM" : "HKCU";
                string fullDisplay = $"{hivePrefix}\\{subKeyPath}";
                if (seenPaths.Contains(fullDisplay)) return;
                if (IsCriticalSystemRegistry(fullDisplay)) return;

                try
                {
                    using var baseKey = RegistryKey.OpenBaseKey(hive, view);
                    using var targetKey = baseKey.OpenSubKey(subKeyPath, writable: false);
                    if (targetKey != null)
                    {
                        seenPaths.Add(fullDisplay);
                        results.Add(new LeftoverItem
                        {
                            Type = LeftoverType.RegistryKey,
                            Confidence = conf,
                            Path = fullDisplay,
                            Reason = reason,
                            IsSelected = conf == ConfidenceLevel.High
                        });
                    }
                }
                catch { }
            }

            // ১. মূল Uninstall রেজিস্ট্রি কী যদি এখনো থেকে যায়
            if (!string.IsNullOrWhiteSpace(app.RegistryKeyPath))
            {
                string raw = app.RegistryKeyPath;
                if (raw.StartsWith("HKCU\\", StringComparison.OrdinalIgnoreCase))
                    AddRegCandidate(RegistryHive.CurrentUser, RegistryView.Default, raw.Substring(5), "Primary Uninstall Registry Entry", ConfidenceLevel.High);
                else if (raw.StartsWith("HKLM\\", StringComparison.OrdinalIgnoreCase))
                {
                    AddRegCandidate(RegistryHive.LocalMachine, RegistryView.Registry64, raw.Substring(5), "Primary Uninstall Registry Entry", ConfidenceLevel.High);
                    AddRegCandidate(RegistryHive.LocalMachine, RegistryView.Registry32, raw.Substring(5), "Primary Uninstall Registry Entry (32-bit)", ConfidenceLevel.High);
                }
            }

            // ২. সরাসরি Software\<AppName> ও Software\<CompactAppName> স্ক্যান (HKCU ও HKLM)
            var candidateNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (cleanAppName.Length >= 3) candidateNames.Add(cleanAppName);
            if (compactAppName.Length >= 3) candidateNames.Add(compactAppName);

                        foreach (var name in candidateNames)
            {
                AddRegCandidate(RegistryHive.CurrentUser, RegistryView.Default, $@"Software\Microsoft\Windows\CurrentVersion\Uninstall\{name}", "Uninstall Registry Entry (HKCU)", ConfidenceLevel.High);
                AddRegCandidate(RegistryHive.LocalMachine, RegistryView.Registry64, $@"Software\Microsoft\Windows\CurrentVersion\Uninstall\{name}", "Uninstall Registry Entry (HKLM)", ConfidenceLevel.High);
                AddRegCandidate(RegistryHive.LocalMachine, RegistryView.Registry32, $@"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\{name}", "Uninstall Registry Entry (32-bit)", ConfidenceLevel.High);
                AddRegCandidate(RegistryHive.CurrentUser, RegistryView.Default, $@"Software\{name}", "App Configuration Registry Key (HKCU)", ConfidenceLevel.High);
                AddRegCandidate(RegistryHive.LocalMachine, RegistryView.Registry64, $@"Software\{name}", "App Configuration Registry Key (HKLM)", ConfidenceLevel.High);
                AddRegCandidate(RegistryHive.LocalMachine, RegistryView.Registry32, $@"Software\WOW6432Node\{name}", "App Configuration Registry Key (32-bit)", ConfidenceLevel.High);

                if (!string.IsNullOrWhiteSpace(publisher) && publisher.Length >= 3 && !publisher.Contains("Vendor", StringComparison.OrdinalIgnoreCase))
                {
                    AddRegCandidate(RegistryHive.CurrentUser, RegistryView.Default, $@"Software\{publisher}\{name}", "Publisher/App Subkey (HKCU)", ConfidenceLevel.High);
                    AddRegCandidate(RegistryHive.LocalMachine, RegistryView.Registry64, $@"Software\{publisher}\{name}", "Publisher/App Subkey (HKLM)", ConfidenceLevel.High);
                }
            }

            ScanPrimaryUninstallKeys();
            return results;
        }
    }
}



