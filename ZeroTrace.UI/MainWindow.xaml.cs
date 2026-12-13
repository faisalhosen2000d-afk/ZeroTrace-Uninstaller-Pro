using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using ZeroTrace.Core.Discovery;
using ZeroTrace.Core.Execution;
using ZeroTrace.Core.Models;
using ZeroTrace.Core.Monitoring;
using ZeroTrace.Core.Safety;
using ZeroTrace.Core.Scanner;

namespace ZeroTrace.UI
{
    public partial class MainWindow : Window
    {
        private readonly AppInventoryService _inventoryService = new();
        private readonly UninstallOrchestrator _orchestrator = new();
        private List<AppDisplayModel> _allDisplayApps = new();
        private bool _isLoading;
        private InteractiveTutorialManager? _tutorialManager;

        public MainWindow()
        {
            InitializeComponent();
            Loaded += async (s, e) =>
            {
                await LoadApplicationsAsync();
                InitializeAndCheckFirstRunTutorial();
            };
        }

        private void InitializeAndCheckFirstRunTutorial()
        {
            var steps = new List<TutorialStep>
            {
                new TutorialStep
                {
                    Title = "স্বাগতম ZeroTrace Uninstaller Pro-তে!",
                    Description = "চলুন মাত্র কয়েক সেকেন্ডে দেখে নিই কীভাবে এই অ্যাপটি ব্যবহার করে আপনার পিসির যেকোনো সফটওয়্যার কোনো চিহ্ন (Leftover) ছাড়াই চিরতরে মুছে ফেলবেন।",
                    TargetElement = null
                },
                new TutorialStep
                {
                    Title = "১. ইনস্টল করা সফটওয়্যারের তালিকা",
                    Description = "এখানে আপনার পিসিতে ইনস্টল থাকা সব থার্ড-পার্টি সফটওয়্যার ও Windows Store অ্যাপ দেখা যায়। প্রতিটি অ্যাপের বাম পাশের বক্সে টিক দিয়ে একসাথে একাধিক অ্যাপ সিলেক্ট করতে পারবেন।",
                    TargetElement = AppsGrid,
                    OnBeforeShow = () => MainTabControl.SelectedIndex = 0
                },
                new TutorialStep
                {
                    Title = "২. দ্রুত সার্চ ও ক্যাটাগরি ফিল্টার",
                    Description = "যেকোনো সফটওয়্যার দ্রুত খুঁজে পেতে এখানে নাম লিখুন, অথবা পাশের বাটন থেকে Desktop ও Store Apps আলাদা করে দেখুন।",
                    TargetElement = SearchFilterPanel,
                    OnBeforeShow = () => MainTabControl.SelectedIndex = 0
                },
                new TutorialStep
                {
                    Title = "৩. Preview Footprints (আগেই যাচাই করুন)",
                    Description = "কোনো সফটওয়্যার ডিলিট করার আগেই এটি পিসির কোথায় কী কী লুকানো ক্যাশ ফাইল, Prefetch ও রেজিস্ট্রি কী তৈরি করেছে তা নিরাপদে দেখার জন্য এটি ব্যবহার করুন।",
                    TargetElement = PreviewBtn,
                    OnBeforeShow = () => MainTabControl.SelectedIndex = 0
                },
                new TutorialStep
                {
                    Title = "৪. Force Deep Clean (জোরপূর্বক ক্লিন)",
                    Description = "যেসব সফটওয়্যার সাধারণভাবে আনইনস্টল হতে চায় না বা ব্যাকগ্রাউন্ডে আটকে থাকে, সেগুলোকে জোরপূর্বক বন্ধ করে সমূলে মুছে ফেলতে এটি চাপুন।",
                    TargetElement = ForceCleanBtn,
                    OnBeforeShow = () => MainTabControl.SelectedIndex = 0
                },
                new TutorialStep
                {
                    Title = "৫. Zero-Trace Uninstall (মূল আনইনস্টলার)",
                    Description = "এটি আপনার প্রধান বাটন! এটি প্রথমে সফটওয়্যারের অফিশিয়াল আনইনস্টলার চালাবে এবং তারপর পিসিতে লুকিয়ে থাকা সব অবশিষ্ট ফাইল ও রেজিস্ট্রি চিরতরে ধ্বংস করবে।",
                    TargetElement = ZeroTraceBtn,
                    OnBeforeShow = () => MainTabControl.SelectedIndex = 0
                },
                new TutorialStep
                {
                    Title = "৬. System Restore Point (নিরাপত্তা ব্যাকআপ)",
                    Description = "কোনো সফটওয়্যার ডিলিট করার আগে পিসির নিরাপত্তার জন্য এটি চালু রাখলে উইন্ডোজ অটোমেটিক একটি রিস্টোর পয়েন্ট তৈরি করে রাখবে।",
                    TargetElement = CreateRestorePointCheck
                },
                new TutorialStep
                {
                    Title = "৭. Real-Time Install Monitor (Tracer)",
                    Description = "নতুন কোনো সফটওয়্যার (.exe বা .msi) ইনস্টল করার সময় এই ট্যাব ব্যবহার করলে সেটি পিসির কোথায় কী ফাইল রাখছে তা ১০০% লাইভ রেকর্ড হয়ে থাকবে।",
                    TargetElement = TabTracer,
                    OnBeforeShow = () => MainTabControl.SelectedIndex = 1
                },
                new TutorialStep
                {
                    Title = "৮. Browser Extensions ক্লিনার",
                    Description = "Google Chrome, Microsoft Edge এবং Brave ব্রাউজারে লুকিয়ে থাকা অপ্রয়োজনীয় এক্সটেনশনগুলো এখান থেকে দেখে এক ক্লিকে রিমুভ করতে পারবেন।",
                    TargetElement = TabExtensions,
                    OnBeforeShow = () => MainTabControl.SelectedIndex = 2
                },
                new TutorialStep
                {
                    Title = "৯. লাইভ কনসোল ও সিস্টেম লগ",
                    Description = "অ্যাপের প্রতিটি স্ক্যান, ব্যাকআপ এবং ফাইল ডিলিট হওয়ার রিয়েল-টাইম রিপোর্ট এখানে সরাসরি দেখা যাবে। এখন আপনি ব্যবহারের জন্য প্রস্তুত!",
                    TargetElement = ConsoleBorder,
                    OnBeforeShow = () => MainTabControl.SelectedIndex = 0
                }
            };

            _tutorialManager = new InteractiveTutorialManager(
                this,
                TutorialOverlayCanvas,
                TutorialHighlightBox,
                TutorialTooltipCard,
                TutorialStepBadge,
                TutorialTitleText,
                TutorialDescText,
                TutorialPrevBtn,
                TutorialNextBtn,
                steps);

            // প্রথমবার অ্যাপটি ওপেন হলে অটোমেটিক বাংলা গাইড শুরু হবে
            string flagDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ZeroTraceUninstaller");
            string flagFile = Path.Combine(flagDir, "first_run_tour_completed.flag");
            if (!File.Exists(flagFile))
            {
                Directory.CreateDirectory(flagDir);
                File.WriteAllText(flagFile, DateTime.Now.ToString("O"));
                _tutorialManager.Start();
            }
        }

        private void StartTutorial_Click(object sender, RoutedEventArgs e) => _tutorialManager?.Start();
        private void TutorialNext_Click(object sender, RoutedEventArgs e) => _tutorialManager?.Next();
        private void TutorialPrev_Click(object sender, RoutedEventArgs e) => _tutorialManager?.Previous();
        private void TutorialSkip_Click(object sender, RoutedEventArgs e) => _tutorialManager?.Finish();

        private void Log(string message)
        {
            Dispatcher.Invoke(() =>
            {
                ConsoleLogBox.AppendText($"[{DateTime.Now:HH:mm:ss}] {message}\n");
                ConsoleLogBox.ScrollToEnd();
            });
        }

        private List<InstalledApp> GetTargetSelectedApps()
        {
            var checkedApps = _allDisplayApps.Where(a => a.IsChecked).Select(a => a.SourceApp).ToList();
            if (checkedApps.Count > 0) return checkedApps;

            if (AppsGrid.SelectedItems.Count > 0)
            {
                return AppsGrid.SelectedItems.OfType<AppDisplayModel>().Select(a => a.SourceApp).ToList();
            }

            return new List<InstalledApp>();
        }

        private void UpdateSelectionCounter()
        {
            if (SelectedCountText == null) return;
            int count = GetTargetSelectedApps().Count;
            SelectedCountText.Text = $"{count} Selected";
        }

        private void RowCheckBox_Click(object sender, RoutedEventArgs e) => UpdateSelectionCounter();
        private void AppsGrid_SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateSelectionCounter();

        private async Task LoadApplicationsAsync()
        {
            if (_isLoading) return;
            _isLoading = true;
            RefreshBtn.IsEnabled = false;
            RefreshBtn.Content = "⏳ Scanning...";

            try
            {
                Log("Scanning Windows Registry (64/32-bit), Modern AppX packages & Browser Extensions...");
                AppCountText.Text = "Scanning system inventory...";

                var rawApps = await _inventoryService.GetAllThirdPartyAppsAsync(includePrimarySystemApps: false);
                _allDisplayApps = rawApps.Select(a => new AppDisplayModel(a)).ToList();

                ApplyFilters();
                TracesGrid.ItemsSource = InstallationTraceLog.LoadAllTraces();
                ExtensionsGrid.ItemsSource = await Task.Run(() => BrowserExtensionScanner.GetAllBrowserExtensions());

                Log($"Inventory ready: {_allDisplayApps.Count} apps & {((List<BrowserExtensionItem>)ExtensionsGrid.ItemsSource).Count} browser extensions loaded.");
                await Task.WhenAll(_allDisplayApps.Select(m => m.LoadMetadataAsync()));
                Log("All application icons and missing folder sizes hydrated asynchronously.");
            }
            finally
            {
                _isLoading = false;
                RefreshBtn.IsEnabled = true;
                RefreshBtn.Content = "↻ Refresh All";
                UpdateSelectionCounter();
            }
        }

        private void ApplyFilters()
        {
            if (_allDisplayApps == null || AppsGrid == null) return;

            string query = SearchBox?.Text.Trim() ?? string.Empty;
            IEnumerable<AppDisplayModel> filtered = _allDisplayApps;

            if (FilterDesktop?.IsChecked == true)
                filtered = filtered.Where(a => a.AppType != AppArchitectureType.ModernStoreAppx);
            else if (FilterStore?.IsChecked == true)
                filtered = filtered.Where(a => a.AppType == AppArchitectureType.ModernStoreAppx);

            if (!string.IsNullOrEmpty(query))
            {
                filtered = filtered.Where(a =>
                    a.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                    a.CleanPublisher.Contains(query, StringComparison.OrdinalIgnoreCase));
            }

            var list = filtered.ToList();
            AppsGrid.ItemsSource = list;
            AppCountText.Text = $"Showing {list.Count} of {_allDisplayApps.Count} Third-Party Applications";
        }

        private void FilterChanged(object sender, RoutedEventArgs e) => ApplyFilters();

        private async void RefreshApps_Click(object sender, RoutedEventArgs e)
        {
            SearchBox.Text = string.Empty;
            FilterAll.IsChecked = true;
            await LoadApplicationsAsync();
        }

        private void ClearChecks_Click(object sender, RoutedEventArgs e)
        {
            foreach (var app in _allDisplayApps) app.IsChecked = false;
            AppsGrid.UnselectAll();
            UpdateSelectionCounter();
        }

        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            SearchPlaceholder.Visibility = string.IsNullOrEmpty(SearchBox.Text) ? Visibility.Visible : Visibility.Collapsed;
            ApplyFilters();
        }

        private async void PreviewFootprints_Click(object sender, RoutedEventArgs e)
        {
            var targets = GetTargetSelectedApps();
            if (targets.Count == 0)
            {
                ZeroTraceDialog.ShowAlert(this, "No Selection", "Please check or select at least one application from the list.", DialogTone.Info);
                return;
            }

            var allLeftovers = new List<LeftoverItem>();
            foreach (var app in targets)
            {
                Log($"Running non-destructive Deep Footprint Scan for '{app.DisplayName}'...");
                var leftovers = await ScanAllLeftoversAsync(app);
                allLeftovers.AddRange(leftovers);
            }

            string titleLabel = targets.Count == 1 ? targets[0].DisplayName : $"{targets.Count} Selected Apps (Batch Scan)";
            Log($"Scan complete: Found {allLeftovers.Count} files, cache folders, Prefetch traces, and registry keys.");

            var reviewWin = new LeftoverReviewWindow(titleLabel, allLeftovers, isReadOnlyPreview: true) { Owner = this };
            reviewWin.ShowDialog();

            if (reviewWin.IsConfirmed)
            {
                var batchTarget = targets.Count == 1 ? targets[0] : new InstalledApp { DisplayName = $"Batch_{targets.Count}_Apps" }; await ExecuteCleanupPipelineAsync(batchTarget, reviewWin.Items);
            }
        }

        private async void ZeroTraceUninstall_Click(object sender, RoutedEventArgs e)
        {
            var targets = GetTargetSelectedApps();
            if (targets.Count == 0)
            {
                ZeroTraceDialog.ShowAlert(this, "No Selection", "Please check or select at least one application to uninstall.", DialogTone.Info);
                return;
            }

            string appNamesList = string.Join(", ", targets.Select(t => t.DisplayName));
            if (!ZeroTraceDialog.ShowConfirm(this, "Confirm Zero-Trace Uninstall", $"Start Zero-Trace Uninstall for ({targets.Count} App(s)):\n{appNamesList}\n\n1. Automatic System Restore Point & Registry Backup\n2. Run Official Uninstaller(s)\n3. Deep Scan & Destroy all remaining cache, Prefetch & registry footprints")) return;

            if (CreateRestorePointCheck.IsChecked == true)
            {
                Log($"Creating Windows System Restore Point before removing {targets.Count} app(s)...");
                var rp = await RestoreManager.CreateSystemRestorePointAsync(targets[0].DisplayName);
                Log(rp.Message);
            }

            var combinedLeftovers = new List<LeftoverItem>();
            foreach (var app in targets)
            {
                Log($"Launching official uninstaller for '{app.DisplayName}'...");
                var uninstResult = await _orchestrator.RunOfficialUninstallerAsync(app, silentMode: targets.Count > 1);
                Log(uninstResult.Message);

                Log($"Running Zero-Trace Deep Leftover Scan for '{app.DisplayName}'...");
                var leftovers = await ScanAllLeftoversAsync(app);
                combinedLeftovers.AddRange(leftovers);
            }

            if (combinedLeftovers.Count == 0)
            {
                Log("Clean! No leftover traces found.");
                await LoadApplicationsAsync();
                return;
            }

            string titleLabel = targets.Count == 1 ? targets[0].DisplayName : $"{targets.Count} Uninstalled Apps (Combined Leftovers)";
            var reviewWin = new LeftoverReviewWindow(titleLabel, combinedLeftovers) { Owner = this };
            reviewWin.ShowDialog();

            if (reviewWin.IsConfirmed)
            {
                var batchTarget = targets.Count == 1 ? targets[0] : new InstalledApp { DisplayName = $"Batch_{targets.Count}_Apps" }; await ExecuteCleanupPipelineAsync(batchTarget, reviewWin.Items);
            }
        }

        private async void ForceDeepClean_Click(object sender, RoutedEventArgs e)
        {
            var targets = GetTargetSelectedApps();
            if (targets.Count == 0)
            {
                ZeroTraceDialog.ShowAlert(this, "No Selection", "Please check or select at least one application for Force Deep Clean.", DialogTone.Info);
                return;
            }

            string appNamesList = string.Join(", ", targets.Select(t => t.DisplayName));
            if (!ZeroTraceDialog.ShowConfirm(this, "Force Deep Clean Warning", $"FORCE DEEP CLEAN ({targets.Count} App(s)):\n{appNamesList}\n\nThis will immediately terminate running processes, skip standard uninstallers, and scan all directories & registry keys for permanent deletion.\n\nContinue?")) return;

            if (CreateRestorePointCheck.IsChecked == true)
            {
                Log("Creating safety System Restore Point...");
                var rp = await RestoreManager.CreateSystemRestorePointAsync(targets[0].DisplayName);
                Log(rp.Message);
            }

            var combinedLeftovers = new List<LeftoverItem>();
            foreach (var app in targets)
            {
                Log($"Terminating active processes for '{app.DisplayName}'...");
                await Task.Run(() => ProcessUnlocker.TerminateAppProcesses(app.InstallLocation, app.DisplayName));
                combinedLeftovers.AddRange(await ScanAllLeftoversAsync(app));
            }

            string titleLabel = targets.Count == 1 ? targets[0].DisplayName : $"{targets.Count} Apps (Force Deep Clean)";
            var reviewWin = new LeftoverReviewWindow(titleLabel, combinedLeftovers) { Owner = this };
            reviewWin.ShowDialog();

            if (reviewWin.IsConfirmed)
            {
                var batchTarget = targets.Count == 1 ? targets[0] : new InstalledApp { DisplayName = $"Batch_{targets.Count}_Apps" }; await ExecuteCleanupPipelineAsync(batchTarget, reviewWin.Items);
            }
        }

        private async Task<List<LeftoverItem>> ScanAllLeftoversAsync(InstalledApp app)
        {
            return await Task.Run(() =>
            {
                var files = DeepFileScanner.ScanLeftoverFiles(app);
                var regs = DeepRegistryScanner.ScanLeftoverRegistry(app);
                return files.Concat(regs).ToList();
            });
        }

        private async Task ExecuteCleanupPipelineAsync(InstalledApp app, List<LeftoverItem> items)
        {
            Log($"Executing Zero-Trace Destruction Engine on {items.Count(i => i.IsSelected)} items...");
            var result = await _orchestrator.ExecuteZeroTraceCleanupAsync(app, items, createBackup: true);

            foreach (var entry in result.Logs)
            {
                Log(entry);
            }

            double freedMb = result.FreedSpaceBytes / (1024.0 * 1024.0);
            string summary = $"Zero-Trace Cleanup Completed!\n\n" +
                             $"• Permanently Deleted Items: {result.DeletedCount}\n" +
                             $"• Space Reclaimed: {freedMb:0.##} MB\n" +
                             $"• Queued for Boot-Time Deletion: {result.ScheduledForRebootCount}";

            Log($"DONE: Deleted {result.DeletedCount} items, Reclaimed {freedMb:0.##} MB, Reboot-Queued: {result.ScheduledForRebootCount}.");
            ZeroTraceDialog.ShowAlert(this, "Zero-Trace Cleanup Completed", summary, DialogTone.Success);
            await LoadApplicationsAsync();
        }

        private async void TraceNewInstaller_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog
            {
                Title = "Select Installer to Trace (.exe or .msi)",
                Filter = "Installers (*.exe;*.msi)|*.exe;*.msi|All Files (*.*)|*.*"
            };

            if (dialog.ShowDialog() != true) return;

            TraceInstallerBtn.IsEnabled = false;
            TraceInstallerBtn.Content = "⏳ Tracing Installation...";
            Log($"[TRACER STARTED] Monitoring file system & registry for: {dialog.FileName}");

            try
            {
                using var monitor = new InstallationMonitorService();
                monitor.OnActivityDetected += activity => Log(activity);

                var traceLog = await monitor.TraceInstallerAsync(dialog.FileName);
                TracesGrid.ItemsSource = InstallationTraceLog.LoadAllTraces();

                Log($"[TRACER SAVED] Captured {traceLog.CreatedDirectories.Count} folders, {traceLog.CreatedFiles.Count} files, and {traceLog.CreatedRegistryKeys.Count} registry keys.");
                MessageBox.Show(
                    $"Installation Trace Recorded for '{traceLog.AppName}'!\n\n" +
                    $"• Folders Captured: {traceLog.CreatedDirectories.Count}\n" +
                    $"• Files Captured: {traceLog.CreatedFiles.Count}\n" +
                    $"• Registry Keys Captured: {traceLog.CreatedRegistryKeys.Count}",
                    "Trace Saved", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                Log($"[TRACER ERROR] {ex.Message}");
                MessageBox.Show($"Error during tracing: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                TraceInstallerBtn.IsEnabled = true;
                TraceInstallerBtn.Content = "➕ Select Installer & Start Tracing";
                await LoadApplicationsAsync();
            }
        }

        private async void UninstallTracedApp_Click(object sender, RoutedEventArgs e)
        {
            if (TracesGrid.SelectedItem is not InstallationTraceLog trace)
            {
                MessageBox.Show("Please select a traced snapshot from the table.", "ZeroTrace", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var items = trace.ToLeftoverItems();
            if (items.Count == 0)
            {
                MessageBox.Show("All files from this trace have already been removed.", "ZeroTrace", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var dummyApp = new InstalledApp { DisplayName = trace.AppName };
            var reviewWin = new LeftoverReviewWindow($"{trace.AppName} (Exact Trace)", items) { Owner = this };
            reviewWin.ShowDialog();

            if (reviewWin.IsConfirmed)
            {
                await ExecuteCleanupPipelineAsync(dummyApp, reviewWin.Items);
            }
        }

        private async void RemoveExtension_Click(object sender, RoutedEventArgs e)
        {
            if (ExtensionsGrid.SelectedItem is not BrowserExtensionItem ext)
            {
                MessageBox.Show("Please select a browser extension to remove.", "ZeroTrace", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var confirm = MessageBox.Show($"Permanently remove '{ext.Name}' from {ext.BrowserName}?\n\nPath: {ext.FolderPath}",
                "Confirm Extension Removal", MessageBoxButton.YesNo, MessageBoxImage.Warning);

            if (confirm != MessageBoxResult.Yes) return;

            try
            {
                if (Directory.Exists(ext.FolderPath))
                {
                    Directory.Delete(ext.FolderPath, true);
                    Log($"[BROWSER GUARD] Removed extension '{ext.Name}' ({ext.BrowserName}).");
                    ExtensionsGrid.ItemsSource = await Task.Run(() => BrowserExtensionScanner.GetAllBrowserExtensions());
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Could not remove extension (ensure {ext.BrowserName} is closed): {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
}


