using System;
using System.Collections.Generic;
using System.Windows.Interop;

namespace LyricOverlay
{
    /// <summary>
    /// Manages global Win32 hotkeys via a hidden message-only HwndSource.
    /// Designed to host both Phase 1 lyric overlay shortcuts and future ZoomIt shortcuts.
    /// </summary>
    internal sealed class HotkeyManager : IDisposable
    {
        private readonly HwndSource _source;
        private readonly Dictionary<int, Action> _handlers = new Dictionary<int, Action>();
        private readonly uint _singleInstanceMsg;
        private readonly Action _onSecondInstance;
        private int _nextId = 100;
        private bool _disposed;

        public HotkeyManager(uint singleInstanceMsg, Action onSecondInstance)
        {
            _singleInstanceMsg = singleInstanceMsg;
            _onSecondInstance = onSecondInstance;

            HwndSourceParameters parameters = new HwndSourceParameters("LyricOverlayHotkeyHost");
            parameters.Width = 0;
            parameters.Height = 0;
            parameters.PositionX = 0;
            parameters.PositionY = 0;
            parameters.WindowStyle = 0;

            _source = new HwndSource(parameters);
            _source.AddHook(WndProc);
        }

        public bool Register(uint modifiers, uint virtualKey, Action handler)
        {
            if (_disposed || handler == null) return false;

            int id = _nextId++;
            bool ok = NativeMethods.RegisterHotKey(
                _source.Handle,
                id,
                modifiers | NativeMethods.MOD_NOREPEAT,
                virtualKey);

            if (ok)
            {
                _handlers[id] = handler;
            }
            return ok;
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == NativeMethods.WM_HOTKEY)
            {
                int id = wParam.ToInt32();
                Action action;
                if (_handlers.TryGetValue(id, out action) && action != null)
                {
                    action();
                    handled = true;
                }
            }
            else if (_singleInstanceMsg != 0 && (uint)msg == _singleInstanceMsg)
            {
                if (_onSecondInstance != null)
                {
                    _onSecondInstance();
                }
                handled = true;
            }
            return IntPtr.Zero;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            foreach (int id in _handlers.Keys)
            {
                NativeMethods.UnregisterHotKey(_source.Handle, id);
            }
            _handlers.Clear();
            _source.RemoveHook(WndProc);
            _source.Dispose();
        }
    }
}
