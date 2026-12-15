using System;
using System.Drawing;
using System.IO;
using System.Media;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using FontFamily = System.Windows.Media.FontFamily;
using Point = System.Windows.Point;

namespace KNote
{
    /// <summary>
    /// Runs the startup sticky-note welcome sequence, spring-flies to the system tray chevron,
    /// plays a gentle 2-note chime, shows a brief sticky anchor badge, and then spawns the first note.
    /// </summary>
    internal static class IntroSequence
    {
        public static void RunAndThen(Action onSpawnFirstNote)
        {
            StickyWelcomeWindow win = new StickyWelcomeWindow(onSpawnFirstNote);
            win.Show();
        }

        private static ImageSource LoadExeIcon(int size)
        {
            try
            {
                string exePath = System.Reflection.Assembly.GetExecutingAssembly().Location;
                using (Icon ico = Icon.ExtractAssociatedIcon(exePath))
                {
                    if (ico != null)
                    {
                        return Imaging.CreateBitmapSourceFromHIcon(
                            ico.Handle,
                            Int32Rect.Empty,
                            BitmapSizeOptions.FromWidthAndHeight(size, size));
                    }
                }
            }
            catch
            {
                // Ignore icon extraction errors
            }
            return null;
        }

        private static Point GetChevronCenterDip(Visual refVisual)
        {
            Rect wa = SystemParameters.WorkArea;
            try
            {
                AutomationElement root = AutomationElement.RootElement;
                AutomationElement taskbar = root.FindFirst(
                    TreeScope.Children,
                    new PropertyCondition(AutomationElement.ClassNameProperty, "Shell_TrayWnd"));

                if (taskbar != null)
                {
                    AutomationElementCollection buttons = taskbar.FindAll(
                        TreeScope.Descendants,
                        new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button));

                    foreach (AutomationElement btn in buttons)
                    {
                        string name = btn.Current.Name ?? "";
                        if (name.IndexOf("숨겨진", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            name.IndexOf("hidden", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            Rect r = btn.Current.BoundingRectangle;
                            if (!r.IsEmpty && r.Width > 0)
                            {
                                double cxPx = (r.Left + r.Right) / 2.0;
                                double cyPx = (r.Top + r.Bottom) / 2.0;
                                Point pt = new Point(cxPx, cyPx);
                                if (refVisual != null)
                                {
                                    PresentationSource src = PresentationSource.FromVisual(refVisual);
                                    if (src != null && src.CompositionTarget != null)
                                    {
                                        pt = src.CompositionTarget.TransformFromDevice.Transform(pt);
                                    }
                                }
                                return pt;
                            }
                        }
                    }
                }
            }
            catch
            {
                // Fallback below
            }

            return new Point(wa.Right - 220, wa.Bottom + 18);
        }

        private static void PlayWarmChime()
        {
            try
            {
                const int sampleRate = 22050;
                int samples = (int)(sampleRate * 0.22);
                short[] pcm = new short[samples];
                int split = (int)(sampleRate * 0.065);

                for (int i = 0; i < samples; i++)
                {
                    double tAll = (double)i / sampleRate;
                    double val = 0;

                    // Note 1: C6 (1046.5 Hz)
                    double env1 = Math.Exp(-18.0 * tAll) * Math.Min(1.0, i / 120.0);
                    val += Math.Sin(2.0 * Math.PI * 1046.5 * tAll) * env1 * 0.6;

                    // Note 2: G6 (1567.98 Hz) entering 65ms later
                    if (i >= split)
                    {
                        double t2 = (double)(i - split) / sampleRate;
                        double env2 = Math.Exp(-14.0 * t2) * Math.Min(1.0, (i - split) / 120.0);
                        val += Math.Sin(2.0 * Math.PI * 1567.98 * t2) * env2 * 0.75;
                    }

                    pcm[i] = (short)(Math.Max(-1.0, Math.Min(1.0, val)) * 6200.0);
                }

                byte[] wav;
                using (MemoryStream ms = new MemoryStream())
                using (BinaryWriter bw = new BinaryWriter(ms))
                {
                    int dataBytes = pcm.Length * 2;
                    bw.Write(new char[] { 'R', 'I', 'F', 'F' });
                    bw.Write(36 + dataBytes);
                    bw.Write(new char[] { 'W', 'A', 'V', 'E' });
                    bw.Write(new char[] { 'f', 'm', 't', ' ' });
                    bw.Write(16);
                    bw.Write((short)1);
                    bw.Write((short)1);
                    bw.Write(sampleRate);
                    bw.Write(sampleRate * 2);
                    bw.Write((short)2);
                    bw.Write((short)16);
                    bw.Write(new char[] { 'd', 'a', 't', 'a' });
                    bw.Write(dataBytes);
                    for (int i = 0; i < pcm.Length; i++)
                    {
                        bw.Write(pcm[i]);
                    }
                    wav = ms.ToArray();
                }

                MemoryStream playStream = new MemoryStream(wav);
                SoundPlayer player = new SoundPlayer(playStream);
                player.Play();
            }
            catch
            {
                // Ignore audio errors on muted/headless systems
            }
        }

        private sealed class StickyWelcomeWindow : Window
        {
            private const double CardPad = 28.0;
            private const double CardW = 420.0;
            private const double CardH = 158.0;

            private readonly Action _onSpawnNote;
            private readonly DispatcherTimer _timer;
            private readonly Grid _captureHost;
            private readonly Border _hl1;
            private readonly Border _hl2;
            private readonly RotateTransform _cardRot;
            private readonly ScaleTransform _stampSc;
            private double _elapsedMs;
            private bool _hl2Done;
            private bool _closing;

            public StickyWelcomeWindow(Action onSpawnNote)
            {
                _onSpawnNote = onSpawnNote;

                double winW = CardW + CardPad * 2;
                double winH = CardH + CardPad * 2;

                WindowStyle = WindowStyle.None;
                AllowsTransparency = true;
                Background = Brushes.Transparent;
                Topmost = true;
                ShowInTaskbar = false;
                Width = winW;
                Height = winH;

                Rect wa = SystemParameters.WorkArea;
                Left = wa.Left + (wa.Width - winW) / 2.0;
                Top = wa.Top + wa.Height * 0.24;

                _captureHost = new Grid { Width = winW, Height = winH, Background = Brushes.Transparent };

                Border card = new Border
                {
                    Width = CardW,
                    Height = CardH,
                    CornerRadius = new CornerRadius(8),
                    Background = new SolidColorBrush(Color.FromRgb(255, 250, 224)),
                    BorderBrush = new SolidColorBrush(Color.FromRgb(230, 206, 118)),
                    BorderThickness = new Thickness(1.5),
                    Padding = new Thickness(22, 16, 22, 16),
                    RenderTransformOrigin = new Point(0.5, 0.5),
                    Effect = new DropShadowEffect
                    {
                        Color = Color.FromRgb(20, 30, 45),
                        BlurRadius = 20,
                        ShadowDepth = 6,
                        Opacity = 0.24
                    }
                };
                _cardRot = new RotateTransform(-2.8);
                card.RenderTransform = _cardRot;

                StackPanel sp = new StackPanel();
                DockPanel top = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };

                System.Windows.Controls.Image stamp = new System.Windows.Controls.Image
                {
                    Source = LoadExeIcon(32),
                    Width = 32,
                    Height = 32,
                    RenderTransformOrigin = new Point(0.5, 0.5)
                };
                _stampSc = new ScaleTransform(1.45, 1.45);
                stamp.RenderTransform = _stampSc;
                DockPanel.SetDock(stamp, Dock.Right);
                top.Children.Add(stamp);

                StackPanel titleSp = new StackPanel();
                titleSp.Children.Add(new TextBlock
                {
                    Text = "K-Note",
                    FontFamily = new FontFamily("Malgun Gothic"),
                    FontSize = 17,
                    FontWeight = FontWeights.Bold,
                    Foreground = new SolidColorBrush(Color.FromRgb(24, 38, 60))
                });
                titleSp.Children.Add(new TextBlock
                {
                    Text = "화면 위 다정한 메모 노트",
                    FontFamily = new FontFamily("Malgun Gothic"),
                    FontSize = 11.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = new SolidColorBrush(Color.FromRgb(90, 108, 130))
                });
                top.Children.Add(titleSp);
                sp.Children.Add(top);

                sp.Children.Add(MakeHighlighterRow("Ctrl + Shift + M", "메모 추가", Color.FromArgb(155, 255, 214, 64), out _hl1));
                sp.Children.Add(MakeHighlighterRow("Alt + 드래그", "메모 이동", Color.FromArgb(135, 120, 198, 255), out _hl2));

                card.Child = sp;
                _captureHost.Children.Add(card);
                Content = _captureHost;

                Opacity = 0.0;
                Loaded += delegate
                {
                    BeginAnimation(OpacityProperty, new DoubleAnimation(0.0, 1.0, new Duration(TimeSpan.FromMilliseconds(120))));
                    Duration d = new Duration(TimeSpan.FromMilliseconds(240));
                    BackEase back = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.42 };
                    _cardRot.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(-2.8, 0.0, d) { EasingFunction = back });
                    _stampSc.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.45, 1.0, d) { EasingFunction = back });
                    _stampSc.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.45, 1.0, d) { EasingFunction = back });

                    _hl1.BeginAnimation(
                        FrameworkElement.WidthProperty,
                        new DoubleAnimation(0, 368, new Duration(TimeSpan.FromMilliseconds(260)))
                        {
                            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                        });
                    _timer.Start();
                };

                _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(20) };
                _timer.Tick += delegate
                {
                    if (IsMouseOver) return;
                    _elapsedMs += 20;
                    if (!_hl2Done && _elapsedMs >= 500)
                    {
                        _hl2Done = true;
                        _hl2.BeginAnimation(
                            FrameworkElement.WidthProperty,
                            new DoubleAnimation(0, 368, new Duration(TimeSpan.FromMilliseconds(260)))
                            {
                                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                            });
                    }
                    if (_elapsedMs >= 1400)
                    {
                        TriggerSpringFly();
                    }
                };
                Closed += delegate { _timer.Stop(); };
            }

            private static Grid MakeHighlighterRow(string key, string desc, Color hlColor, out Border hlBar)
            {
                Grid g = new Grid { Margin = new Thickness(0, 3.5, 0, 3.5), Height = 30 };
                hlBar = new Border
                {
                    Width = 0,
                    Height = 28,
                    HorizontalAlignment = HorizontalAlignment.Left,
                    CornerRadius = new CornerRadius(5),
                    Background = new SolidColorBrush(hlColor)
                };
                g.Children.Add(hlBar);

                StackPanel row = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(10, 0, 0, 0)
                };
                row.Children.Add(new TextBlock
                {
                    Text = key,
                    FontFamily = new FontFamily("Malgun Gothic"),
                    FontSize = 12.5,
                    FontWeight = FontWeights.Bold,
                    Foreground = new SolidColorBrush(Color.FromRgb(20, 35, 62)),
                    Width = 148
                });
                row.Children.Add(new TextBlock
                {
                    Text = "→   " + desc,
                    FontFamily = new FontFamily("Malgun Gothic"),
                    FontSize = 12.5,
                    FontWeight = FontWeights.Bold,
                    Foreground = new SolidColorBrush(Color.FromRgb(30, 41, 59))
                });
                g.Children.Add(row);
                return g;
            }

            private void TriggerSpringFly()
            {
                if (_closing) return;
                _closing = true;
                _timer.Stop();

                Rect wa = SystemParameters.WorkArea;
                Point trayPt = GetChevronCenterDip(this);

                Window stage = new Window
                {
                    WindowStyle = WindowStyle.None,
                    AllowsTransparency = true,
                    Background = Brushes.Transparent,
                    Topmost = true,
                    ShowInTaskbar = false,
                    IsHitTestVisible = false,
                    Left = SystemParameters.VirtualScreenLeft,
                    Top = SystemParameters.VirtualScreenTop,
                    Width = SystemParameters.VirtualScreenWidth,
                    Height = SystemParameters.VirtualScreenHeight
                };

                Canvas canvas = new Canvas();
                canvas.Clip = new RectangleGeometry(new Rect(0, 0, stage.Width, wa.Bottom - stage.Top));
                stage.Content = canvas;

                RenderTargetBitmap rtb = new RenderTargetBitmap(
                    (int)Math.Ceiling(Width),
                    (int)Math.Ceiling(Height),
                    96, 96, PixelFormats.Pbgra32);
                rtb.Render(_captureHost);

                System.Windows.Controls.Image ghost = new System.Windows.Controls.Image
                {
                    Source = rtb,
                    Width = Width,
                    Height = Height,
                    RenderTransformOrigin = new Point(0.5, 0.5)
                };

                ScaleTransform sc = new ScaleTransform(1.0, 1.0);
                RotateTransform rot = new RotateTransform(0.0);
                TranslateTransform tr = new TranslateTransform(0.0, 0.0);
                TransformGroup tg = new TransformGroup();
                tg.Children.Add(sc);
                tg.Children.Add(rot);
                tg.Children.Add(tr);
                ghost.RenderTransform = tg;

                double startX = Left - stage.Left;
                double startY = Top - stage.Top;
                double endX = trayPt.X - stage.Left;
                double endY = trayPt.Y - stage.Top;

                Canvas.SetLeft(ghost, startX);
                Canvas.SetTop(ghost, startY);
                canvas.Children.Add(ghost);

                stage.Show();
                Hide();

                double dx = (endX - Width / 2.0) - startX;
                double dy = (endY - Height / 2.0) - startY;

                Duration dur = new Duration(TimeSpan.FromMilliseconds(380));
                BackEase easeX = new BackEase { EasingMode = EasingMode.EaseIn, Amplitude = 0.35 };
                CubicEase easeY = new CubicEase { EasingMode = EasingMode.EaseIn };

                DoubleAnimation ax = new DoubleAnimation(0, dx, dur) { EasingFunction = easeX };
                DoubleAnimation ay = new DoubleAnimation(0, dy, dur) { EasingFunction = easeY };
                DoubleAnimation sx = new DoubleAnimation(1.0, 0.08, dur) { EasingFunction = easeY };
                DoubleAnimation sy = new DoubleAnimation(1.0, 0.08, dur) { EasingFunction = easeY };
                DoubleAnimation rt = new DoubleAnimation(0, 3.5, dur) { EasingFunction = easeX };

                ay.Completed += delegate
                {
                    canvas.Children.Remove(ghost);
                    canvas.Clip = null;
                    PlayWarmChime();

                    double landY = wa.Bottom - stage.Top - 2;
                    ShowStickyAnchor(canvas, endX, landY, _onSpawnNote, delegate
                    {
                        stage.Close();
                        Close();
                    });
                };

                tr.BeginAnimation(TranslateTransform.XProperty, ax);
                tr.BeginAnimation(TranslateTransform.YProperty, ay);
                sc.BeginAnimation(ScaleTransform.ScaleXProperty, sx);
                sc.BeginAnimation(ScaleTransform.ScaleYProperty, sy);
                rot.BeginAnimation(RotateTransform.AngleProperty, rt);
            }

            private static void ShowStickyAnchor(Canvas canvas, double cx, double cy, Action onSpawnNote, Action onStageDone)
            {
                Ellipse ring = new Ellipse
                {
                    Width = 14,
                    Height = 14,
                    Stroke = new SolidColorBrush(Color.FromRgb(255, 196, 36)),
                    StrokeThickness = 2.5,
                    Fill = new SolidColorBrush(Color.FromArgb(70, 46, 125, 210)),
                    RenderTransformOrigin = new Point(0.5, 0.5)
                };
                ScaleTransform rSc = new ScaleTransform(0.6, 0.6);
                ring.RenderTransform = rSc;
                Canvas.SetLeft(ring, cx - 7);
                Canvas.SetTop(ring, cy - 7);
                canvas.Children.Add(ring);

                Duration rDur = new Duration(TimeSpan.FromMilliseconds(340));
                CubicEase rEase = new CubicEase { EasingMode = EasingMode.EaseOut };
                rSc.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.6, 2.8, rDur) { EasingFunction = rEase });
                rSc.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.6, 2.8, rDur) { EasingFunction = rEase });
                ring.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1.0, 0.0, rDur) { EasingFunction = rEase });

                DispatcherTimer noteTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(90) };
                noteTimer.Tick += delegate
                {
                    noteTimer.Stop();
                    if (onSpawnNote != null) onSpawnNote();
                };
                noteTimer.Start();

                StackPanel bubbleWrap = new StackPanel
                {
                    HorizontalAlignment = HorizontalAlignment.Center,
                    RenderTransformOrigin = new Point(0.5, 1.0),
                    Opacity = 0.0
                };
                ScaleTransform bSc = new ScaleTransform(0.55, 0.55);
                TranslateTransform bTr = new TranslateTransform(0, 8);
                TransformGroup bTg = new TransformGroup();
                bTg.Children.Add(bSc);
                bTg.Children.Add(bTr);
                bubbleWrap.RenderTransform = bTg;

                StackPanel inner = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                inner.Children.Add(new System.Windows.Controls.Image
                {
                    Source = LoadExeIcon(24),
                    Width = 16,
                    Height = 16,
                    Margin = new Thickness(0, 0, 6, 0)
                });
                inner.Children.Add(new TextBlock
                {
                    Text = "K-Note",
                    FontFamily = new FontFamily("Malgun Gothic"),
                    FontSize = 11.5,
                    FontWeight = FontWeights.Bold,
                    Foreground = new SolidColorBrush(Color.FromRgb(24, 38, 60)),
                    VerticalAlignment = VerticalAlignment.Center
                });

                Color borderCol = Color.FromRgb(228, 200, 108);
                Border pill = new Border
                {
                    CornerRadius = new CornerRadius(7),
                    Background = new SolidColorBrush(Color.FromRgb(255, 250, 224)),
                    BorderBrush = new SolidColorBrush(borderCol),
                    BorderThickness = new Thickness(1.3),
                    Padding = new Thickness(10, 5, 11, 5),
                    Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 10, ShadowDepth = 2, Opacity = 0.22 },
                    Child = inner
                };

                Polygon pointer = new Polygon
                {
                    Points = new PointCollection { new Point(0, 0), new Point(10, 0), new Point(5, 6) },
                    Fill = new SolidColorBrush(borderCol),
                    HorizontalAlignment = HorizontalAlignment.Center
                };

                bubbleWrap.Children.Add(pill);
                bubbleWrap.Children.Add(pointer);
                bubbleWrap.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
                double bw = bubbleWrap.DesiredSize.Width;
                double bh = bubbleWrap.DesiredSize.Height;

                Canvas.SetLeft(bubbleWrap, cx - bw / 2.0);
                Canvas.SetTop(bubbleWrap, cy - bh - 5);
                canvas.Children.Add(bubbleWrap);

                Duration popDur = new Duration(TimeSpan.FromMilliseconds(240));
                BackEase popSpring = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.65 };
                bubbleWrap.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, new Duration(TimeSpan.FromMilliseconds(140))));
                bSc.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.55, 1.0, popDur) { EasingFunction = popSpring });
                bSc.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.55, 1.0, popDur) { EasingFunction = popSpring });
                bTr.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(8.0, 0.0, popDur) { EasingFunction = popSpring });

                DispatcherTimer holdTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1250) };
                holdTimer.Tick += delegate
                {
                    holdTimer.Stop();
                    Duration outDur = new Duration(TimeSpan.FromMilliseconds(240));
                    CubicEase outEase = new CubicEase { EasingMode = EasingMode.EaseIn };
                    bTr.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0.0, -5.0, outDur) { EasingFunction = outEase });
                    DoubleAnimation fadeOut = new DoubleAnimation(1.0, 0.0, outDur) { EasingFunction = outEase };
                    fadeOut.Completed += delegate { if (onStageDone != null) onStageDone(); };
                    bubbleWrap.BeginAnimation(UIElement.OpacityProperty, fadeOut);
                };
                holdTimer.Start();
            }
        }
    }
}
