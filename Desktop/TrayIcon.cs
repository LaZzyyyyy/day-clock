using System;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;
using System.Windows.Threading;

namespace DayClock
{
    internal sealed class TrayIcon : IDisposable
    {
        private readonly Icon image;
        private readonly ContextMenuStrip menu;
        private readonly NotifyIcon icon;

        public TrayIcon(Dispatcher dispatcher, Action openWindow, Action quit)
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("DayClock.Icon.ico"))
            using (var source = new Icon(stream, 32, 32))
            {
                image = (Icon)source.Clone();
            }

            menu = new ContextMenuStrip();
            menu.Items.Add("打开日刻", null, delegate { dispatcher.BeginInvoke(openWindow); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("退出日刻", null, delegate { dispatcher.BeginInvoke(quit); });

            icon = new NotifyIcon { Icon = image, Text = "日刻", ContextMenuStrip = menu, Visible = true };
            icon.MouseDoubleClick += delegate(object sender, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) dispatcher.BeginInvoke(openWindow);
            };
        }

        public void Dispose()
        {
            icon.Dispose();
            menu.Dispose();
            image.Dispose();
        }
    }
}
