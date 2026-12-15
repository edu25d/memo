using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Color = System.Windows.Media.Color;
using Brushes = System.Windows.Media.Brushes;
using FontFamily = System.Windows.Media.FontFamily;
using Image = System.Windows.Controls.Image;
using Point = System.Windows.Point;
using Rectangle = System.Drawing.Rectangle;

namespace KNote
{
    /// <summary>
    /// Full-virtual-screen frozen overlay for drag-selecting a region to pin as a sticker.
    /// </summary>
    internal sealed class ScreenCaptureOverlay : Window
    {
        private readonly Action<BitmapSource, double, double, double, double> _onCaptured;
        private readonly Bitmap _screenBitmap;
        private readonly int _physLeft;
        private readonly int _physTop;
        private readonly int _physWidth;
        private readonly int _physHeight;

        private Canvas _canvas;
        private Path _dimMask;
        private Border _selectionBorder;
        private Border _sizeBadge;
        private TextBlock _sizeText;

        private bool _isDragging;
        private Point _startPoint;
        private Rect _currentRect;
        private bool _completed;

        public ScreenCaptureOverlay(Action<BitmapSource, double, double, double, double> onCaptured)
        {
            _onCaptured = onCaptured;

            _physLeft = System.Windows.Forms.SystemInformation.VirtualScreen.Left;
            _physTop = System.Windows.Forms.SystemInformation.VirtualScreen.Top;
            _physWidth = System.Windows.Forms.SystemInformation.VirtualScreen.Width;
            _physHeight = System.Windows.Forms.SystemInformation.VirtualScreen.Height;

            _screenBitmap = CaptureVirtualScreen(_physLeft, _physTop, _physWidth, _physHeight);

            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            Cursor = Cursors.Cross;

            Left = SystemParameters.VirtualScreenLeft;
            Top = SystemParameters.VirtualScreenTop;
            Width = SystemParameters.VirtualScreenWidth;
            Height = SystemParameters.VirtualScreenHeight;

            BuildVisualTree();

            KeyDown += OnOverlayKeyDown;
            MouseLeftButtonDown += OnOverlayMouseLeftButtonDown;
            MouseMove += OnOverlayMouseMove;
            MouseLeftButtonUp += OnOverlayMouseLeftButtonUp;
            MouseRightButtonDown += delegate { CancelAndClose(); };
            Closed += delegate
            {
                if (_screenBitmap != null)
                {
                    _screenBitmap.Dispose();
                }
            };
        }

        private static Bitmap CaptureVirtualScreen(int left, int top, int width, int height)
        {
            Bitmap bmp = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.CopyFromScreen(left, top, 0, 0, new System.Drawing.Size(width, height), CopyPixelOperation.SourceCopy);
            }
            return bmp;
        }

        private void BuildVisualTree()
        {
            _canvas = new Canvas();
            _canvas.Width = Width;
            _canvas.Height = Height;

            BitmapSource frozenSource = ToBitmapSource(_screenBitmap);
            Image bgImage = new Image();
            bgImage.Source = frozenSource;
            bgImage.Width = Width;
            bgImage.Height = Height;
            bgImage.Stretch = Stretch.Fill;
            _canvas.Children.Add(bgImage);

            _dimMask = new Path();
            _dimMask.Fill = new SolidColorBrush(Color.FromArgb(115, 10, 14, 20));
            _dimMask.IsHitTestVisible = false;
            UpdateMaskGeometry(Rect.Empty);
            _canvas.Children.Add(_dimMask);

            _selectionBorder = new Border();
            _selectionBorder.BorderBrush = new SolidColorBrush(Color.FromRgb(96, 165, 250));
            _selectionBorder.BorderThickness = new Thickness(1.5);
            _selectionBorder.Visibility = Visibility.Collapsed;
            _selectionBorder.IsHitTestVisible = false;
            _canvas.Children.Add(_selectionBorder);

            _sizeBadge = new Border();
            _sizeBadge.Background = new SolidColorBrush(Color.FromArgb(225, 24, 30, 38));
            _sizeBadge.BorderBrush = new SolidColorBrush(Color.FromArgb(180, 96, 165, 250));
            _sizeBadge.BorderThickness = new Thickness(1);
            _sizeBadge.CornerRadius = new CornerRadius(4);
            _sizeBadge.Padding = new Thickness(6, 2, 6, 2);
            _sizeBadge.Visibility = Visibility.Collapsed;
            _sizeBadge.IsHitTestVisible = false;

            _sizeText = new TextBlock();
            _sizeText.Foreground = Brushes.White;
            _sizeText.FontFamily = new FontFamily("Malgun Gothic");
            _sizeText.FontSize = 11;
            _sizeBadge.Child = _sizeText;
            _canvas.Children.Add(_sizeBadge);

            Content = _canvas;
        }

        private void UpdateMaskGeometry(Rect hole)
        {
            RectangleGeometry full = new RectangleGeometry(new Rect(0, 0, Width, Height));
            if (hole.IsEmpty || hole.Width <= 0 || hole.Height <= 0)
            {
                _dimMask.Data = full;
                return;
            }
            RectangleGeometry cutout = new RectangleGeometry(hole);
            _dimMask.Data = new CombinedGeometry(GeometryCombineMode.Exclude, full, cutout);
        }

        private void OnOverlayKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                CancelAndClose();
            }
        }

        private void OnOverlayMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            _isDragging = true;
            _startPoint = e.GetPosition(_canvas);
            _currentRect = new Rect(_startPoint, _startPoint);
            CaptureMouse();
            UpdateSelectionVisual();
        }

        private void OnOverlayMouseMove(object sender, MouseEventArgs e)
        {
            if (!_isDragging) return;

            Point pt = e.GetPosition(_canvas);
            double x = Math.Max(0, Math.Min(_startPoint.X, pt.X));
            double y = Math.Max(0, Math.Min(_startPoint.Y, pt.Y));
            double right = Math.Min(Width, Math.Max(_startPoint.X, pt.X));
            double bottom = Math.Min(Height, Math.Max(_startPoint.Y, pt.Y));

            _currentRect = new Rect(x, y, Math.Max(0, right - x), Math.Max(0, bottom - y));
            UpdateSelectionVisual();
        }

        private void OnOverlayMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (!_isDragging) return;
            _isDragging = false;
            if (IsMouseCaptured) ReleaseMouseCapture();

            if (_currentRect.Width < 8 || _currentRect.Height < 8)
            {
                CancelAndClose();
                return;
            }

            CompleteCapture(_currentRect);
        }

        private void UpdateSelectionVisual()
        {
            UpdateMaskGeometry(_currentRect);

            if (_currentRect.Width < 1 || _currentRect.Height < 1)
            {
                _selectionBorder.Visibility = Visibility.Collapsed;
                _sizeBadge.Visibility = Visibility.Collapsed;
                return;
            }

            Canvas.SetLeft(_selectionBorder, _currentRect.X);
            Canvas.SetTop(_selectionBorder, _currentRect.Y);
            _selectionBorder.Width = _currentRect.Width;
            _selectionBorder.Height = _currentRect.Height;
            _selectionBorder.Visibility = Visibility.Visible;

            double scaleX;
            double scaleY;
            GetDpiScale(out scaleX, out scaleY);
            int pxW = Math.Max(1, (int)Math.Round(_currentRect.Width * scaleX));
            int pxH = Math.Max(1, (int)Math.Round(_currentRect.Height * scaleY));
            _sizeText.Text = string.Format("{0} × {1}  (ESC 취소)", pxW, pxH);

            _sizeBadge.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
            double badgeW = _sizeBadge.DesiredSize.Width;
            double badgeH = _sizeBadge.DesiredSize.Height;

            double badgeLeft = _currentRect.X;
            if (badgeLeft + badgeW > Width - 8)
            {
                badgeLeft = Math.Max(8, Width - badgeW - 8);
            }

            double badgeTop = _currentRect.Y - badgeH - 6;
            if (badgeTop < 8)
            {
                badgeTop = Math.Min(Height - badgeH - 8, _currentRect.Bottom + 6);
            }

            Canvas.SetLeft(_sizeBadge, badgeLeft);
            Canvas.SetTop(_sizeBadge, badgeTop);
            _sizeBadge.Visibility = Visibility.Visible;
        }

        private void CompleteCapture(Rect dipRect)
        {
            if (_completed) return;
            _completed = true;

            double scaleX;
            double scaleY;
            GetDpiScale(out scaleX, out scaleY);

            int cropX = Math.Max(0, (int)Math.Round(dipRect.X * scaleX));
            int cropY = Math.Max(0, (int)Math.Round(dipRect.Y * scaleY));
            int cropW = Math.Max(1, Math.Min(_physWidth - cropX, (int)Math.Round(dipRect.Width * scaleX)));
            int cropH = Math.Max(1, Math.Min(_physHeight - cropY, (int)Math.Round(dipRect.Height * scaleY)));

            BitmapSource croppedSource = null;
            using (Bitmap cropped = _screenBitmap.Clone(new Rectangle(cropX, cropY, cropW, cropH), _screenBitmap.PixelFormat))
            {
                croppedSource = ToBitmapSource(cropped);
            }

            double screenDipLeft = Left + dipRect.X;
            double screenDipTop = Top + dipRect.Y;
            double screenDipWidth = dipRect.Width;
            double screenDipHeight = dipRect.Height;

            Close();

            if (_onCaptured != null && croppedSource != null)
            {
                _onCaptured(croppedSource, screenDipLeft, screenDipTop, screenDipWidth, screenDipHeight);
            }
        }

        private void CancelAndClose()
        {
            if (_completed) return;
            _completed = true;
            if (IsMouseCaptured) ReleaseMouseCapture();
            Close();
        }

        private void GetDpiScale(out double scaleX, out double scaleY)
        {
            PresentationSource src = PresentationSource.FromVisual(this);
            if (src != null && src.CompositionTarget != null)
            {
                Matrix m = src.CompositionTarget.TransformToDevice;
                scaleX = m.M11;
                scaleY = m.M22;
                return;
            }
            scaleX = _physWidth / Math.Max(1.0, Width);
            scaleY = _physHeight / Math.Max(1.0, Height);
        }

        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr hObject);

        private static BitmapSource ToBitmapSource(Bitmap bitmap)
        {
            IntPtr hBitmap = bitmap.GetHbitmap();
            try
            {
                BitmapSource source = Imaging.CreateBitmapSourceFromHBitmap(
                    hBitmap,
                    IntPtr.Zero,
                    Int32Rect.Empty,
                    BitmapSizeOptions.FromEmptyOptions());
                source.Freeze();
                return source;
            }
            finally
            {
                DeleteObject(hBitmap);
            }
        }
    }
}
