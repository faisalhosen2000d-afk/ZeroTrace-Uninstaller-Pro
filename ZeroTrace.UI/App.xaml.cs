using System;
using System.Threading;
using System.Windows;

namespace ZeroTrace.UI
{
    public partial class App : Application
    {
        private static Mutex? _instanceMutex;

        protected override void OnStartup(StartupEventArgs e)
        {
            const string mutexName = "Global\\ZeroTraceUninstallerPro_SingleInstance_Mutex";
            _instanceMutex = new Mutex(true, mutexName, out bool isNewInstance);

            if (!isNewInstance)
            {
                MessageBox.Show("ZeroTrace Uninstaller Pro is already running!", "ZeroTrace Uninstaller", MessageBoxButton.OK, MessageBoxImage.Information);
                Shutdown();
                return;
            }

            base.OnStartup(e);
            DispatcherUnhandledException += (s, args) =>
            {
                MessageBox.Show($"Unexpected UI Error: {args.Exception.Message}", "ZeroTrace Diagnostics", MessageBoxButton.OK, MessageBoxImage.Error);
                args.Handled = true;
            };
        }

        protected override void OnExit(ExitEventArgs e)
        {
            _instanceMutex?.ReleaseMutex();
            _instanceMutex?.Dispose();
            base.OnExit(e);
        }
    }
}
