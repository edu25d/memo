using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace LyricOverlay
{
    /// <summary>
    /// Borderless, transparent, always-on-top editable lyric overlay ("post-it" style).
    /// Shows a clean box at rest and reveals a compact formatting/move bar on hover.
    /// </summary>
    internal sealed class LyricMemoWindow : Window
    {
        private const double ToolbarAreaHeight = 36.0;
        private const double MinBoxWidth = 140.0;
        private const double MinBoxHeight = 38.0;

        private struct ColorTheme
        {
            public string Name;
            public Color Bg;
            public Color BorderRest;
            public Color BorderHover;
            public Color Text;
        }

        private static readonly ColorTheme[] Themes = new ColorTheme[]
        {
            new ColorTheme
            {
                Name = "연하늘",
                Bg = Color.FromRgb(245, 250, 255),
                BorderRest = Color.FromArgb(190, 168, 208, 240),
                BorderHover = Color.FromRgb(64, 140, 224),
                Text = Color.FromRgb(17, 17, 17)
            },
            new ColorTheme
            {
                Name = "흰색",
                Bg = Color.FromRgb(255, 255, 255),
                BorderRest = Color.FromArgb(180, 205, 213, 222),
                BorderHover = Color.FromRgb(64, 140, 224),
                Text = Color.FromRgb(17, 17, 17)
            },
            new ColorTheme
            {
                Name = "연노랑",
                Bg = Color.FromRgb(255, 252, 235),
                BorderRest = Color.FromArgb(190, 226, 208, 138),
                BorderHover = Color.FromRgb(204, 152, 32),
                Text = Color.FromRgb(25, 25, 25)
            },
            new ColorTheme
            {
                Name = "어두운 배경",
                Bg = Color.FromRgb(30, 32, 36),
                BorderRest = Color.FromArgb(200, 95, 102, 114),
                BorderHover = Color.FromRgb(108, 178, 255),
                Text = Color.FromRgb(250, 250, 250)
            }
        };

        private static readonly byte[] OpacityAlphas = new byte[] { 252, 232, 198 };
        private static readonly string[] OpacityLabels = new string[] { "100%", "90%", "78%" };

        private readonly OverlayManager _manager;
        private readonly DispatcherTimer _hoverLeaveTimer;

        private Border _toolbarBorder;
        private Border _boxBorder;
        private TextBox _textBox;
        private TextBlock _placeholder;
        private TextBlock _fontSizeLabel;
        private Button _alignButton;
        private MenuItem _alignLeftItem;
        private MenuItem _alignCenterItem;
        private MenuItem _alignRightItem;
        private Button _themeButton;
        private Button _opacityButton;
        private ScaleTransform _textScale;

        private int _themeIndex = 0;
        private int _opacityIndex = 0;
        private double _fontSize = 26.0;
        private double _textScaleX = 1.0;
        private HorizontalAlignment _textAlign = HorizontalAlignment.Center;
        private bool _isResizing;

        public IntPtr Handle { get; private set; }

        public double BoxHeight
        {
            get { return Math.Max(MinBoxHeight, Height - ToolbarAreaHeight); }
        }

        public LyricMemoWindow(OverlayManager manager, LyricMemoStyle initialStyle)
        {
            _manager = manager;

            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.NoResize;

            double boxW = 680.0;
            double boxH = 62.0;

            if (initialStyle != null)
            {
                boxW = Math.Max(MinBoxWidth, initialStyle.BoxWidth);
                boxH = Math.Max(MinBoxHeight, initialStyle.BoxHeight);
                _fontSize = initialStyle.FontSize;
                _textScaleX = initialStyle.TextScaleX;
                _textAlign = initialStyle.TextAlignment;
                _themeIndex = initialStyle.ThemeIndex % Themes.Length;
                _opacityIndex = initialStyle.OpacityIndex % OpacityAlphas.Length;
            }

            Width = boxW;
            Height = boxH + ToolbarAreaHeight;

            _hoverLeaveTimer = new DispatcherTimer();
            _hoverLeaveTimer.Interval = TimeSpan.FromMilliseconds(220);
            _hoverLeaveTimer.Tick += OnHoverLeaveTimerTick;

            BuildVisualTree();
            ApplyVisualStyle();
            SetHoverBarVisible(false);

            SourceInitialized += OnSourceInitialized;
            MouseEnter += delegate { ShowHoverBar(); };
            MouseLeave += delegate { ScheduleHideHoverBar(); };
        }

        private void OnSourceInitialized(object sender, EventArgs e)
        {
            HwndSource source = PresentationSource.FromVisual(this) as HwndSource;
            if (source != null)
            {
                Handle = source.Handle;
                NativeMethods.HideFromAltTab(Handle);
            }
        }

        public void FocusInput()
        {
            Activate();
            _textBox.Focus();
        }

        public LyricMemoStyle CaptureStyle()
        {
            LyricMemoStyle style = new LyricMemoStyle();
            style.BoxWidth = Width;
            style.BoxHeight = BoxHeight;
            style.FontSize = _fontSize;
            style.TextScaleX = _textScaleX;
            style.TextAlignment = _textAlign;
            style.ThemeIndex = _themeIndex;
            style.OpacityIndex = _opacityIndex;
            return style;
        }

        private void BuildVisualTree()
        {
            Grid root = new Grid();
            root.Background = Brushes.Transparent;

            RowDefinition toolbarRow = new RowDefinition();
            toolbarRow.Height = new GridLength(ToolbarAreaHeight);
            RowDefinition boxRow = new RowDefinition();
            boxRow.Height = new GridLength(1.0, GridUnitType.Star);
            root.RowDefinitions.Add(toolbarRow);
            root.RowDefinitions.Add(boxRow);

            // Row 0: Floating hover toolbar
            _toolbarBorder = BuildHoverToolbar();
            Grid.SetRow(_toolbarBorder, 0);
            root.Children.Add(_toolbarBorder);

            // Row 1: Lyric box + resize thumbs
            Grid boxHost = new Grid();
            Grid.SetRow(boxHost, 1);

            _boxBorder = new Border();
            _boxBorder.CornerRadius = new CornerRadius(4);
            _boxBorder.BorderThickness = new Thickness(1.5);
            _boxBorder.SnapsToDevicePixels = true;

            Grid innerGrid = new Grid();
            innerGrid.Margin = new Thickness(8, 2, 8, 2);

            _textScale = new ScaleTransform(_textScaleX, 1.0);

            _placeholder = new TextBlock();
            _placeholder.Text = "여기에 개사한 가사를 입력하세요 (Alt+드래그 이동)";
            _placeholder.FontFamily = new FontFamily("Malgun Gothic");
            _placeholder.FontSize = 16;
            _placeholder.VerticalAlignment = VerticalAlignment.Center;
            _placeholder.HorizontalAlignment = _textAlign;
            _placeholder.TextAlignment = ToTextAlignment(_textAlign);
            _placeholder.Foreground = new SolidColorBrush(Color.FromArgb(140, 110, 125, 140));
            _placeholder.IsHitTestVisible = false;
            innerGrid.Children.Add(_placeholder);

            _textBox = new TextBox();
            _textBox.Background = Brushes.Transparent;
            _textBox.BorderThickness = new Thickness(0);
            _textBox.FontFamily = new FontFamily("Malgun Gothic");
            _textBox.FontWeight = FontWeights.Bold;
            _textBox.AcceptsReturn = true;
            _textBox.TextWrapping = TextWrapping.Wrap;
            _textBox.VerticalAlignment = VerticalAlignment.Stretch;
            _textBox.VerticalContentAlignment = VerticalAlignment.Center;
            _textBox.HorizontalContentAlignment = _textAlign;
            _textBox.TextAlignment = ToTextAlignment(_textAlign);
            _textBox.Padding = new Thickness(2, 0, 2, 0);
            _textBox.LayoutTransform = _textScale;
            _textBox.TextChanged += delegate
            {
                _placeholder.Visibility = string.IsNullOrEmpty(_textBox.Text)
                    ? Visibility.Visible
                    : Visibility.Collapsed;
            };
            _textBox.PreviewMouseLeftButtonDown += OnBoxPreviewMouseLeftButtonDown;
            _textBox.PreviewMouseWheel += OnBoxPreviewMouseWheel;
            _textBox.ContextMenu = BuildBoxContextMenu();

            innerGrid.Children.Add(_textBox);
            _boxBorder.Child = innerGrid;
            boxHost.Children.Add(_boxBorder);

            AddResizeThumbs(boxHost);
            root.Children.Add(boxHost);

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

            // Drag handle
            Border dragGrip = new Border();
            dragGrip.Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));
            dragGrip.Cursor = Cursors.SizeAll;
            dragGrip.Padding = new Thickness(6, 2, 6, 2);
            dragGrip.ToolTip = "드래그하여 창 이동 (박스 위 Alt+드래그도 가능)";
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

            // Font size controls
            panel.Children.Add(CreateToolButton("가-", "글자 작게 (Ctrl+휠 아래)", delegate { AdjustFontSize(-2); }));
            _fontSizeLabel = new TextBlock();
            _fontSizeLabel.Foreground = new SolidColorBrush(Color.FromRgb(200, 215, 230));
            _fontSizeLabel.FontSize = 11;
            _fontSizeLabel.VerticalAlignment = VerticalAlignment.Center;
            _fontSizeLabel.Margin = new Thickness(2, 0, 2, 0);
            panel.Children.Add(_fontSizeLabel);
            panel.Children.Add(CreateToolButton("가+", "글자 크게 (Ctrl+휠 위)", delegate { AdjustFontSize(2); }));

            panel.Children.Add(CreateSeparator());

            // Horizontal width / syllable spacing scale
            panel.Children.Add(CreateToolButton("↔-", "글자 폭 좁게 (음표 맞춤)", delegate { AdjustTextScaleX(-0.06); }));
            panel.Children.Add(CreateToolButton("↔+", "글자 폭 넓게 (음표 맞춤)", delegate { AdjustTextScaleX(0.06); }));

            panel.Children.Add(CreateSeparator());

            // Alignment cycle: 왼쪽 -> 가운데 -> 오른쪽 -> 왼쪽 ...
            _alignButton = CreateToolButton("가운데", "글자 정렬 전환: 왼쪽 / 가운데 / 오른쪽 (우클릭 메뉴에서도 선택 가능)", delegate
            {
                CycleAlignment();
            });
            panel.Children.Add(_alignButton);

            // Theme color cycle
            _themeButton = CreateToolButton("연하늘", "배경/글자 색상 전환", delegate
            {
                _themeIndex = (_themeIndex + 1) % Themes.Length;
                ApplyVisualStyle();
            });
            panel.Children.Add(_themeButton);

            // Opacity cycle
            _opacityButton = CreateToolButton("100%", "배경 불투명도 전환", delegate
            {
                _opacityIndex = (_opacityIndex + 1) % OpacityAlphas.Length;
                ApplyVisualStyle();
            });
            panel.Children.Add(_opacityButton);

            panel.Children.Add(CreateSeparator());

            // Duplicate below
            panel.Children.Add(CreateToolButton("+", "같은 스타일로 아래에 새 가사 창 추가", delegate
            {
                _manager.DuplicateBelow(this);
            }));

            // Close window
            Button closeBtn = CreateToolButton("×", "이 가사 창 닫기", delegate { Close(); });
            closeBtn.Foreground = new SolidColorBrush(Color.FromRgb(255, 150, 150));
            panel.Children.Add(closeBtn);

            bar.Child = panel;
            return bar;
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
            sep.Height = 14;
            sep.Margin = new Thickness(4, 0, 4, 0);
            sep.Background = new SolidColorBrush(Color.FromArgb(90, 255, 255, 255));
            return sep;
        }

        private ContextMenu BuildBoxContextMenu()
        {
            ContextMenu menu = new ContextMenu();

            MenuItem dupItem = new MenuItem();
            dupItem.Header = "아래에 같은 창 추가 (+)";
            dupItem.Click += delegate { _manager.DuplicateBelow(this); };
            menu.Items.Add(dupItem);

            MenuItem newItem = new MenuItem();
            newItem.Header = "새 가사 창 추가 (Ctrl+Shift+M)";
            newItem.Click += delegate { _manager.CreateMemo(null, null, null); };
            menu.Items.Add(newItem);

            menu.Items.Add(new Separator());

            MenuItem alignMenu = new MenuItem();
            alignMenu.Header = "글자 정렬";
            _alignLeftItem = CreateAlignmentMenuItem("왼쪽 정렬", HorizontalAlignment.Left);
            _alignCenterItem = CreateAlignmentMenuItem("가운데 정렬", HorizontalAlignment.Center);
            _alignRightItem = CreateAlignmentMenuItem("오른쪽 정렬", HorizontalAlignment.Right);
            alignMenu.Items.Add(_alignLeftItem);
            alignMenu.Items.Add(_alignCenterItem);
            alignMenu.Items.Add(_alignRightItem);
            menu.Items.Add(alignMenu);

            MenuItem resetScaleItem = new MenuItem();
            resetScaleItem.Header = "글자 폭 기본(100%)으로 되돌리기";
            resetScaleItem.Click += delegate
            {
                _textScaleX = 1.0;
                ApplyVisualStyle();
            };
            menu.Items.Add(resetScaleItem);

            MenuItem clearItem = new MenuItem();
            clearItem.Header = "가사 내용 비우기";
            clearItem.Click += delegate { _textBox.Clear(); };
            menu.Items.Add(clearItem);

            menu.Items.Add(new Separator());

            MenuItem closeItem = new MenuItem();
            closeItem.Header = "이 창 닫기";
            closeItem.Click += delegate { Close(); };
            menu.Items.Add(closeItem);

            return menu;
        }

        private void AddResizeThumbs(Grid host)
        {
            // Edges
            AddThumb(host, HorizontalAlignment.Left, VerticalAlignment.Stretch, 6, double.NaN, Cursors.SizeWE, true, false, false, false);
            AddThumb(host, HorizontalAlignment.Right, VerticalAlignment.Stretch, 6, double.NaN, Cursors.SizeWE, false, true, false, false);
            AddThumb(host, HorizontalAlignment.Stretch, VerticalAlignment.Top, double.NaN, 6, Cursors.SizeNS, false, false, true, false);
            AddThumb(host, HorizontalAlignment.Stretch, VerticalAlignment.Bottom, double.NaN, 6, Cursors.SizeNS, false, false, false, true);

            // Corners
            AddThumb(host, HorizontalAlignment.Left, VerticalAlignment.Top, 10, 10, Cursors.SizeNWSE, true, false, true, false);
            AddThumb(host, HorizontalAlignment.Right, VerticalAlignment.Top, 10, 10, Cursors.SizeNESW, false, true, true, false);
            AddThumb(host, HorizontalAlignment.Left, VerticalAlignment.Bottom, 10, 10, Cursors.SizeNESW, true, false, false, true);
            AddThumb(host, HorizontalAlignment.Right, VerticalAlignment.Bottom, 10, 10, Cursors.SizeNWSE, false, true, false, true);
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
                    Width = Math.Max(MinBoxWidth, Width + e.HorizontalChange);
                }
                if (resizeLeft)
                {
                    double nextW = Width - e.HorizontalChange;
                    if (nextW >= MinBoxWidth)
                    {
                        Left += e.HorizontalChange;
                        Width = nextW;
                    }
                }
                if (resizeBottom)
                {
                    double minTotalH = MinBoxHeight + ToolbarAreaHeight;
                    Height = Math.Max(minTotalH, Height + e.VerticalChange);
                }
                if (resizeTop)
                {
                    double minTotalH = MinBoxHeight + ToolbarAreaHeight;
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

        private void OnBoxPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if ((Keyboard.Modifiers & ModifierKeys.Alt) == ModifierKeys.Alt)
            {
                e.Handled = true;
                try { DragMove(); } catch { }
            }
        }

        private void OnBoxPreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if ((Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
            {
                e.Handled = true;
                AdjustFontSize(e.Delta > 0 ? 2 : -2);
            }
        }

        private MenuItem CreateAlignmentMenuItem(string header, HorizontalAlignment alignment)
        {
            MenuItem item = new MenuItem();
            item.Header = header;
            item.IsCheckable = true;
            item.Click += delegate { SetAlignment(alignment); };
            return item;
        }

        private void CycleAlignment()
        {
            if (_textAlign == HorizontalAlignment.Left)
            {
                SetAlignment(HorizontalAlignment.Center);
            }
            else if (_textAlign == HorizontalAlignment.Center)
            {
                SetAlignment(HorizontalAlignment.Right);
            }
            else
            {
                SetAlignment(HorizontalAlignment.Left);
            }
        }

        private void SetAlignment(HorizontalAlignment alignment)
        {
            _textAlign = alignment;
            ApplyVisualStyle();
        }

        private static TextAlignment ToTextAlignment(HorizontalAlignment alignment)
        {
            if (alignment == HorizontalAlignment.Left)
            {
                return TextAlignment.Left;
            }
            if (alignment == HorizontalAlignment.Right)
            {
                return TextAlignment.Right;
            }
            return TextAlignment.Center;
        }

        private static string AlignmentLabel(HorizontalAlignment alignment)
        {
            if (alignment == HorizontalAlignment.Left)
            {
                return "왼쪽";
            }
            if (alignment == HorizontalAlignment.Right)
            {
                return "오른쪽";
            }
            return "가운데";
        }

        private void AdjustFontSize(double delta)
        {
            _fontSize = Math.Max(12.0, Math.Min(72.0, _fontSize + delta));
            ApplyVisualStyle();
        }

        private void AdjustTextScaleX(double delta)
        {
            _textScaleX = Math.Max(0.65, Math.Min(1.65, _textScaleX + delta));
            ApplyVisualStyle();
        }

        private void ApplyVisualStyle()
        {
            ColorTheme theme = Themes[_themeIndex];
            byte alpha = OpacityAlphas[_opacityIndex];

            Color bgWithAlpha = Color.FromArgb(alpha, theme.Bg.R, theme.Bg.G, theme.Bg.B);
            _boxBorder.Background = new SolidColorBrush(bgWithAlpha);
            _textBox.Foreground = new SolidColorBrush(theme.Text);
            _textBox.CaretBrush = new SolidColorBrush(theme.Text);
            _textBox.FontSize = _fontSize;
            _textBox.HorizontalContentAlignment = _textAlign;
            _textBox.TextAlignment = ToTextAlignment(_textAlign);
            if (_placeholder != null)
            {
                _placeholder.HorizontalAlignment = _textAlign;
                _placeholder.TextAlignment = ToTextAlignment(_textAlign);
            }
            _textScale.ScaleX = _textScaleX;

            if (_toolbarBorder != null && _toolbarBorder.IsHitTestVisible)
            {
                _boxBorder.BorderBrush = new SolidColorBrush(theme.BorderHover);
            }
            else
            {
                _boxBorder.BorderBrush = new SolidColorBrush(theme.BorderRest);
            }

            if (_fontSizeLabel != null)
            {
                _fontSizeLabel.Text = string.Format("{0:0}", _fontSize);
            }
            if (_alignButton != null)
            {
                _alignButton.Content = AlignmentLabel(_textAlign);
            }
            if (_alignLeftItem != null)
            {
                _alignLeftItem.IsChecked = (_textAlign == HorizontalAlignment.Left);
            }
            if (_alignCenterItem != null)
            {
                _alignCenterItem.IsChecked = (_textAlign == HorizontalAlignment.Center);
            }
            if (_alignRightItem != null)
            {
                _alignRightItem.IsChecked = (_textAlign == HorizontalAlignment.Right);
            }
            if (_themeButton != null)
            {
                _themeButton.Content = theme.Name;
            }
            if (_opacityButton != null)
            {
                _opacityButton.Content = OpacityLabels[_opacityIndex];
            }
        }

        private void ShowHoverBar()
        {
            _hoverLeaveTimer.Stop();
            SetHoverBarVisible(true);
        }

        private void ScheduleHideHoverBar()
        {
            _hoverLeaveTimer.Stop();
            _hoverLeaveTimer.Start();
        }

        private void OnHoverLeaveTimerTick(object sender, EventArgs e)
        {
            _hoverLeaveTimer.Stop();
            if (!_isResizing && !IsMouseOver && (_textBox.ContextMenu == null || !_textBox.ContextMenu.IsOpen))
            {
                SetHoverBarVisible(false);
            }
        }

        private void SetHoverBarVisible(bool visible)
        {
            ColorTheme theme = Themes[_themeIndex];
            if (visible)
            {
                _toolbarBorder.Opacity = 1.0;
                _toolbarBorder.IsHitTestVisible = true;
                _boxBorder.BorderBrush = new SolidColorBrush(theme.BorderHover);
            }
            else
            {
                _toolbarBorder.Opacity = 0.0;
                _toolbarBorder.IsHitTestVisible = false;
                _boxBorder.BorderBrush = new SolidColorBrush(theme.BorderRest);
            }
        }
    }
}
