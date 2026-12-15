using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using WinForms = System.Windows.Forms;

namespace KNote
{
    /// <summary>
    /// Manages the system tray icon and context menu (resident UX).
    /// </summary>
    internal sealed class TrayManager : IDisposable
    {
        private readonly WinForms.NotifyIcon _notifyIcon;
        private readonly Icon _trayIcon;
        private readonly WinForms.ToolStripMenuItem _toggleVisibilityItem;
        private bool _disposed;

        public TrayManager(
            Action onAddMemo,
            Action onCaptureSticker,
            Action onToggleAllVisibility,
            Action onBringAllToFront,
            Action onCloseAll,
            Action onShowHelp,
            Action onExit)
        {
            _trayIcon = LoadAppIcon();

            WinForms.ContextMenuStrip menu = new WinForms.ContextMenuStrip();

            WinForms.ToolStripMenuItem addItem = new WinForms.ToolStripMenuItem("새 노트 추가 (Ctrl+Shift+M)");
            addItem.Click += delegate { if (onAddMemo != null) onAddMemo(); };
            menu.Items.Add(addItem);

            WinForms.ToolStripMenuItem captureItem = new WinForms.ToolStripMenuItem("화면 캡처 스티커 (Ctrl+Shift+S)");
            captureItem.Click += delegate { if (onCaptureSticker != null) onCaptureSticker(); };
            menu.Items.Add(captureItem);

            _toggleVisibilityItem = new WinForms.ToolStripMenuItem("모든 노트 숨기기 (Ctrl+Shift+H)");
            _toggleVisibilityItem.Click += delegate { if (onToggleAllVisibility != null) onToggleAllVisibility(); };
            menu.Items.Add(_toggleVisibilityItem);

            WinForms.ToolStripMenuItem frontItem = new WinForms.ToolStripMenuItem("모든 노트 맨 앞으로");
            frontItem.Click += delegate { if (onBringAllToFront != null) onBringAllToFront(); };
            menu.Items.Add(frontItem);

            WinForms.ToolStripMenuItem closeAllItem = new WinForms.ToolStripMenuItem("모든 노트 닫기");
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
            _notifyIcon.Text = "K-Note — 화면 위 다정한 메모 노트";
            _notifyIcon.ContextMenuStrip = menu;
            _notifyIcon.Visible = true;
            _notifyIcon.DoubleClick += delegate { if (onAddMemo != null) onAddMemo(); };
        }

        public void UpdateVisibilityMenuText(bool areVisible)
        {
            if (_disposed) return;
            _toggleVisibilityItem.Text = areVisible
                ? "모든 노트 숨기기 (Ctrl+Shift+H)"
                : "모든 노트 보이기 (Ctrl+Shift+H)";
        }

        public void ShowBalloon(string title, string message)
        {
            if (_disposed) return;
            _notifyIcon.ShowBalloonTip(2500, title, message, WinForms.ToolTipIcon.Info);
        }

        private static Icon LoadAppIcon()
        {
            try
            {
                Icon exeIcon = Icon.ExtractAssociatedIcon(WinForms.Application.ExecutablePath);
                if (exeIcon != null)
                {
                    return exeIcon;
                }
            }
            catch
            {
                // Fallback below
            }
            return (Icon)SystemIcons.Application.Clone();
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
