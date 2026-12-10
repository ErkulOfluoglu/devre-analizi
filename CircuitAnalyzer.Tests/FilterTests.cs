using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Text.Json;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using CircuitAnalyzer.WPF;
using CircuitAnalyzer.WPF.Models;
using CircuitAnalyzer.WPF.Services;
using CircuitAnalyzer.WPF.Views;
using ScottPlot.Plottables;
using Xunit;

namespace CircuitAnalyzer.Tests;

/// <summary>
/// Kondansatörlü filtre (Faz 4c-4) WPF testleri:
/// DTO ayrıştırma, Dalga Şekli kartı satırları (filtre yok / normal / book null / >%10 uyarı),
/// ScottPlot V_DC çizgisi + etiketi (açık ve koyu tema), yazdırma bloğu ve hazır örnek devre.
/// </summary>
[Collection(WpfUiCollection.Name)]
public class FilterTests
{
    private static void RunOnSta(Action action)
    {
        Exception? ex = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception e)
            {
                ex = e;
            }
            finally
            {
                System.Windows.Threading.Dispatcher.CurrentDispatcher.InvokeShutdown();
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        if (ex != null)
            ExceptionDispatchInfo.Capture(ex).Throw();
    }

    private static List<string> CollectRenderedTexts(DependencyObject root)
    {
        var texts = new List<string>();
        var visited = new HashSet<DependencyObject>();

        static string InlineText(Inline inline) => inline switch
        {
            Run r => r.Text,
            Span s => string.Concat(s.Inlines.Select(InlineText)),
            LineBreak => "\n",
            _ => string.Empty,
        };

        void Walk(DependencyObject obj)
        {
            if (!visited.Add(obj))
                return;

            if (obj is TextBlock tb)
            {
                string t = tb.Inlines.Count > 0
                    ? string.Concat(tb.Inlines.Select(InlineText))
                    : tb.Text;
                if (!string.IsNullOrEmpty(t))
                    texts.Add(t);
            }

            if (obj is Panel panel)
            {
                foreach (UIElement child in panel.Children)
                    Walk(child);
            }
            else if (obj is Decorator dec && dec.Child != null)
            {
                Walk(dec.Child);
            }
            else if (obj is ContentControl cc && cc.Content is DependencyObject dep)
            {
                Walk(dep);
            }
        }

        Walk(root);
        return texts;
    }

    private static List<T> FindDescendants<T>(DependencyObject root) where T : DependencyObject
    {
        var found = new List<T>();
        var visited = new HashSet<DependencyObject>();

        void Walk(DependencyObject obj)
        {
            if (!visited.Add(obj))
                return;

            if (obj is T match)
                found.Add(match);

            if (obj is Panel panel)
            {
                foreach (UIElement child in panel.Children)
                    Walk(child);
            }
            else if (obj is Decorator dec && dec.Child != null)
            {
                Walk(dec.Child);
            }
            else if (obj is ContentControl cc && cc.Content is DependencyObject dep)
            {
                Walk(dep);
            }
        }

        Walk(root);
        return found;
    }

    private static string CollectFlowDocumentText(FlowDocument doc)
    {
        var parts = new List<string> { new TextRange(doc.ContentStart, doc.ContentEnd).Text };
        foreach (var container in doc.Blocks.OfType<BlockUIContainer>())
        {
            if (container.Child != null)
                parts.AddRange(CollectRenderedTexts(container.Child));
        }
        return string.Join("\n", parts);
    }

    private static string SampleFilteredResponseJson(
        bool includeFilter = true,
        bool includeBook = true,
        bool within10Pct = true,
        bool includeStaleUnfilteredFields = false)
    {
        string bookJson = includeBook
            ? $$"""
              {
                "v_r": 0.93,
                "v_dc": 8.835,
                "rf": 0.1053,
                "ratio": {{(within10Pct ? "0.1" : "0.18")}},
                "within_10pct": {{(within10Pct ? "true" : "false")}}
              }
              """
            : "null";

        string filterJson = includeFilter
            ? $$"""
              {
                "capacitor_id": "C1",
                "load_id": "R1",
                "c": 1e-4,
                "r_l": 1000.0,
                "tau": 0.1,
                "ripple_frequency": 100.0,
                "drop": 0.7,
                "v_peak": 9.3,
                "v_max": 9.3,
                "v_min": 8.522,
                "v_r": 0.778,
                "v_dc": 8.9223,
                "rf": 0.0872,
                "conduction_ratio": 0.16,
                "book": {{bookJson}}
              }
              """
            : "null";

        string bookFormulaJson = includeStaleUnfilteredFields
            ? """{ "name": "Tam dalga doğrultucu", "text": "V_DC = 0,636·(V_m − V_T) = 5,91 V", "value": 5.91 }"""
            : "null";
        string angleJson = includeStaleUnfilteredFields ? "4.01" : "null";

        return $$"""
        {
          "status": "success",
          "mode": "AC_PHASOR",
          "analysis_type": "WAVEFORM",
          "results": {
            "waveform": {
              "source_id": "VAC1",
              "shape": "SINE",
              "frequency": 50.0,
              "period": 0.02,
              "output_id": "R1",
              "output_label": "v_O (R1)",
              "t": [0.0, 0.0025, 0.005, 0.0075, 0.01, 0.015, 0.02],
              "v_in": [0.0, 7.07, 10.0, 7.07, 0.0, -10.0, 0.0],
              "v_out": [8.62, 8.522, 9.3, 9.05, 8.81, 9.3, 8.62],
              "diodes": [],
              "v_out_max": 9.3,
              "v_out_min": 8.522,
              "v_dc_numeric": 8.9223,
              "book_formula": {{bookFormulaJson}},
              "conduction_angle_deg": {{angleJson}},
              "levels": null,
              "clamper": null,
              "filter": {{filterJson}}
            }
          }
        }
        """;
    }

    // ═══════════════════════════════════════════════════════
    //  1. DTO AYRIŞTIRMA
    // ═══════════════════════════════════════════════════════

    [Fact]
    public void ResponseDto_DeserializesWaveformFilterAndBook_AndHandlesNulls()
    {
        var resp = JsonSerializer.Deserialize<AnalysisResponseDto>(SampleFilteredResponseJson())!;
        var wf = resp.WaveformResult;
        Assert.NotNull(wf);
        Assert.Null(wf!.BookFormula);
        Assert.Null(wf.ConductionAngleDeg);

        var f = wf.Filter;
        Assert.NotNull(f);
        Assert.Equal("C1", f!.CapacitorId);
        Assert.Equal("R1", f.LoadId);
        Assert.Equal(1e-4, f.C, 12);
        Assert.Equal(1000.0, f.RL, 6);
        Assert.Equal(0.1, f.Tau, 6);
        Assert.Equal(100.0, f.RippleFrequency, 6);
        Assert.Equal(0.7, f.Drop, 6);
        Assert.Equal(9.3, f.VPeak, 6);
        Assert.Equal(9.3, f.VMax, 6);
        Assert.Equal(8.522, f.VMin, 6);
        Assert.Equal(0.778, f.VR, 6);
        Assert.Equal(8.9223, f.VDc, 6);
        Assert.Equal(0.0872, f.Rf, 6);
        Assert.Equal(0.16, f.ConductionRatio, 6);

        Assert.NotNull(f.Book);
        Assert.Equal(0.93, f.Book!.VR, 6);
        Assert.Equal(8.835, f.Book.VDc, 6);
        Assert.Equal(0.1053, f.Book.Rf, 6);
        Assert.Equal(0.1, f.Book.Ratio, 6);
        Assert.True(f.Book.Within10Pct);

        // book = null
        var noBook = JsonSerializer.Deserialize<AnalysisResponseDto>(
            SampleFilteredResponseJson(includeFilter: true, includeBook: false))!;
        Assert.NotNull(noBook.WaveformResult!.Filter);
        Assert.Null(noBook.WaveformResult.Filter!.Book);

        // filter = null
        var noFilter = JsonSerializer.Deserialize<AnalysisResponseDto>(
            SampleFilteredResponseJson(includeFilter: false))!;
        Assert.Null(noFilter.WaveformResult!.Filter);
    }

    // ═══════════════════════════════════════════════════════
    //  2. DALGA ŞEKLİ KARTI SATIRLARI
    // ═══════════════════════════════════════════════════════

    [Fact]
    public void WaveformCard_FilterPresent_ShowsAllFilterRows_AndHidesUnfilteredRows()
    {
        var resp = JsonSerializer.Deserialize<AnalysisResponseDto>(
            SampleFilteredResponseJson(includeFilter: true, includeBook: true, within10Pct: true, includeStaleUnfilteredFields: true))!;

        RunOnSta(() =>
        {
            var panel = new AnalysisPanel();
            panel.ShowResults(resp);
            panel.SelectExplanationView(false);

            string joined = string.Join("\n", CollectRenderedTexts(panel.ResultsCard));

            Assert.Contains("Kondansatörlü filtre", joined);
            Assert.Contains("τ = RL·C", joined);
            Assert.Contains("100 ms", joined);
            Assert.Contains("1 kΩ", joined);
            Assert.Contains("100 µF", joined);
            Assert.Contains("Dalgalılık frekansı fr", joined);
            Assert.Contains("100 Hz", joined);
            Assert.Contains("VO,tepe", joined);
            Assert.Contains("9,3 V", joined);
            Assert.Contains("Vmax / Vmin", joined);
            Assert.Contains("9,3 V / 8,522 V", joined);
            Assert.Contains("Vr (sayısal)", joined);
            Assert.Contains("0,778 V", joined);
            Assert.Contains("Vr (ders notu formülü)", joined);
            Assert.Contains("0,93 V", joined);
            Assert.Contains("VDC (sayısal)", joined);
            Assert.Contains("8,922 V", joined);
            Assert.Contains("VDC (formül)", joined);
            Assert.Contains("8,835 V", joined);
            Assert.Contains("Rf (sayısal / formül)", joined);
            Assert.Contains("0,0872 (%8,72)", joined);
            Assert.Contains("0,1053 (%10,53)", joined);
            Assert.Contains("Diyotlar periyodun %16 kadar iletimde", joined);

            // Geçerli formülde uyarı ya da "uygulanmadı" notu görünmez
            Assert.DoesNotContain("Formül uygulanmadı", joined);
            Assert.DoesNotContain("Formül geçerlilik sınırının dışında", joined);

            // Filtresiz doğrultucu satırları gizlenir
            Assert.DoesNotContain("Kitap formülü", joined);
            Assert.DoesNotContain("İletim θ", joined);
        });
    }

    [Fact]
    public void WaveformCard_FilterNull_OmitsFilterBlock_AndShowsUnfilteredRows()
    {
        var resp = JsonSerializer.Deserialize<AnalysisResponseDto>(
            SampleFilteredResponseJson(includeFilter: false, includeStaleUnfilteredFields: true))!;

        RunOnSta(() =>
        {
            var panel = new AnalysisPanel();
            panel.ShowResults(resp);
            panel.SelectExplanationView(false);

            string joined = string.Join("\n", CollectRenderedTexts(panel.ResultsCard));

            Assert.DoesNotContain("Kondansatörlü filtre", joined);
            Assert.DoesNotContain("Diyotlar periyodun", joined);
            Assert.Contains("Kitap formülü", joined);
            Assert.Contains("İletim θ", joined);
        });
    }

    [Fact]
    public void WaveformCard_FilterBookNull_ShowsUnavailableNote_AndHidesBookRows()
    {
        var resp = JsonSerializer.Deserialize<AnalysisResponseDto>(
            SampleFilteredResponseJson(includeFilter: true, includeBook: false))!;

        RunOnSta(() =>
        {
            var panel = new AnalysisPanel();
            panel.ShowResults(resp);
            panel.SelectExplanationView(false);

            string joined = string.Join("\n", CollectRenderedTexts(panel.ResultsCard));

            Assert.Contains("Kondansatörlü filtre", joined);
            Assert.Contains("Vr (sayısal)", joined);
            Assert.Contains("VDC (sayısal)", joined);
            Assert.Contains("Rf (sayısal)", joined);
            Assert.DoesNotContain("Vr (ders notu formülü)", joined);
            Assert.DoesNotContain("VDC (formül)", joined);
            Assert.DoesNotContain("Rf (sayısal / formül)", joined);
            Assert.Contains("Formül uygulanmadı (Vr tepe değere göre çok büyük ya da giriş sinüs değil)", joined);
            Assert.DoesNotContain("Formül geçerlilik sınırının dışında", joined);
        });
    }

    [Fact]
    public void WaveformCard_FilterWithin10PctFalse_ShowsWarningLine()
    {
        var resp = JsonSerializer.Deserialize<AnalysisResponseDto>(
            SampleFilteredResponseJson(includeFilter: true, includeBook: true, within10Pct: false))!;

        RunOnSta(() =>
        {
            var panel = new AnalysisPanel();
            panel.ShowResults(resp);
            panel.SelectExplanationView(false);

            string joined = string.Join("\n", CollectRenderedTexts(panel.ResultsCard));
            Assert.Contains("Formül geçerlilik sınırının dışında (Vr > %10)", joined);
            Assert.DoesNotContain("Formül uygulanmadı", joined);

            // Uyarı satırı InfoBar.Warning çerçevesi içinde gelir
            var borders = FindDescendants<Border>(panel.ResultsCard);
            Assert.NotEmpty(borders);
        });
    }

    // ═══════════════════════════════════════════════════════
    //  3. GRAFİK: KESİKLİ V_DC ÇİZGİSİ VE ETİKETİ (AÇIK + KOYU TEMA)
    // ═══════════════════════════════════════════════════════

    [Fact]
    public void WaveformPlot_Filtered_DrawsDashedVDcLineAndLabel_InLightAndDarkThemes()
    {
        var filteredWf = JsonSerializer.Deserialize<AnalysisResponseDto>(SampleFilteredResponseJson())!.WaveformResult!;
        var unfilteredWf = JsonSerializer.Deserialize<AnalysisResponseDto>(
            SampleFilteredResponseJson(includeFilter: false))!.WaveformResult!;

        RunOnSta(() =>
        {
            // Canlı WPF kontrolü STA üzerinde hatasız yüklenir
            var view = new WaveformPlotView();
            view.LoadData(filteredWf);

            // Hem açık hem koyu tema sözlükleriyle grafik üretimi hatasız çalışır
            string[] themeUris =
            {
                "pack://application:,,,/CircuitAnalyzer;component/Themes/Light.xaml",
                "pack://application:,,,/CircuitAnalyzer;component/Themes/Dark.xaml",
            };

            foreach (string uri in themeUris)
            {
                var dict = new ResourceDictionary { Source = new Uri(uri, UriKind.Absolute) };
                ScottPlot.Color ThemeColor(string key)
                {
                    var brush = Assert.IsType<SolidColorBrush>(dict[key]);
                    var c = brush.Color;
                    return new ScottPlot.Color(c.R, c.G, c.B, c.A);
                }

                var (scale, unit) = WaveformPlotView.TimeUnitFor(filteredWf);

                var plotFiltered = new ScottPlot.Plot();
                WaveformPlotView.BuildPlot(plotFiltered, filteredWf, scale, unit, 500, 220, ThemeColor);

                var hLines = plotFiltered.GetPlottables<HorizontalLine>().ToList();
                // Sıfır ekseni + V_DC çizgisi
                var dcLine = Assert.Single(hLines, l => Math.Abs(l.Y - filteredWf.Filter!.VDc) < 1e-6);
                Assert.Equal(ScottPlot.LinePattern.Dashed, dcLine.LinePattern);
                Assert.Equal(ThemeColor("Brush.Success"), dcLine.Color);

                var labels = plotFiltered.GetPlottables<Text>().ToList();
                var dcLabel = Assert.Single(labels, t => t.LabelText == "VDC");
                Assert.Equal(filteredWf.Filter!.VDc, dcLabel.Location.Y, 6);

                // PNG üretimi iki temada da çökmeden tamamlanır
                byte[] png = plotFiltered.GetImageBytes(600, 260, ScottPlot.ImageFormat.Png);
                Assert.NotEmpty(png);

                // Filtresiz durumda V_DC çizgisi ve etiketi eklenmez
                var plotUnfiltered = new ScottPlot.Plot();
                WaveformPlotView.BuildPlot(plotUnfiltered, unfilteredWf, scale, unit, 500, 220, ThemeColor);
                Assert.DoesNotContain(plotUnfiltered.GetPlottables<HorizontalLine>(),
                    l => Math.Abs(l.Y - filteredWf.Filter!.VDc) < 1e-6);
                Assert.DoesNotContain(plotUnfiltered.GetPlottables<Text>(), t => t.LabelText == "VDC");
            }
        });
    }

    // ═══════════════════════════════════════════════════════
    //  4. YAZDIRMA BLOĞU
    // ═══════════════════════════════════════════════════════

    [Fact]
    public void PrintContentAndSolutionPrinter_IncludeFilterBlock_AndHandleBookNullAndOutOfRange()
    {
        var respOk = JsonSerializer.Deserialize<AnalysisResponseDto>(
            SampleFilteredResponseJson(includeFilter: true, includeBook: true, within10Pct: true, includeStaleUnfilteredFields: true))!;
        var respNoBook = JsonSerializer.Deserialize<AnalysisResponseDto>(
            SampleFilteredResponseJson(includeFilter: true, includeBook: false))!;
        var respWarn = JsonSerializer.Deserialize<AnalysisResponseDto>(
            SampleFilteredResponseJson(includeFilter: true, includeBook: true, within10Pct: false))!;

        var rows = PrintContent.WaveformFilterRows(respOk.WaveformResult);
        Assert.Equal(9, rows.Count);
        Assert.Equal("τ = R_L·C", rows[0].Label);
        Assert.Contains("100 ms", rows[0].Value);
        Assert.Equal("Diyotlar periyodun %16 kadar iletimde", PrintContent.WaveformFilterConductionLine(respOk.WaveformResult));
        Assert.Null(PrintContent.WaveformFilterNote(respOk.WaveformResult));

        var noteNoBook = PrintContent.WaveformFilterNote(respNoBook.WaveformResult);
        Assert.NotNull(noteNoBook);
        Assert.False(noteNoBook!.Value.IsWarning);
        Assert.Contains("Formül uygulanmadı", noteNoBook.Value.Text);

        var noteWarn = PrintContent.WaveformFilterNote(respWarn.WaveformResult);
        Assert.NotNull(noteWarn);
        Assert.True(noteWarn!.Value.IsWarning);
        Assert.Contains("Formül geçerlilik sınırının dışında", noteWarn.Value.Text);

        Assert.Contains("V_DC", PrintContent.WaveformCaption(respOk.WaveformResult!));

        RunOnSta(() =>
        {
            var docOk = SolutionPrinter.BuildDocument(new PrintInput
            {
                Response = respOk,
                Method = "Dalga Şekli",
                Title = "Köprü doğrultucu + kondansatörlü filtre",
            });
            string textOk = CollectFlowDocumentText(docOk);
            Assert.Contains("Kondansatörlü filtre", textOk);
            Assert.Contains("100 ms", textOk);
            Assert.Contains("100 Hz", textOk);
            Assert.Contains("9,3 V / 8,522 V", textOk);
            Assert.Contains("0,778 V", textOk);
            Assert.Contains("0,93 V", textOk);
            Assert.Contains("8,922 V", textOk);
            Assert.Contains("8,835 V", textOk);
            Assert.Contains("0,0872 (%8,72)", textOk);
            Assert.Contains("0,1053 (%10,53)", textOk);
            Assert.Contains("Diyotlar periyodun %16 kadar iletimde", textOk);
            Assert.DoesNotContain("Kitap formülü", textOk);
            Assert.DoesNotContain("İletim θ", textOk);

            var docNoBook = SolutionPrinter.BuildDocument(new PrintInput
            {
                Response = respNoBook,
                Method = "Dalga Şekli",
                Title = "Filtre (formülsüz)",
            });
            string textNoBook = CollectFlowDocumentText(docNoBook);
            Assert.Contains("Formül uygulanmadı", textNoBook);
            Assert.DoesNotContain("Formül geçerlilik sınırının dışında", textNoBook);

            var docWarn = SolutionPrinter.BuildDocument(new PrintInput
            {
                Response = respWarn,
                Method = "Dalga Şekli",
                Title = "Filtre (uyarı)",
            });
            string textWarn = CollectFlowDocumentText(docWarn);
            Assert.Contains("Formül geçerlilik sınırının dışında", textWarn);
        });
    }

    // ═══════════════════════════════════════════════════════
    //  5. HAZIR ÖRNEK DEVRE
    // ═══════════════════════════════════════════════════════

    [Fact]
    public void ExampleCircuit_AcBridgeRectifierWithCapacitorFilter_AppendedAtEnd_LoadsAndPutsCapacitorAcrossLoad()
    {
        // En sona eklenmeli; mevcut indeksler (ör. All[12]) kaymamalı
        Assert.Equal((Func<ExampleCircuit>)ExampleCircuits.AcClamperSiSquare, ExampleCircuits.All[12]);
        Assert.Equal((Func<ExampleCircuit>)ExampleCircuits.AcBridgeRectifierWithCapacitorFilter, ExampleCircuits.All[^1]);

        var c = ExampleCircuits.AcBridgeRectifierWithCapacitorFilter();
        Assert.Equal("Köprü doğrultucu + kondansatörlü filtre", c.Name);
        Assert.Equal(AnalysisTypes.Waveform, c.SuggestedAnalysisType);
        Assert.Equal("R1", c.SuggestedWaveformOutput);

        var vac = Assert.Single(c.Elements.OfType<AcVoltageSource>());
        Assert.Equal(AcWaveform.Sine, vac.Waveform);
        Assert.Equal(12.0, vac.Amplitude, 6);
        Assert.Equal(50.0, vac.Frequency, 6);
        Assert.Equal(AcValueKind.Rms, vac.ValueKind);

        var diodes = c.Elements.OfType<Diode>().ToList();
        Assert.Equal(4, diodes.Count);
        Assert.All(diodes, d => Assert.Equal(DiodeModel.Si, d.Model));

        var r1 = Assert.Single(c.Elements.OfType<Resistor>());
        Assert.Equal("R1", r1.Id);
        Assert.Equal(1000.0, r1.Value, 6);

        var c1 = Assert.Single(c.Elements.OfType<Capacitor>());
        Assert.Equal("C1", c1.Id);
        Assert.Equal(470e-6, c1.Value, 12);

        var netlist = NetlistBuilder.Build(c.Elements, c.Wires);
        Assert.True(netlist.HasGround);
        Assert.True(netlist.HasAcSource);

        int acPos = netlist.NodeMap[vac.Pins[0]];
        int acNeg = netlist.NodeMap[vac.Pins[1]];
        int outNode = netlist.NodeMap[r1.Pins[0]];
        int gndNode = netlist.NodeMap[r1.Pins[1]];

        // 4 ayrı düğüm: AC+, AC−, OUT+, GND (0)
        Assert.Equal(0, gndNode);
        Assert.NotEqual(0, acPos);
        Assert.NotEqual(0, acNeg);
        Assert.NotEqual(0, outNode);
        Assert.NotEqual(acPos, acNeg);
        Assert.NotEqual(acPos, outNode);
        Assert.NotEqual(acNeg, outNode);

        // C1, yük direnci R1 ile tam paralel bağlı (aynı iki düğüm arasında)
        var r1Nodes = new HashSet<int> { netlist.NodeMap[r1.Pins[0]], netlist.NodeMap[r1.Pins[1]] };
        var c1Nodes = new HashSet<int> { netlist.NodeMap[c1.Pins[0]], netlist.NodeMap[c1.Pins[1]] };
        Assert.Equal(r1Nodes, c1Nodes);

        // Köprü diyot bağlantıları: D1 (AC+→OUT), D2 (AC−→OUT), D3 (0→AC+), D4 (0→AC−)
        var d1 = diodes.Single(d => d.Id == "D1");
        var d2 = diodes.Single(d => d.Id == "D2");
        var d3 = diodes.Single(d => d.Id == "D3");
        var d4 = diodes.Single(d => d.Id == "D4");
        Assert.Equal((acPos, outNode), (netlist.NodeMap[d1.Pins[0]], netlist.NodeMap[d1.Pins[1]]));
        Assert.Equal((acNeg, outNode), (netlist.NodeMap[d2.Pins[0]], netlist.NodeMap[d2.Pins[1]]));
        Assert.Equal((0, acPos), (netlist.NodeMap[d3.Pins[0]], netlist.NodeMap[d3.Pins[1]]));
        Assert.Equal((0, acNeg), (netlist.NodeMap[d4.Pins[0]], netlist.NodeMap[d4.Pins[1]]));

        Assert.Contains($"VAC1 {acPos} {acNeg} SINE(0 12 50 0 0 0) RMS", netlist.Text);
        Assert.Contains($"R1 {outNode} 0 1000", netlist.Text);
        Assert.Contains($"C1 {outNode} 0 470u", netlist.Text);

        // MainWindow.LoadExample hatasız yükler ve yöntemi/çıkışı ayarlar
        RunOnSta(() =>
        {
            var win = new MainWindow();
            win.LoadExample(c);
            var settings = win.AnalysisPanel.GetAnalysisSettings();
            Assert.Equal(AnalysisTypes.Waveform, settings.Type);
            Assert.Equal("R1", settings.WaveformOutput);
        });
    }
}
