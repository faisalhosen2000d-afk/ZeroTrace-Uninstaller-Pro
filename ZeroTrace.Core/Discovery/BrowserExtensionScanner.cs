using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace ZeroTrace.Core.Discovery
{
    public class BrowserExtensionItem
    {
        public string BrowserName { get; set; } = string.Empty;
        public string ExtensionId { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Version { get; set; } = string.Empty;
        public string FolderPath { get; set; } = string.Empty;
    }

    public static class BrowserExtensionScanner
    {
        public static List<BrowserExtensionItem> GetAllBrowserExtensions()
        {
            var results = new List<BrowserExtensionItem>();
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

            var browserPaths = new Dictionary<string, string>
            {
                { "Google Chrome", Path.Combine(localAppData, @"Google\Chrome\User Data\Default\Extensions") },
                { "Microsoft Edge", Path.Combine(localAppData, @"Microsoft\Edge\User Data\Default\Extensions") },
                { "Brave Browser", Path.Combine(localAppData, @"BraveSoftware\Brave-Browser\User Data\Default\Extensions") }
            };

            foreach (var browser in browserPaths)
            {
                if (!Directory.Exists(browser.Value)) continue;

                foreach (var extDir in Directory.GetDirectories(browser.Value))
                {
                    string extId = Path.GetFileName(extDir);
                    if (extId.Equals("Temp", StringComparison.OrdinalIgnoreCase)) continue;

                    foreach (var verDir in Directory.GetDirectories(extDir))
                    {
                        string manifestPath = Path.Combine(verDir, "manifest.json");
                        if (!File.Exists(manifestPath)) continue;

                        try
                        {
                            using var doc = JsonDocument.Parse(File.ReadAllText(manifestPath));
                            var root = doc.RootElement;
                            string name = root.TryGetProperty("name", out var n) ? n.GetString() ?? extId : extId;
                            string version = root.TryGetProperty("version", out var v) ? v.GetString() ?? "1.0" : "1.0";

                            if (name.StartsWith("__MSG_") && name.EndsWith("__"))
                            {
                                string msgKey = name.Substring(6, name.Length - 8);
                                string resolved = ResolveLocalizedMessage(verDir, msgKey);
                                if (!string.IsNullOrWhiteSpace(resolved)) name = resolved;
                            }

                            results.Add(new BrowserExtensionItem
                            {
                                BrowserName = browser.Key,
                                ExtensionId = extId,
                                Name = name,
                                Version = version,
                                FolderPath = extDir
                            });
                            break;
                        }
                        catch { }
                    }
                }
            }
            return results;
        }

        private static string ResolveLocalizedMessage(string verDir, string key)
        {
            string[] candidateLocales = { "en", "en_US", "en_GB" };
            foreach (var loc in candidateLocales)
            {
                string msgFile = Path.Combine(verDir, "_locales", loc, "messages.json");
                if (!File.Exists(msgFile)) continue;

                try
                {
                    using var doc = JsonDocument.Parse(File.ReadAllText(msgFile));
                    foreach (var prop in doc.RootElement.EnumerateObject())
                    {
                        if (prop.Name.Equals(key, StringComparison.OrdinalIgnoreCase) &&
                            prop.Value.TryGetProperty("message", out var msgVal))
                        {
                            return msgVal.GetString() ?? string.Empty;
                        }
                    }
                }
                catch { }
            }
            return string.Empty;
        }
    }
}
