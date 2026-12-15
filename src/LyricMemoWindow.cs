using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace KNote
{
    /// <summary>
    /// Borderless, transparent, always-on-top editable lyric overlay ("post-it" style).
    /// Shows a clean box at rest and reveals a compact formatting/move bar on hover.
    /// </summary>
    internal sealed class LyricMemoWindow : Window
    {
        private const double ToolbarAreaHeight = 0.0;
        private const double MinBoxWidth = 140.0;
        private const double MinBoxHeight = 38.0;

        private struct ColorTheme
        {
            public string Name;
            public Color Bg;
            public Color Swatch;
            public Color BorderRest;
            public Color BorderHover;
            public Color Text;
        }

        private static readonly ColorTheme[] Themes = new ColorTheme[]
        {
            new ColorTheme
            {
                Name = "연하늘",
                Bg = Color.FromRgb(239, 247, 255),
                Swatch = Color.FromRgb(125, 188, 245),
                BorderRest = Color.FromArgb(200, 158, 200, 238),
                BorderHover = Color.FromRgb(64, 140, 224),
                Text = Color.FromRgb(17, 24, 39)
            },
            new ColorTheme
            {
                Name = "순백",
                Bg = Color.FromRgb(255, 255, 255),
                Swatch = Color.FromRgb(255, 255, 255),
                BorderRest = Color.FromArgb(200, 203, 213, 225),
                BorderHover = Color.FromRgb(64, 140, 224),
                Text = Color.FromRgb(17, 24, 39)
            },
            new ColorTheme
            {
                Name = "버터 옐로우",
                Bg = Color.FromRgb(255, 251, 230),
                Swatch = Color.FromRgb(245, 212, 95),
                BorderRest = Color.FromArgb(210, 229, 207, 123),
                BorderHover = Color.FromRgb(204, 152, 32),
                Text = Color.FromRgb(31, 41, 55)
            },
            new ColorTheme
            {
                Name = "민트 그린",
                Bg = Color.FromRgb(238, 250, 244),
                Swatch = Color.FromRgb(118, 214, 168),
                BorderRest = Color.FromArgb(200, 154, 215, 186),
                BorderHover = Color.FromRgb(47, 158, 104),
                Text = Color.FromRgb(18, 38, 28)
            },
            new ColorTheme
            {
                Name = "차콜 다크",
                Bg = Color.FromRgb(30, 34, 41),
                Swatch = Color.FromRgb(46, 52, 64),
                BorderRest = Color.FromArgb(210, 90, 99, 114),
                BorderHover = Color.FromRgb(108, 178, 255),
                Text = Color.FromRgb(248, 250, 252)
            }
        };

        private static readonly byte[] OpacityAlphas = new byte[] { 252, 232, 198 };
        private static readonly string[] OpacityLabels = new string[] { "100%", "90%", "78%" };

        private static readonly Color[] TextColors = new Color[]
        {
            Color.FromRgb(17, 24, 39),   // 진한 검정
            Color.FromRgb(220, 38, 38),  // 빨강
            Color.FromRgb(37, 99, 235),  // 파랑
            Color.FromRgb(22, 163, 74),  // 초록
            Color.FromRgb(234, 88, 12),  // 주황
            Color.FromRgb(147, 51, 234), // 보라
            Color.FromRgb(248, 250, 252) // 흰색
        };
        private static readonly string[] TextColorNames = new string[]
        {
            "검정", "빨강", "파랑", "초록", "주황", "보라", "흰색"
        };

        private readonly OverlayManager _manager;
        private readonly DispatcherTimer _hoverLeaveTimer;
        private readonly DispatcherTimer _themeHoldTimer;
        private readonly DispatcherTimer _textColorHoldTimer;
        private readonly DispatcherTimer _resizeFitTimer;
        private Typeface _cachedTypeface;

        private Popup _toolbarPopup;
        private Popup _themePickerPopup;
        private Border _themePickerBorder;
        private Popup _textColorPickerPopup;
        private Border _textColorPickerBorder;
        private Border _toolbarBorder;
        private Border _boxBorder;
        private Button _closeInsideBtn;
        private RichTextBox _richTextBox;
        private TextBlock _placeholder;
        private Button _fontDualButton;
        private Button _scaleDualButton;
        private Button _hAlignButton;
        private Path _hAlignIcon;
        private Button _vAlignButton;
        private Path _vAlignIcon;
        private MenuItem _alignLeftItem;
        private MenuItem _alignCenterItem;
        private MenuItem _alignRightItem;
        private Button _themeButton;
        private Ellipse _themeSwatch;
        private Button _textColorButton;
        private Border _textColorBar;
        private Button _opacityButton;
        private TextBlock _opacityLabel;
        private ScaleTransform _textScale;

        private int _themeIndex = 0;
        private int _textColorIndex = 0;
        private int _opacityIndex = 0;
        private double _fontSize = 26.0;
        private double _textScaleX = 1.0;
        private double _userBaseHeight = 62.0;
        private HorizontalAlignment _textAlign = HorizontalAlignment.Center;
        private VerticalAlignment _verticalTextAlign = VerticalAlignment.Center;
        private bool _isResizing;
        private bool _isResizingVertical;
        private bool _isDraggingMove;
        private bool _themeLongPressed;
        private bool _textColorLongPressed;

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
                _verticalTextAlign = initialStyle.VerticalTextAlignment;
                _themeIndex = initialStyle.ThemeIndex % Themes.Length;
                _opacityIndex = initialStyle.OpacityIndex % OpacityAlphas.Length;
            }

            Width = boxW;
            Height = boxH + ToolbarAreaHeight;
            _userBaseHeight = Height;

            _hoverLeaveTimer = new DispatcherTimer();
            _hoverLeaveTimer.Interval = TimeSpan.FromMilliseconds(220);
            _hoverLeaveTimer.Tick += OnHoverLeaveTimerTick;

            _themeHoldTimer = new DispatcherTimer();
            _themeHoldTimer.Interval = TimeSpan.FromMilliseconds(260);
            _themeHoldTimer.Tick += delegate
            {
                _themeHoldTimer.Stop();
                _themeLongPressed = true;
                if (_themePickerPopup != null)
                {
                    _themePickerPopup.IsOpen = true;
                }
            };

            _textColorHoldTimer = new DispatcherTimer();
            _textColorHoldTimer.Interval = TimeSpan.FromMilliseconds(260);
            _textColorHoldTimer.Tick += delegate
            {
                _textColorHoldTimer.Stop();
                _textColorLongPressed = true;
                if (_textColorPickerPopup != null)
                {
                    _textColorPickerPopup.IsOpen = true;
                }
            };

            _resizeFitTimer = new DispatcherTimer();
            _resizeFitTimer.Interval = TimeSpan.FromMilliseconds(35);
            _resizeFitTimer.Tick += delegate
            {
                _resizeFitTimer.Stop();
                EnsureBoxFitsContent();
            };

            BuildVisualTree();
            ApplyVisualStyle();
            SetHoverBarVisible(false);

            SourceInitialized += OnSourceInitialized;
            MouseEnter += delegate { ShowHoverBar(); };
            MouseLeave += delegate { ScheduleHideHoverBar(); };
            LocationChanged += delegate { SyncToolbarPopupPosition(); };
            SizeChanged += delegate
            {
                SyncToolbarPopupPosition();
                ScheduleEnsureBoxFitsContent();
            };
            Closed += delegate
            {
                if (_toolbarPopup != null)
                {
                    _toolbarPopup.IsOpen = false;
                }
                if (_themePickerPopup != null)
                {
                    _themePickerPopup.IsOpen = false;
                }
                if (_textColorPickerPopup != null)
                {
                    _textColorPickerPopup.IsOpen = false;
                }
            };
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
            _richTextBox.Focus();
        }

        public LyricMemoStyle CaptureStyle()
        {
            LyricMemoStyle style = new LyricMemoStyle();
            style.BoxWidth = Width;
            style.BoxHeight = BoxHeight;
            style.FontSize = _fontSize;
            style.TextScaleX = _textScaleX;
            style.TextAlignment = _textAlign;
            style.VerticalTextAlignment = _verticalTextAlign;
            style.ThemeIndex = _themeIndex;
            style.OpacityIndex = _opacityIndex;
            return style;
        }

        private void BuildVisualTree()
        {
            Grid boxHost = new Grid();
            boxHost.Background = Brushes.Transparent;

            _boxBorder = new Border();
            _boxBorder.CornerRadius = new CornerRadius(6);
            _boxBorder.BorderThickness = new Thickness(1.5);
            _boxBorder.SnapsToDevicePixels = true;

            Grid innerGrid = new Grid();
            innerGrid.Margin = new Thickness(10, 4, 22, 4);

            _textScale = new ScaleTransform(_textScaleX, 1.0);

            _placeholder = new TextBlock();
            _placeholder.Text = "여기에 내용을 입력하세요 (Alt+드래그 이동)";
            _placeholder.FontFamily = new FontFamily("Malgun Gothic");
            _placeholder.FontSize = 16;
            _placeholder.VerticalAlignment = _verticalTextAlign;
            _placeholder.HorizontalAlignment = _textAlign;
            _placeholder.TextAlignment = ToTextAlignment(_textAlign);
            _placeholder.Foreground = new SolidColorBrush(Color.FromArgb(140, 110, 125, 140));
            _placeholder.IsHitTestVisible = false;
            innerGrid.Children.Add(_placeholder);

            _richTextBox = new RichTextBox();
            _richTextBox.Background = Brushes.Transparent;
            _richTextBox.BorderThickness = new Thickness(0);
            _richTextBox.FontFamily = new FontFamily("Malgun Gothic");
            _richTextBox.FontWeight = FontWeights.Bold;
            _richTextBox.AcceptsReturn = true;
            _richTextBox.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            _richTextBox.VerticalScrollBarVisibility = ScrollBarVisibility.Hidden;
            _richTextBox.VerticalAlignment = _verticalTextAlign;
            _richTextBox.Padding = new Thickness(2, 0, 2, 0);
            _richTextBox.LayoutTransform = _textScale;

            Style paraStyle = new Style(typeof(Paragraph));
            paraStyle.Setters.Add(new Setter(Block.MarginProperty, new Thickness(0)));
            _richTextBox.Resources.Add(typeof(Paragraph), paraStyle);

            FlowDocument doc = new FlowDocument();
            doc.PagePadding = new Thickness(0);
            doc.PageWidth = double.NaN;
            doc.TextAlignment = ToTextAlignment(_textAlign);
            doc.Blocks.Add(new Paragraph());
            _richTextBox.Document = doc;

            DataObject.AddPastingHandler(_richTextBox, OnRichTextBoxPasting);
            _richTextBox.TextChanged += delegate
            {
                string plain = GetPlainTextForMeasure();
                _placeholder.Visibility = string.IsNullOrEmpty(plain)
                    ? Visibility.Visible
                    : Visibility.Collapsed;
                ScheduleEnsureBoxFitsContent();
            };
            _richTextBox.PreviewMouseLeftButtonDown += OnBoxPreviewMouseLeftButtonDown;
            _richTextBox.PreviewMouseWheel += OnBoxPreviewMouseWheel;
            _richTextBox.ContextMenu = BuildBoxContextMenu();

            _boxBorder.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if ((Keyboard.Modifiers & ModifierKeys.Alt) == ModifierKeys.Alt)
                {
                    OnBoxPreviewMouseLeftButtonDown(s, e);
                    return;
                }
                _richTextBox.Focus();
            };

            innerGrid.Children.Add(_richTextBox);
            _boxBorder.Child = innerGrid;
            boxHost.Children.Add(_boxBorder);

            AddResizeThumbs(boxHost);

            // Quiet internal close button at top-right inside the memo box
            _closeInsideBtn = BuildInternalCloseButton();
            boxHost.Children.Add(_closeInsideBtn);

            // Unclipped floating toolbar Popup above the box
            _toolbarBorder = BuildHoverToolbar();
            _toolbarBorder.MouseEnter += delegate { ShowHoverBar(); };
            _toolbarBorder.MouseLeave += delegate { ScheduleHideHoverBar(); };

            _toolbarPopup = new Popup();
            _toolbarPopup.AllowsTransparency = true;
            _toolbarPopup.Placement = PlacementMode.Custom;
            _toolbarPopup.CustomPopupPlacementCallback = PlaceToolbarPopup;
            _toolbarPopup.PlacementTarget = _boxBorder;
            _toolbarPopup.StaysOpen = true;
            _toolbarPopup.Child = _toolbarBorder;

            Content = boxHost;
        }

        private Button BuildInternalCloseButton()
        {
            Button btn = new Button();
            btn.Content = "×";
            btn.ToolTip = "이 노트 닫기";
            btn.Width = 20;
            btn.Height = 20;
            btn.HorizontalAlignment = HorizontalAlignment.Right;
            btn.VerticalAlignment = VerticalAlignment.Top;
            btn.Margin = new Thickness(0, 4, 8, 0);
            btn.FontSize = 13.5;
            btn.FontWeight = FontWeights.SemiBold;
            btn.Padding = new Thickness(0, -2, 0, 0);
            btn.BorderThickness = new Thickness(0);
            btn.Background = Brushes.Transparent;
            btn.Foreground = new SolidColorBrush(Color.FromArgb(170, 90, 100, 115));
            btn.Cursor = Cursors.Hand;
            btn.Focusable = false;
            btn.Opacity = 0.0;
            btn.IsHitTestVisible = false;
            btn.MouseEnter += delegate
            {
                btn.Opacity = 1.0;
                btn.Background = new SolidColorBrush(Color.FromArgb(40, 220, 60, 60));
                btn.Foreground = new SolidColorBrush(Color.FromRgb(210, 50, 50));
            };
            btn.MouseLeave += delegate
            {
                bool dark = (_themeIndex == 4);
                btn.Background = Brushes.Transparent;
                btn.Foreground = dark
                    ? new SolidColorBrush(Color.FromArgb(175, 220, 226, 235))
                    : new SolidColorBrush(Color.FromArgb(170, 90, 100, 115));
                btn.Opacity = (_toolbarPopup != null && _toolbarPopup.IsOpen) ? 0.72 : 0.0;
            };
            btn.Click += delegate { Close(); };
            return btn;
        }

        private Border BuildHoverToolbar()
        {
            Border bar = new Border();
            bar.Height = 32;
            bar.CornerRadius = new CornerRadius(10);
            bar.Background = new SolidColorBrush(Color.FromArgb(238, 24, 30, 40));
            bar.BorderBrush = new SolidColorBrush(Color.FromArgb(70, 255, 255, 255));
            bar.BorderThickness = new Thickness(1);
            bar.Padding = new Thickness(6, 3, 6, 3);

            StackPanel panel = new StackPanel();
            panel.Orientation = Orientation.Horizontal;
            panel.VerticalAlignment = VerticalAlignment.Center;

            // Drag handle ("⋮⋮ 이동" kept intact)
            Border dragGrip = new Border();
            dragGrip.Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));
            dragGrip.Cursor = Cursors.SizeAll;
            dragGrip.Padding = new Thickness(4, 2, 5, 2);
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
                    _isDraggingMove = true;
                    try { DragMove(); } catch { }
                    _isDraggingMove = false;
                    SyncToolbarPopupPosition();
                }
            };
            panel.Children.Add(dragGrip);

            panel.Children.Add(CreateSeparator());

            // Pill Group 1: Dual-Action Typography (Font Size + Horizontal Scale)
            StackPanel typoGroup = new StackPanel { Orientation = Orientation.Horizontal };
            _fontDualButton = CreatePillButton("A 26", "글자 크기: 좌클릭 크게 / 우클릭 작게 / 휠 조절", delegate { AdjustFontSize(2); });
            _fontDualButton.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; AdjustFontSize(-2); };
            _fontDualButton.MouseWheel += delegate(object s, MouseWheelEventArgs e) { e.Handled = true; AdjustFontSize(e.Delta > 0 ? 2 : -2); };
            typoGroup.Children.Add(_fontDualButton);

            _scaleDualButton = CreatePillButton("↔ 100%", "글자 폭(장평): 좌클릭 넓게 / 우클릭 좁게 / 휠 조절", delegate { AdjustTextScaleX(0.06); });
            _scaleDualButton.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; AdjustTextScaleX(-0.06); };
            _scaleDualButton.MouseWheel += delegate(object s, MouseWheelEventArgs e) { e.Handled = true; AdjustTextScaleX(e.Delta > 0 ? 0.06 : -0.06); };
            typoGroup.Children.Add(_scaleDualButton);
            panel.Children.Add(WrapPillGroup(typoGroup));

            panel.Children.Add(CreateSeparator());

            // Pill Group 2: Separate Horizontal + Vertical Alignment Icons
            StackPanel alignGroup = new StackPanel { Orientation = Orientation.Horizontal };
            _hAlignIcon = CreateVectorIcon("M2,3 L12,3 M3.5,7 L10.5,7 M2.5,11 L11.5,11");
            _hAlignButton = CreateIconPillButton(_hAlignIcon, "가로 정렬 전환 (왼쪽 / 가운데 / 오른쪽)", delegate { CycleAlignment(); });
            alignGroup.Children.Add(_hAlignButton);

            _vAlignIcon = CreateVectorIcon("M2,2 L12,2 M7,4.5 L7,11.5 M4.5,9 L7,11.5 L9.5,9");
            _vAlignButton = CreateIconPillButton(_vAlignIcon, "세로 정렬 전환 (위 / 가운데 / 아래)", delegate { CycleVerticalAlignment(); });
            alignGroup.Children.Add(_vAlignButton);
            panel.Children.Add(WrapPillGroup(alignGroup));

            panel.Children.Add(CreateSeparator());

            // Pill Group 3: Theme Color Swatch + Opacity
            StackPanel styleGroup = new StackPanel { Orientation = Orientation.Horizontal };
            _themeSwatch = new Ellipse();
            _themeSwatch.Width = 11;
            _themeSwatch.Height = 11;
            _themeSwatch.Stroke = new SolidColorBrush(Color.FromArgb(220, 255, 255, 255));
            _themeSwatch.StrokeThickness = 1.4;
            _themeButton = CreateIconPillButton(_themeSwatch, "배경/글자 색상 (클릭/휠 전환 · 꾹 누르면 전체 색상)", delegate
            {
                if (_themeLongPressed)
                {
                    _themeLongPressed = false;
                    return;
                }
                _themeIndex = (_themeIndex + 1) % Themes.Length;
                ApplyVisualStyle();
            });
            _themeButton.PreviewMouseLeftButtonDown += delegate
            {
                _themeLongPressed = false;
                _themeHoldTimer.Stop();
                _themeHoldTimer.Start();
            };
            _themeButton.PreviewMouseLeftButtonUp += delegate
            {
                _themeHoldTimer.Stop();
            };
            _themeButton.MouseWheel += delegate(object s, MouseWheelEventArgs e)
            {
                e.Handled = true;
                int step = (e.Delta > 0) ? -1 : 1;
                _themeIndex = (_themeIndex + step + Themes.Length) % Themes.Length;
                ApplyVisualStyle();
            };
            BuildThemePickerPopup();
            styleGroup.Children.Add(_themeButton);

            // Text Color button (A with colored bar): click/wheel cycles, hold opens 7-color palette
            StackPanel textColorContent = new StackPanel { Orientation = Orientation.Vertical, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            TextBlock aGlyph = new TextBlock
            {
                Text = "A",
                FontSize = 10.5,
                FontWeight = FontWeights.Bold,
                Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, -1, 0, 0)
            };
            _textColorBar = new Border
            {
                Width = 12,
                Height = 2.5,
                CornerRadius = new CornerRadius(1),
                Background = new SolidColorBrush(TextColors[_textColorIndex]),
                Margin = new Thickness(0, -1, 0, 0)
            };
            textColorContent.Children.Add(aGlyph);
            textColorContent.Children.Add(_textColorBar);

            _textColorButton = CreateIconPillButton(textColorContent, "글자색 (선택 영역 또는 전체 · 클릭/휠 전환 · 꾹 누르면 전체 색상)", delegate
            {
                if (_textColorLongPressed)
                {
                    _textColorLongPressed = false;
                    return;
                }
                _textColorIndex = (_textColorIndex + 1) % TextColors.Length;
                ApplyTextColor(TextColors[_textColorIndex]);
            });
            _textColorButton.Padding = new Thickness(6, 1, 6, 2);
            _textColorButton.PreviewMouseLeftButtonDown += delegate
            {
                _textColorLongPressed = false;
                _textColorHoldTimer.Stop();
                _textColorHoldTimer.Start();
            };
            _textColorButton.PreviewMouseLeftButtonUp += delegate
            {
                _textColorHoldTimer.Stop();
            };
            _textColorButton.MouseWheel += delegate(object s, MouseWheelEventArgs e)
            {
                e.Handled = true;
                int step = (e.Delta > 0) ? -1 : 1;
                _textColorIndex = (_textColorIndex + step + TextColors.Length) % TextColors.Length;
                ApplyTextColor(TextColors[_textColorIndex]);
            };
            BuildTextColorPickerPopup();
            styleGroup.Children.Add(_textColorButton);

            StackPanel opContent = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            UIElement opIcon = CreateOpacityIcon();
            _opacityLabel = new TextBlock { Text = "100%", FontSize = 11, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center };
            opContent.Children.Add(opIcon);
            opContent.Children.Add(_opacityLabel);
            _opacityButton = CreateIconPillButton(opContent, "배경 불투명도 전환", delegate
            {
                _opacityIndex = (_opacityIndex + 1) % OpacityAlphas.Length;
                ApplyVisualStyle();
            });
            styleGroup.Children.Add(_opacityButton);
            panel.Children.Add(WrapPillGroup(styleGroup));

            panel.Children.Add(CreateSeparator());

            // Duplicate below
            Path plusIcon = CreateVectorIcon("M7,2 L7,12 M2,7 L12,7");
            Button addBtn = CreateIconPillButton(plusIcon, "같은 스타일로 아래에 새 노트 추가", delegate
            {
                _manager.DuplicateBelow(this);
            });
            addBtn.Background = new SolidColorBrush(Color.FromArgb(35, 255, 255, 255));
            panel.Children.Add(addBtn);

            bar.Child = panel;
            return bar;
        }

        private static UIElement CreateOpacityIcon()
        {
            Border frame = new Border();
            frame.Width = 12;
            frame.Height = 12;
            frame.CornerRadius = new CornerRadius(2.5);
            frame.BorderBrush = Brushes.White;
            frame.BorderThickness = new Thickness(1.1);
            frame.Margin = new Thickness(0, 0, 4, 0);
            frame.SnapsToDevicePixels = true;

            Grid grid = new Grid();
            for (int i = 0; i < 3; i++)
            {
                grid.RowDefinitions.Add(new RowDefinition());
                grid.ColumnDefinitions.Add(new ColumnDefinition());
            }

            Brush white = new SolidColorBrush(Color.FromArgb(230, 255, 255, 255));
            Brush dim = new SolidColorBrush(Color.FromArgb(65, 255, 255, 255));

            for (int r = 0; r < 3; r++)
            {
                for (int c = 0; c < 3; c++)
                {
                    Border cell = new Border();
                    cell.Background = ((r + c) % 2 == 0) ? white : dim;
                    Grid.SetRow(cell, r);
                    Grid.SetColumn(cell, c);
                    grid.Children.Add(cell);
                }
            }

            frame.Child = grid;
            return frame;
        }

        private static Border WrapPillGroup(UIElement content)
        {
            Border pill = new Border();
            pill.CornerRadius = new CornerRadius(11);
            pill.Background = new SolidColorBrush(Color.FromArgb(28, 255, 255, 255));
            pill.Padding = new Thickness(2, 1, 2, 1);
            pill.Child = content;
            return pill;
        }

        private static Path CreateVectorIcon(string pathData)
        {
            Path path = new Path();
            path.Data = Geometry.Parse(pathData);
            path.Stroke = Brushes.White;
            path.StrokeThickness = 1.4;
            path.StrokeStartLineCap = PenLineCap.Round;
            path.StrokeEndLineCap = PenLineCap.Round;
            path.StrokeLineJoin = PenLineJoin.Round;
            path.Width = 14;
            path.Height = 14;
            path.Stretch = Stretch.Uniform;
            return path;
        }

        private void BuildThemePickerPopup()
        {
            _themePickerBorder = new Border();
            _themePickerBorder.CornerRadius = new CornerRadius(10);
            _themePickerBorder.Background = new SolidColorBrush(Color.FromArgb(245, 24, 30, 40));
            _themePickerBorder.BorderBrush = new SolidColorBrush(Color.FromArgb(90, 255, 255, 255));
            _themePickerBorder.BorderThickness = new Thickness(1);
            _themePickerBorder.Padding = new Thickness(6, 5, 6, 5);
            _themePickerBorder.MouseEnter += delegate { ShowHoverBar(); };
            _themePickerBorder.MouseLeave += delegate { ScheduleHideHoverBar(); };

            StackPanel row = new StackPanel { Orientation = Orientation.Horizontal };
            for (int i = 0; i < Themes.Length; i++)
            {
                int idx = i;
                Ellipse dot = new Ellipse();
                dot.Width = 15;
                dot.Height = 15;
                dot.Fill = new SolidColorBrush(Themes[idx].Swatch);
                dot.Stroke = new SolidColorBrush(Color.FromArgb(220, 255, 255, 255));
                dot.StrokeThickness = 1.4;

                Button chip = CreateIconPillButton(dot, Themes[idx].Name, delegate
                {
                    _themeIndex = idx;
                    ApplyVisualStyle();
                    if (_themePickerPopup != null)
                    {
                        _themePickerPopup.IsOpen = false;
                    }
                });
                chip.Padding = new Thickness(4, 3, 4, 3);
                row.Children.Add(chip);
            }
            _themePickerBorder.Child = row;

            _themePickerPopup = new Popup();
            _themePickerPopup.AllowsTransparency = true;
            _themePickerPopup.Placement = PlacementMode.Bottom;
            _themePickerPopup.PlacementTarget = _themeButton;
            _themePickerPopup.VerticalOffset = 6;
            _themePickerPopup.StaysOpen = false;
            _themePickerPopup.Child = _themePickerBorder;
        }

        private void BuildTextColorPickerPopup()
        {
            _textColorPickerBorder = new Border();
            _textColorPickerBorder.CornerRadius = new CornerRadius(10);
            _textColorPickerBorder.Background = new SolidColorBrush(Color.FromArgb(245, 24, 30, 40));
            _textColorPickerBorder.BorderBrush = new SolidColorBrush(Color.FromArgb(90, 255, 255, 255));
            _textColorPickerBorder.BorderThickness = new Thickness(1);
            _textColorPickerBorder.Padding = new Thickness(6, 5, 6, 5);
            _textColorPickerBorder.MouseEnter += delegate { ShowHoverBar(); };
            _textColorPickerBorder.MouseLeave += delegate { ScheduleHideHoverBar(); };

            StackPanel row = new StackPanel { Orientation = Orientation.Horizontal };
            for (int i = 0; i < TextColors.Length; i++)
            {
                int idx = i;
                Ellipse dot = new Ellipse();
                dot.Width = 14;
                dot.Height = 14;
                dot.Fill = new SolidColorBrush(TextColors[idx]);
                dot.Stroke = new SolidColorBrush(Color.FromArgb(220, 255, 255, 255));
                dot.StrokeThickness = 1.4;

                Button chip = CreateIconPillButton(dot, TextColorNames[idx], delegate
                {
                    _textColorIndex = idx;
                    ApplyTextColor(TextColors[idx]);
                    if (_textColorPickerPopup != null)
                    {
                        _textColorPickerPopup.IsOpen = false;
                    }
                });
                chip.Padding = new Thickness(4, 3, 4, 3);
                row.Children.Add(chip);
            }
            _textColorPickerBorder.Child = row;

            _textColorPickerPopup = new Popup();
            _textColorPickerPopup.AllowsTransparency = true;
            _textColorPickerPopup.Placement = PlacementMode.Bottom;
            _textColorPickerPopup.PlacementTarget = _textColorButton;
            _textColorPickerPopup.VerticalOffset = 6;
            _textColorPickerPopup.StaysOpen = false;
            _textColorPickerPopup.Child = _textColorPickerBorder;
        }

        private static ControlTemplate CreateDarkPillTemplate()
        {
            ControlTemplate template = new ControlTemplate(typeof(Button));
            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.Name = "bd";
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(9));
            border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Button.PaddingProperty));

            FrameworkElementFactory presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            presenter.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(presenter);

            template.VisualTree = border;

            Trigger hoverTrigger = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hoverTrigger.Setters.Add(new Setter(Border.BackgroundProperty, new SolidColorBrush(Color.FromArgb(52, 255, 255, 255)), "bd"));
            template.Triggers.Add(hoverTrigger);

            Trigger pressTrigger = new Trigger { Property = Button.IsPressedProperty, Value = true };
            pressTrigger.Setters.Add(new Setter(Border.BackgroundProperty, new SolidColorBrush(Color.FromArgb(80, 255, 255, 255)), "bd"));
            template.Triggers.Add(pressTrigger);

            return template;
        }

        private static Button CreatePillButton(string text, string tooltip, Action onClick)
        {
            Button btn = new Button();
            btn.Content = text;
            btn.ToolTip = tooltip;
            btn.Foreground = Brushes.White;
            btn.Background = Brushes.Transparent;
            btn.BorderThickness = new Thickness(0);
            btn.Padding = new Thickness(7, 2, 7, 2);
            btn.Margin = new Thickness(1, 0, 1, 0);
            btn.FontSize = 11;
            btn.FontFamily = new FontFamily("Malgun Gothic");
            btn.Cursor = Cursors.Hand;
            btn.Focusable = false;
            btn.Template = CreateDarkPillTemplate();
            btn.Click += delegate { if (onClick != null) onClick(); };
            return btn;
        }

        private static Button CreateIconPillButton(UIElement content, string tooltip, Action onClick)
        {
            Button btn = new Button();
            btn.Content = content;
            btn.ToolTip = tooltip;
            btn.Foreground = Brushes.White;
            btn.Background = Brushes.Transparent;
            btn.BorderThickness = new Thickness(0);
            btn.Padding = new Thickness(6, 3, 6, 3);
            btn.Margin = new Thickness(1, 0, 1, 0);
            btn.Cursor = Cursors.Hand;
            btn.Focusable = false;
            btn.Template = CreateDarkPillTemplate();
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
            dupItem.Header = "아래에 같은 노트 추가 (+)";
            dupItem.Click += delegate { _manager.DuplicateBelow(this); };
            menu.Items.Add(dupItem);

            MenuItem newItem = new MenuItem();
            newItem.Header = "새 노트 추가 (Ctrl+Shift+M)";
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
            clearItem.Header = "내용 비우기";
            clearItem.Click += delegate
            {
                _richTextBox.Document.Blocks.Clear();
                _richTextBox.Document.Blocks.Add(new Paragraph());
            };
            menu.Items.Add(clearItem);

            menu.Items.Add(new Separator());

            MenuItem closeItem = new MenuItem();
            closeItem.Header = "이 노트 닫기";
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
                _isResizingVertical = (resizeTop || resizeBottom);
                _hoverLeaveTimer.Stop();
                if (_toolbarPopup != null)
                {
                    _toolbarPopup.IsOpen = false;
                }
                if (_themePickerPopup != null)
                {
                    _themePickerPopup.IsOpen = false;
                }
            };

            thumb.DragCompleted += delegate
            {
                _isResizing = false;
                _isResizingVertical = false;
                _resizeFitTimer.Stop();
                EnsureBoxFitsContent();
                if (IsMouseOver)
                {
                    ShowHoverBar();
                }
                else
                {
                    ScheduleHideHoverBar();
                }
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
                    _userBaseHeight = Height;
                }
                if (resizeTop)
                {
                    double minTotalH = MinBoxHeight + ToolbarAreaHeight;
                    double nextH = Height - e.VerticalChange;
                    if (nextH >= minTotalH)
                    {
                        Top += e.VerticalChange;
                        Height = nextH;
                        _userBaseHeight = Height;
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

        private void CycleVerticalAlignment()
        {
            if (_verticalTextAlign == VerticalAlignment.Top)
            {
                _verticalTextAlign = VerticalAlignment.Center;
            }
            else if (_verticalTextAlign == VerticalAlignment.Center)
            {
                _verticalTextAlign = VerticalAlignment.Bottom;
            }
            else
            {
                _verticalTextAlign = VerticalAlignment.Top;
            }
            ApplyVisualStyle();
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

        private void OnRichTextBoxPasting(object sender, DataObjectPastingEventArgs e)
        {
            if (e.DataObject.GetDataPresent(DataFormats.UnicodeText))
            {
                string plain = e.DataObject.GetData(DataFormats.UnicodeText) as string;
                e.CancelCommand();
                if (!string.IsNullOrEmpty(plain))
                {
                    _richTextBox.Selection.Text = plain;
                }
            }
            else if (e.DataObject.GetDataPresent(DataFormats.Text))
            {
                string plain = e.DataObject.GetData(DataFormats.Text) as string;
                e.CancelCommand();
                if (!string.IsNullOrEmpty(plain))
                {
                    _richTextBox.Selection.Text = plain;
                }
            }
        }

        private string GetPlainTextForMeasure()
        {
            if (_richTextBox == null || _richTextBox.Document == null)
            {
                return string.Empty;
            }
            string raw = new TextRange(_richTextBox.Document.ContentStart, _richTextBox.Document.ContentEnd).Text;
            if (raw.EndsWith("\r\n"))
            {
                raw = raw.Substring(0, raw.Length - 2);
            }
            return raw;
        }

        private void ApplyTextColor(Color color)
        {
            SolidColorBrush brush = new SolidColorBrush(color);
            if (_richTextBox != null)
            {
                if (_richTextBox.Selection != null && !_richTextBox.Selection.IsEmpty)
                {
                    _richTextBox.Selection.ApplyPropertyValue(TextElement.ForegroundProperty, brush);
                }
                else
                {
                    TextRange all = new TextRange(_richTextBox.Document.ContentStart, _richTextBox.Document.ContentEnd);
                    all.ApplyPropertyValue(TextElement.ForegroundProperty, brush);
                    _richTextBox.Foreground = brush;
                    _richTextBox.CaretBrush = brush;
                }
            }
            if (_textColorBar != null)
            {
                _textColorBar.Background = brush;
            }
            if (_textColorButton != null)
            {
                _textColorButton.ToolTip = string.Format("글자색: {0} (선택 영역 또는 전체 · 클릭/휠 전환 · 꾹 누르면 전체 색상)", TextColorNames[_textColorIndex]);
            }
        }

        private void ApplyVisualStyle()
        {
            ColorTheme theme = Themes[_themeIndex];
            byte alpha = OpacityAlphas[_opacityIndex];

            Color bgWithAlpha = Color.FromArgb(alpha, theme.Bg.R, theme.Bg.G, theme.Bg.B);
            _boxBorder.Background = new SolidColorBrush(bgWithAlpha);
            _richTextBox.Foreground = new SolidColorBrush(theme.Text);
            _richTextBox.CaretBrush = new SolidColorBrush(theme.Text);
            _richTextBox.FontSize = _fontSize;
            _richTextBox.VerticalAlignment = _verticalTextAlign;
            if (_richTextBox.Document != null)
            {
                _richTextBox.Document.FontSize = _fontSize;
                _richTextBox.Document.TextAlignment = ToTextAlignment(_textAlign);
                foreach (Block block in _richTextBox.Document.Blocks)
                {
                    block.TextAlignment = ToTextAlignment(_textAlign);
                }
            }
            if (_placeholder != null)
            {
                _placeholder.HorizontalAlignment = _textAlign;
                _placeholder.VerticalAlignment = _verticalTextAlign;
                _placeholder.TextAlignment = ToTextAlignment(_textAlign);
            }
            _textScale.ScaleX = _textScaleX;

            bool isHoverOpen = (_toolbarPopup != null && _toolbarPopup.IsOpen);
            _boxBorder.BorderBrush = new SolidColorBrush(isHoverOpen ? theme.BorderHover : theme.BorderRest);

            if (_closeInsideBtn != null && !_closeInsideBtn.IsMouseOver)
            {
                bool dark = (_themeIndex == 4);
                _closeInsideBtn.Foreground = dark
                    ? new SolidColorBrush(Color.FromArgb(175, 220, 226, 235))
                    : new SolidColorBrush(Color.FromArgb(170, 90, 100, 115));
            }

            if (_fontDualButton != null)
            {
                _fontDualButton.Content = string.Format("A {0:0}", _fontSize);
            }
            if (_scaleDualButton != null)
            {
                _scaleDualButton.Content = string.Format("↔ {0:0}%", _textScaleX * 100.0);
            }
            if (_hAlignIcon != null)
            {
                if (_textAlign == HorizontalAlignment.Left)
                {
                    _hAlignIcon.Data = Geometry.Parse("M2,3 L12,3 M2,7 L9,7 M2,11 L10.5,11");
                }
                else if (_textAlign == HorizontalAlignment.Right)
                {
                    _hAlignIcon.Data = Geometry.Parse("M2,3 L12,3 M5,7 L12,7 M3.5,11 L12,11");
                }
                else
                {
                    _hAlignIcon.Data = Geometry.Parse("M2,3 L12,3 M3.5,7 L10.5,7 M2.5,11 L11.5,11");
                }
            }
            if (_vAlignIcon != null)
            {
                if (_verticalTextAlign == VerticalAlignment.Top)
                {
                    _vAlignIcon.Data = Geometry.Parse("M2,2 L12,2 M7,12 L7,5 M4.5,7.5 L7,5 L9.5,7.5");
                }
                else if (_verticalTextAlign == VerticalAlignment.Bottom)
                {
                    _vAlignIcon.Data = Geometry.Parse("M2,12 L12,12 M7,2 L7,9 M4.5,6.5 L7,9 L9.5,6.5");
                }
                else
                {
                    _vAlignIcon.Data = Geometry.Parse("M2,7 L12,7 M7,2 L7,5 M7,12 L7,9");
                }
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
            if (_themeSwatch != null)
            {
                _themeSwatch.Fill = new SolidColorBrush(theme.Swatch);
                _themeButton.ToolTip = string.Format("배경/글자 색상: {0} (클릭/휠 전환 · 꾹 누르면 전체 색상)", theme.Name);
            }
            if (_opacityLabel != null)
            {
                _opacityLabel.Text = OpacityLabels[_opacityIndex];
            }
            ScheduleEnsureBoxFitsContent();
        }

        private void ScheduleEnsureBoxFitsContent()
        {
            if (_resizeFitTimer == null)
            {
                return;
            }
            if (_isResizing)
            {
                // Debounce at 35ms during resize drag so we don't recalculate every pixel
                if (!_resizeFitTimer.IsEnabled)
                {
                    _resizeFitTimer.Start();
                }
            }
            else
            {
                _resizeFitTimer.Stop();
                Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(EnsureBoxFitsContent));
            }
        }

        private void EnsureBoxFitsContent()
        {
            if (_isResizingVertical || _richTextBox == null || double.IsNaN(Width) || Width <= 0)
            {
                return;
            }

            double boxW = ActualWidth > 0 ? ActualWidth : Width;
            double availW = Math.Max(20.0, (boxW - 38.0) / Math.Max(0.5, _textScaleX));

            string text = GetPlainTextForMeasure();
            if (string.IsNullOrEmpty(text))
            {
                text = "가";
            }
            else if (text.EndsWith("\n") || text.EndsWith("\r"))
            {
                text += " ";
            }

            if (_cachedTypeface == null)
            {
                _cachedTypeface = new Typeface(_richTextBox.FontFamily, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
            }
            double pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;

            FormattedText ft = new FormattedText(
                text,
                CultureInfo.CurrentUICulture,
                FlowDirection.LeftToRight,
                _cachedTypeface,
                _fontSize,
                Brushes.Black,
                pixelsPerDip);

            ft.MaxTextWidth = availW;
            ft.Trimming = TextTrimming.None;

            double neededHeight = Math.Ceiling(ft.Height) + 22.0;
            double targetHeight = Math.Max(_userBaseHeight, neededHeight);
            if (Math.Abs(Height - targetHeight) > 0.5)
            {
                Height = targetHeight;
            }
        }

        private CustomPopupPlacement[] PlaceToolbarPopup(Size popupSize, Size targetSize, Point offset)
        {
            if (_isDraggingMove)
            {
                // Keep toolbar anchored above while dragging "⋮⋮ 이동" so it never flips away from the cursor mid-drag
                return new CustomPopupPlacement[]
                {
                    new CustomPopupPlacement(new Point(0, -popupSize.Height - 6), PopupPrimaryAxis.Horizontal)
                };
            }

            return new CustomPopupPlacement[]
            {
                // Primary: exact top-left of the memo box, sliding horizontally if near right screen edge
                new CustomPopupPlacement(new Point(0, -popupSize.Height - 6), PopupPrimaryAxis.Horizontal),
                // Fallback: exact bottom-left of the memo box if too close to top screen edge
                new CustomPopupPlacement(new Point(0, targetSize.Height + 6), PopupPrimaryAxis.Horizontal)
            };
        }

        private void SyncToolbarPopupPosition()
        {
            if (_toolbarPopup != null && _toolbarPopup.IsOpen)
            {
                double offset = _toolbarPopup.HorizontalOffset;
                _toolbarPopup.HorizontalOffset = offset + 0.1;
                _toolbarPopup.HorizontalOffset = offset;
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
            bool overToolbar = (_toolbarBorder != null && _toolbarBorder.IsMouseOver);
            bool overThemePicker = (_themePickerPopup != null && _themePickerPopup.IsOpen && _themePickerBorder != null && _themePickerBorder.IsMouseOver);
            bool overTextPicker = (_textColorPickerPopup != null && _textColorPickerPopup.IsOpen && _textColorPickerBorder != null && _textColorPickerBorder.IsMouseOver);
            if (!_isResizing && !IsMouseOver && !overToolbar && !overThemePicker && !overTextPicker && (_richTextBox.ContextMenu == null || !_richTextBox.ContextMenu.IsOpen))
            {
                SetHoverBarVisible(false);
            }
        }

        private void SetHoverBarVisible(bool visible)
        {
            ColorTheme theme = Themes[_themeIndex];
            if (_toolbarPopup != null)
            {
                _toolbarPopup.IsOpen = visible;
            }
            if (!visible && _themePickerPopup != null)
            {
                _themePickerPopup.IsOpen = false;
            }
            if (!visible && _textColorPickerPopup != null)
            {
                _textColorPickerPopup.IsOpen = false;
            }
            if (_closeInsideBtn != null)
            {
                _closeInsideBtn.IsHitTestVisible = visible;
                if (!visible || !_closeInsideBtn.IsMouseOver)
                {
                    _closeInsideBtn.Opacity = visible ? 0.72 : 0.0;
                }
            }
            _boxBorder.BorderBrush = new SolidColorBrush(visible ? theme.BorderHover : theme.BorderRest);
        }
    }
}
