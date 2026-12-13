using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.Management.Deployment;
using ZeroTrace.Core.Models;

namespace ZeroTrace.UI
{
    public class AppDisplayModel : INotifyPropertyChanged
    {
        private bool _isChecked;
        public bool IsChecked
        {
            get => _isChecked;
            set { _isChecked = value; OnPropertyChanged(); }
        }

        private ImageSource _iconImage;
        public ImageSource IconImage
        {
            get => _iconImage;
            private set { _iconImage = value; OnPropertyChanged(); }
        }

        private string _formattedSize;
        public string FormattedSize
        {
            get => _formattedSize;
            private set { _formattedSize = value; OnPropertyChanged(); }
        }

        public InstalledApp SourceApp { get; }
        public string DisplayName => SourceApp.DisplayName;
        public string CleanPublisher => SourceApp.CleanPublisher;
        public string DisplayVersion => SourceApp.DisplayVersion;
        public AppArchitectureType AppType => SourceApp.AppType;
        public string InstallLocation => SourceApp.InstallLocation;

        public event PropertyChangedEventHandler? PropertyChanged;
        private void OnPropertyChanged([CallerMemberName] string? name = null) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

        private static readonly ImageSource DefaultDesktopIcon = CreateDefaultSystemIcon();
        private static Dictionary<string, string>? _storeLogoCache;

        public AppDisplayModel(InstalledApp app)
        {
            SourceApp = app;
            _iconImage = DefaultDesktopIcon;
            _formattedSize = app.FormattedSize;
        }

        private static Dictionary<string, string> GetStoreLogoCache()
        {
            if (_storeLogoCache != null) return _storeLogoCache;
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                var pm = new PackageManager();
                foreach (var pkg in pm.FindPackagesForUser(string.Empty))
                {
                    try
                    {
                        if (pkg.Logo != null && File.Exists(pkg.Logo.LocalPath))
                        {
                            map[pkg.Id.Name] = pkg.Logo.LocalPath;
                            if (!string.IsNullOrEmpty(pkg.DisplayName))
                                map[pkg.DisplayName] = pkg.Logo.LocalPath;
                        }
                    }
                    catch { }
                }
            }
            catch { }
            _storeLogoCache = map;
            return map;
        }

        public async Task LoadMetadataAsync()
        {
            await Task.Run(() =>
            {
                var extracted = ExtractIconSafe(SourceApp);
                if (extracted != null) IconImage = extracted;

                if (SourceApp.EstimatedSizeBytes <= 0 && !string.IsNullOrWhiteSpace(SourceApp.InstallLocation) && Directory.Exists(SourceApp.InstallLocation))
                {
                    try
                    {
                        long dirSize = Directory.EnumerateFiles(SourceApp.InstallLocation, "*", SearchOption.AllDirectories)
                            .Take(2500)
                            .Sum(f => { try { return new FileInfo(f).Length; } catch { return 0L; } });
                        if (dirSize > 0)
                        {
                            SourceApp.EstimatedSizeBytes = dirSize;
                            FormattedSize = SourceApp.FormattedSize;
                        }
                    }
                    catch { }
                }
            });
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SHGetFileInfo(string pszPath, uint dwFileAttributes, ref SHFILEINFO psfi, uint cbFileInfo, uint uFlags);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool DestroyIcon(IntPtr hIcon);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct SHFILEINFO
        {
            public IntPtr hIcon;
            public int iIcon;
            public uint dwAttributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string szDisplayName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
            public string szTypeName;
        }

        private static ImageSource? ExtractIconSafe(InstalledApp app)
        {
            try
            {
                // ১. WinRT PackageManager ক্যাশ থেকে Store App-এর আসল রঙিন লোগো নেওয়া
                if (app.AppType == AppArchitectureType.ModernStoreAppx)
                {
                    var cache = GetStoreLogoCache();
                    string cleanName = app.DisplayName.Replace(" (Store App)", "").Trim();
                    if (cache.TryGetValue(cleanName, out var logoPath) || cache.TryGetValue(app.Id, out logoPath))
                    {
                        var bmp = LoadBitmapFrozen(logoPath);
                        if (bmp != null) return bmp;
                    }
                }

                // ২. DisplayIcon বা .exe থেকে আইকন নেওয়া
                string? targetFile = null;
                if (!string.IsNullOrWhiteSpace(app.DisplayIcon) && File.Exists(app.DisplayIcon))
                {
                    if (app.DisplayIcon.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ||
                        app.DisplayIcon.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase))
                    {
                        return LoadBitmapFrozen(app.DisplayIcon);
                    }
                    targetFile = app.DisplayIcon;
                }

                if (string.IsNullOrEmpty(targetFile) && !string.IsNullOrWhiteSpace(app.InstallLocation) && Directory.Exists(app.InstallLocation))
                {
                    targetFile = Directory.EnumerateFiles(app.InstallLocation, "*.exe", SearchOption.AllDirectories)
                        .FirstOrDefault(f =>
                        {
                            string fn = Path.GetFileName(f);
                            return !fn.StartsWith("unins", StringComparison.OrdinalIgnoreCase) &&
                                   !fn.Contains("crash", StringComparison.OrdinalIgnoreCase) &&
                                   !fn.Contains("update", StringComparison.OrdinalIgnoreCase);
                        });
                }

                if (string.IsNullOrEmpty(targetFile) || !File.Exists(targetFile)) return null;

                SHFILEINFO shinfo = new();
                SHGetFileInfo(targetFile, 0, ref shinfo, (uint)Marshal.SizeOf(shinfo), 0x100 | 0x0);
                if (shinfo.hIcon == IntPtr.Zero) return null;

                try
                {
                    var bs = Imaging.CreateBitmapSourceFromHIcon(shinfo.hIcon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                    if (bs.CanFreeze) bs.Freeze();
                    return bs;
                }
                finally
                {
                    DestroyIcon(shinfo.hIcon);
                }
            }
            catch { return null; }
        }

        private static ImageSource? LoadBitmapFrozen(string imagePath)
        {
            try
            {
                using var fs = new FileStream(imagePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                var bi = new BitmapImage();
                bi.BeginInit();
                bi.StreamSource = fs;
                bi.CacheOption = BitmapCacheOption.OnLoad;
                bi.DecodePixelWidth = 32;
                bi.EndInit();
                if (bi.CanFreeze) bi.Freeze();
                return bi;
            }
            catch { return null; }
        }

        private static ImageSource CreateDefaultSystemIcon()
        {
            var bs = Imaging.CreateBitmapSourceFromHIcon(SystemIcons.Application.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            if (bs.CanFreeze) bs.Freeze();
            return bs;
        }
    }
}
