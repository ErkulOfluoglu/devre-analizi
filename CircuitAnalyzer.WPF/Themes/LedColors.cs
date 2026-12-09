using System.Windows;
using System.Windows.Media;
using CircuitAnalyzer.WPF.Models;

namespace CircuitAnalyzer.WPF.Themes
{
    /// <summary>
    /// LED parıltı renklerinin tek sabit fiziksel tablosu (temadan bağımsız fiziksel ışık renkleri).
    /// Tasarım taraması (DesignLintTests) sabit renkleri yalnızca Themes/ altında kabul eder.
    /// </summary>
    public static class LedColors
    {
        private static readonly (LedColor Key, Color Color)[] Table =
        {
            (LedColor.Red,    Color.FromRgb(0xEF, 0x44, 0x44)),
            (LedColor.Yellow, Color.FromRgb(0xEA, 0xB3, 0x08)),
            (LedColor.Orange, Color.FromRgb(0xF9, 0x73, 0x16)),
            (LedColor.Green,  Color.FromRgb(0x22, 0xC5, 0x5E)),
            (LedColor.Blue,   Color.FromRgb(0x3B, 0x82, 0xF6)),
        };

        public static Color GlowColorOf(LedColor color) => color switch
        {
            LedColor.Yellow => Table[1].Color,
            LedColor.Orange => Table[2].Color,
            LedColor.Green  => Table[3].Color,
            LedColor.Blue   => Table[4].Color,
            _               => Table[0].Color,
        };

        /// <summary>LED arkasındaki yumuşak radyal hale fırçası.</summary>
        public static RadialGradientBrush CreateHaloBrush(LedColor color)
        {
            Color c = GlowColorOf(color);
            var brush = new RadialGradientBrush
            {
                GradientOrigin = new Point(0.5, 0.5),
                Center = new Point(0.5, 0.5),
                RadiusX = 0.5,
                RadiusY = 0.5,
                GradientStops = new GradientStopCollection
                {
                    new GradientStop(Color.FromArgb(255, c.R, c.G, c.B), 0.0),
                    new GradientStop(Color.FromArgb(140, c.R, c.G, c.B), 0.45),
                    new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 1.0),
                }
            };
            brush.Freeze();
            return brush;
        }

        /// <summary>Yanan LED üçgeni için sabit fiziksel renk dolgusu.</summary>
        public static SolidColorBrush CreateFillBrush(LedColor color)
        {
            var brush = new SolidColorBrush(GlowColorOf(color)) { Opacity = 0.85 };
            brush.Freeze();
            return brush;
        }
    }
}
