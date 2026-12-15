using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace KNote
{
    /// <summary>
    /// Always-on-top floating image sticker with independent frame resizing,
    /// mouse-wheel image zoom, and Ctrl+drag image panning.
    /// </summary>
    internal sealed class StickerWindow : Window
    {
        private const double ToolbarAreaHeight = 36.0;
        private const double MinFrameWidth = 80.0;
        private const double MinFrameHeight = 50.0;
        private const double ResizeGrip = 7.0;
        private const double MinZoom = 0.2;
        private const double MaxZoom = 5.0;

        private static readonly double[] OpacityLevels = new double[] { 1.0, 0.90, 0.75, 0.55 };

        private readonly OverlayManager _manager;
        private readonly BitmapSource _imageSource;
        private readonly double _baseImageWidth;
        private readonly double _baseImageHeight;
        private readonly DispatcherTimer _hoverHideTimer;

        private Border _toolbarBorder;
        private Border _frameBorder;
        private Image _imageControl;
        private ScaleTransform _zoomTransform;
        private TranslateTransform _panTransform;
        private Button _zoomResetButton;
        private Button _opacityButton;
        private Button _copyButton;

        private double _zoom = 1.0;
        private double _panX;
        private double _panY;
        private int _opacityIndex;
        private bool _isResizing;
        private bool _isPanning;
        private Point _panLastPoint;
        private DispatcherTimer _copyResetTimer;

        public StickerWindow(
            OverlayManager manager,
            BitmapSource imageSource,
            double initialLeft,
            double initialTop,
            double initialWidth,
            double initialHeight)
        {
            _manager = manager;
            _imageSource = imageSource;
            _baseImageWidth = Math.Max(16.0, initialWidth);
            _baseImageHeight = Math.Max(16.0, initialHeight);

            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;

            Left = initialLeft;
            Top = Math.Max(SystemParameters.VirtualScreenTop, initialTop - ToolbarAreaHeight);
            Width = Math.Max(MinFrameWidth, _baseImageWidth);
            Height = Math.Max(MinFrameHeight, _baseImageHeight) + ToolbarAreaHeight;

            _hoverHideTimer = new DispatcherTimer();
            _hoverHideTimer.Interval = TimeSpan.FromMilliseconds(140);
            _hoverHideTimer.Tick += delegate
            {
                _hoverHideTimer.Stop();
                if (!IsMouseOver && !_isResizing && !_isPanning)
                {
                    SetToolbarVisible(false);
                }
            };

            BuildVisualTree();
            UpdateTransformAndLabels();

            SourceInitialized += delegate
            {
                NativeMethods.HideFromAltTab(Handle);
                NativeMethods.BringToTopMostNoActivate(Handle);
            };

            MouseEnter += delegate { ShowHoverBar(); };
            MouseLeave += delegate { ScheduleHideHoverBar(); };
            SetToolbarVisible(false);
        }

        public IntPtr Handle
        {
            get { return new WindowInteropHelper(this).Handle; }
        }

        private void BuildVisualTree()
        {
            Grid root = new Grid();
            root.Background = Brushes.Transparent;

            RowDefinition toolbarRow = new RowDefinition();
            toolbarRow.Height = new GridLength(ToolbarAreaHeight);
            RowDefinition frameRow = new RowDefinition();
            frameRow.Height = new GridLength(1.0, GridUnitType.Star);
            root.RowDefinitions.Add(toolbarRow);
            root.RowDefinitions.Add(frameRow);

            _toolbarBorder = BuildHoverToolbar();
            Grid.SetRow(_toolbarBorder, 0);
            root.Children.Add(_toolbarBorder);

            Grid frameHost = new Grid();
            Grid.SetRow(frameHost, 1);

            _frameBorder = new Border();
            _frameBorder.Background = new SolidColorBrush(Color.FromArgb(180, 24, 30, 38));
            _frameBorder.BorderBrush = new SolidColorBrush(Color.FromArgb(210, 96, 165, 250));
            _frameBorder.BorderThickness = new Thickness(1.5);
            _frameBorder.CornerRadius = new CornerRadius(3);
            _frameBorder.ClipToBounds = true;
            _frameBorder.SnapsToDevicePixels = true;
            _frameBorder.ToolTip = "드래그: 창 이동 | 테두리: 창 크기 | 휠: 이미지 확대·축소 | Ctrl+드래그: 이미지 이동";

            Grid imageCanvas = new Grid();
            imageCanvas.Background = Brushes.Transparent;

            _zoomTransform = new ScaleTransform(1.0, 1.0);
            _panTransform = new TranslateTransform(0.0, 0.0);
            TransformGroup group = new TransformGroup();
            group.Children.Add(_zoomTransform);
            group.Children.Add(_panTransform);

            _imageControl = new Image();
            _imageControl.Source = _imageSource;
            _imageControl.Width = _baseImageWidth;
            _imageControl.Height = _baseImageHeight;
            _imageControl.Stretch = Stretch.Fill;
            _imageControl.HorizontalAlignment = HorizontalAlignment.Center;
            _imageControl.VerticalAlignment = VerticalAlignment.Center;
            _imageControl.RenderTransformOrigin = new Point(0.5, 0.5);
            _imageControl.RenderTransform = group;
            RenderOptions.SetBitmapScalingMode(_imageControl, BitmapScalingMode.HighQuality);

            imageCanvas.Children.Add(_imageControl);
            _frameBorder.Child = imageCanvas;

            _frameBorder.MouseLeftButtonDown += OnFrameMouseLeftButtonDown;
            _frameBorder.MouseMove += OnFrameMouseMove;
            _frameBorder.MouseLeftButtonUp += OnFrameMouseLeftButtonUp;
            _frameBorder.PreviewMouseWheel += OnFramePreviewMouseWheel;
            _frameBorder.ContextMenu = BuildContextMenu();

            frameHost.Children.Add(_frameBorder);
            AddResizeThumbs(frameHost);
            root.Children.Add(frameHost);

            Content = root;
        }

        private Border BuildHoverToolbar()
        {
            Border bar = new Border();
            bar.Height = 30;
            bar.VerticalAlignment = VerticalAlignment.Top;
            bar.HorizontalAlignment = HorizontalAlignment.Left;
            bar.CornerRadius = new CornerRadius(6);
            bar.Background = new SolidColorBrush(Color.FromArgb(242, 34, 41, 51));
            bar.BorderBrush = new SolidColorBrush(Color.FromArgb(220, 74, 90, 110));
            bar.BorderThickness = new Thickness(1);
            bar.Padding = new Thickness(4, 2, 4, 2);

            StackPanel panel = new StackPanel();
            panel.Orientation = Orientation.Horizontal;
            panel.VerticalAlignment = VerticalAlignment.Center;

            Border dragGrip = new Border();
            dragGrip.Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));
            dragGrip.Cursor = Cursors.SizeAll;
            dragGrip.Padding = new Thickness(6, 2, 6, 2);
            dragGrip.ToolTip = "드래그하여 스티커 창 이동";
            TextBlock gripText = new TextBlock();
            gripText.Text = "⋮⋮ 이동";
            gripText.Foreground = Brushes.White;
            gripText.FontSize = 11.5;
            gripText.FontWeight = FontWeights.SemiBold;
            gripText.VerticalAlignment = VerticalAlignment.Center;
            dragGrip.Child = gripText;
            dragGrip.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.ButtonState == MouseButtonState.Pressed)
                {
                    try { DragMove(); } catch { }
                }
            };
            panel.Children.Add(dragGrip);

            panel.Children.Add(CreateSeparator());

            _zoomResetButton = CreateToolButton("100%", "줌 초기화 (100% · 위치 중앙)", delegate { ResetZoomAndPan(); });
            panel.Children.Add(_zoomResetButton);

            panel.Children.Add(CreateToolButton("창 맞춤", "현재 이미지 크기에 맞게 스티커 창 크기 조절", delegate { FitWindowToImage(); }));

            _opacityButton = CreateToolButton("100%", "스티커 투명도 전환", delegate
            {
                _opacityIndex = (_opacityIndex + 1) % OpacityLevels.Length;
                _frameBorder.Opacity = OpacityLevels[_opacityIndex];
                UpdateTransformAndLabels();
            });
            panel.Children.Add(_opacityButton);

            panel.Children.Add(CreateSeparator());

            _copyButton = CreateToolButton("복사", "캡처 이미지를 클립보드에 복사", delegate { CopyToClipboard(); });
            panel.Children.Add(_copyButton);

            Button closeBtn = CreateToolButton("×", "이 스티커 닫기", delegate { Close(); });
            closeBtn.Foreground = new SolidColorBrush(Color.FromRgb(255, 150, 150));
            panel.Children.Add(closeBtn);

            bar.Child = panel;
            return bar;
        }

        private ContextMenu BuildContextMenu()
        {
            ContextMenu menu = new ContextMenu();

            MenuItem resetItem = new MenuItem();
            resetItem.Header = "줌 초기화 (100%)";
            resetItem.Click += delegate { ResetZoomAndPan(); };
            menu.Items.Add(resetItem);

            MenuItem fitItem = new MenuItem();
            fitItem.Header = "창 크기를 이미지에 맞춤";
            fitItem.Click += delegate { FitWindowToImage(); };
            menu.Items.Add(fitItem);

            MenuItem copyItem = new MenuItem();
            copyItem.Header = "클립보드에 복사";
            copyItem.Click += delegate { CopyToClipboard(); };
            menu.Items.Add(copyItem);

            menu.Items.Add(new Separator());

            MenuItem closeItem = new MenuItem();
            closeItem.Header = "스티커 닫기";
            closeItem.Click += delegate { Close(); };
            menu.Items.Add(closeItem);

            return menu;
        }

        private void OnFrameMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if ((Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
            {
                _isPanning = true;
                _panLastPoint = e.GetPosition(_frameBorder);
                _frameBorder.Cursor = Cursors.Hand;
                _frameBorder.CaptureMouse();
                e.Handled = true;
                return;
            }

            if (e.ButtonState == MouseButtonState.Pressed)
            {
                try { DragMove(); } catch { }
            }
        }

        private void OnFrameMouseMove(object sender, MouseEventArgs e)
        {
            if (!_isPanning) return;

            Point current = e.GetPosition(_frameBorder);
            _panX += current.X - _panLastPoint.X;
            _panY += current.Y - _panLastPoint.Y;
            _panLastPoint = current;
            UpdateTransformAndLabels();
        }

        private void OnFrameMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (!_isPanning) return;
            _isPanning = false;
            _frameBorder.Cursor = Cursors.Arrow;
            if (_frameBorder.IsMouseCaptured) _frameBorder.ReleaseMouseCapture();
            ScheduleHideHoverBar();
        }

        private void OnFramePreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            e.Handled = true;
            double factor = e.Delta > 0 ? 1.1 : (1.0 / 1.1);
            double nextZoom = Math.Max(MinZoom, Math.Min(MaxZoom, _zoom * factor));
            if (Math.Abs(nextZoom - 1.0) < 0.04)
            {
                nextZoom = 1.0;
            }
            _zoom = nextZoom;
            UpdateTransformAndLabels();
        }

        private void ResetZoomAndPan()
        {
            _zoom = 1.0;
            _panX = 0.0;
            _panY = 0.0;
            UpdateTransformAndLabels();
        }

        private void FitWindowToImage()
        {
            _panX = 0.0;
            _panY = 0.0;
            double targetW = Math.Max(MinFrameWidth, _baseImageWidth * _zoom + 3.0);
            double targetH = Math.Max(MinFrameHeight, _baseImageHeight * _zoom + 3.0);
            Width = Math.Min(SystemParameters.VirtualScreenWidth, targetW);
            Height = Math.Min(SystemParameters.VirtualScreenHeight, targetH + ToolbarAreaHeight);
            UpdateTransformAndLabels();
        }

        private void CopyToClipboard()
        {
            try
            {
                Clipboard.SetImage(_imageSource);
                if (_copyButton != null)
                {
                    _copyButton.Content = "복사됨!";
                    if (_copyResetTimer == null)
                    {
                        _copyResetTimer = new DispatcherTimer();
                        _copyResetTimer.Interval = TimeSpan.FromMilliseconds(1200);
                        _copyResetTimer.Tick += delegate
                        {
                            _copyResetTimer.Stop();
                            if (_copyButton != null) _copyButton.Content = "복사";
                        };
                    }
                    _copyResetTimer.Stop();
                    _copyResetTimer.Start();
                }
            }
            catch
            {
                // Ignore clipboard lock errors
            }
        }

        private void UpdateTransformAndLabels()
        {
            _zoomTransform.ScaleX = _zoom;
            _zoomTransform.ScaleY = _zoom;
            _panTransform.X = _panX;
            _panTransform.Y = _panY;

            if (_zoomResetButton != null)
            {
                _zoomResetButton.Content = string.Format("{0}%", (int)Math.Round(_zoom * 100.0));
            }
            if (_opacityButton != null)
            {
                _opacityButton.Content = string.Format("{0}%", (int)Math.Round(OpacityLevels[_opacityIndex] * 100.0));
            }
        }

        private void AddResizeThumbs(Grid host)
        {
            AddThumb(host, HorizontalAlignment.Left, VerticalAlignment.Stretch, ResizeGrip, double.NaN, Cursors.SizeWE, true, false, false, false);
            AddThumb(host, HorizontalAlignment.Right, VerticalAlignment.Stretch, ResizeGrip, double.NaN, Cursors.SizeWE, false, true, false, false);
            AddThumb(host, HorizontalAlignment.Stretch, VerticalAlignment.Top, double.NaN, ResizeGrip, Cursors.SizeNS, false, false, true, false);
            AddThumb(host, HorizontalAlignment.Stretch, VerticalAlignment.Bottom, double.NaN, ResizeGrip, Cursors.SizeNS, false, false, false, true);

            AddThumb(host, HorizontalAlignment.Left, VerticalAlignment.Top, ResizeGrip + 3, ResizeGrip + 3, Cursors.SizeNWSE, true, false, true, false);
            AddThumb(host, HorizontalAlignment.Right, VerticalAlignment.Top, ResizeGrip + 3, ResizeGrip + 3, Cursors.SizeNESW, false, true, true, false);
            AddThumb(host, HorizontalAlignment.Left, VerticalAlignment.Bottom, ResizeGrip + 3, ResizeGrip + 3, Cursors.SizeNESW, true, false, false, true);
            AddThumb(host, HorizontalAlignment.Right, VerticalAlignment.Bottom, ResizeGrip + 3, ResizeGrip + 3, Cursors.SizeNWSE, false, true, false, true);
        }

        private void AddThumb(
            Grid host,
            HorizontalAlignment hAlign,
            VerticalAlignment vAlign,
            double width,
            double height,
            Cursor cursor,
            bool resizeLeft,
            bool resizeRight,
            bool resizeTop,
            bool resizeBottom)
        {
            Thumb thumb = new Thumb();
            thumb.HorizontalAlignment = hAlign;
            thumb.VerticalAlignment = vAlign;
            if (!double.IsNaN(width)) thumb.Width = width;
            if (!double.IsNaN(height)) thumb.Height = height;
            thumb.Cursor = cursor;
            thumb.Opacity = 0.01;
            thumb.Background = Brushes.Black;

            thumb.DragStarted += delegate
            {
                _isResizing = true;
                ShowHoverBar();
            };

            thumb.DragCompleted += delegate
            {
                _isResizing = false;
                ScheduleHideHoverBar();
            };

            thumb.DragDelta += delegate(object s, DragDeltaEventArgs e)
            {
                if (resizeRight)
                {
                    Width = Math.Max(MinFrameWidth, Width + e.HorizontalChange);
                }
                if (resizeLeft)
                {
                    double nextW = Width - e.HorizontalChange;
                    if (nextW >= MinFrameWidth)
                    {
                        Left += e.HorizontalChange;
                        Width = nextW;
                    }
                }
                if (resizeBottom)
                {
                    double minTotalH = MinFrameHeight + ToolbarAreaHeight;
                    Height = Math.Max(minTotalH, Height + e.VerticalChange);
                }
                if (resizeTop)
                {
                    double minTotalH = MinFrameHeight + ToolbarAreaHeight;
                    double nextH = Height - e.VerticalChange;
                    if (nextH >= minTotalH)
                    {
                        Top += e.VerticalChange;
                        Height = nextH;
                    }
                }
            };

            host.Children.Add(thumb);
        }

        private static Button CreateToolButton(string text, string tooltip, Action onClick)
        {
            Button btn = new Button();
            btn.Content = text;
            btn.ToolTip = tooltip;
            btn.Foreground = Brushes.White;
            btn.Background = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255));
            btn.BorderThickness = new Thickness(0);
            btn.Padding = new Thickness(6, 2, 6, 2);
            btn.Margin = new Thickness(1.5, 0, 1.5, 0);
            btn.FontSize = 11.5;
            btn.FontFamily = new FontFamily("Malgun Gothic");
            btn.Cursor = Cursors.Hand;
            btn.Focusable = false;
            btn.Click += delegate { if (onClick != null) onClick(); };
            return btn;
        }

        private static Border CreateSeparator()
        {
            Border sep = new Border();
            sep.Width = 1;
            sep.Height = 16;
            sep.Margin = new Thickness(4, 0, 4, 0);
            sep.Background = new SolidColorBrush(Color.FromArgb(80, 255, 255, 255));
            return sep;
        }

        private void ShowHoverBar()
        {
            _hoverHideTimer.Stop();
            SetToolbarVisible(true);
        }

        private void ScheduleHideHoverBar()
        {
            _hoverHideTimer.Stop();
            _hoverHideTimer.Start();
        }

        private void SetToolbarVisible(bool visible)
        {
            if (_toolbarBorder == null) return;
            _toolbarBorder.Opacity = visible ? 1.0 : 0.0;
            _toolbarBorder.IsHitTestVisible = visible;
        }
    }
}
