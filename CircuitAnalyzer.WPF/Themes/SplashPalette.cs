using System.Windows.Media;

namespace CircuitAnalyzer.WPF.Themes
{
    /// <summary>
    /// Logo ve açılış ekranı renkleri (2026-11-26'da seçilen yeşil osiloskop paleti). Açılış ekranı
    /// ayrı iş parçacığında çalıştığı için tema sözlüğünü kullanamaz; renkler burada sabittir.
    /// Logo iki temada da aynıdır (her yerde aynı simge); kart ve yazılar temaya göre değişir.
    /// </summary>
    internal static class SplashPalette
    {
        // Logo (assets/logo.svg ile aynı)
        public static readonly Color Edge = Color.FromRgb(0x24, 0x35, 0x2B);
        public static readonly Color LogoBackground = Color.FromRgb(0x0A, 0x10, 0x0C);
        public static readonly Color Grid = Color.FromRgb(0x1F, 0x4A, 0x33);
        public static readonly Color Trace = Color.FromRgb(0x3D, 0xFF, 0x8F);
        public static readonly Color Head = Color.FromRgb(0xE8, 0xFF, 0xF1);

        // Kart ve yazılar: koyu tema
        public static readonly Color DarkCard = Color.FromRgb(0x06, 0x0A, 0x07);
        public static readonly Color DarkBorder = Color.FromRgb(0x1A, 0x2A, 0x20);
        public static readonly Color DarkTitle = Color.FromRgb(0xE8, 0xFF, 0xF1);
        public static readonly Color DarkSubtitle = Color.FromRgb(0x6F, 0xA8, 0x89);

        // Kart ve yazılar: açık tema (seçilen A çeşidi: açık kart, logo yine koyu)
        public static readonly Color LightCard = Color.FromRgb(0xF3, 0xF6, 0xF4);
        public static readonly Color LightBorder = Color.FromRgb(0xD3, 0xDE, 0xD7);
        public static readonly Color LightTitle = Color.FromRgb(0x0E, 0x1A, 0x12);
        public static readonly Color LightSubtitle = Color.FromRgb(0x3F, 0x7A, 0x5A);
    }
}
