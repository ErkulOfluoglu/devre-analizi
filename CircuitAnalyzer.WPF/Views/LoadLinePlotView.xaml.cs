using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using CircuitAnalyzer.WPF.Services;
using ScottPlot;

namespace CircuitAnalyzer.WPF.Views
{
    /// <summary>
    /// Genel yük doğrusu ve çalışma noktası grafiği (ScottPlot 5):
    /// Eleman I–V karakteristiği (düz vurgu eğrisi), Thevenin / akım kaynağı yük doğrusu
    /// (kutu içine kırpılmış kesikli doğru), tepe/çukur işaretçileri ve kararlı/kararsız
    /// çalışma noktalarını (Q1, Q2, Q3…) çizer. İleride BJT Q-noktası grafiği de bunu kullanır.
    /// </summary>
    public partial class LoadLinePlotView : UserControl
    {
        public event EventHandler? EnlargeClicked;

        private LoadLineDto? _data;
        private string _xLabel = "V_D (V)";
        private string _yLabel = "I_D (mA)";
        private string _xSymbol = "V_D";
        private string _ySymbol = "I_D";
        private double _currentScale = 1e3;
        private string _currentUnit = "mA";
        private ScottPlot.Plottables.Crosshair? _crosshair;
        private (double VMin, double VMax, double IMin, double IMax) _axisBounds;
        private bool _builtForSize;

        public bool IsEnlarged
        {
            get => BtnEnlarge.Visibility == Visibility.Collapsed;
            set
            {
                BtnEnlarge.Visibility = value ? Visibility.Collapsed : Visibility.Visible;
                // Büyütülmüş pencerenin kendi başlığı var; kart başlığı iki kez görünmesin
                TxtHeaderTitle.Visibility = value ? Visibility.Collapsed : Visibility.Visible;
            }
        }

        public LoadLinePlotView()
        {
            InitializeComponent();
            Loaded += OnLoaded;
            Unloaded += OnUnloaded;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            ThemeManager.ThemeChanged += OnThemeChanged;
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            ThemeManager.ThemeChanged -= OnThemeChanged;
        }

        private void OnThemeChanged(object? sender, EventArgs e)
        {
            if (_data != null)
                RenderPlot();
        }

        /// <summary>Yük doğrusu verisini yükler; eksen başlıkları tünel diyot varsayılanıdır, BJT için değiştirilebilir.</summary>
        public void LoadData(
            LoadLineDto data,
            string xLabel = "V_D (V)",
            string yLabel = "I_D (mA)",
            string xSymbol = "V_D",
            string ySymbol = "I_D",
            double currentScale = 1e3,
            string currentUnit = "mA")
        {
            _data = data;
            if (data == null)
                return;

            _xLabel = xLabel;
            _yLabel = yLabel;
            _xSymbol = xSymbol;
            _ySymbol = ySymbol;
            _currentScale = currentScale > 0 ? currentScale : 1e3;
            _currentUnit = string.IsNullOrEmpty(currentUnit) ? "mA" : currentUnit;

            TxtSummaryInfo.Text = FormatSubtitle(data);
            SubscriptText.Apply(TxtSummaryInfo);

            string? offAxis = FormatOffAxisVthNote(data);
            if (!string.IsNullOrEmpty(offAxis))
            {
                TxtOffAxisNote.Text = offAxis;
                SubscriptText.Apply(TxtOffAxisNote);
                TxtOffAxisNote.Visibility = Visibility.Visible;
            }
            else
            {
                TxtOffAxisNote.Text = "";
                TxtOffAxisNote.Visibility = Visibility.Collapsed;
            }

            RenderPlot();
        }

        private void RenderPlot()
        {
            if (_data == null)
                return;

            double w = PlotMarkers.DataWidthPx(PlotLoadLine.ActualWidth);
            double h = PlotMarkers.DataHeightPx(PlotLoadLine.ActualHeight);
            _builtForSize = w > 0 && h > 0;
            _axisBounds = ResolveBounds(_data);
            _crosshair = BuildPlot(
                PlotLoadLine.Plot, _data, _xLabel, _yLabel, _currentScale, w, h, GetThemeColor);
            PlotLoadLine.Refresh();
        }

        private void PlotLoadLine_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (!_builtForSize && _data != null)
                RenderPlot();
        }

        /// <summary>Gerilimi kitap biçiminde (1 mV–999 V arası doğrudan V, ondalık virgülüyle) biçimlendirir.</summary>
        internal static string FormatVoltage(double v)
        {
            if (!double.IsFinite(v))
                return "— V";
            double abs = Math.Abs(v);
            if (abs < 1e-15)
                return "0 V";
            if (abs >= 1e-3 && abs < 1000)
                return $"{TurkishNumber.FormatDisplay(v, "G4")} V";
            return EngFormat.Format(v, "V");
        }

        /// <summary>Kart alt başlığı: Thevenin eşdeğeri (veya akım kaynağı notu) ve seçilen çalışma noktası Q.</summary>
        internal static string FormatSubtitle(LoadLineDto data)
        {
            var parts = new List<string>();
            if (data.RTh is { } rth && double.IsFinite(rth) && data.VTh is { } vth && double.IsFinite(vth))
            {
                parts.Add($"V_th = {FormatVoltage(vth)}");
                parts.Add($"R_th = {EngFormat.Format(rth, "Ω")}");
            }
            else
            {
                parts.Add("akım kaynağıyla sürülüyor");
            }

            if (data.Points is { Count: > 0 } && data.Chosen >= 0 && data.Chosen < data.Points.Count)
            {
                var q = data.Points[data.Chosen];
                parts.Add($"Q = {FormatVoltage(q.V)}, {EngFormat.Format(q.I, "A")}");
            }

            return string.Join(" | ", parts);
        }

        /// <summary>V_th eksen aralığı dışındaysa gösterilecek kısa not; içerideyse veya R_th sonsuzsa null.</summary>
        internal static string? FormatOffAxisVthNote(LoadLineDto data)
        {
            if (data.RTh == null || !double.IsFinite(data.RTh.Value)
                || data.VTh is not { } vth || !double.IsFinite(vth))
                return null;

            var (vMin, vMax, _, _) = ResolveBounds(data);
            double eps = Math.Max(1e-9, (vMax - vMin) * 1e-6);
            if (vth < vMin - eps || vth > vMax + eps)
                return $"V_th = {FormatVoltage(vth)} (grafiğin dışında)";
            return null;
        }

        /// <summary>Eksen sınırlarını SI (V, A) cinsinden çözer; eksik/bozuksa eğriden ve noktalardan türetir.</summary>
        internal static (double VMin, double VMax, double IMin, double IMax) ResolveBounds(LoadLineDto data)
        {
            bool validV = double.IsFinite(data.VMin) && double.IsFinite(data.VMax) && data.VMax > data.VMin;
            bool validI = double.IsFinite(data.IMin) && double.IsFinite(data.IMax) && data.IMax > data.IMin;
            if (validV && validI)
                return (data.VMin, data.VMax, data.IMin, data.IMax);

            var vs = new List<double>();
            var isList = new List<double>();
            if (data.Curve != null)
            {
                foreach (var c in data.Curve)
                {
                    if (double.IsFinite(c.V)) vs.Add(c.V);
                    if (double.IsFinite(c.I)) isList.Add(c.I);
                }
            }
            if (data.Points != null)
            {
                foreach (var p in data.Points)
                {
                    if (double.IsFinite(p.V)) vs.Add(p.V);
                    if (double.IsFinite(p.I)) isList.Add(p.I);
                }
            }

            double vMin = validV ? data.VMin : (vs.Count > 0 ? vs.Min() : 0.0);
            double vMax = validV ? data.VMax : (vs.Count > 0 ? vs.Max() : 1.0);
            if (vMax <= vMin) { vMin -= 0.1; vMax += 0.9; }

            double iMin = validI ? data.IMin : (isList.Count > 0 ? isList.Min() : 0.0);
            double iMax = validI ? data.IMax : (isList.Count > 0 ? isList.Max() : 0.01);
            if (iMax <= iMin) { iMin -= 0.001; iMax += 0.01; }

            return (vMin, vMax, iMin, iMax);
        }

        /// <summary>
        /// Yük doğrusunu (I = i_sc − V / r_th; r_th null ise yatay I = i_sc) grafik kutusuna kırpar.
        /// V_th çok uzakta olsa bile eksenler bozulmadan doğru tam kutu kenarlarında kesilir.
        /// </summary>
        internal static ((double V, double I) Start, (double V, double I) End)? ClipLoadLine(
            double iSc, double? rTh, double vMin, double vMax, double iMin, double iMax)
        {
            if (!double.IsFinite(iSc) || vMax <= vMin || iMax <= iMin)
                return null;

            double iTol = Math.Max(1e-12, (iMax - iMin) * 1e-9);
            if (rTh == null || !double.IsFinite(rTh.Value))
            {
                if (iSc < iMin - iTol || iSc > iMax + iTol)
                    return null;
                double clampedI = Math.Clamp(iSc, iMin, iMax);
                return ((vMin, clampedI), (vMax, clampedI));
            }

            double r = rTh.Value;
            if (Math.Abs(r) < 1e-15)
                return null;

            // r > 0 için I(V) azalandır: iMin ≤ iSc − V/r ≤ iMax ⇔ (iSc − iMax)·r ≤ V ≤ (iSc − iMin)·r
            double vAtIMax = (iSc - iMax) * r;
            double vAtIMin = (iSc - iMin) * r;
            double vBoxLo = Math.Min(vAtIMax, vAtIMin);
            double vBoxHi = Math.Max(vAtIMax, vAtIMin);

            double vLo = Math.Max(vMin, vBoxLo);
            double vHi = Math.Min(vMax, vBoxHi);
            double vTol = Math.Max(1e-12, (vMax - vMin) * 1e-9);
            if (vLo > vHi + vTol)
                return null;

            vLo = Math.Clamp(vLo, vMin, vMax);
            vHi = Math.Clamp(vHi, vMin, vMax);
            double iLo = iSc - vLo / r;
            double iHi = iSc - vHi / r;
            return ((vLo, iLo), (vHi, iHi));
        }

        /// <summary>
        /// Yük doğrusu grafiğini verilen <paramref name="plot"/>'a kurar.
        /// Ekrandaki kontrol uygulama temasının, yazdırma ise açık temanın renkleriyle çağırır.
        /// </summary>
        internal static ScottPlot.Plottables.Crosshair BuildPlot(
            Plot plot,
            LoadLineDto data,
            string xLabel,
            string yLabel,
            double currentScale,
            double dataWidth,
            double dataHeight,
            Func<string, ScottPlot.Color> color)
        {
            plot.Clear();

            var bgCol = color("Brush.Bg.Surface");
            var textCol = color("Brush.Text.Primary");
            var subTextCol = color("Brush.Text.Secondary");
            var gridCol = color("Brush.Border.Default");
            var curveCol = color("Brush.Accent");
            var okCol = color("Brush.Success");
            var dangerCol = color("Brush.Error");
            var warnCol = color("Brush.Warning");

            plot.FigureBackground.Color = bgCol;
            plot.DataBackground.Color = bgCol;
            plot.Axes.Color(subTextCol);
            plot.Grid.MajorLineColor = gridCol;

            var (vMin, vMax, iMin, iMax) = ResolveBounds(data);
            double iMinS = iMin * currentScale;
            double iMaxS = iMax * currentScale;
            double vSpan = Math.Max(1e-9, vMax - vMin);
            double iSpanS = Math.Max(1e-9, iMaxS - iMinS);

            // Sıfır eksen çizgileri (aralık içindeyse)
            if (vMin < 0 && vMax > 0)
            {
                var v0 = plot.Add.VerticalLine(0);
                v0.Color = gridCol;
                v0.LineWidth = 1f;
            }
            if (iMinS < 0 && iMaxS > 0)
            {
                var i0 = plot.Add.HorizontalLine(0);
                i0.Color = gridCol;
                i0.LineWidth = 1f;
            }

            // 1. Eleman karakteristiği (düz vurgu çizgisi)
            if (data.Curve is { Count: >= 2 })
            {
                var valid = data.Curve.Where(c => double.IsFinite(c.V) && double.IsFinite(c.I)).ToList();
                if (valid.Count >= 2)
                {
                    double[] xs = valid.Select(c => c.V).ToArray();
                    double[] ys = valid.Select(c => c.I * currentScale).ToArray();
                    var curve = plot.Add.Scatter(xs, ys, curveCol);
                    curve.LineWidth = 2.5f;
                    curve.MarkerSize = 0;
                }
            }

            // 2. Yük doğrusu (kutu içine kırpılmış kesikli doğru)
            var clipped = ClipLoadLine(data.ISc, data.RTh, vMin, vMax, iMin, iMax);
            if (clipped is { } seg)
            {
                var ll = plot.Add.Scatter(
                    new[] { seg.Start.V, seg.End.V },
                    new[] { seg.Start.I * currentScale, seg.End.I * currentScale },
                    subTextCol);
                ll.LineWidth = 2f;
                ll.LinePattern = ScottPlot.LinePattern.Dashed;
                ll.MarkerSize = 0;
            }

            // 3. Tepe ve çukur işaretçileri
            if (data.Peak is { } pk && double.IsFinite(pk.V) && double.IsFinite(pk.I))
            {
                double py = pk.I * currentScale;
                var m = plot.Add.Marker(pk.V, py, MarkerShape.FilledCircle, size: 6, color: curveCol);
                m.MarkerLineColor = bgCol;
                m.MarkerLineWidth = 1.2f;

                // Kısa ad ve tepenin SOL üstü: çalışma noktası etiketleri sağ üste yazılır, tepeye yakın
                // Q1 etiketiyle çakışmasın (değerler başlıkta ve anlatımda zaten var)
                var lbl = plot.Add.Text("Tepe", pk.V, py);
                lbl.LabelFontSize = 10.5f;
                lbl.LabelFontColor = subTextCol;
                lbl.LabelBackgroundColor = bgCol;
                lbl.LabelAlignment = py > iMaxS - iSpanS * 0.14 ? Alignment.UpperRight : Alignment.LowerRight;
                lbl.LabelOffsetX = -6;
                lbl.LabelOffsetY = py > iMaxS - iSpanS * 0.14 ? 6 : -6;
            }

            if (data.Valley is { } vl && double.IsFinite(vl.V) && double.IsFinite(vl.I))
            {
                double vy = vl.I * currentScale;
                var m = plot.Add.Marker(vl.V, vy, MarkerShape.FilledCircle, size: 6, color: curveCol);
                m.MarkerLineColor = bgCol;
                m.MarkerLineWidth = 1.2f;

                var lbl = plot.Add.Text("Çukur", vl.V, vy);
                lbl.LabelFontSize = 10.5f;
                lbl.LabelFontColor = subTextCol;
                lbl.LabelBackgroundColor = bgCol;
                lbl.LabelAlignment = vy < iMinS + iSpanS * 0.16 ? Alignment.LowerCenter : Alignment.UpperCenter;
                lbl.LabelOffsetY = vy < iMinS + iSpanS * 0.16 ? -6 : 6;
            }

            // 4. Çalışma noktaları (Q1, Q2, Q3…): kararlı dolu yeşil, kararsız içi boş kırmızı, belirsiz uyarı
            if (data.Points is { Count: > 0 })
            {
                for (int idx = 0; idx < data.Points.Count; idx++)
                {
                    var pt = data.Points[idx];
                    if (!double.IsFinite(pt.V) || !double.IsFinite(pt.I))
                        continue;

                    double px = pt.V;
                    double py = pt.I * currentScale;
                    bool isChosen = idx == data.Chosen;
                    float markerSize = isChosen ? 10f : 8f;

                    ScottPlot.Color ptCol = pt.Stable switch
                    {
                        true => okCol,
                        false => dangerCol,
                        null => warnCol,
                    };

                    if (pt.Stable == false)
                    {
                        // Kararsız nokta: eğri içinden geçmesin diye zemin dolgusu üstüne içi boş halka
                        var core = plot.Add.Marker(px, py, MarkerShape.FilledCircle, size: markerSize - 1f, color: bgCol);
                        core.MarkerLineWidth = 0;
                        var ring = plot.Add.Marker(px, py, MarkerShape.OpenCircle, size: markerSize, color: ptCol);
                        ring.MarkerLineWidth = 2.2f;
                    }
                    else
                    {
                        var dot = plot.Add.Marker(px, py, MarkerShape.FilledCircle, size: markerSize, color: ptCol);
                        dot.MarkerLineColor = bgCol;
                        dot.MarkerLineWidth = 1.5f;
                    }

                    if (isChosen)
                    {
                        // Seçilen çalışma noktası için dış vurgu halkası
                        var halo = plot.Add.Marker(px, py, MarkerShape.OpenCircle, size: 16f, color: ptCol);
                        halo.MarkerLineWidth = 2f;
                    }

                    string baseName = string.IsNullOrWhiteSpace(pt.Name) ? $"Q{idx + 1}" : pt.Name.Trim();
                    string labelText = isChosen && !string.Equals(baseName, "Q", StringComparison.OrdinalIgnoreCase)
                        ? $"{baseName} (Q)"
                        : baseName;

                    bool nearRight = px > vMax - vSpan * 0.18;
                    bool nearTop = py > iMaxS - iSpanS * 0.16;

                    var qLbl = plot.Add.Text(labelText, px, py);
                    qLbl.LabelFontSize = isChosen ? 12f : 11f;
                    qLbl.LabelBold = isChosen;
                    qLbl.LabelFontColor = isChosen ? textCol : ptCol;
                    qLbl.LabelBackgroundColor = bgCol;
                    qLbl.LabelBorderColor = isChosen ? ptCol : gridCol;
                    qLbl.LabelBorderWidth = isChosen ? 1.2f : 0.8f;
                    qLbl.LabelBorderRadius = 4;
                    qLbl.LabelPadding = 3f;
                    qLbl.LabelAlignment = (nearRight, nearTop) switch
                    {
                        (true, true) => Alignment.UpperRight,
                        (true, false) => Alignment.LowerRight,
                        (false, true) => Alignment.UpperLeft,
                        (false, false) => Alignment.LowerLeft,
                    };
                    qLbl.LabelOffsetX = nearRight ? -8 : 8;
                    qLbl.LabelOffsetY = nearTop ? 8 : -8;
                    if (pt.Stable == false && !nearTop)
                    {
                        // Kararsız orta nokta Q1'e çok yakındır: etiketi sol alta yazılır, Q1 etiketini örtmesin
                        // (orası inen eğrinin ve yük doğrusunun altında, boş kalan bölge)
                        qLbl.LabelAlignment = Alignment.UpperRight;
                        qLbl.LabelOffsetX = -8;
                        qLbl.LabelOffsetY = 8;
                    }
                }
            }

            plot.Axes.SetLimits(vMin, vMax, iMinS, iMaxS);
            plot.Title("");
            // Grafik kütüphanesi alt simge çizemez: "V_D" → "VD" (Zener Aralığı grafiğindeki gibi)
            plot.XLabel(SubscriptText.Plain(xLabel));
            plot.YLabel(SubscriptText.Plain(yLabel));

            PlotMarkers.ApplyBottomTicks(plot, vMin, vMax, dataWidth);
            PlotMarkers.ApplyLeftTicks(plot);

            var crosshair = plot.Add.Crosshair(0, 0);
            crosshair.IsVisible = false;
            crosshair.LineColor = curveCol;
            crosshair.LinePattern = ScottPlot.LinePattern.Dotted;
            return crosshair;
        }

        private static ScottPlot.Color GetThemeColor(string resourceKey)
        {
            if (Application.Current?.TryFindResource(resourceKey) is SolidColorBrush b)
            {
                var c = b.Color;
                return new ScottPlot.Color(c.R, c.G, c.B, c.A);
            }
            return new ScottPlot.Color(128, 128, 128);
        }

        private void PlotLoadLine_MouseMove(object sender, MouseEventArgs e)
        {
            if (_data == null || _crosshair == null)
                return;

            // Ekran ölçeği (%125/%150) hesaba katılır; bkz. PlotMouse.
            var coords = PlotLoadLine.Plot.GetCoordinates(PlotMouse.ToPlotPixel(PlotLoadLine, e));
            double vMin = _axisBounds.VMin;
            double vMax = _axisBounds.VMax;
            double iMinS = _axisBounds.IMin * _currentScale;
            double iMaxS = _axisBounds.IMax * _currentScale;

            if (!double.IsFinite(coords.X) || !double.IsFinite(coords.Y)
                || coords.X < vMin || coords.X > vMax
                || coords.Y < iMinS || coords.Y > iMaxS)
            {
                _crosshair.IsVisible = false;
                PlotLoadLine.Refresh();
                TxtHover.Text = "";
                return;
            }

            _crosshair.Position = new ScottPlot.Coordinates(coords.X, coords.Y);
            _crosshair.IsVisible = true;
            PlotLoadLine.Refresh();

            TxtHover.Text = $"{_xSymbol} = {TurkishNumber.FormatDisplay(coords.X, "G4")} V, {_ySymbol} = {TurkishNumber.FormatDisplay(coords.Y, "G4")} {_currentUnit}";
            SubscriptText.Apply(TxtHover);
        }

        private void PlotLoadLine_MouseLeave(object sender, MouseEventArgs e)
        {
            if (_crosshair != null)
            {
                _crosshair.IsVisible = false;
                PlotLoadLine.Refresh();
            }
            TxtHover.Text = "";
        }

        private void BtnEnlarge_Click(object sender, RoutedEventArgs e)
        {
            EnlargeClicked?.Invoke(this, EventArgs.Empty);
        }
    }
}
