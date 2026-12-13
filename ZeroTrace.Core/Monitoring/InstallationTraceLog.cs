using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using ZeroTrace.Core.Models;

namespace ZeroTrace.Core.Monitoring
{
    public class InstallationTraceLog
    {
        public string TraceId { get; set; } = Guid.NewGuid().ToString("N");
        public string AppName { get; set; } = string.Empty;
        public string InstallerPath { get; set; } = string.Empty;
        public DateTime RecordedAt { get; set; } = DateTime.Now;
        public List<string> CreatedDirectories { get; set; } = new();
        public List<string> CreatedFiles { get; set; } = new();
        public List<string> CreatedRegistryKeys { get; set; } = new();

        private static readonly string TracesDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "ZeroTraceUninstaller", "Traces");

        public void SaveToDisk()
        {
            Directory.CreateDirectory(TracesDirectory);
            string safeName = string.Concat(AppName.Where(c => !Path.GetInvalidFileNameChars().Contains(c)));
            if (string.IsNullOrWhiteSpace(safeName)) safeName = "TracedApp";

            string filePath = Path.Combine(TracesDirectory, $"{safeName}_{TraceId[..8]}.json");
            string json = JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(filePath, json);
        }

        public static List<InstallationTraceLog> LoadAllTraces()
        {
            var traces = new List<InstallationTraceLog>();
            if (!Directory.Exists(TracesDirectory)) return traces;

            foreach (var file in Directory.EnumerateFiles(TracesDirectory, "*.json"))
            {
                try
                {
                    string json = File.ReadAllText(file);
                    var log = JsonSerializer.Deserialize<InstallationTraceLog>(json);
                    if (log != null) traces.Add(log);
                }
                catch { }
            }
            return traces.OrderByDescending(t => t.RecordedAt).ToList();
        }

        /// <summary>
        /// ট্র্যাক করা লগকে সরাসরি LeftoverItem লিস্টে রূপান্তর করে যাতে ১০০% নিখুঁত ক্লিনআপ করা যায়।
        /// </summary>
        public List<LeftoverItem> ToLeftoverItems()
        {
            var items = new List<LeftoverItem>();

            foreach (var dir in CreatedDirectories.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (Directory.Exists(dir))
                {
                    items.Add(new LeftoverItem
                    {
                        Path = dir,
                        Name = Path.GetFileName(dir),
                        Type = LeftoverType.Directory,
                        Confidence = ConfidenceLevel.High,
                        Reason = $"[Traced Install] Created during {AppName} setup",
                        IsSelected = true
                    });
                }
            }

            foreach (var file in CreatedFiles.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (File.Exists(file))
                {
                    long size = 0;
                    try { size = new FileInfo(file).Length; } catch { }
                    items.Add(new LeftoverItem
                    {
                        Path = file,
                        Name = Path.GetFileName(file),
                        Type = LeftoverType.File,
                        Confidence = ConfidenceLevel.High,
                        SizeBytes = size,
                        Reason = $"[Traced Install] Created during {AppName} setup",
                        IsSelected = true
                    });
                }
            }

            foreach (var reg in CreatedRegistryKeys.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                items.Add(new LeftoverItem
                {
                    Path = reg,
                    Name = reg.Split('\\').LastOrDefault() ?? reg,
                    Type = LeftoverType.RegistryKey,
                    Confidence = ConfidenceLevel.High,
                    Reason = $"[Traced Install] Registry key added during {AppName} setup",
                    IsSelected = true
                });
            }

            return items;
        }
    }
}
