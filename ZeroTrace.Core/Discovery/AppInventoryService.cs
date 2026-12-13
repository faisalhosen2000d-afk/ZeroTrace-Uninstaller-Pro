using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using ZeroTrace.Core.Models;

namespace ZeroTrace.Core.Discovery
{
    public class AppInventoryService
    {
        private static readonly string[] ProtectedPrimaryPrefixes =
        {
            "Microsoft.Windows", "MicrosoftWindows.", "Microsoft.SecHealthUI", "Microsoft.DesktopAppInstaller",
            "Microsoft.UI.Xaml", "Microsoft.VCLibs", "Microsoft.NET.Native", "Microsoft.Services.Store",
            "Microsoft.StorePurchaseApp", "Microsoft.ScreenSketch", "Microsoft.Paint", "Microsoft.Bing",
            "Microsoft.GetHelp", "Microsoft.Getstarted", "Microsoft.Zune", "Microsoft.YourPhone",
            "Microsoft.Todos", "Microsoft.PowerAutomateDesktop", "Microsoft.HEIFImageExtension",
            "Microsoft.HEVCVideoExtension", "Microsoft.VP9VideoExtensions", "Microsoft.WebMediaExtensions",
            "Microsoft.WebpImageExtension", "Microsoft.RawImageExtension", "Microsoft.AV1VideoExtension",
            "Microsoft.AVCEncoderVideoExtension", "Microsoft.MPEG2VideoExtension",
            "Microsoft.ApplicationCompatibilityEnhancements", "Microsoft.CommandPalette",
            "Microsoft.DevHome", "Microsoft.Edge"
        };

        public async Task<List<InstalledApp>> GetAllThirdPartyAppsAsync(bool includePrimarySystemApps = false)
        {
            var win32Task = Task.Run(() => Win32AppScanner.ScanWin32Apps());
            var appxTask = ScanModernAppxPackagesAsync();
            await Task.WhenAll(win32Task, appxTask);

            var allApps = new List<InstalledApp>();
            allApps.AddRange(win32Task.Result);
            allApps.AddRange(appxTask.Result);

            if (!includePrimarySystemApps)
                allApps = allApps.Where(a => !a.IsSystemOrPrimaryApp).ToList();

            return allApps.OrderBy(a => a.DisplayName, StringComparer.OrdinalIgnoreCase).ToList();
        }

        private async Task<List<InstalledApp>> ScanModernAppxPackagesAsync()
        {
            var appxList = new List<InstalledApp>();
            try
            {
                ProcessStartInfo psi = new()
                {
                    FileName = "powershell.exe",
                    Arguments = "-NoProfile -Command \"Get-AppxPackage | Where-Object {$_.IsFramework -eq $false -and $_.NonRemovable -eq $false} | Select-Object Name, PackageFullName, Publisher, Version, InstallLocation | ConvertTo-Json -Compress\"",
                    RedirectStandardOutput = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };

                using Process? process = Process.Start(psi);
                if (process == null) return appxList;

                string jsonOutput = await process.StandardOutput.ReadToEndAsync();
                await process.WaitForExitAsync();
                if (string.IsNullOrWhiteSpace(jsonOutput)) return appxList;

                using JsonDocument doc = JsonDocument.Parse(jsonOutput);
                var elements = doc.RootElement.ValueKind == JsonValueKind.Array
                    ? doc.RootElement.EnumerateArray()
                    : new[] { doc.RootElement }.AsEnumerable();

                foreach (var item in elements)
                {
                    string name = item.GetProperty("Name").GetString() ?? string.Empty;
                    string fullName = item.GetProperty("PackageFullName").GetString() ?? string.Empty;
                    string publisher = item.GetProperty("Publisher").GetString() ?? "Unknown";
                    string version = item.GetProperty("Version").GetString() ?? string.Empty;
                    string location = item.GetProperty("InstallLocation").GetString() ?? string.Empty;

                    if (string.IsNullOrWhiteSpace(name)) continue;

                    bool isPrimary = ProtectedPrimaryPrefixes.Any(p => name.StartsWith(p, StringComparison.OrdinalIgnoreCase));
                    var parts = name.Split('.');
                    string cleanDisplayName = parts.Length > 1 && !int.TryParse(parts.Last(), out _)
                        ? parts.Last()
                        : (parts.Length > 2 ? parts[^2] : name);

                    long folderSize = CalculateDirectorySizeSafe(location);

                    appxList.Add(new InstalledApp
                    {
                        Id = fullName,
                        DisplayName = $"{cleanDisplayName} (Store App)",
                        Publisher = ExtractPublisherCn(publisher),
                        DisplayVersion = version,
                        InstallLocation = location,
                        UninstallString = $"powershell.exe -Command \"Remove-AppxPackage -Package '{fullName}'\"",
                        EstimatedSizeBytes = folderSize,
                        AppType = AppArchitectureType.ModernStoreAppx,
                        IsSystemOrPrimaryApp = isPrimary
                    });
                }
            }
            catch { }
            return appxList;
        }

        private static long CalculateDirectorySizeSafe(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path)) return 0;
            try
            {
                return Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories)
                    .Sum(f => { try { return new FileInfo(f).Length; } catch { return 0L; } });
            }
            catch { return 0; }
        }

        private static string ExtractPublisherCn(string rawPublisher)
        {
            rawPublisher = rawPublisher.Trim('"');
            if (rawPublisher.StartsWith("CN=", StringComparison.OrdinalIgnoreCase))
            {
                int commaIdx = rawPublisher.IndexOf(',');
                string cn = commaIdx > 3 ? rawPublisher[3..commaIdx] : rawPublisher[3..];
                return cn.Trim('"');
            }
            return rawPublisher;
        }
    }
}
