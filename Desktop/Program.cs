using System;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media.Imaging;

namespace DayClock
{
    internal static class Program
    {
        [STAThread]
        private static int Main()
        {
            var dataPath = Environment.GetEnvironmentVariable("DAY_CLOCK_DATA_FILE") ?? JournalStore.DefaultPath;
            var instanceKey = GetInstanceKey(dataPath);
            bool firstInstance;
            using (var instance = new Mutex(true, instanceKey, out firstInstance))
            using (var activate = new EventWaitHandle(false, EventResetMode.AutoReset, instanceKey + ".Activate"))
            {
                if (!firstInstance)
                {
                    activate.Set();
                    return 0;
                }

                try
                {
                    var store = new JournalStore(dataPath);
                    var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
                    var window = LoadWindow();
                    var controller = new DesktopJournal(window, store, store.Load());
                    app.SessionEnding += delegate { controller.EndSession(); };

                    using (var tray = new TrayIcon(window.Dispatcher, controller.ShowWindow, controller.Quit))
                    {
                        var listener = ThreadPool.RegisterWaitForSingleObject(activate, delegate
                        {
                            window.Dispatcher.BeginInvoke(new Action(controller.ShowWindow));
                        }, null, Timeout.Infinite, false);
                        try
                        {
                            return app.Run(window);
                        }
                        finally
                        {
                            listener.Unregister(null);
                        }
                    }
                }
                catch (Exception error)
                {
                    MessageBox.Show("日刻无法启动。\n\n" + error.Message, "日刻", MessageBoxButton.OK, MessageBoxImage.Error);
                    return 1;
                }
            }
        }

        private static Window LoadWindow()
        {
            var assembly = Assembly.GetExecutingAssembly();
            using (var view = assembly.GetManifestResourceStream("DayClock.MainWindow.xaml"))
            using (var icon = assembly.GetManifestResourceStream("DayClock.Icon.ico"))
            {
                var window = (Window)XamlReader.Load(view);
                window.Icon = BitmapFrame.Create(icon, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                return window;
            }
        }

        private static string GetInstanceKey(string dataPath)
        {
            var path = Path.GetFullPath(dataPath).ToUpperInvariant();
            using (var sha = SHA256.Create())
            {
                var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(path));
                return @"Local\DayClock." + BitConverter.ToString(hash).Replace("-", "");
            }
        }
    }
}
