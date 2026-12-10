using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using CircuitAnalyzer.WPF.Services;
using CircuitAnalyzer.WPF.Themes;
using Path = System.Windows.Shapes.Path;

namespace CircuitAnalyzer.WPF.Views
{
    /// <summary>
    /// Açılış ekranının çizimi (480×320): osiloskop logosu belirir, ışın ucu soldan sağa koşup dalgayı
    /// çizer, dalga parlar, sonra program adı gelir. Her kare tek bir zaman değerinden (saniye)
    /// yeniden kurulur; böylece "animasyon kapalı" hâli ve ekran testi aynı kodla son kareyi çizer.
    /// Uygulama kaynaklarına (tema sözlüğü) dokunmaz: ayrı iş parçacığında da çalışabilmeli.
    /// </summary>
    internal sealed class SplashVisual : Canvas
    {
        public const double CardWidth = 480;
        public const double CardHeight = 320;

        /// <summary>Animasyonun son karesinin zamanı (s); sonrası çözücü hazır olana kadar sabit kalır.</summary>
        public const double AnimationEnd = 2.2;


        // Dalganın logo koordinatlarındaki (256×256) eğrisi: logo.svg ile aynı noktalar
        private static readonly IReadOnlyList<Point> WavePoints = BuildWave();
        private static readonly double[] Cumulative = BuildCumulative(WavePoints);

        private readonly Canvas _logo = new() { Width = 256, Height = 256 };
        private readonly Path _grid;
        private readonly Path _traceGlow;
        private readonly Path _trace;
        private readonly Ellipse _headGlow;
        private readonly Ellipse _head;
        private readonly Canvas _text = new() { Width = CardWidth, Height = CardHeight };

        public SplashVisual(bool dark)
        {
            Width = CardWidth;
            Height = CardHeight;
            ClipToBounds = true;

            Color card = dark ? SplashPalette.DarkCard : SplashPalette.LightCard;
            Color border = dark ? SplashPalette.DarkBorder : SplashPalette.LightBorder;
            Color title = dark ? SplashPalette.DarkTitle : SplashPalette.LightTitle;
            Color subtitle = dark ? SplashPalette.DarkSubtitle : SplashPalette.LightSubtitle;

            // Kart: ince kenar açık masaüstünde de kartın sınırını belli eder
            Children.Add(new Border
            {
                Width = CardWidth,
                Height = CardHeight,
                CornerRadius = new CornerRadius(18),
                Background = Frozen(card),
                BorderBrush = Frozen(border),
                BorderThickness = new Thickness(1)
            });

            // ── Logo (logo.svg'nin vektör karşılığı) ──
            _logo.Children.Add(Rect(4, 4, 248, 248, 58, Frozen(SplashPalette.Edge), null, 0));
            _logo.Children.Add(Rect(9, 9, 238, 238, 53, Frozen(SplashPalette.LogoBackground), null, 0));
            _logo.Children.Add(Rect(44, 60, 168, 136, 26, null, Frozen(SplashPalette.Grid), 10));
            _grid = new Path
            {
                Data = Geometry.Parse("M86 60 V196 M128 60 V196 M170 60 V196 M44 105 H212 M44 151 H212"),
                Stroke = Frozen(SplashPalette.Grid),
                StrokeThickness = 5
            };
            _logo.Children.Add(_grid);

            // Parlama: SVG'deki feGaussianBlur(7) yerine bulanıklık efekti; altta kalın, yarı saydam iz
            _traceGlow = new Path
            {
                Stroke = Frozen(SplashPalette.Trace),
                StrokeThickness = 22,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Effect = new BlurEffect { Radius = 18, KernelType = KernelType.Gaussian }
            };
            _trace = new Path
            {
                Stroke = Frozen(SplashPalette.Trace),
                StrokeThickness = 14,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round
            };
            _headGlow = new Ellipse
            {
                Width = 36,
                Height = 36,
                Fill = Frozen(SplashPalette.Trace),
                Opacity = 0.45,
                Effect = new BlurEffect { Radius = 18, KernelType = KernelType.Gaussian }
            };
            _head = new Ellipse { Width = 18, Height = 18, Fill = Frozen(SplashPalette.Head) };
            _logo.Children.Add(_traceGlow);
            _logo.Children.Add(_trace);
            _logo.Children.Add(_headGlow);
            _logo.Children.Add(_head);
            Children.Add(_logo);

            // ── Program adı ve alt satır (SVG önizlemesindeki taban çizgileri: 252 ve 280) ──
            AddCenteredText("Devre Analizi", 30, FontWeights.SemiBold, title, 252);
            AddCenteredText("Çözücü hazırlanıyor…", 13, FontWeights.Normal, subtitle, 280);
            Children.Add(_text);

            Render(0);
        }

        /// <summary>t anındaki kareyi kurar (önizleme betiğindeki zaman çizelgesinin aynısı).</summary>
        public void Render(double t)
        {
            double pBg = Ease(Phase(t, 0.00, 0.35));
            double pGrid = Ease(Phase(t, 0.25, 0.60));
            double pTrace = Ease(Phase(t, 0.55, 1.55));
            double pGlow = Ease(Phase(t, 1.40, 1.90));
            double pText = Ease(Phase(t, 1.60, 2.20));

            // Logo hafifçe büyüyerek belirir; 256'lık logo kartta 0,62 ölçekle, merkezi (240, 112)
            double scale = 0.62 * (0.92 + 0.08 * pBg);
            _logo.RenderTransform = new MatrixTransform(
                scale, 0, 0, scale, CardWidth / 2 - 128 * scale, 112 - 128 * scale);
            _logo.Opacity = pBg;
            _grid.Opacity = pGrid;

            if (pTrace > 0)
            {
                var (geometry, head) = WavePrefix(pTrace);
                _traceGlow.Data = geometry;
                _trace.Data = geometry;
                _traceGlow.Opacity = 0.25 + 0.30 * pGlow;
                SetCenter(_headGlow, head);
                SetCenter(_head, head);
                _traceGlow.Visibility = _trace.Visibility = Visibility.Visible;
                _headGlow.Visibility = _head.Visibility = Visibility.Visible;
            }
            else
            {
                _traceGlow.Visibility = _trace.Visibility = Visibility.Hidden;
                _headGlow.Visibility = _head.Visibility = Visibility.Hidden;
            }

            _text.Opacity = pText;
            _text.RenderTransform = new TranslateTransform(0, 8 * (1 - pText));
        }

        /// <summary>Dalganın baştan f oranındaki kısmı ve ışın ucunun yeri (yay uzunluğuna göre).</summary>
        private static (Geometry, Point) WavePrefix(double f)
        {
            double target = Cumulative[^1] * f;
            var pts = new List<Point> { WavePoints[0] };
            for (int i = 1; i < WavePoints.Count; i++)
            {
                if (Cumulative[i] <= target)
                {
                    pts.Add(WavePoints[i]);
                    continue;
                }
                double seg = Cumulative[i] - Cumulative[i - 1];
                double k = seg > 0 ? (target - Cumulative[i - 1]) / seg : 0;
                Point a = WavePoints[i - 1], b = WavePoints[i];
                pts.Add(new Point(a.X + k * (b.X - a.X), a.Y + k * (b.Y - a.Y)));
                break;
            }

            var geometry = new StreamGeometry();
            using (var ctx = geometry.Open())
            {
                ctx.BeginFigure(pts[0], false, false);
                ctx.PolyLineTo(pts.GetRange(1, pts.Count - 1), true, true);
            }
            geometry.Freeze();
            return (geometry, pts[^1]);
        }

        private static List<Point> BuildWave()
        {
            var pts = new List<Point> { new(34, 128), new(70, 128) };
            AddCubic(pts, new(70, 128), new(82, 128), new(86, 86), new(99, 86));
            AddCubic(pts, new(99, 86), new(112, 86), new(117, 110), new(128, 128));
            AddCubic(pts, new(128, 128), new(139, 146), new(144, 170), new(157, 170));
            AddCubic(pts, new(157, 170), new(170, 170), new(174, 128), new(186, 128));
            pts.Add(new Point(222, 128));
            return pts;
        }

        private static void AddCubic(List<Point> pts, Point p0, Point p1, Point p2, Point p3)
        {
            const int n = 40;
            for (int i = 1; i <= n; i++)
            {
                double t = (double)i / n, u = 1 - t;
                pts.Add(new Point(
                    u * u * u * p0.X + 3 * t * u * u * p1.X + 3 * t * t * u * p2.X + t * t * t * p3.X,
                    u * u * u * p0.Y + 3 * t * u * u * p1.Y + 3 * t * t * u * p2.Y + t * t * t * p3.Y));
            }
        }

        private static double[] BuildCumulative(IReadOnlyList<Point> pts)
        {
            var cum = new double[pts.Count];
            for (int i = 1; i < pts.Count; i++)
                cum[i] = cum[i - 1] + (pts[i] - pts[i - 1]).Length;
            return cum;
        }

        private void AddCenteredText(string text, double size, FontWeight weight, Color color, double baseline)
        {
            var typeface = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, weight, FontStretches.Normal);
            var block = new TextBlock
            {
                Text = text,
                FontFamily = typeface.FontFamily,
                FontSize = size,
                FontWeight = weight,
                Foreground = Frozen(color)
            };
            // Yazıyı SVG'deki gibi taban çizgisine oturt: üst kenar = taban − yazı tipinin taban mesafesi
            var formatted = new FormattedText(text, CultureInfo.GetCultureInfo("tr-TR"), FlowDirection.LeftToRight,
                typeface, size, block.Foreground, 1.0);
            SetLeft(block, CardWidth / 2 - formatted.WidthIncludingTrailingWhitespace / 2);
            SetTop(block, baseline - formatted.Baseline);
            _text.Children.Add(block);
        }

        private static Rectangle Rect(double x, double y, double w, double h, double r,
            Brush? fill, Brush? stroke, double strokeThickness)
        {
            var rect = new Rectangle
            {
                Width = w,
                Height = h,
                RadiusX = r,
                RadiusY = r,
                Fill = fill,
                Stroke = stroke,
                StrokeThickness = strokeThickness
            };
            // SVG'de kontur şeklin kenarının iki yanına taşar; WPF'te içe çizilir: dışa doğru yarım kontur aç
            double half = strokeThickness / 2;
            rect.Width += strokeThickness;
            rect.Height += strokeThickness;
            rect.RadiusX = rect.RadiusY = r + half;
            SetLeft(rect, x - half);
            SetTop(rect, y - half);
            return rect;
        }

        private static void SetCenter(FrameworkElement e, Point p)
        {
            SetLeft(e, p.X - e.Width / 2);
            SetTop(e, p.Y - e.Height / 2);
        }

        private static double Phase(double t, double a, double b) => Math.Clamp((t - a) / (b - a), 0, 1);
        private static double Ease(double x) => x * x * (3 - 2 * x);

        private static SolidColorBrush Frozen(Color c)
        {
            var b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        /// <summary>
        /// Ekran testi (--splash-shot klasör): iki temada birkaç anın karesini PNG olarak yazar.
        /// Açılış ekranı normal ekran testlerinde gösterilmediği için onu görmenin tek yolu budur.
        /// </summary>
        public static void WriteShots(string folder)
        {
            Directory.CreateDirectory(folder);
            foreach (bool dark in new[] { false, true })
            {
                foreach (double t in new[] { 0.3, 0.9, 1.3, 1.8, AnimationEnd })
                {
                    var v = new SplashVisual(dark);
                    v.Render(t);
                    v.Measure(new Size(CardWidth, CardHeight));
                    v.Arrange(new Rect(0, 0, CardWidth, CardHeight));
                    v.UpdateLayout();
                    var bmp = new RenderTargetBitmap(960, 640, 192, 192, PixelFormats.Pbgra32);
                    bmp.Render(v);
                    var enc = new PngBitmapEncoder();
                    enc.Frames.Add(BitmapFrame.Create(bmp));
                    string name = $"acilis-{(dark ? "koyu" : "acik")}-{t.ToString("0.00", CultureInfo.InvariantCulture)}.png";
                    using var fs = File.Create(System.IO.Path.Combine(folder, name));
                    enc.Save(fs);
                }
            }
        }
    }

    /// <summary>
    /// Açılış penceresi. Kendi STA iş parçacığında çalışır: ana pencere kurulurken (arayüz iş
    /// parçacığı meşgulken) animasyon takılmasın. Hiçbir hatası programın açılmasını engellemez.
    /// </summary>
    internal sealed class StartupSplash
    {
        private Dispatcher? _dispatcher;
        private Window? _window;
        private int _closing;

        private StartupSplash()
        {
        }

        /// <summary>Açılış ekranını başlatır; başlatılamazsa null (program açılmaya devam eder).</summary>
        public static StartupSplash? TryShow(bool dark, bool animate)
        {
            var splash = new StartupSplash();
            try
            {
                var thread = new Thread(() => splash.Run(dark, animate))
                {
                    IsBackground = true,   // program kapanırken bu iş parçacığı onu bekletmesin
                    Name = "Açılış ekranı"
                };
                thread.SetApartmentState(ApartmentState.STA);
                thread.Start();
                return splash;
            }
            catch (Exception ex)
            {
                CrashLog.Write(ex, "Açılış ekranı başlatılamadı");
                return null;
            }
        }

        private void Run(bool dark, bool animate)
        {
            try
            {
                _dispatcher = Dispatcher.CurrentDispatcher;
                var visual = new SplashVisual(dark);
                var window = new Window
                {
                    Title = "Devre Analizi",
                    WindowStyle = WindowStyle.None,
                    ResizeMode = ResizeMode.NoResize,
                    AllowsTransparency = true,
                    Background = Brushes.Transparent,
                    ShowInTaskbar = true,
                    SizeToContent = SizeToContent.WidthAndHeight,
                    WindowStartupLocation = WindowStartupLocation.CenterScreen,
                    Content = new Border
                    {
                        // Gölge için kenar payı; gölge kartın masaüstünden ayrılmasını sağlar
                        Margin = new Thickness(16),
                        Child = visual,
                        Effect = new DropShadowEffect { BlurRadius = 22, ShadowDepth = 3, Opacity = 0.35 }
                    }
                };
                try
                {
                    window.Icon = BitmapFrame.Create(new Uri(
                        "pack://application:,,,/CircuitAnalyzer;component/Assets/app.ico", UriKind.Absolute));
                }
                catch (Exception)
                {
                    // Simge yüklenemezse pencere simgesiz açılır; önemli değil
                }
                _window = window;

                if (animate)
                {
                    var clock = Stopwatch.StartNew();
                    EventHandler? tick = null;
                    tick = (_, _) =>
                    {
                        double t = clock.Elapsed.TotalSeconds;
                        visual.Render(Math.Min(t, SplashVisual.AnimationEnd));
                        if (t >= SplashVisual.AnimationEnd)
                            CompositionTarget.Rendering -= tick;   // son kare çizildi: boşuna kare üretme
                    };
                    CompositionTarget.Rendering += tick;
                }
                else
                {
                    // Windows animasyonları kapalı: doğrudan son kare
                    visual.Render(SplashVisual.AnimationEnd);
                }

                window.Show();
                if (Volatile.Read(ref _closing) == 1)
                {
                    // Ana pencere biz kurulurken hazır oldu: hemen kapan
                    CloseNow();
                    return;
                }
                Dispatcher.Run();
            }
            catch (Exception ex)
            {
                CrashLog.Write(ex, "Açılış ekranı");
                try { Dispatcher.CurrentDispatcher.InvokeShutdown(); } catch (Exception) { }
            }
        }

        /// <summary>Herhangi bir iş parçacığından çağrılabilir: kısa bir solmayla kapanır.</summary>
        public void Close(bool animate)
        {
            if (Interlocked.Exchange(ref _closing, 1) == 1)
                return;
            var d = _dispatcher;
            if (d == null)
                return;   // pencere daha kurulmadı: Run kurduktan sonra _closing'i görüp kapatır
            try
            {
                d.BeginInvoke(() =>
                {
                    if (_window == null || !animate)
                    {
                        CloseNow();
                        return;
                    }
                    var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(180));
                    fade.Completed += (_, _) => CloseNow();
                    _window.BeginAnimation(UIElement.OpacityProperty, fade);
                });
            }
            catch (Exception)
            {
                // İş parçacığı zaten kapandıysa yapacak bir şey yok
            }
        }

        private void CloseNow()
        {
            try
            {
                _window?.Close();
            }
            catch (Exception)
            {
            }
            finally
            {
                _window = null;
                Dispatcher.CurrentDispatcher.InvokeShutdown();
            }
        }
    }
}
