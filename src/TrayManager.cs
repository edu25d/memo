using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using WinForms = System.Windows.Forms;

namespace LyricOverlay
{
    /// <summary>
    /// Manages the system tray icon and context menu (ZoomIt-style resident UX).
    /// </summary>
    internal sealed class TrayManager : IDisposable
    {
        private readonly WinForms.NotifyIcon _notifyIcon;
        private readonly Icon _trayIcon;
        private readonly WinForms.ToolStripMenuItem _toggleVisibilityItem;
        private bool _disposed;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool DestroyIcon(IntPtr hIcon);

        public TrayManager(
            Action onAddMemo,
            Action onToggleAllVisibility,
            Action onBringAllToFront,
            Action onCloseAll,
            Action onShowHelp,
            Action onExit)
        {
            _trayIcon = CreateNoteIcon();

            WinForms.ContextMenuStrip menu = new WinForms.ContextMenuStrip();

            WinForms.ToolStripMenuItem addItem = new WinForms.ToolStripMenuItem("새 가사 창 추가 (Ctrl+Shift+M)");
            addItem.Click += delegate { if (onAddMemo != null) onAddMemo(); };
            menu.Items.Add(addItem);

            _toggleVisibilityItem = new WinForms.ToolStripMenuItem("모든 가사 창 숨기기 (Ctrl+Shift+H)");
            _toggleVisibilityItem.Click += delegate { if (onToggleAllVisibility != null) onToggleAllVisibility(); };
            menu.Items.Add(_toggleVisibilityItem);

            WinForms.ToolStripMenuItem frontItem = new WinForms.ToolStripMenuItem("모든 가사 창 맨 앞으로");
            frontItem.Click += delegate { if (onBringAllToFront != null) onBringAllToFront(); };
            menu.Items.Add(frontItem);

            WinForms.ToolStripMenuItem closeAllItem = new WinForms.ToolStripMenuItem("모든 가사 창 닫기");
            closeAllItem.Click += delegate { if (onCloseAll != null) onCloseAll(); };
            menu.Items.Add(closeAllItem);

            menu.Items.Add(new WinForms.ToolStripSeparator());

            WinForms.ToolStripMenuItem helpItem = new WinForms.ToolStripMenuItem("사용법 및 단축키 안내");
            helpItem.Click += delegate { if (onShowHelp != null) onShowHelp(); };
            menu.Items.Add(helpItem);

            WinForms.ToolStripMenuItem exitItem = new WinForms.ToolStripMenuItem("종료");
            exitItem.Click += delegate { if (onExit != null) onExit(); };
            menu.Items.Add(exitItem);

            _notifyIcon = new WinForms.NotifyIcon();
            _notifyIcon.Icon = _trayIcon;
            _notifyIcon.Text = "가사 오버레이 (Ctrl+Shift+M: 새 창)";
            _notifyIcon.ContextMenuStrip = menu;
            _notifyIcon.Visible = true;
            _notifyIcon.DoubleClick += delegate { if (onAddMemo != null) onAddMemo(); };
        }

        public void UpdateVisibilityMenuText(bool areVisible)
        {
            if (_disposed) return;
            _toggleVisibilityItem.Text = areVisible
                ? "모든 가사 창 숨기기 (Ctrl+Shift+H)"
                : "모든 가사 창 보이기 (Ctrl+Shift+H)";
        }

        public void ShowBalloon(string title, string message)
        {
            if (_disposed) return;
            _notifyIcon.ShowBalloonTip(2500, title, message, WinForms.ToolTipIcon.Info);
        }

        private static Icon CreateNoteIcon()
        {
            using (Bitmap bmp = new Bitmap(32, 32))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);

                using (SolidBrush bg = new SolidBrush(Color.FromArgb(46, 125, 210)))
                using (GraphicsPath path = RoundedRect(new Rectangle(2, 2, 28, 28), 6))
                {
                    g.FillPath(bg, path);
                }

                // Draw a crisp white eighth-note glyph inside
                using (SolidBrush white = new SolidBrush(Color.White))
                using (Pen stem = new Pen(Color.White, 2.8f))
                {
                    g.FillEllipse(white, 9, 18, 8, 6);
                    g.DrawLine(stem, 16, 20, 16, 8);
                    g.DrawLine(stem, 16, 9, 23, 12);
                }

                IntPtr hIcon = bmp.GetHicon();
                try
                {
                    using (Icon temp = Icon.FromHandle(hIcon))
                    {
                        return (Icon)temp.Clone();
                    }
                }
                finally
                {
                    DestroyIcon(hIcon);
                }
            }
        }

        private static GraphicsPath RoundedRect(Rectangle bounds, int radius)
        {
            int d = radius * 2;
            GraphicsPath path = new GraphicsPath();
            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
            if (_trayIcon != null)
            {
                _trayIcon.Dispose();
            }
        }
    }
}
