using System;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using CircuitAnalyzer.WPF;
using CircuitAnalyzer.WPF.Views;
using Xunit;

namespace CircuitAnalyzer.Tests
{
    /// <summary>
    /// Açılış ekranı: ekran testleri onu göstermediği için çizim ve açılış bayrakları burada denetlenir.
    /// </summary>
    [Collection(WpfUiCollection.Name)]
    public class StartupSplashTests
    {
        private static void RunOnSta(Action action)
        {
            Exception? ex = null;
            var thread = new Thread(() =>
            {
                try { action(); }
                catch (Exception e) { ex = e; }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (ex != null)
                ExceptionDispatchInfo.Capture(ex).Throw();
        }

        private static SplashVisual Render(bool dark, double t)
        {
            var v = new SplashVisual(dark);
            v.Render(t);
            v.Measure(new Size(SplashVisual.CardWidth, SplashVisual.CardHeight));
            v.Arrange(new Rect(0, 0, SplashVisual.CardWidth, SplashVisual.CardHeight));
            v.UpdateLayout();
            return v;
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void FinalFrame_ShowsLogoTraceAndTitle(bool dark)
        {
            RunOnSta(() =>
            {
                var v = Render(dark, SplashVisual.AnimationEnd);
                var texts = v.Children.OfType<Canvas>().SelectMany(c => c.Children.OfType<TextBlock>())
                    .Select(t => t.Text).ToList();
                Assert.Contains("Devre Analizi", texts);
                Assert.Contains("Çözücü hazırlanıyor…", texts);

                // Son karede iz tam çizilmiş, ışın ucu sağ uçta (logo koordinatı x = 222)
                var logo = v.Children.OfType<Canvas>().First(c => c.Width == 256);
                Assert.Equal(1.0, logo.Opacity, 6);
                var head = logo.Children.OfType<Ellipse>().Last();
                Assert.Equal(Visibility.Visible, head.Visibility);
                Assert.Equal(222.0, Canvas.GetLeft(head) + head.Width / 2, 6);
                Assert.Equal(128.0, Canvas.GetTop(head) + head.Height / 2, 6);

                // Çizim gerçekten bir şey üretiyor (boş görüntü değil)
                var bmp = new RenderTargetBitmap(480, 320, 96, 96, PixelFormats.Pbgra32);
                bmp.Render(v);
                var px = new byte[4];
                bmp.CopyPixels(new Int32Rect(240, 112, 1, 1), px, 4, 0);
                Assert.NotEqual(0, px[3]);
            });
        }

        [Fact]
        public void BeforeTraceStarts_HeadIsHidden()
        {
            RunOnSta(() =>
            {
                var v = Render(dark: false, t: 0.3);
                var logo = v.Children.OfType<Canvas>().First(c => c.Width == 256);
                Assert.All(logo.Children.OfType<Ellipse>(), e => Assert.Equal(Visibility.Hidden, e.Visibility));
            });
        }

        [Fact]
        public void SplashShotFlag_CountsAsSelfTest()
        {
            // Ekran testi tek kopya kilidine girmemeli (açık programa iletilmemeli)
            Assert.True(MainWindow.HasAnySelfTest(new[] { "--splash-shot", "klasor" }));
            Assert.False(MainWindow.HasAnySelfTest(new[] { "devre.json" }));
        }
    }
}
