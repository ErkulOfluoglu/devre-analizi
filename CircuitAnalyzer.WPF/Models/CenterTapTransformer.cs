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
    /// Orta uçlu trafo (Centre-Tap Transformer) devre elemanı — tam dalga doğrultucu kaynağı.
    /// Primer tarafı görseldir (220 V ~ şebeke); elektriksel bağlantısı olan 3 sekonder ucu vardır:
    ///   Pins[0] = a (sekonder üst uç)
    ///   Pins[1] = c (orta uç / tap)
    ///   Pins[2] = b (sekonder alt uç)
    /// Netlist satırı:
    ///   T1 a c b CENTERTAP SINE(0 &lt;değer&gt; &lt;f&gt;)[ RMS]
    /// Değer tek bir yarının (a–c ve c–b) gerilimidir.
    /// </summary>
    public class CenterTapTransformer : CircuitElement
    {
        // Genişlik yüksekliği aşmalı: 90°/270° dönüşlerde hem 20 px ızgaraya oturur
        // (cx+cy=100, cy-cx=-20) hem de tüm uçların OutwardDirection yönü dışa bakar.
        private const double TotalWidth = 120;
        private const double TotalHeight = 80;

        public override double VisualWidth => TotalWidth;
        public override double VisualHeight => TotalHeight;

        /// <summary>Frekans [Hz] (varsayılan 50 Hz şebeke).</summary>
        public double Frequency { get; set; } = 50.0;

        /// <summary>Girilen gerilim değerinin türü: Etkin (varsayılan) veya Tepe.</summary>
        public AcValueKind ValueKind { get; set; } = AcValueKind.Rms;

        public CenterTapTransformer()
        {
            Id = "T";
            Value = 12.0; // Ders notları varsayılanı: her yarı 12 V etkin
            Unit = "V";

            // Pins[0]: a (sekonder üst uç)
            Pins.Add(new Pin
            {
                Id = "a",
                RelativePosition = new Point(TotalWidth, 0),
                Owner = this
            });

            // Pins[1]: c (orta uç)
            Pins.Add(new Pin
            {
                Id = "c",
                RelativePosition = new Point(TotalWidth, TotalHeight / 2),
                Owner = this
            });

            // Pins[2]: b (sekonder alt uç)
            Pins.Add(new Pin
            {
                Id = "b",
                RelativePosition = new Point(TotalWidth, TotalHeight),
                Owner = this
            });
        }

        /// <summary>
        /// Tuvalde gösterilen değer etiketi: ör. "2×12 V (etkin), 50 Hz" veya "2×17 V (tepe), 50 Hz".
        /// </summary>
        public string FormatDisplayValue()
        {
            string basis = ValueKind == AcValueKind.Rms ? "etkin" : "tepe";
            string voltStr = $"{TurkishNumber.Format(Value, "G4")} V";
            string freqStr = FormatFrequency(Frequency);
            return $"2×{voltStr} ({basis}), {freqStr}";
        }

        private static string FormatFrequency(double frequency)
        {
            if (frequency >= 1_000_000)
                return $"{TurkishNumber.Format(frequency / 1_000_000, "G4")} MHz";
            if (frequency >= 1000)
                return $"{TurkishNumber.Format(frequency / 1000, "G4")} kHz";
            return $"{TurkishNumber.Format(frequency, "G4")} Hz";
        }

        public override UIElement CreateVisual()
        {
            var container = new Canvas
            {
                Width = TotalWidth,
                Height = TotalHeight,
                Background = Brushes.Transparent
            };

            // Gövde dolgusu (ızgara noktaları sargıların altından görünmesin)
            var bodyBg = new Rectangle
            {
                Width = 60,
                Height = TotalHeight,
            };
            bodyBg.SetResourceReference(Shape.FillProperty, "Brush.Circuit.Fill");
            Canvas.SetLeft(bodyBg, 34);
            Canvas.SetTop(bodyBg, 0);
            container.Children.Add(bodyBg);

            // ── Primer sargı (sol taraf, yalnızca görsel — pin yok) ──
            var pFigure = new PathFigure
            {
                StartPoint = new Point(40, 16),
                IsClosed = false
            };
            pFigure.Segments.Add(new LineSegment(new Point(48, 16), true));
            pFigure.Segments.Add(new ArcSegment(new Point(48, 28), new Size(7, 6), 0, false, SweepDirection.Counterclockwise, true));
            pFigure.Segments.Add(new ArcSegment(new Point(48, 40), new Size(7, 6), 0, false, SweepDirection.Counterclockwise, true));
            pFigure.Segments.Add(new ArcSegment(new Point(48, 52), new Size(7, 6), 0, false, SweepDirection.Counterclockwise, true));
            pFigure.Segments.Add(new ArcSegment(new Point(48, 64), new Size(7, 6), 0, false, SweepDirection.Counterclockwise, true));
            pFigure.Segments.Add(new LineSegment(new Point(40, 64), true));

            var pGeom = new PathGeometry();
            pGeom.Figures.Add(pFigure);
            var pPath = new Path
            {
                Data = pGeom,
                StrokeThickness = 2,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Fill = Brushes.Transparent
            };
            pPath.SetResourceReference(Shape.StrokeProperty, "Brush.Circuit.Stroke");
            container.Children.Add(pPath);

            // Primer şebeke etiketi (küçük, dekoratif)
            var primaryLabel = new TextBlock
            {
                Text = "220 V ~",
                FontSize = 9.5,
                TextAlignment = TextAlignment.Center
            };
            primaryLabel.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Circuit.LabelSecondary");
            primaryLabel.SetResourceReference(TextBlock.FontFamilyProperty, "Font.UI");
            primaryLabel.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Canvas.SetLeft(primaryLabel, Math.Max(0, 38 - primaryLabel.DesiredSize.Width));
            Canvas.SetTop(primaryLabel, (TotalHeight - primaryLabel.DesiredSize.Height) / 2);
            container.Children.Add(primaryLabel);

            // ── Çekirdek çizgileri (ortada iki dikey çizgi) ──
            var core1 = new Line { X1 = 60, Y1 = 6, X2 = 60, Y2 = 74, StrokeThickness = 1.5 };
            core1.SetResourceReference(Shape.StrokeProperty, "Brush.Circuit.Stroke");
            var core2 = new Line { X1 = 65, Y1 = 6, X2 = 65, Y2 = 74, StrokeThickness = 1.5 };
            core2.SetResourceReference(Shape.StrokeProperty, "Brush.Circuit.Stroke");
            container.Children.Add(core1);
            container.Children.Add(core2);

            // ── Sekonder sargı (sağ taraf: üst yarı a–c ve alt yarı c–b) ──
            var sFigure = new PathFigure
            {
                StartPoint = new Point(TotalWidth, 0),
                IsClosed = false
            };
            sFigure.Segments.Add(new LineSegment(new Point(77, 0), true));
            sFigure.Segments.Add(new LineSegment(new Point(77, 4), true));
            // Üst yarı: 3 kavis (y = 4 → 40)
            sFigure.Segments.Add(new ArcSegment(new Point(77, 16), new Size(7, 6), 0, false, SweepDirection.Clockwise, true));
            sFigure.Segments.Add(new ArcSegment(new Point(77, 28), new Size(7, 6), 0, false, SweepDirection.Clockwise, true));
            sFigure.Segments.Add(new ArcSegment(new Point(77, 40), new Size(7, 6), 0, false, SweepDirection.Clockwise, true));
            // Alt yarı: 3 kavis (y = 40 → 76)
            sFigure.Segments.Add(new ArcSegment(new Point(77, 52), new Size(7, 6), 0, false, SweepDirection.Clockwise, true));
            sFigure.Segments.Add(new ArcSegment(new Point(77, 64), new Size(7, 6), 0, false, SweepDirection.Clockwise, true));
            sFigure.Segments.Add(new ArcSegment(new Point(77, 76), new Size(7, 6), 0, false, SweepDirection.Clockwise, true));
            sFigure.Segments.Add(new LineSegment(new Point(77, TotalHeight), true));
            sFigure.Segments.Add(new LineSegment(new Point(TotalWidth, TotalHeight), true));

            var sGeom = new PathGeometry();
            sGeom.Figures.Add(sFigure);
            var sPath = new Path
            {
                Data = sGeom,
                StrokeThickness = 2,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Fill = Brushes.Transparent
            };
            sPath.SetResourceReference(Shape.StrokeProperty, "Brush.Circuit.Stroke");
            container.Children.Add(sPath);

            // ── Orta uç (c) bağlantı teli ve sargı birleşim noktası ──
            var tapLead = new Line
            {
                X1 = 77,
                Y1 = TotalHeight / 2,
                X2 = TotalWidth,
                Y2 = TotalHeight / 2,
                StrokeThickness = 2,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            };
            tapLead.SetResourceReference(Shape.StrokeProperty, "Brush.Circuit.Stroke");
            container.Children.Add(tapLead);

            var tapNode = new Ellipse { Width = 5, Height = 5 };
            tapNode.SetResourceReference(Shape.FillProperty, "Brush.Circuit.Stroke");
            Canvas.SetLeft(tapNode, 77 - 2.5);
            Canvas.SetTop(tapNode, TotalHeight / 2 - 2.5);
            container.Children.Add(tapNode);

            // ── Üst uç (a) polarite noktası ──
            var dotA = new Ellipse { Width = 5, Height = 5 };
            dotA.SetResourceReference(Shape.FillProperty, "Brush.Circuit.Stroke");
            Canvas.SetLeft(dotA, 85);
            Canvas.SetTop(dotA, 6);
            container.Children.Add(dotA);

            // ── Uç etiketleri (a, c, b) ──
            void AddPinLabel(string text, double y)
            {
                var lbl = new TextBlock
                {
                    Text = text,
                    FontSize = 10,
                    FontWeight = FontWeights.SemiBold
                };
                lbl.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Circuit.LabelSecondary");
                lbl.SetResourceReference(TextBlock.FontFamilyProperty, "Font.UI");
                lbl.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                Canvas.SetLeft(lbl, TotalWidth - lbl.DesiredSize.Width - 6);
                Canvas.SetTop(lbl, y - lbl.DesiredSize.Height - 1);
                container.Children.Add(lbl);
            }

            AddPinLabel("a", 0);
            AddPinLabel("c", TotalHeight / 2);
            AddPinLabel("b", TotalHeight);

            // ── ID etiketi (üstte, ör: "T1") ──
            var idLabel = new TextBlock
            {
                Text = Id,
                FontSize = 12
            };
            idLabel.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Circuit.Label");
            idLabel.SetResourceReference(TextBlock.FontFamilyProperty, "Font.UI");
            idLabel.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Canvas.SetLeft(idLabel, (TotalWidth - idLabel.DesiredSize.Width) / 2);
            Canvas.SetTop(idLabel, -idLabel.DesiredSize.Height - 1);
            container.Children.Add(idLabel);

            // ── Değer etiketi (adın üstünde — alt taraf akım sonuç rozeti için boş kalır) ──
            var valLabel = new TextBlock
            {
                Text = FormatDisplayValue(),
                FontSize = 11,
                TextAlignment = TextAlignment.Center
            };
            valLabel.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Circuit.LabelSecondary");
            valLabel.SetResourceReference(TextBlock.FontFamilyProperty, "Font.UI");
            valLabel.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Canvas.SetLeft(valLabel, (TotalWidth - valLabel.DesiredSize.Width) / 2);
            Canvas.SetTop(valLabel, -idLabel.DesiredSize.Height - valLabel.DesiredSize.Height - 2);
            container.Children.Add(valLabel);

            AddPinIndicators(container);

            return container;
        }

        public override string ToNetlistEntry(Dictionary<Pin, int> nodeMap)
        {
            int nodeA = nodeMap[Pins[0]];
            int nodeC = nodeMap[Pins[1]];
            int nodeB = nodeMap[Pins[2]];

            string valStr = Value.ToString("G", CultureInfo.InvariantCulture);
            string freqStr = Frequency.ToString("G", CultureInfo.InvariantCulture);
            string rmsSuffix = ValueKind == AcValueKind.Rms ? " RMS" : "";

            return $"{Id} {nodeA} {nodeC} {nodeB} CENTERTAP SINE(0 {valStr} {freqStr}){rmsSuffix}";
        }
    }
}
