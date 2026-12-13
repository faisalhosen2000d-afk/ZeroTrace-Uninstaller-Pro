using System.Collections.Generic;
using System.Linq;
using System.Windows;
using ZeroTrace.Core.Models;

namespace ZeroTrace.UI
{
    public partial class LeftoverReviewWindow : Window
    {
        public List<LeftoverItem> Items { get; }
        public bool IsConfirmed { get; private set; }

        public LeftoverReviewWindow(string appName, List<LeftoverItem> items, bool isReadOnlyPreview = false)
        {
            InitializeComponent();
            Items = items;
            HeaderTitle.Text = $"{appName} — {items.Count} Leftover Traces Found";
            LeftoversGrid.ItemsSource = Items;

            double totalMb = items.Sum(i => i.SizeBytes) / (1024.0 * 1024.0);
            TotalSizeBadge.Text = $"Reclaimable: {totalMb:0.##} MB";

            if (isReadOnlyPreview)
            {
                SubHeaderText.Text = "PREVIEW MODE: Inspecting hidden cache, Prefetch, and registry footprints (nothing deleted yet).";
                ConfirmDeleteBtn.Content = "🗑 Delete Selected Now";
            }
        }

        private void SelectAll_Click(object sender, RoutedEventArgs e)
        {
            foreach (var item in Items) item.IsSelected = true;
            LeftoversGrid.Items.Refresh();
        }

        private void DeselectAll_Click(object sender, RoutedEventArgs e)
        {
            foreach (var item in Items) item.IsSelected = false;
            LeftoversGrid.Items.Refresh();
        }

        private void ConfirmDelete_Click(object sender, RoutedEventArgs e)
        {
            if (!Items.Any(i => i.IsSelected))
            {
                ZeroTraceDialog.ShowAlert(this, "No Trace Selected", "Please check at least one item to delete.", DialogTone.Info);
                return;
            }
            IsConfirmed = true;
            Close();
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            IsConfirmed = false;
            Close();
        }
    }
}

