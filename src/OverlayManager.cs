using System;
using System.Collections.Generic;
using System.Windows;

namespace KNote
{
    /// <summary>
    /// Style snapshot passed when duplicating an existing lyric box.
    /// </summary>
    internal sealed class LyricMemoStyle
    {
        public double BoxWidth { get; set; }
        public double BoxHeight { get; set; }
        public double FontSize { get; set; }
        public double TextScaleX { get; set; }
        public HorizontalAlignment TextAlignment { get; set; }
        public VerticalAlignment VerticalTextAlignment { get; set; }
        public int ThemeIndex { get; set; }
        public int OpacityIndex { get; set; }
    }

    /// <summary>
    /// Coordinates all active lyric overlay windows and provides extension points
    /// for future Phase 2 ZoomIt features (screen zoom, live draw, spotlight).
    /// </summary>
    internal sealed class OverlayManager
    {
        private readonly List<LyricMemoWindow> _windows = new List<LyricMemoWindow>();
        private readonly List<StickerWindow> _stickers = new List<StickerWindow>();
        private bool _allVisible = true;
        private bool _isCapturing;
        private int _staggerCount;

        public event Action<bool> VisibilityStateChanged;

        public int Count
        {
            get { return _windows.Count + _stickers.Count; }
        }

        public bool AreVisible
        {
            get { return _allVisible; }
        }

        public LyricMemoWindow CreateMemo(LyricMemoStyle style, double? left, double? top)
        {
            if (!_allVisible)
            {
                SetAllVisible(true);
            }

            LyricMemoWindow win = new LyricMemoWindow(this, style);

            Rect workArea = SystemParameters.WorkArea;
            double defaultLeft = workArea.Left + Math.Max(40, (workArea.Width - win.Width) / 2.0);
            double defaultTop = workArea.Top + Math.Max(60, workArea.Height * 0.28);

            if (left.HasValue && top.HasValue)
            {
                win.Left = Math.Max(workArea.Left, Math.Min(left.Value, workArea.Right - 120));
                win.Top = Math.Max(workArea.Top, Math.Min(top.Value, workArea.Bottom - 60));
            }
            else
            {
                int offset = (_staggerCount % 6) * 28;
                _staggerCount++;
                win.Left = Math.Min(defaultLeft + offset, workArea.Right - 160);
                win.Top = Math.Min(defaultTop + offset, workArea.Bottom - 80);
            }

            win.Closed += delegate
            {
                _windows.Remove(win);
            };

            _windows.Add(win);
            win.Show();
            win.FocusInput();
            return win;
        }

        public void DuplicateBelow(LyricMemoWindow source)
        {
            if (source == null)
            {
                CreateMemo(null, null, null);
                return;
            }

            LyricMemoStyle style = source.CaptureStyle();
            double nextLeft = source.Left;
            double nextTop = source.Top + source.BoxHeight + 18;
            CreateMemo(style, nextLeft, nextTop);
        }

        public void StartScreenCapture()
        {
            if (_isCapturing) return;
            _isCapturing = true;

            ScreenCaptureOverlay overlay = new ScreenCaptureOverlay(delegate(
                System.Windows.Media.Imaging.BitmapSource image,
                double left,
                double top,
                double width,
                double height)
            {
                if (!_allVisible)
                {
                    SetAllVisible(true);
                }

                StickerWindow sticker = new StickerWindow(this, image, left, top, width, height);
                sticker.Closed += delegate
                {
                    _stickers.Remove(sticker);
                };
                _stickers.Add(sticker);
                sticker.Show();
                NativeMethods.BringToTopMostNoActivate(sticker.Handle);
            });

            overlay.Closed += delegate
            {
                _isCapturing = false;
            };

            overlay.Show();
            overlay.Activate();
        }

        public void ToggleAllVisibility()
        {
            if (_windows.Count == 0 && _stickers.Count == 0)
            {
                CreateMemo(null, null, null);
                return;
            }
            SetAllVisible(!_allVisible);
        }

        public void SetAllVisible(bool visible)
        {
            _allVisible = visible;
            foreach (LyricMemoWindow win in _windows.ToArray())
            {
                if (visible)
                {
                    win.Show();
                    NativeMethods.BringToTopMostNoActivate(win.Handle);
                }
                else
                {
                    win.Hide();
                }
            }

            foreach (StickerWindow sticker in _stickers.ToArray())
            {
                if (visible)
                {
                    sticker.Show();
                    NativeMethods.BringToTopMostNoActivate(sticker.Handle);
                }
                else
                {
                    sticker.Hide();
                }
            }

            if (VisibilityStateChanged != null)
            {
                VisibilityStateChanged(_allVisible);
            }
        }

        public void BringAllToFront()
        {
            if (!_allVisible)
            {
                SetAllVisible(true);
                return;
            }

            foreach (LyricMemoWindow win in _windows.ToArray())
            {
                win.Topmost = false;
                win.Topmost = true;
                NativeMethods.BringToTopMostNoActivate(win.Handle);
            }

            foreach (StickerWindow sticker in _stickers.ToArray())
            {
                sticker.Topmost = false;
                sticker.Topmost = true;
                NativeMethods.BringToTopMostNoActivate(sticker.Handle);
            }
        }

        public void CloseAll()
        {
            foreach (LyricMemoWindow win in _windows.ToArray())
            {
                win.Close();
            }
            _windows.Clear();

            foreach (StickerWindow sticker in _stickers.ToArray())
            {
                sticker.Close();
            }
            _stickers.Clear();

            _allVisible = true;
            if (VisibilityStateChanged != null)
            {
                VisibilityStateChanged(true);
            }
        }
    }
}
