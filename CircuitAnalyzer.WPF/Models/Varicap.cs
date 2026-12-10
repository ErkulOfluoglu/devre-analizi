using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace CircuitAnalyzer.WPF.Models
{
    /// <summary>
    /// Varikap (varaktör) diyot: ters polarma altında kapasitans gibi davranan yarıiletken eleman.
    /// 2 pinli, polar: Pins[0] = Anot (sol), Pins[1] = Katot (sağ).
    ///
    /// Görsel yapısı (80×40 piksel, yatay konumda):
    ///   diyot üçgeni + katot çubuğu + katot tarafında paralel kapasitör plaka çifti.
    ///
    /// Netlist satırı:
    ///   C1 anot_düğümü katot_düğümü 1E-10 VARICAP
    /// </summary>
    public class Varicap : CircuitElement
    {
        private const double TotalWidth = 80;
        private const double TotalHeight = 40;
        private const double TriangleLeft = 22;
        private const double TriangleRight = 40;
        private const double CathodeBarX = 40;
        private const double FirstPlateX = 46;
        private const double SecondPlateX = 52;
        private const double HalfBodyHeight = 11;

        /// <summary>Eşdeğer kapasitans (farad, varsayılan 100 pF). Value ile ortak alan.</summary>
        public double Capacitance
        {
            get => Value;
            set => Value = value;
        }

        public Varicap()
        {
            Id = "C";
            Unit = "F";
            Value = 100e-12; // Varsayılan: 100 pF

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

            // ── Sol bağlantı ucu (anot) ──
            var leftLead = new Line
            {
                X1 = 0, Y1 = centerY,
                X2 = TriangleLeft, Y2 = centerY,
                StrokeThickness = 2
            };
            leftLead.SetResourceReference(Shape.StrokeProperty, "Brush.Circuit.Stroke");

            // ── Sağ bağlantı ucu (katot) ──
            var rightLead = new Line
            {
                X1 = SecondPlateX, Y1 = centerY,
                X2 = TotalWidth, Y2 = centerY,
                StrokeThickness = 2
            };
            rightLead.SetResourceReference(Shape.StrokeProperty, "Brush.Circuit.Stroke");

            // ── Diyot üçgeni ──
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

            // ── Katot çubuğu + katot tarafında kısa kapasitör plaka çifti (standart varaktör simgesi) ──
            var cathodeBar = new Line
            {
                X1 = CathodeBarX, Y1 = centerY - HalfBodyHeight,
                X2 = CathodeBarX, Y2 = centerY + HalfBodyHeight,
                StrokeThickness = 2.2,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            };
            cathodeBar.SetResourceReference(Shape.StrokeProperty, "Brush.Circuit.Stroke");

            // Katot çubuğundan ilk plakaya kısa bağlantı
            var bridge = new Line
            {
                X1 = CathodeBarX, Y1 = centerY,
                X2 = FirstPlateX, Y2 = centerY,
                StrokeThickness = 2
            };
            bridge.SetResourceReference(Shape.StrokeProperty, "Brush.Circuit.Stroke");

            var plate1 = new Line
            {
                X1 = FirstPlateX, Y1 = centerY - HalfBodyHeight,
                X2 = FirstPlateX, Y2 = centerY + HalfBodyHeight,
                StrokeThickness = 2,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            };
            plate1.SetResourceReference(Shape.StrokeProperty, "Brush.Circuit.Stroke");

            var plate2 = new Line
            {
                X1 = SecondPlateX, Y1 = centerY - HalfBodyHeight,
                X2 = SecondPlateX, Y2 = centerY + HalfBodyHeight,
                StrokeThickness = 2,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            };
            plate2.SetResourceReference(Shape.StrokeProperty, "Brush.Circuit.Stroke");

            container.Children.Add(leftLead);
            container.Children.Add(rightLead);
            container.Children.Add(triangle);
            container.Children.Add(cathodeBar);
            container.Children.Add(bridge);
            container.Children.Add(plate1);
            container.Children.Add(plate2);

            // ── Üst etiket ("Varikap") ──
            var label = new TextBlock
            {
                Text = "Varikap",
                FontSize = 12,
                TextAlignment = TextAlignment.Center
            };
            label.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Circuit.LabelSecondary");
            label.SetResourceReference(TextBlock.FontFamilyProperty, "Font.UI");
            label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Canvas.SetLeft(label, centerX - (label.DesiredSize.Width / 2));
            Canvas.SetTop(label, centerY - HalfBodyHeight - label.DesiredSize.Height - 2);
            container.Children.Add(label);

            // ── ID etiketi (ör: "C1") — gövdenin altında ──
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

        public override string ToNetlistEntry(Dictionary<Pin, int> nodeMap)
        {
            int nodeAnode = nodeMap[Pins[0]];
            int nodeCathode = nodeMap[Pins[1]];
            string capStr = Capacitance.ToString("G", CultureInfo.InvariantCulture);
            return $"{Id} {nodeAnode} {nodeCathode} {capStr} VARICAP";
        }
    }
}
