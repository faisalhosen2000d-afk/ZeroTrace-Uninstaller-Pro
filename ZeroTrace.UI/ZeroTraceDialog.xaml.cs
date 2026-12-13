using System.Windows;
using System.Windows.Media;

namespace ZeroTrace.UI
{
    public enum DialogTone { Info, Warning, Success, Error }

    public partial class ZeroTraceDialog : Window
    {
        public bool Result { get; private set; }

        public ZeroTraceDialog(string title, string message, DialogTone tone = DialogTone.Info, bool isYesNo = false)
        {
            InitializeComponent();
            TitleText.Text = title;
            MessageText.Text = message;

            switch (tone)
            {
                case DialogTone.Warning:
                    IconBadge.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#D97706"));
                    IconGlyph.Text = "⚡";
                    ConfirmYesBtn.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#EF4444"));
                    break;
                case DialogTone.Success:
                    IconBadge.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#10B981"));
                    IconGlyph.Text = "✔";
                    ConfirmYesBtn.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#10B981"));
                    ConfirmYesBtn.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#064E3B"));
                    break;
                case DialogTone.Error:
                    IconBadge.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#EF4444"));
                    IconGlyph.Text = "✖";
                    ConfirmYesBtn.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#EF4444"));
                    break;
            }

            if (isYesNo)
            {
                CancelNoBtn.Visibility = Visibility.Visible;
                CancelNoBtn.Content = "Cancel (No)";
                ConfirmYesBtn.Content = "Yes, Continue";
            }
            else
            {
                CancelNoBtn.Visibility = Visibility.Collapsed;
                ConfirmYesBtn.Content = "OK";
            }
        }

        private void Yes_Click(object sender, RoutedEventArgs e)
        {
            Result = true;
            Close();
        }

        private void No_Click(object sender, RoutedEventArgs e)
        {
            Result = false;
            Close();
        }

        public static bool ShowConfirm(Window owner, string title, string message)
        {
            var dlg = new ZeroTraceDialog(title, message, DialogTone.Warning, isYesNo: true) { Owner = owner };
            dlg.ShowDialog();
            return dlg.Result;
        }

        public static void ShowAlert(Window owner, string title, string message, DialogTone tone = DialogTone.Info)
        {
            var dlg = new ZeroTraceDialog(title, message, tone, isYesNo: false) { Owner = owner };
            dlg.ShowDialog();
        }
    }
}
