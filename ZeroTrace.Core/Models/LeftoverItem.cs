namespace ZeroTrace.Core.Models
{
    public enum LeftoverType { Directory, File, PrefetchTrace, Shortcut, RegistryKey, RegistryValue, WindowsService, ScheduledTask }
    public enum ConfidenceLevel { High, Medium, Low }

    public class LeftoverItem
    {
        public string Path { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public LeftoverType Type { get; set; }
        public ConfidenceLevel Confidence { get; set; }
        public long SizeBytes { get; set; }
        public string Reason { get; set; } = string.Empty;
        public bool IsSelected { get; set; }
    }
}
