using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using CircuitAnalyzer.WPF.Services;
using CircuitAnalyzer.WPF.Views;

namespace CircuitAnalyzer.WPF
{
    public partial class App : Application
    {
        /// <summary>Tek kopya kilidi; program kapanana kadar tutulur (çöp toplayıcı bırakmasın).</summary>
        private static SingleInstance? _singleInstance;

        /// <summary>Pencere yüklenmeden gelen "dosyayı aç / öne gel" istekleri (null: yalnız öne gel).</summary>
        private readonly List<string?> _pendingActivations = new();

        protected override void OnStartup(StartupEventArgs e)
        {
            // Tek kopya: ikinci açılış dosyasını ilk kopyaya iletip hemen kapanır. Ekran testleri
            // (--selftest, --*-shot) buna katılmaz: kullanıcının açık programına bir şey iletmez,
            // o açıkken de çalışabilir.
            if (!CircuitAnalyzer.WPF.MainWindow.HasAnySelfTest(e.Args))
            {
                string? file = StartupArgs.FindFileArgument(e.Args);
                string? fullPath = null;
                if (file != null)
                {
                    try { fullPath = System.IO.Path.GetFullPath(file); }   // göreli yol bu kopyanın klasörüne göredir
                    catch (Exception) { fullPath = null; }
                }

                var (primary, forwarded) = SingleInstance.Acquire(
                    SingleInstance.DefaultBaseName, fullPath, TimeSpan.FromSeconds(8));
                if (forwarded)
                {
                    // Shutdown() burada StartupUri penceresinin açılmasını kesin olarak durdurmuyor
                    Environment.Exit(0);
                    return;
                }
                if (primary != null)
                {
                    _singleInstance = primary;
                    primary.StartListening(path =>
                        Dispatcher.BeginInvoke(new Action(() => DeliverActivation(path))));
                }
            }

            // Türkçe sayı ve arayüz biçimlendirmesi (ondalık virgülü)
            System.Globalization.CultureInfo.DefaultThreadCurrentCulture = TurkishNumber.Culture;
            System.Globalization.CultureInfo.DefaultThreadCurrentUICulture = TurkishNumber.Culture;
            System.Threading.Thread.CurrentThread.CurrentCulture = TurkishNumber.Culture;
            System.Threading.Thread.CurrentThread.CurrentUICulture = TurkishNumber.Culture;
            FrameworkElement.LanguageProperty.OverrideMetadata(
                typeof(FrameworkElement),
                new FrameworkPropertyMetadata(System.Windows.Markup.XmlLanguage.GetLanguage("tr-TR")));

            // Ekran testi için: --theme light|dark (kayıtlı seçimi değiştirmez)
            ThemeChoice? forced = null;
            int i = Array.FindIndex(e.Args, a => string.Equals(a, "--theme", StringComparison.OrdinalIgnoreCase));
            if (i >= 0 && i + 1 < e.Args.Length && Enum.TryParse(e.Args[i + 1], ignoreCase: true, out ThemeChoice c))
                forced = c;

            // Ekran kartı sürücüsü sorunlarına karşı: --software-render ya da ayarlardaki SoftwareRendering
            if (AppSettings.SoftwareRendering
                || Array.Exists(e.Args, a => string.Equals(a, "--software-render", StringComparison.OrdinalIgnoreCase)))
                RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;

            ThemeManager.Initialize(forced);

            RegisterGlobalExceptionHandlers(CircuitAnalyzer.WPF.MainWindow.HasAnySelfTest(e.Args));
            base.OnStartup(e);

            // Açılış ekranının karelerini PNG'ye yazan ekran testi: ana pencere hiç açılmaz
            if (TryGetSplashShot(e.Args, out string? shotFolder))
            {
                try { SplashVisual.WriteShots(shotFolder!); }
                catch (Exception ex) { CrashLog.Write(ex, "Açılış ekranı testi"); }
                Shutdown();
                return;
            }

            StartMainWindow(e.Args);
        }

        /// <summary>Açılış ekranında çözücü için en fazla bu kadar beklenir; sonra ana pencere yine açılır.</summary>
        private static readonly TimeSpan SplashMaxWait = TimeSpan.FromSeconds(8);

        /// <summary>
        /// Ana pencereyi açar. App.xaml'da StartupUri yok: önce açılış ekranı gösterilsin, ana pencere
        /// gizliyken kurulsun ve çözücü hemen başlasın diye pencere burada elle oluşturulur.
        /// Ekran testleri açılış ekranı olmadan eskisi gibi doğrudan ana pencereyle çalışır.
        /// </summary>
        private void StartMainWindow(string[] args)
        {
            var started = System.Diagnostics.Stopwatch.StartNew();
            bool animate = SystemParameters.ClientAreaAnimation
                           && RenderOptions.ProcessRenderMode != RenderMode.SoftwareOnly;
            StartupSplash? splash = CircuitAnalyzer.WPF.MainWindow.HasAnySelfTest(args)
                ? null
                : StartupSplash.TryShow(ThemeManager.IsDark, animate);

            var window = new CircuitAnalyzer.WPF.MainWindow();
            MainWindow = window;
            if (splash == null)
            {
                window.Show();
                return;
            }
            _ = ShowAfterSplashAsync(window, splash, animate, started);
        }

        /// <summary>
        /// Çözücü hazır olunca (ya da başlatılamayınca, ya da en geç SplashMaxWait sonunda) ana pencereyi
        /// gösterir; açılış ekranı ana pencere ilk kez çizildikten sonra solar. Yapay bekleme yoktur:
        /// çözücü animasyon bitmeden hazırsa animasyon yarıda kesilir.
        /// </summary>
        private async System.Threading.Tasks.Task ShowAfterSplashAsync(
            CircuitAnalyzer.WPF.MainWindow window, StartupSplash splash, bool animate,
            System.Diagnostics.Stopwatch started)
        {
            try
            {
                var backend = window.StartBackendEarly();
                var remaining = SplashMaxWait - started.Elapsed;
                if (remaining > TimeSpan.Zero)
                    await System.Threading.Tasks.Task.WhenAny(backend, System.Threading.Tasks.Task.Delay(remaining));
            }
            catch (Exception ex)
            {
                // Çözücü hatası ana pencerede kendi kartıyla gösterilir; burada yalnız kayıt
                CrashLog.Write(ex, "Açılışta çözücü beklenirken");
            }
            finally
            {
                window.ContentRendered += (_, _) => splash.Close(animate);
                window.Show();
                window.Activate();
            }
        }

        private static bool TryGetSplashShot(string[] args, out string? folder)
        {
            folder = null;
            int i = Array.FindIndex(args, a => string.Equals(a, "--splash-shot", StringComparison.OrdinalIgnoreCase));
            if (i < 0 || i + 1 >= args.Length)
                return false;
            folder = System.IO.Path.GetFullPath(args[i + 1]);
            return true;
        }

        private bool _showCrashDialogs;
        private bool _crashDialogOpen;

        /// <summary>
        /// Yakalanmamış hatalar: dosyaya yazılır; arayüz hatasında öğrenciye tek kısa ileti gösterilir
        /// ve program açık kalır. Ekran testlerinde ileti kutusu çıkmaz (yalnız kayıt).
        /// </summary>
        private void RegisterGlobalExceptionHandlers(bool isSelfTest)
        {
            _showCrashDialogs = !isSelfTest;

            DispatcherUnhandledException += (_, args) =>
            {
                CrashLog.Write(args.Exception, "Arayüz (DispatcherUnhandledException)");
                if (_showCrashDialogs && !_crashDialogOpen)
                {
                    _crashDialogOpen = true;
                    try { ShowCrashMessage(); }
                    finally { _crashDialogOpen = false; }
                }
                args.Handled = true;
            };

            AppDomain.CurrentDomain.UnhandledException += (_, args) =>
                CrashLog.Write(args.ExceptionObject as Exception, "Alan (AppDomain.UnhandledException)");

            System.Threading.Tasks.TaskScheduler.UnobservedTaskException += (_, args) =>
            {
                CrashLog.Write(args.Exception, "Arka plan görevi (UnobservedTaskException)");
                args.SetObserved();
            };

            SessionEnding += (_, args) =>
            {
                if (_showCrashDialogs && MainWindow is CircuitAnalyzer.WPF.MainWindow window)
                    window.HandleSessionEnding(args);
            };
        }

        private void ShowCrashMessage()
        {
            string text = CrashLog.UserMessage();
            try
            {
                if (MainWindow is CircuitAnalyzer.WPF.MainWindow { IsLoaded: true } window)
                {
                    window.Inform("Beklenmeyen hata", text, CircuitAnalyzer.WPF.Views.DialogKind.Error);
                    return;
                }
            }
            catch (Exception)
            {
                // Kart açılamadıysa düz ileti kutusuna düş
            }
            MessageBox.Show(text, "Devre Analizi", MessageBoxButton.OK, MessageBoxImage.Error);
        }

        /// <summary>İkinci açılıştan gelen istek: pencere hazırsa hemen işlenir, değilse sıraya girer.</summary>
        private void DeliverActivation(string? path)
        {
            if (MainWindow is CircuitAnalyzer.WPF.MainWindow window && window.IsLoaded)
                window.HandleSecondInstance(path);
            else
                _pendingActivations.Add(path);
        }

        /// <summary>Pencere yüklenince bekleyen istekleri alır (ve sırayı boşaltır).</summary>
        internal IReadOnlyList<string?> TakePendingActivations()
        {
            var list = _pendingActivations.ToArray();
            _pendingActivations.Clear();
            return list;
        }

        protected override void OnExit(ExitEventArgs e)
        {
            _singleInstance?.Dispose();
            _singleInstance = null;
            base.OnExit(e);
        }
    }
}
