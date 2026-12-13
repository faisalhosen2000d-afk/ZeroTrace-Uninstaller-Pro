using System;
using System.Text.RegularExpressions;

namespace ZeroTrace.Core.Models
{
    public enum AppArchitectureType
    {
        Win32Exe,
        WindowsInstallerMsi,
        ModernStoreAppx
    }

    public class InstalledApp
    {
        public string Id { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public string Publisher { get; set; } = "Unknown Publisher";
        public string DisplayVersion { get; set; } = string.Empty;
        public string InstallDate { get; set; } = string.Empty;
        public string InstallLocation { get; set; } = string.Empty;
        public string UninstallString { get; set; } = string.Empty;
        public string QuietUninstallString { get; set; } = string.Empty;
        public string DisplayIcon { get; set; } = string.Empty;
        public string RegistryKeyPath { get; set; } = string.Empty;
        public string ProductGuid { get; set; } = string.Empty;
        public long EstimatedSizeBytes { get; set; }
        public AppArchitectureType AppType { get; set; }
        public bool IsSystemOrPrimaryApp { get; set; }

        public string CleanPublisher
        {
            get
            {
                if (string.IsNullOrWhiteSpace(Publisher)) return "Third-Party Vendor";
                if (Regex.IsMatch(Publisher, @"^[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-"))
                {
                    if (DisplayName.Contains("AMD", StringComparison.OrdinalIgnoreCase)) return "AMD Technologies";
                    if (DisplayName.Contains("Realtek", StringComparison.OrdinalIgnoreCase)) return "Realtek Semiconductor";
                    if (DisplayName.Contains("DTS", StringComparison.OrdinalIgnoreCase)) return "DTS / Xperi Inc.";
                    if (DisplayName.Contains("ChatGPT", StringComparison.OrdinalIgnoreCase)) return "OpenAI (Store App)";
                    if (DisplayName.Contains("FACEBOOK", StringComparison.OrdinalIgnoreCase)) return "Meta Platforms Inc.";
                    return "Microsoft Store Vendor";
                }
                return Publisher.Trim('"');
            }
        }

        public string FormattedSize
        {
            get
            {
                if (EstimatedSizeBytes <= 0) return "—";
                string[] sizes = { "B", "KB", "MB", "GB", "TB" };
                double len = EstimatedSizeBytes;
                int order = 0;
                while (len >= 1024 && order < sizes.Length - 1)
                {
                    order++;
                    len /= 1024;
                }
                return $"{len:0.##} {sizes[order]}";
            }
        }
    }
}
