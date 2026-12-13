using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ZeroTrace.Core.Models;
using ZeroTrace.Core.Safety;

namespace ZeroTrace.Core.Scanner
{
    public static class DeepFileScanner
    {
        private static readonly HashSet<string> GenericStopWords = new(StringComparer.OrdinalIgnoreCase)
        {
            "app", "application", "software", "desktop", "client", "player", "tool", "tools",
            "manager", "launcher", "installer", "setup", "update", "updater", "helper", "service",
            "windows", "microsoft", "system", "common", "shared", "data", "files", "program", "inc", "ltd", "llc", "corp", "game", "games", "smart", "clean", "pro", "studio", "driver", "audio", "video"
        };

        public static List<LeftoverItem> ScanLeftoverFiles(InstalledApp app)
        {
            var results = new List<LeftoverItem>();
            var addedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            var searchTokens = BuildSearchTokens(app);
            if (searchTokens.Count == 0 && string.IsNullOrWhiteSpace(app.InstallLocation))
                return results;

            if (!string.IsNullOrWhiteSpace(app.InstallLocation) && Directory.Exists(app.InstallLocation))
            {
                string normLoc = app.InstallLocation.TrimEnd('\\', '/');
                string locFolderName = Path.GetFileName(normLoc);
                string cleanAppName = System.Text.RegularExpressions.Regex.Replace(app.DisplayName ?? "", @"\(.*?\)", "").Trim();
                string compactAppName = System.Text.RegularExpressions.Regex.Replace(cleanAppName, @"[^a-zA-Z0-9]", "");

                // চেক করা হচ্ছে InstallLocation ফোল্ডারটির নাম অ্যাপের নামের সাথে মেলে কি না
                bool locMatchesApp = !string.IsNullOrWhiteSpace(locFolderName) &&
                                     (locFolderName.Equals(cleanAppName, StringComparison.OrdinalIgnoreCase) ||
                                      locFolderName.Replace(" ", "").Equals(compactAppName, StringComparison.OrdinalIgnoreCase) ||
                                      (compactAppName.Length >= 4 && locFolderName.Replace(" ", "").Contains(compactAppName, StringComparison.OrdinalIgnoreCase)));

                if (locMatchesApp)
                {
                    // যেমন: D:\Games\FunGame -> সরাসরি নিরাপদভাবে ডিলিট হবে
                    AddDirectoryIfSafe(normLoc, ConfidenceLevel.High, "Original Install Directory", results, addedPaths);
                }
                else
                {
                    // যেমন: InstallLocation যদি D:\Games হয়, তবে ভেতরে D:\Games\FunGame সাবফোল্ডার খোঁজা হবে
                    bool foundNestedAppDir = false;
                    try
                    {
                        foreach (var subDir in Directory.EnumerateDirectories(normLoc))
                        {
                            string subName = Path.GetFileName(subDir);
                            var subMatch = EvaluateNameMatch(subName, searchTokens, app.ProductGuid);
                            if (subMatch.IsMatch ||
                                (!string.IsNullOrWhiteSpace(cleanAppName) && subName.Equals(cleanAppName, StringComparison.OrdinalIgnoreCase)) ||
                                (!string.IsNullOrWhiteSpace(compactAppName) && subName.Replace(" ", "").Equals(compactAppName, StringComparison.OrdinalIgnoreCase)))
                            {
                                AddDirectoryIfSafe(subDir, ConfidenceLevel.High, "Nested App Install Directory", results, addedPaths);
                                foundNestedAppDir = true;
                            }
                        }
                    }
                    catch { }

                    // যদি কোনো সাবফোল্ডার না পাওয়া যায়, তবে প্যারেন্ট ফোল্ডারটি (D:\Games) কেবল তখনই ডিলিট হবে যদি সেটি খালি থাকে বা অন্য কোনো ফোল্ডার না থাকে
                    if (!foundNestedAppDir)
                    {
                        try
                        {
                            var siblingDirs = Directory.GetDirectories(normLoc);
                            if (siblingDirs.Length == 0)
                            {
                                AddDirectoryIfSafe(normLoc, ConfidenceLevel.High, "Original Install Directory", results, addedPaths);
                            }
                        }
                        catch { }
                    }
                }
            }

            string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string[] targetRoots =
            {
                Path.Combine(userProfile, "AppData", "Local"),
                Path.Combine(userProfile, "AppData", "LocalLow"),
                Path.Combine(userProfile, "AppData", "Roaming"),
                Path.Combine(userProfile, "AppData", "Local", "Packages"),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32", "Tasks")
            };

            foreach (var root in targetRoots)
            {
                if (!Directory.Exists(root)) continue;
                try
                {
                    foreach (var dir in Directory.EnumerateDirectories(root))
                    {
                        string dirName = Path.GetFileName(dir);
                        var match = EvaluateNameMatch(dirName, searchTokens, app.ProductGuid);
                        if (match.IsMatch)
                        {
                            if (match.IsPublisherOnlyMatch)
                                ScanInsidePublisherDirectory(dir, searchTokens, results, addedPaths);
                            else
                                AddDirectoryIfSafe(dir, match.Confidence, match.Reason, results, addedPaths);
                        }
                    }
                }
                catch { }
            }

            ScanPrefetchAndTemp(searchTokens, results, addedPaths);
            ScanBrokenShortcuts(searchTokens, results, addedPaths);
            return results;
        }

        private static void ScanInsidePublisherDirectory(string publisherDir, List<(string Token, bool IsExactAppName)> tokens, List<LeftoverItem> results, HashSet<string> addedPaths)
        {
            try
            {
                var subDirs = Directory.GetDirectories(publisherDir);
                int matchedSubDirs = 0;

                foreach (var sub in subDirs)
                {
                    string subName = Path.GetFileName(sub);
                    foreach (var (token, _) in tokens.Where(t => t.IsExactAppName))
                    {
                        if (subName.Contains(token, StringComparison.OrdinalIgnoreCase))
                        {
                            AddDirectoryIfSafe(sub, ConfidenceLevel.High, $"App subfolder inside publisher directory ({subName})", results, addedPaths);
                            matchedSubDirs++;
                        }
                    }
                }

                if (subDirs.Length > 0 && subDirs.Length == matchedSubDirs && Directory.GetFiles(publisherDir).Length == 0)
                    AddDirectoryIfSafe(publisherDir, ConfidenceLevel.High, "Empty publisher container directory", results, addedPaths);
            }
            catch { }
        }

        private static void ScanPrefetchAndTemp(List<(string Token, bool IsExactAppName)> tokens, List<LeftoverItem> results, HashSet<string> addedPaths)
        {
            string prefetchDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Prefetch");
            string tempDir = Path.GetTempPath();
            var appTokens = tokens.Where(t => t.IsExactAppName && t.Token.Length >= 4).Select(t => t.Token).ToList();
            if (appTokens.Count == 0) return;

            if (Directory.Exists(prefetchDir))
            {
                try
                {
                    foreach (var file in Directory.EnumerateFiles(prefetchDir, "*.pf"))
                    {
                        string fileName = Path.GetFileNameWithoutExtension(file);
                        if (appTokens.Any(t => fileName.StartsWith(t, StringComparison.OrdinalIgnoreCase)))
                            AddFileIfSafe(file, LeftoverType.PrefetchTrace, ConfidenceLevel.High, "Windows Prefetch execution trace", results, addedPaths);
                    }
                }
                catch { }
            }

            if (Directory.Exists(tempDir))
            {
                try
                {
                    foreach (var entry in Directory.EnumerateFileSystemEntries(tempDir))
                    {
                        string name = Path.GetFileName(entry);
                        if (appTokens.Any(t => name.Contains(t, StringComparison.OrdinalIgnoreCase)))
                        {
                            if (Directory.Exists(entry))
                                AddDirectoryIfSafe(entry, ConfidenceLevel.Medium, "Temporary cache folder", results, addedPaths);
                            else
                                AddFileIfSafe(entry, LeftoverType.File, ConfidenceLevel.Medium, "Temporary installer/cache file", results, addedPaths);
                        }
                    }
                }
                catch { }
            }
        }

        private static void ScanBrokenShortcuts(List<(string Token, bool IsExactAppName)> tokens, List<LeftoverItem> results, HashSet<string> addedPaths)
        {
            string[] shortcutDirs =
            {
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory),
                Environment.GetFolderPath(Environment.SpecialFolder.StartMenu),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu)
            };

            var appTokens = tokens.Where(t => t.IsExactAppName && t.Token.Length >= 4).Select(t => t.Token).ToList();

            foreach (var dir in shortcutDirs)
            {
                if (!Directory.Exists(dir)) continue;
                try
                {
                    foreach (var lnk in Directory.EnumerateFiles(dir, "*.lnk", SearchOption.AllDirectories))
                    {
                        string lnkName = Path.GetFileNameWithoutExtension(lnk);
                        if (appTokens.Any(t => lnkName.Contains(t, StringComparison.OrdinalIgnoreCase)))
                            AddFileIfSafe(lnk, LeftoverType.Shortcut, ConfidenceLevel.High, "Leftover Desktop/StartMenu shortcut", results, addedPaths);
                    }
                }
                catch { }
            }
        }

        private static void AddDirectoryIfSafe(string dirPath, ConfidenceLevel confidence, string reason, List<LeftoverItem> results, HashSet<string> addedPaths)
        {
            if (addedPaths.Contains(dirPath) || !SystemGuard.IsSafeToDeletePath(dirPath)) return;

            try
            {
                var exeOrDlls = Directory.EnumerateFiles(dirPath, "*.*", SearchOption.AllDirectories)
                    .Where(f => f.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                    .Take(5);

                foreach (var binary in exeOrDlls)
                    if (SignatureVerifier.IsMicrosoftSignedSystemFile(binary)) return;
            }
            catch { }

            long size = 0;
            try
            {
                size = Directory.EnumerateFiles(dirPath, "*", SearchOption.AllDirectories)
                    .Sum(f => { try { return new FileInfo(f).Length; } catch { return 0L; } });
            }
            catch { }

            addedPaths.Add(dirPath);
            results.Add(new LeftoverItem
            {
                Path = dirPath, Name = Path.GetFileName(dirPath), Type = LeftoverType.Directory,
                Confidence = confidence, SizeBytes = size, Reason = reason, IsSelected = confidence == ConfidenceLevel.High
            });
        }

        private static void AddFileIfSafe(string filePath, LeftoverType type, ConfidenceLevel confidence, string reason, List<LeftoverItem> results, HashSet<string> addedPaths)
        {
            if (addedPaths.Contains(filePath) || !SystemGuard.IsSafeToDeletePath(filePath)) return;
            if (SignatureVerifier.IsMicrosoftSignedSystemFile(filePath)) return;

            long size = 0;
            try { size = new FileInfo(filePath).Length; } catch { }

            addedPaths.Add(filePath);
            results.Add(new LeftoverItem
            {
                Path = filePath, Name = Path.GetFileName(filePath), Type = type,
                Confidence = confidence, SizeBytes = size, Reason = reason, IsSelected = confidence == ConfidenceLevel.High
            });
        }

        private static List<(string Token, bool IsExactAppName)> BuildSearchTokens(InstalledApp app)
        {
            var tokens = new List<(string, bool)>();
            string cleanAppName = app.DisplayName.Replace("(Store App)", "", StringComparison.OrdinalIgnoreCase).Trim();
            string baseAppName = new string(cleanAppName.TakeWhile(c => !char.IsDigit(c)).ToArray()).Trim(' ', '-', '_', '.');

            if (cleanAppName.Length >= 3 && !GenericStopWords.Contains(cleanAppName))
                tokens.Add((cleanAppName, true));

            if (baseAppName.Length >= 4 && !baseAppName.Equals(cleanAppName, StringComparison.OrdinalIgnoreCase) && !GenericStopWords.Contains(baseAppName))
                tokens.Add((baseAppName, true));

            if (!string.IsNullOrWhiteSpace(app.InstallLocation))
            {
                string folderName = Path.GetFileName(app.InstallLocation.TrimEnd('\\'));
                if (folderName.Length >= 4 && !GenericStopWords.Contains(folderName))
                    tokens.Add((folderName, true));
            }

            if (!string.IsNullOrWhiteSpace(app.Publisher) && !app.Publisher.Equals("Unknown Publisher", StringComparison.OrdinalIgnoreCase))
            {
                string cleanPub = app.Publisher.Split(',')[0].Trim();
                if (cleanPub.Length >= 4 && !GenericStopWords.Contains(cleanPub) && !cleanPub.Contains("Microsoft", StringComparison.OrdinalIgnoreCase))
                    tokens.Add((cleanPub, false));
            }

            return tokens.Distinct().ToList();
        }

        private static (bool IsMatch, bool IsPublisherOnlyMatch, ConfidenceLevel Confidence, string Reason) EvaluateNameMatch(
            string folderName, List<(string Token, bool IsExactAppName)> tokens, string productGuid)
        {
            if (!string.IsNullOrWhiteSpace(productGuid) && folderName.Contains(productGuid, StringComparison.OrdinalIgnoreCase))
                return (true, false, ConfidenceLevel.High, "Matched exact MSI Product GUID");

            foreach (var (token, isExactApp) in tokens)
            {
                if (folderName.Equals(token, StringComparison.OrdinalIgnoreCase))
                    return isExactApp
                        ? (true, false, ConfidenceLevel.High, $"Exact application folder match ({token})")
                        : (true, true, ConfidenceLevel.Medium, $"Publisher container folder ({token})");

                if (token.Length >= 6 && folderName.Contains(token, StringComparison.OrdinalIgnoreCase))
                    return isExactApp
                        ? (true, false, ConfidenceLevel.High, $"Application name match ({token})")
                        : (true, true, ConfidenceLevel.Medium, $"Publisher name match ({token})");
            }

            return (false, false, ConfidenceLevel.Low, string.Empty);
        }
    }
}


