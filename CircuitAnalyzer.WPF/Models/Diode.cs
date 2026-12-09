using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using CircuitAnalyzer.WPF.Services;

namespace CircuitAnalyzer.WPF.Models
{
    /// <summary>
    /// Diyot modeli (eşik gerilimi / zener kırılma gerilimi / özel yarıiletken türleri).
    /// </summary>
    public enum DiodeModel
    {
        /// <summary>İdeal diyot (V_T = 0 V).</summary>
        Ideal,

        /// <summary>Silisyum diyot (V_T = 0,7 V).</summary>
        Si,

        /// <summary>Germanyum diyot (V_T = 0,3 V).</summary>
        Ge,

        /// <summary>Zener diyot (ters kırılma gerilimi V_Z).</summary>
        Zener,

        /// <summary>Işık yayan diyot (LED).</summary>
        Led,

        /// <summary>Kızılötesi LED (IR LED).</summary>
        IrLed,

        /// <summary>Schottky diyot.</summary>
        Schottky,

        /// <summary>Özel eşik gerilimli diyot (V_T kullanıcı tarafından girilir).</summary>
        Custom,

        /// <summary>Foto diyot (ışığa duyarlı ideal ders modeli).</summary>
        Photo,

        /// <summary>Tünel diyot (negatif direnç bölgeli karakteristik).</summary>
        Tunnel
    }

    /// <summary>LED rengi (ders notlarındaki standart eşik gerilimi ve maks. akım tablosu).</summary>
    public enum LedColor
    {
        Red,
        Yellow,
        Orange,
        Green,
        Blue
    }

    /// <summary>
    /// Tek bir LED rengi için ders notları tablo satırı (netlist kodu, Türkçe ad,
    /// V_F ve I_FM değerleri).
    /// </summary>
    public readonly record struct LedColorPreset(
        LedColor Color,
        string NetlistCode,
        string TurkishName,
        double ForwardVoltage,
        double MaxCurrent);

    /// <summary>
    /// Diyot devre elemanı (2 pinli, polar: Pins[0] = Anot, Pins[1] = Katot).
    ///
    /// Görsel yapısı (80×40 piksel, yatay konumda):
    ///
    ///                     Si
    ///   Pin0 (A)         |\|         Pin1 (K)
    ///     ●━━━━━━━━━━━━━━|/|━━━━━━━━━━━━●
    ///    (0,20)         (28..50)      (80,20)
    ///                     D1
    ///
    /// Netlist satırı:
    ///   D1 anot_düğümü katot_düğümü MODEL [parametreler]
    /// </summary>
    public class Diode : CircuitElement
    {
        private const double TotalWidth = 80;
        private const double TotalHeight = 40;
        private const double TriangleLeft = 28;
        private const double TriangleRight = 50;
        private const double HalfBodyHeight = 11;

        // Kaynak: ders notları LED tablosu (sabit fiziksel parıltı renkleri Themes/LedColors.cs içinde).
        private static readonly LedColorPreset[] LedPresetTable =
        {
            new(LedColor.Red,    "RED",    "kırmızı", 1.8, 0.015),
            new(LedColor.Yellow, "YELLOW", "sarı",    2.0, 0.015),
            new(LedColor.Orange, "ORANGE", "turuncu", 2.0, 0.015),
            new(LedColor.Green,  "GREEN",  "yeşil",   2.2, 0.015),
            new(LedColor.Blue,   "BLUE",   "mavi",    3.0, 0.030),
        };

        public static IReadOnlyList<LedColorPreset> LedPresets => LedPresetTable;

        public static LedColorPreset LedPreset(LedColor color) => color switch
        {
            LedColor.Yellow => LedPresetTable[1],
            LedColor.Orange => LedPresetTable[2],
            LedColor.Green  => LedPresetTable[3],
            LedColor.Blue   => LedPresetTable[4],
            _               => LedPresetTable[0],
        };

        public static bool TryParseLedColor(string? code, out LedColor color)
        {
            switch ((code ?? string.Empty).Trim().ToUpperInvariant())
            {
                case "RED":    color = LedColor.Red;    return true;
                case "YELLOW": color = LedColor.Yellow; return true;
                case "ORANGE": color = LedColor.Orange; return true;
                case "GREEN":  color = LedColor.Green;  return true;
                case "BLUE":   color = LedColor.Blue;   return true;
                default:       color = LedColor.Red;    return false;
            }
        }

        /// <summary>Model için varsayılan ileri eşik gerilimi V_F (volt).</summary>
        public static double DefaultForwardVoltage(DiodeModel model, LedColor ledColor = LedColor.Red) => model switch
        {
            DiodeModel.Led      => LedPreset(ledColor).ForwardVoltage,
            DiodeModel.IrLed    => 1.2,
            DiodeModel.Schottky => 0.3,
            DiodeModel.Custom   => 0.7,
            DiodeModel.Ge       => 0.3,
            DiodeModel.Ideal    => 0.0,
            _                   => 0.7,
        };

        /// <summary>Model için varsayılan maks. ileri akım I_FM (amper; yalnız LED'de tanımlı).</summary>
        public static double? DefaultForwardMaxCurrent(DiodeModel model, LedColor ledColor = LedColor.Red) =>
            model == DiodeModel.Led ? LedPreset(ledColor).MaxCurrent : null;

        /// <summary>
        /// Gövde merkezinden aşağıda, diyotun kendi yazısının (ad ya da döndürülmüşse Si/Ge)
        /// bittiği yer. Sonuç etiketleri bunun altına konur ki yazıyı örtmesin.
        /// </summary>
        public const double TextZoneBelow = HalfBodyHeight + 2 + 17;

        public DiodeModel Model { get; set; } = DiodeModel.Si;

        /// <summary>Zener kırılma gerilimi V_Z (volt, varsayılan 5,1 V).</summary>
        public double ZenerVoltage { get; set; } = 5.1;

        /// <summary>İsteğe bağlı maksimum zener akımı I_ZM (amper, null ise sınır kontrolü yapılmaz).</summary>
        public double? ZenerMaxCurrent { get; set; }

        /// <summary>LED rengi (yalnız LED modelinde kullanılır; varsayılan kırmızı).</summary>
        public LedColor LedColor { get; set; } = LedColor.Red;

        /// <summary>İleri eşik gerilimi V_F (volt; LED, IR LED, Schottky ve Özel modeller için).</summary>
        public double ForwardVoltage { get; set; } = 0.7;

        /// <summary>İsteğe bağlı maksimum ileri akım I_FM (amper; LED'de tablodan, diğerlerinde null).</summary>
        public double? ForwardMaxCurrent { get; set; }

        /// <summary>Tünel diyot örnek varsayılanları (ders notlarında sayı verilmediği için tipik değerler).</summary>
        public const double DefaultTunnelPeakCurrent = 0.01;
        public const double DefaultTunnelPeakVoltage = 0.1;
        public const double DefaultTunnelValleyCurrent = 0.001;
        public const double DefaultTunnelValleyVoltage = 0.4;
        public const double DefaultTunnelForwardVoltage = 0.6;

        /// <summary>Foto diyotta ışık var mı (true = aydınlık, ters yönde kısa devre).</summary>
        public bool PhotoLit { get; set; }

        /// <summary>Tünel diyot tepe akımı I_P (amper, varsayılan 10 mA).</summary>
        public double PeakCurrent { get; set; } = DefaultTunnelPeakCurrent;

        /// <summary>Tünel diyot tepe gerilimi V_P (volt, varsayılan 0,1 V).</summary>
        public double PeakVoltage { get; set; } = DefaultTunnelPeakVoltage;

        /// <summary>Tünel diyot çukur akımı I_V (amper, varsayılan 1 mA).</summary>
        public double ValleyCurrent { get; set; } = DefaultTunnelValleyCurrent;

        /// <summary>Tünel diyot çukur gerilimi V_V (volt, varsayılan 0,4 V).</summary>
        public double ValleyVoltage { get; set; } = DefaultTunnelValleyVoltage;

        /// <summary>Tünel diyot ileri gerilimi V_F: akımın yeniden I_P'ye ulaştığı nokta (volt, varsayılan 0,6 V).</summary>
        public double TunnelForwardVoltage { get; set; } = DefaultTunnelForwardVoltage;

        /// <summary>Ekranda gövde üstünde gösterilen model etiketi (Ideal için boş).</summary>
        public string ModelLabel => Model switch
        {
            DiodeModel.Si       => "Si",
            DiodeModel.Ge       => "Ge",
            DiodeModel.Zener    => $"Vz={TurkishNumber.Format(ZenerVoltage, "0.###")}V",
            DiodeModel.Led      => "LED",
            DiodeModel.IrLed    => "IR",
            DiodeModel.Schottky => "Schottky",
            DiodeModel.Custom   => $"Vt={TurkishNumber.Format(ForwardVoltage, "0.###")}V",
            // "☀" simgesi arayüz yazı tipinde boş halka gibi çiziliyordu; ışık durumu düz yazıyla gösterilir
            DiodeModel.Photo    => PhotoLit ? "Foto (ışık)" : "Foto",
            DiodeModel.Tunnel   => "Tünel",
            _                   => string.Empty
        };

        /// <summary>Netlist ve dosya kaydı için model kodu.</summary>
        public string NetlistModel => Model switch
        {
            DiodeModel.Ideal    => "IDEAL",
            DiodeModel.Ge       => "GE",
            DiodeModel.Zener    => "ZENER",
            DiodeModel.Led      => "LED",
            DiodeModel.IrLed    => "IRLED",
            DiodeModel.Schottky => "SCHOTTKY",
            DiodeModel.Custom   => "CUSTOM",
            DiodeModel.Photo    => "PHOTO",
            DiodeModel.Tunnel   => "TUNNEL",
            _                   => "SI"
        };

        public Diode() : this(DiodeModel.Si)
        {
        }

        public Diode(DiodeModel model)
        {
            Id = "D";
            Model = model;
            ForwardVoltage = DefaultForwardVoltage(model, LedColor);
            ForwardMaxCurrent = DefaultForwardMaxCurrent(model, LedColor);

            // Pin 0 = Anot (sol uç)
            // Pin 1 = Katot (sağ uç, çizgili taraf)
            Pins.Add(new Pin
            {
                Id = "A",
                RelativePosition = new Point(0, TotalHeight / 2),
                Owner = this
            });
            Pins.Add(new Pin
            {
                Id = "K",
                RelativePosition = new Point(TotalWidth, TotalHeight / 2),
                Owner = this
            });
        }

        public override UIElement CreateVisual()
        {
            var container = new Canvas
            {
                Width = TotalWidth,
                Height = TotalHeight,
                Background = Brushes.Transparent
            };

            double centerX = TotalWidth / 2;
            double centerY = TotalHeight / 2;

            // ── Sol bağlantı ucu (anot tarafı) ──
            var leftLead = new Line
            {
                X1 = 0, Y1 = centerY,
                X2 = TriangleLeft, Y2 = centerY,
                StrokeThickness = 2
            };
            leftLead.SetResourceReference(Shape.StrokeProperty, "Brush.Circuit.Stroke");

            // ── Sağ bağlantı ucu (katot tarafı) ──
            var rightLead = new Line
            {
                X1 = TriangleRight, Y1 = centerY,
                X2 = TotalWidth, Y2 = centerY,
                StrokeThickness = 2
            };
            rightLead.SetResourceReference(Shape.StrokeProperty, "Brush.Circuit.Stroke");

            // ── Üçgen (anot solda, katoda doğru işaret eder) ──
            var triangle = new Polygon
            {
                Points = new PointCollection
                {
                    new Point(TriangleLeft, centerY - HalfBodyHeight),
                    new Point(TriangleRight, centerY),
                    new Point(TriangleLeft, centerY + HalfBodyHeight)
                },
                StrokeThickness = 2,
                StrokeLineJoin = PenLineJoin.Round
            };
            triangle.SetResourceReference(Shape.StrokeProperty, "Brush.Circuit.Stroke");
            triangle.SetResourceReference(Shape.FillProperty, "Brush.Circuit.Fill");

            // ── Katot çubuğu (Zener: Z kanatlı; Schottky: S kancalı; diğerleri: düz) ──
            Shape cathodeBar;
            if (Model == DiodeModel.Zener)
            {
                // Üst kanat anot tarafına, alt kanat katot tarafına bükülür (standart zener simgesi)
                cathodeBar = new Polyline
                {
                    Points = new PointCollection
                    {
                        new Point(TriangleRight - 4, centerY - HalfBodyHeight - 2),
                        new Point(TriangleRight, centerY - HalfBodyHeight),
                        new Point(TriangleRight, centerY + HalfBodyHeight),
                        new Point(TriangleRight + 4, centerY + HalfBodyHeight + 2)
                    },
                    StrokeThickness = 2.2,
                    StrokeLineJoin = PenLineJoin.Round,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round
                };
            }
            else if (Model == DiodeModel.Schottky)
            {
                // Üst uç katoda doğru bükülüp aşağı, alt uç anoda doğru bükülüp yukarı döner (standart Schottky S kancası)
                cathodeBar = new Polyline
                {
                    Points = new PointCollection
                    {
                        new Point(TriangleRight + 4, centerY - HalfBodyHeight + 3),
                        new Point(TriangleRight + 4, centerY - HalfBodyHeight),
                        new Point(TriangleRight, centerY - HalfBodyHeight),
                        new Point(TriangleRight, centerY + HalfBodyHeight),
                        new Point(TriangleRight - 4, centerY + HalfBodyHeight),
                        new Point(TriangleRight - 4, centerY + HalfBodyHeight - 3)
                    },
                    StrokeThickness = 2.2,
                    StrokeLineJoin = PenLineJoin.Round,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round
                };
            }
            else if (Model == DiodeModel.Tunnel)
            {
                // Katot çubuğunun iki ucu anot yönüne dik kıvrılır (köşeli parantez: standart tünel diyot simgesi)
                cathodeBar = new Polyline
                {
                    Points = new PointCollection
                    {
                        new Point(TriangleRight - 4, centerY - HalfBodyHeight),
                        new Point(TriangleRight, centerY - HalfBodyHeight),
                        new Point(TriangleRight, centerY + HalfBodyHeight),
                        new Point(TriangleRight - 4, centerY + HalfBodyHeight)
                    },
                    StrokeThickness = 2.2,
                    StrokeLineJoin = PenLineJoin.Round,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round
                };
            }
            else
            {
                cathodeBar = new Line
                {
                    X1 = TriangleRight, Y1 = centerY - HalfBodyHeight,
                    X2 = TriangleRight, Y2 = centerY + HalfBodyHeight,
                    StrokeThickness = 2.2,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round
                };
            }
            cathodeBar.SetResourceReference(Shape.StrokeProperty, "Brush.Circuit.Stroke");

            container.Children.Add(leftLead);
            container.Children.Add(rightLead);
            container.Children.Add(triangle);
            container.Children.Add(cathodeBar);

            // ── Optik oklar (LED / IR LED dışa, Foto diyot içe) ──
            bool hasArrows = Model is DiodeModel.Led or DiodeModel.IrLed or DiodeModel.Photo;
            if (Model is DiodeModel.Led or DiodeModel.IrLed)
            {
                bool dashed = Model == DiodeModel.IrLed;
                AddArrow(container, new Point(44, 11), new Point(52, 3), "Brush.Circuit.Stroke", dashed);
                AddArrow(container, new Point(50, 13), new Point(58, 5), "Brush.Circuit.Stroke", dashed);
            }
            else if (Model == DiodeModel.Photo)
            {
                // Aydınlık durum çözmeden önce de seçilsin diye uyarı fırçası kullanılır
                string brushKey = PhotoLit ? "Brush.Warning" : "Brush.Circuit.Stroke";
                AddArrow(container, new Point(52, 2), new Point(44, 10), brushKey, dashed: false);
                AddArrow(container, new Point(58, 5), new Point(50, 13), brushKey, dashed: false);
            }

            // ── Model etiketi ("Si", "LED", "Foto"…; Ideal için boş) — gövdenin üstünde ──
            string modelText = ModelLabel;
            if (!string.IsNullOrEmpty(modelText))
            {
                var label = new TextBlock
                {
                    Text = modelText,
                    FontSize = 12,
                    TextAlignment = TextAlignment.Center
                };
                label.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Circuit.LabelSecondary");
                label.SetResourceReference(TextBlock.FontFamilyProperty, "Font.UI");
                label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                // Oklar sağ üstte durur; etiket onlarla çakışmasın diye gövde üstünün soluna çekilir
                double labelLeft = hasArrows
                    ? Math.Max(0, 41 - label.DesiredSize.Width)
                    : centerX - (label.DesiredSize.Width / 2);
                Canvas.SetLeft(label, labelLeft);
                Canvas.SetTop(label, centerY - HalfBodyHeight - label.DesiredSize.Height - 2);
                container.Children.Add(label);
            }

            // ── ID etiketi (ör: "D1") — gövdenin altında ──
            var idLabel = new TextBlock
            {
                Text = Id,
                FontSize = 12
            };
            idLabel.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Circuit.Label");
            idLabel.SetResourceReference(TextBlock.FontFamilyProperty, "Font.UI");
            idLabel.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Canvas.SetLeft(idLabel, centerX - (idLabel.DesiredSize.Width / 2));
            Canvas.SetTop(idLabel, centerY + HalfBodyHeight + 2);
            container.Children.Add(idLabel);

            AddPinIndicators(container);

            return container;
        }

        private static void AddArrow(Canvas container, Point from, Point to, string brushKey, bool dashed)
        {
            var shaft = new Line
            {
                X1 = from.X, Y1 = from.Y,
                X2 = to.X, Y2 = to.Y,
                StrokeThickness = 1.4,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            };
            if (dashed)
                shaft.StrokeDashArray = new DoubleCollection { 2, 1.5 };
            shaft.SetResourceReference(Shape.StrokeProperty, brushKey);

            // Ok ucu: gövde yönünün tersine ±35° iki kısa kanat
            var dir = from - to;
            if (dir.Length > 1e-6)
                dir.Normalize();
            const double headLen = 3.5;
            double rad = 35 * Math.PI / 180.0;
            double cos = Math.Cos(rad);
            double sin = Math.Sin(rad);
            var barb1 = new Point(
                to.X + (dir.X * cos - dir.Y * sin) * headLen,
                to.Y + (dir.X * sin + dir.Y * cos) * headLen);
            var barb2 = new Point(
                to.X + (dir.X * cos + dir.Y * sin) * headLen,
                to.Y + (-dir.X * sin + dir.Y * cos) * headLen);

            var head = new Polyline
            {
                Points = new PointCollection { barb1, to, barb2 },
                StrokeThickness = 1.4,
                StrokeLineJoin = PenLineJoin.Round,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            };
            head.SetResourceReference(Shape.StrokeProperty, brushKey);

            container.Children.Add(shaft);
            container.Children.Add(head);
        }

        public override string ToNetlistEntry(Dictionary<Pin, int> nodeMap)
        {
            int nodeAnode = nodeMap[Pins[0]];
            int nodeCathode = nodeMap[Pins[1]];
            switch (Model)
            {
                case DiodeModel.Zener:
                {
                    string vz = ZenerVoltage.ToString("G", CultureInfo.InvariantCulture);
                    if (ZenerMaxCurrent is { } izm)
                    {
                        string izmStr = izm.ToString("G", CultureInfo.InvariantCulture);
                        return $"{Id} {nodeAnode} {nodeCathode} ZENER VZ={vz} IZM={izmStr}";
                    }
                    return $"{Id} {nodeAnode} {nodeCathode} ZENER VZ={vz}";
                }
                case DiodeModel.Led:
                {
                    var preset = LedPreset(LedColor);
                    string vf = ForwardVoltage.ToString("G", CultureInfo.InvariantCulture);
                    double ifmVal = ForwardMaxCurrent ?? preset.MaxCurrent;
                    string ifm = ifmVal.ToString("G", CultureInfo.InvariantCulture);
                    return $"{Id} {nodeAnode} {nodeCathode} LED COLOR={preset.NetlistCode} VF={vf} IFM={ifm}";
                }
                case DiodeModel.IrLed:
                {
                    string vf = ForwardVoltage.ToString("G", CultureInfo.InvariantCulture);
                    if (ForwardMaxCurrent is { } ifm)
                        return $"{Id} {nodeAnode} {nodeCathode} IRLED VF={vf} IFM={ifm.ToString("G", CultureInfo.InvariantCulture)}";
                    return $"{Id} {nodeAnode} {nodeCathode} IRLED VF={vf}";
                }
                case DiodeModel.Schottky:
                {
                    string vf = ForwardVoltage.ToString("G", CultureInfo.InvariantCulture);
                    return $"{Id} {nodeAnode} {nodeCathode} SCHOTTKY VF={vf}";
                }
                case DiodeModel.Custom:
                {
                    string vf = ForwardVoltage.ToString("G", CultureInfo.InvariantCulture);
                    if (ForwardMaxCurrent is { } ifm)
                        return $"{Id} {nodeAnode} {nodeCathode} CUSTOM VF={vf} IFM={ifm.ToString("G", CultureInfo.InvariantCulture)}";
                    return $"{Id} {nodeAnode} {nodeCathode} CUSTOM VF={vf}";
                }
                case DiodeModel.Photo:
                {
                    string light = PhotoLit ? "ON" : "OFF";
                    return $"{Id} {nodeAnode} {nodeCathode} PHOTO LIGHT={light}";
                }
                case DiodeModel.Tunnel:
                {
                    string ip = PeakCurrent.ToString("G", CultureInfo.InvariantCulture);
                    string vp = PeakVoltage.ToString("G", CultureInfo.InvariantCulture);
                    string iv = ValleyCurrent.ToString("G", CultureInfo.InvariantCulture);
                    string vv = ValleyVoltage.ToString("G", CultureInfo.InvariantCulture);
                    string vf = TunnelForwardVoltage.ToString("G", CultureInfo.InvariantCulture);
                    return $"{Id} {nodeAnode} {nodeCathode} TUNNEL IP={ip} VP={vp} IV={iv} VV={vv} VF={vf}";
                }
                default:
                    return $"{Id} {nodeAnode} {nodeCathode} {NetlistModel}";
            }
        }
    }
}
