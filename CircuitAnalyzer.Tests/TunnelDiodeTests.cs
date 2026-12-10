using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Text.Json;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Shapes;
using CircuitAnalyzer.WPF;
using CircuitAnalyzer.WPF.Models;
using CircuitAnalyzer.WPF.Services;
using CircuitAnalyzer.WPF.Views;
using Xunit;

namespace CircuitAnalyzer.Tests;

[Collection(WpfUiCollection.Name)]
public class TunnelDiodeTests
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

    private static Dictionary<Pin, int> MakeMap(CircuitElement el, int anode = 2, int cathode = 0) => new()
    {
        [el.Pins[0]] = anode,
        [el.Pins[1]] = cathode,
    };

    private static List<string> CollectRenderedTexts(DependencyObject root)
    {
        var texts = new List<string>();
        void Walk(DependencyObject obj)
        {
            if (obj is TextBlock tb)
            {
                string t = tb.Inlines.Count > 0
                    ? string.Concat(tb.Inlines.Select(ExtractInlineText))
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

    private static string ExtractInlineText(Inline inline) => inline switch
    {
        Run r => r.Text,
        Span s => string.Concat(s.Inlines.Select(ExtractInlineText)),
        LineBreak => "\n",
        _ => string.Empty,
    };

    private const string SampleThreePointJson = """
    {
      "status": "success",
      "mode": "DC",
      "analysis_type": "NODAL",
      "results": {
        "node_voltages": { "1": { "value": 1.0, "unit": "V" }, "2": { "value": 0.090909, "unit": "V" } },
        "element_currents": {
          "D1": { "value": 0.0090909, "unit": "A", "direction": "2→0" }
        }
      },
      "diodes": [
        {
          "id": "D1",
          "model": "TUNNEL",
          "v_t": 0.0,
          "state": "TUNNEL",
          "region": "TUNNEL",
          "ip": 0.01,
          "vp": 0.1,
          "iv": 0.001,
          "vv": 0.4,
          "vf": 0.6,
          "v_ak": 0.090909,
          "i": 0.0090909
        }
      ],
      "load_line": {
        "device_id": "D1",
        "v_th": 1.0,
        "r_th": 100.0,
        "i_sc": 0.01,
        "curve": [
          { "v": -0.05, "i": -0.005 },
          { "v": 0.0,   "i": 0.0 },
          { "v": 0.1,   "i": 0.01 },
          { "v": 0.4,   "i": 0.001 },
          { "v": 0.6,   "i": 0.01 },
          { "v": 0.7,   "i": 0.0145 }
        ],
        "v_min": -0.05,
        "v_max": 0.7,
        "i_min": -0.005,
        "i_max": 0.015,
        "peak":   { "v": 0.1, "i": 0.01 },
        "valley": { "v": 0.4, "i": 0.001 },
        "points": [
          { "name": "Q1", "v": 0.090909, "i": 0.0090909, "region": "TUNNEL",    "stable": true },
          { "name": "Q2", "v": 0.15,     "i": 0.0085,    "region": "NEGATIVE",  "stable": false },
          { "name": "Q3", "v": 0.490909, "i": 0.0050909, "region": "DIFFUSION", "stable": true }
        ],
        "chosen": 0
      }
    }
    """;

    // ═══════════════════════════════════════════════════════
    //  1. MODEL VE NETLİST
    // ═══════════════════════════════════════════════════════

    [Fact]
    public void ToNetlistEntry_Tunnel_AlwaysWritesAllFiveParametersInInvariantFormat()
    {
        var d = new Diode(DiodeModel.Tunnel) { Id = "D1" };
        Assert.Equal("Tünel", d.ModelLabel);
        Assert.Equal("TUNNEL", d.NetlistModel);
        Assert.Equal(0.01, d.PeakCurrent, 6);
        Assert.Equal(0.1, d.PeakVoltage, 6);
        Assert.Equal(0.001, d.ValleyCurrent, 6);
        Assert.Equal(0.4, d.ValleyVoltage, 6);
        Assert.Equal(0.6, d.TunnelForwardVoltage, 6);
        Assert.Equal("D1 2 0 TUNNEL IP=0.01 VP=0.1 IV=0.001 VV=0.4 VF=0.6", d.ToNetlistEntry(MakeMap(d)));

        Assert.Equal("D", CircuitClipboard.GetPrefixForElement(d));
        Assert.False(DependentSource.CanBeControl(d));

        var custom = new Diode(DiodeModel.Tunnel)
        {
            Id = "D2",
            PeakCurrent = 0.005,
            PeakVoltage = 0.08,
            ValleyCurrent = 0.0005,
            ValleyVoltage = 0.35,
            TunnelForwardVoltage = 0.55
        };
        Assert.Equal(
            "D2 3 1 TUNNEL IP=0.005 VP=0.08 IV=0.0005 VV=0.35 VF=0.55",
            custom.ToNetlistEntry(MakeMap(custom, 3, 1)));
    }

    // ═══════════════════════════════════════════════════════
    //  2. BELGE KAYIT / YÜKLEME (ROUND-TRIP + ESKİ DOSYA)
    // ═══════════════════════════════════════════════════════

    [Fact]
    public void CircuitDocument_RoundTrip_PreservesTunnelDiode_AndLoadsLegacyFiles()
    {
        var tunnel = new Diode(DiodeModel.Tunnel)
        {
            Id = "D1",
            PeakCurrent = 0.012,
            PeakVoltage = 0.09,
            ValleyCurrent = 0.0015,
            ValleyVoltage = 0.38,
            TunnelForwardVoltage = 0.62,
            Position = new Point(160, 120),
            Rotation = 90
        };

        string json = CircuitDocument.FromCircuit(new[] { tunnel }, Array.Empty<Wire>()).ToJson();
        Assert.Contains("\"model\": \"TUNNEL\"", json);
        Assert.Contains("\"ip\": 0.012", json);
        Assert.Contains("\"vp\": 0.09", json);
        Assert.Contains("\"iv\": 0.0015", json);
        Assert.Contains("\"vv\": 0.38", json);
        Assert.Contains("\"vf\": 0.62", json);

        var restored = Assert.Single(CircuitDocument.FromJson(json).ToCircuit("TunnelRT").Elements.OfType<Diode>());
        Assert.Equal(DiodeModel.Tunnel, restored.Model);
        Assert.Equal(0.012, restored.PeakCurrent, 6);
        Assert.Equal(0.09, restored.PeakVoltage, 6);
        Assert.Equal(0.0015, restored.ValleyCurrent, 6);
        Assert.Equal(0.38, restored.ValleyVoltage, 6);
        Assert.Equal(0.62, restored.TunnelForwardVoltage, 6);
        Assert.Equal(90, restored.Rotation);

        // Si diyot dosyasında tünel alanları yazılmamalı
        string siJson = CircuitDocument.FromCircuit(new[] { new Diode(DiodeModel.Si) { Id = "D2" } }, Array.Empty<Wire>()).ToJson();
        Assert.DoesNotContain("\"ip\"", siJson);
        Assert.DoesNotContain("\"iv\"", siJson);
        Assert.DoesNotContain("\"vv\"", siJson);

        // Eski dosya (tünel alanları olmadan): hem normal diyot hem parametresiz TUNNEL güvenle açılır
        const string oldJson = """
        {
          "format": "devre-analizi",
          "version": 1,
          "elements": [
            { "type": "DIODE", "id": "D1", "model": "SI", "x": 100, "y": 100, "rotation": 0 },
            { "type": "DIODE", "id": "D2", "model": "TUNNEL", "x": 200, "y": 100, "rotation": 0 }
          ],
          "wires": []
        }
        """;
        var oldCircuit = CircuitDocument.FromJson(oldJson).ToCircuit("OldFile");
        var d1 = oldCircuit.Elements.OfType<Diode>().Single(x => x.Id == "D1");
        var d2 = oldCircuit.Elements.OfType<Diode>().Single(x => x.Id == "D2");
        Assert.Equal(DiodeModel.Si, d1.Model);
        Assert.Equal(DiodeModel.Tunnel, d2.Model);
        Assert.Equal(Diode.DefaultTunnelPeakCurrent, d2.PeakCurrent, 6);
        Assert.Equal(Diode.DefaultTunnelForwardVoltage, d2.TunnelForwardVoltage, 6);
    }

    // ═══════════════════════════════════════════════════════
    //  3. DÜZENLEYİCİ DOĞRULAMASI VE FORMU
    // ═══════════════════════════════════════════════════════

    [Fact]
    public void Editor_ValidateTunnelFields_AcceptsValidAndRejectsInvalidWithTurkishMessages()
    {
        Assert.Null(ElementEditorWindow.ValidateTunnelFields(
            "10", "0,1", "1", "0,4", "0,6",
            out double ip, out double vp, out double iv, out double vv, out double vf));
        Assert.Equal(0.01, ip, 6);
        Assert.Equal(0.1, vp, 6);
        Assert.Equal(0.001, iv, 6);
        Assert.Equal(0.4, vv, 6);
        Assert.Equal(0.6, vf, 6);

        // Birim ekli girişler de doğru SI değerine döner
        Assert.Null(ElementEditorWindow.ValidateTunnelFields(
            "0,01 A", "100 mV", "500 µA", "0,4 V", "10",
            out ip, out vp, out iv, out vv, out vf));
        Assert.Equal(0.01, ip, 6);
        Assert.Equal(0.1, vp, 6);
        Assert.Equal(0.0005, iv, 6);
        Assert.Equal(0.4, vv, 6);
        Assert.Equal(10.0, vf, 6);

        // Sıfır veya negatif reddedilir
        Assert.Contains("I_P", ElementEditorWindow.ValidateTunnelFields("0", "0,1", "1", "0,4", "0,6", out _, out _, out _, out _, out _)!);
        Assert.Contains("V_P", ElementEditorWindow.ValidateTunnelFields("10", "-0,1", "1", "0,4", "0,6", out _, out _, out _, out _, out _)!);
        Assert.Contains("I_V", ElementEditorWindow.ValidateTunnelFields("10", "0,1", "0", "0,4", "0,6", out _, out _, out _, out _, out _)!);
        Assert.Contains("V_V", ElementEditorWindow.ValidateTunnelFields("10", "0,1", "1", "0", "0,6", out _, out _, out _, out _, out _)!);
        Assert.Contains("V_F", ElementEditorWindow.ValidateTunnelFields("10", "0,1", "1", "0,4", "", out _, out _, out _, out _, out _)!);

        // Sıralama ve üst sınır: V_P < V_V < V_F ≤ 10 V, I_V < I_P
        Assert.Contains("V_P", ElementEditorWindow.ValidateTunnelFields("10", "0,4", "1", "0,4", "0,6", out _, out _, out _, out _, out _)!);
        Assert.Contains("V_V", ElementEditorWindow.ValidateTunnelFields("10", "0,1", "1", "0,6", "0,6", out _, out _, out _, out _, out _)!);
        Assert.Contains("10",  ElementEditorWindow.ValidateTunnelFields("10", "0,1", "1", "0,4", "10,1", out _, out _, out _, out _, out _)!);
        Assert.Contains("I_V", ElementEditorWindow.ValidateTunnelFields("10", "0,1", "10", "0,4", "0,6", out _, out _, out _, out _, out _)!);
        Assert.Contains("I_V", ElementEditorWindow.ValidateTunnelFields("10", "0,1", "12", "0,4", "0,6", out _, out _, out _, out _, out _)!);
    }

    [Fact]
    public void Editor_DiodeForm_PreFillsTunnelDefaultsShowsNoteAndCommits()
    {
        RunOnSta(() =>
        {
            var d = new Diode(DiodeModel.Tunnel) { Id = "D1" };
            var editor = new ElementEditorWindow(d);
            var modelCombo = Assert.Single(editor.PropertiesPanel.Children.OfType<ComboBox>());
            Assert.Equal(9, modelCombo.SelectedIndex);

            var tunnelPanel = editor.PropertiesPanel.Children.OfType<StackPanel>().Last();
            Assert.Equal(Visibility.Visible, tunnelPanel.Visibility);
            var boxes = tunnelPanel.Children.OfType<TextBox>().ToList();
            Assert.Equal(5, boxes.Count);
            Assert.Equal("10", boxes[0].Text);
            Assert.Equal("0,1", boxes[1].Text);
            Assert.Equal("1", boxes[2].Text);
            Assert.Equal("0,4", boxes[3].Text);
            Assert.Equal("0,6", boxes[4].Text);

            var texts = CollectRenderedTexts(tunnelPanel);
            Assert.Contains(texts, t => t.Contains("Örnek değerler; kendi diyotunuzun kataloğundaki değerleri girin."));

            boxes[0].Text = "15";
            boxes[2].Text = "2";
            Assert.True(editor.TryApplyForTest());
            Assert.Equal(0.015, d.PeakCurrent, 6);
            Assert.Equal(0.002, d.ValleyCurrent, 6);

            // Geçersiz giriş (I_V >= I_P) uygulanmaz
            var editor2 = new ElementEditorWindow(d);
            var panel2 = editor2.PropertiesPanel.Children.OfType<StackPanel>().Last();
            var boxes2 = panel2.Children.OfType<TextBox>().ToList();
            boxes2[2].Text = "20";
            Assert.False(editor2.TryApplyForTest());
        });
    }

    // ═══════════════════════════════════════════════════════
    //  4. SEMBOL VE ÇEKMECE DÜĞMESİ
    // ═══════════════════════════════════════════════════════

    [Fact]
    public void CreateVisual_Tunnel_DrawsBracketCathodeBarAndLabel()
    {
        RunOnSta(() =>
        {
            var d = new Diode(DiodeModel.Tunnel) { Id = "D1" };
            Assert.Equal(new Point(0, 20), d.Pins[0].RelativePosition);
            Assert.Equal(new Point(80, 20), d.Pins[1].RelativePosition);

            var canvas = Assert.IsType<Canvas>(d.CreateVisual());
            Assert.Equal(80, canvas.Width);
            Assert.Equal(40, canvas.Height);

            var texts = canvas.Children.OfType<TextBlock>().Select(t => t.Text).ToList();
            Assert.Contains("Tünel", texts);
            Assert.Contains("D1", texts);

            // Katot köşeli parantezi: 4 nokta, iki uç anot tarafına (sola) kıvrık
            var bracket = Assert.Single(canvas.Children.OfType<Polyline>());
            Assert.Equal(4, bracket.Points.Count);
            Assert.True(bracket.Points[0].X < bracket.Points[1].X);
            Assert.True(bracket.Points[3].X < bracket.Points[2].X);
            Assert.Equal(bracket.Points[0].Y, bracket.Points[1].Y);
            Assert.Equal(bracket.Points[2].Y, bracket.Points[3].Y);
        });
    }

    [Fact]
    public void DrawerButton_BtnAddTunnel_PlacesTunnelDiodeWithDCounter()
    {
        RunOnSta(() =>
        {
            var win = new MainWindow();
            var c = new ExampleCircuit { Name = "WithOneDiode" };
            c.Add(new Diode(DiodeModel.Si), "D1", 100, 100);
            c.Add(new GroundElement(), "GND1", 100, 220);
            win.LoadExample(c);

            win.RailSemiconductor.IsChecked = true;
            win.BtnAddTunnel.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

            Assert.False(win.IsElementDrawerOpen);
            Assert.Contains("D2", win.TxtStatus.Text);
            Assert.True(win.HandleKeyDown(System.Windows.Input.Key.Escape));
        });
    }

    // ═══════════════════════════════════════════════════════
    //  5. DTO, SONUÇ TABLOSU, YAZDIRMA VE OVERLAY METNİ
    // ═══════════════════════════════════════════════════════

    [Fact]
    public void ApiModels_DeserializeSampleTunnelResponseWithLoadLine()
    {
        var dto = JsonSerializer.Deserialize<AnalysisResponseDto>(SampleThreePointJson);
        Assert.NotNull(dto);

        var d = Assert.Single(dto!.DiodeResults!);
        Assert.Equal("D1", d.Id);
        Assert.Equal("TUNNEL", d.Model);
        Assert.Equal("TUNNEL", d.State);
        Assert.Equal("TUNNEL", d.Region);
        Assert.Equal(0.01, d.Ip!.Value, 6);
        Assert.Equal(0.1, d.Vp!.Value, 6);
        Assert.Equal(0.001, d.Iv!.Value, 6);
        Assert.Equal(0.4, d.Vv!.Value, 6);
        Assert.Equal(0.6, d.Vf!.Value, 6);
        Assert.Equal(0.090909, d.VAk, 6);
        Assert.Equal(0.0090909, d.I, 6);

        var ll = dto.LoadLineResult;
        Assert.NotNull(ll);
        Assert.Equal("D1", ll!.DeviceId);
        Assert.Equal(1.0, ll.VTh!.Value, 6);
        Assert.Equal(100.0, ll.RTh!.Value, 6);
        Assert.Equal(0.01, ll.ISc, 6);
        Assert.Equal(6, ll.Curve.Count);
        Assert.Equal(0.1, ll.Peak!.V, 6);
        Assert.Equal(0.01, ll.Peak.I, 6);
        Assert.Equal(0.4, ll.Valley!.V, 6);
        Assert.Equal(0.001, ll.Valley.I, 6);
        Assert.Equal(3, ll.Points.Count);
        Assert.Equal(0, ll.Chosen);
        Assert.True(ll.Points[0].Stable);
        Assert.False(ll.Points[1].Stable);
        Assert.True(ll.Points[2].Stable);
        Assert.Equal(0.15, ll.Points[1].V, 6);
        Assert.Equal(0.0085, ll.Points[1].I, 6);
        Assert.Equal(0.490909, ll.Points[2].V, 6);
        Assert.Equal(0.0050909, ll.Points[2].I, 6);

        // Yazdırma figür listesinde yük doğrusu yer alır
        var figs = PrintContent.Figures(dto);
        Assert.Contains(figs, f => f.Kind == PrintFigureKind.LoadLinePlot);
    }

    [Theory]
    [InlineData("REVERSE",   "ters yönde (tünel iletimi)")]
    [InlineData("TUNNEL",    "tünel bölgesi")]
    [InlineData("PEAK",      "tepe noktası")]
    [InlineData("NEGATIVE",  "negatif direnç bölgesi")]
    [InlineData("VALLEY",    "çukur noktası")]
    [InlineData("DIFFUSION", "klasik diyot bölgesi")]
    public void DiodeTableAndPrint_ShowTunnelRegionWordAndNeverVT(string region, string expectedTurkish)
    {
        var dto = new DiodeResultDto
        {
            Id = "D1",
            Model = "TUNNEL",
            VT = 0.0,
            State = "TUNNEL",
            Region = region,
            VAk = region == "REVERSE" ? -0.05 : 0.090909,
            I = region == "REVERSE" ? -0.005 : 0.0090909
        };

        string line = AnalysisPanel.FormatDiodeLine(dto);
        Assert.Contains("tünel diyot", line);
        Assert.Contains(expectedTurkish, line);
        Assert.DoesNotContain("V_T", line);
        Assert.DoesNotContain("iletimde", line);
        Assert.DoesNotContain("yalıtımda", line);

        var row = Assert.Single(PrintContent.DiodeRows(new[] { dto }));
        Assert.Equal("D1 (tünel diyot)", row.Name);
        Assert.Equal(expectedTurkish, row.State);
        Assert.DoesNotContain("V_T", row.Name);
        Assert.DoesNotContain("iletimde", row.State);
        Assert.DoesNotContain("yalıtımda", row.State);
    }

    [Fact]
    public void ResultOverlay_TunnelDiode_ShowsCurrentAndRegionWordOnSecondLine()
    {
        RunOnSta(() =>
        {
            var c = ExampleCircuits.DcTunnelDiodeThreePoints();
            var netlist = NetlistBuilder.Build(c.Elements, c.Wires);
            var canvas = new Canvas();
            var overlay = new ResultOverlay(canvas);

            var resp = JsonSerializer.Deserialize<AnalysisResponseDto>(SampleThreePointJson)!;
            overlay.ShowResults(netlist, c.Elements, c.Wires, resp);

            var rendered = CollectRenderedTexts(canvas);
            string diodeText = Assert.Single(rendered, t => t.Contains("tünel bölgesi"));
            Assert.Contains("9,091 mA (2→0)", diodeText);
            Assert.Contains("\n", diodeText);
            Assert.DoesNotContain("V_T", diodeText);
            Assert.DoesNotContain("iletimde", diodeText);
            Assert.DoesNotContain("yalıtımda", diodeText);
        });
    }

    // ═══════════════════════════════════════════════════════
    //  6. YÜK DOĞRUSU GRAFİĞİ (LoadLinePlotView)
    // ═══════════════════════════════════════════════════════

    [Fact]
    public void LoadLinePlotView_RendersThreePoints_CurrentSourceNullRth_AndOffAxisVthNote()
    {
        RunOnSta(() =>
        {
            // Durum 1: 3 çalışma noktası + V_th = 1 V eksen dışında (v_max = 0,7 V)
            var resp = JsonSerializer.Deserialize<AnalysisResponseDto>(SampleThreePointJson)!;
            var ll = resp.LoadLineResult!;

            var view = new LoadLinePlotView();
            view.LoadData(ll);
            view.Measure(new Size(420, 320));
            view.Arrange(new Rect(0, 0, 420, 320));

            string summary = string.Concat(CollectRenderedTexts(view.TxtSummaryInfo));
            Assert.Contains("Vth = 1 V", summary.Replace("\n", ""));
            Assert.Contains("Rth = 100 Ω", summary.Replace("\n", ""));
            Assert.Contains("Q =", summary);
            Assert.Contains("9,091 mA", summary);

            Assert.Equal(Visibility.Visible, view.TxtOffAxisNote.Visibility);
            string note = string.Concat(CollectRenderedTexts(view.TxtOffAxisNote));
            Assert.Contains("grafiğin dışında", note);
            Assert.Contains("1 V", note);

            // Büyütme katmanı (PlotOverlay) sorunsuz açılıp kapanır
            var plotOverlay = new PlotOverlay();
            plotOverlay.Show(ll, animate: false);
            Assert.True(plotOverlay.IsOpen);
            plotOverlay.Close(animate: false);
            Assert.False(plotOverlay.IsOpen);

            // AnalysisPanel içinde sekme çubuğunun üstünde kart olarak yerleşir
            var panel = new AnalysisPanel();
            panel.ShowResults(resp);
            var loadLineCards = panel.ResultsContainer.Children
                .OfType<Border>()
                .Select(b => b.Child)
                .OfType<LoadLinePlotView>()
                .ToList();
            Assert.Single(loadLineCards);

            // Durum 2: R_th null (akım kaynağıyla sürülüyor → yatay yük doğrusu, not gizli)
            var currentSourceLl = new LoadLineDto
            {
                DeviceId = "D1",
                VTh = null,
                RTh = null,
                ISc = 0.005,
                Curve = ll.Curve,
                VMin = 0.0,
                VMax = 0.7,
                IMin = 0.0,
                IMax = 0.012,
                Peak = ll.Peak,
                Valley = ll.Valley,
                Points = new List<LoadLinePointDto>
                {
                    new() { Name = "Q1", V = 0.05, I = 0.005, Region = "TUNNEL", Stable = true },
                    new() { Name = "Q2", V = 0.25, I = 0.005, Region = "NEGATIVE", Stable = null },
                },
                Chosen = 0,
            };
            var viewHoriz = new LoadLinePlotView();
            viewHoriz.LoadData(currentSourceLl);
            Assert.Contains("akım kaynağıyla sürülüyor", LoadLinePlotView.FormatSubtitle(currentSourceLl));
            Assert.Equal(Visibility.Collapsed, viewHoriz.TxtOffAxisNote.Visibility);

            var clippedHoriz = LoadLinePlotView.ClipLoadLine(0.005, null, 0.0, 0.7, 0.0, 0.012);
            Assert.NotNull(clippedHoriz);
            Assert.Equal(0.0, clippedHoriz!.Value.Start.V, 6);
            Assert.Equal(0.7, clippedHoriz.Value.End.V, 6);
            Assert.Equal(0.005, clippedHoriz.Value.Start.I, 6);
            Assert.Equal(0.005, clippedHoriz.Value.End.I, 6);

            // Durum 3: V_th eksen içinde ise grafik dışı notu gösterilmez
            var insideLl = new LoadLineDto
            {
                DeviceId = "D1",
                VTh = 0.5,
                RTh = 100.0,
                ISc = 0.005,
                Curve = ll.Curve,
                VMin = 0.0,
                VMax = 0.7,
                IMin = 0.0,
                IMax = 0.012,
                Points = new List<LoadLinePointDto>
                {
                    new() { Name = "Q1", V = 0.045, I = 0.00455, Region = "TUNNEL", Stable = true },
                },
                Chosen = 0,
            };
            var viewInside = new LoadLinePlotView();
            viewInside.LoadData(insideLl);
            Assert.Equal(Visibility.Collapsed, viewInside.TxtOffAxisNote.Visibility);
        });
    }

    // ═══════════════════════════════════════════════════════
    //  7. ÖRNEK DEVRELER (EN SONDA 2 ADET)
    // ═══════════════════════════════════════════════════════

    [Fact]
    public void ExampleCircuits_AppendsTwoTunnelExamplesAtEnd_AndBothLoadCleanly()
    {
        Assert.Equal((Func<ExampleCircuit>)ExampleCircuits.DcTunnelDiodeThreePoints, ExampleCircuits.All[16]);
        Assert.Equal((Func<ExampleCircuit>)ExampleCircuits.DcTunnelDiodeSinglePoint, ExampleCircuits.All[17]);

        var three = ExampleCircuits.DcTunnelDiodeThreePoints();
        Assert.Equal("Tünel diyot: üç çalışma noktası (yük doğrusu)", three.Name);
        Assert.Equal(AnalysisTypes.Nodal, three.SuggestedAnalysisType);
        Assert.Equal(1.0, three.Elements.OfType<VoltageSource>().Single().Value, 6);
        Assert.Equal(100.0, three.Elements.OfType<Resistor>().Single().Value, 6);
        var threeNet = NetlistBuilder.Build(three.Elements, three.Wires);
        Assert.False(threeNet.HasAcSource);
        Assert.Contains("TUNNEL IP=0.01 VP=0.1 IV=0.001 VV=0.4 VF=0.6", threeNet.Text);

        var single = ExampleCircuits.DcTunnelDiodeSinglePoint();
        Assert.Equal("Tünel diyot: tek çalışma noktası", single.Name);
        Assert.Equal(AnalysisTypes.Nodal, single.SuggestedAnalysisType);
        Assert.Equal(1.0, single.Elements.OfType<VoltageSource>().Single().Value, 6);
        Assert.Equal(50.0, single.Elements.OfType<Resistor>().Single().Value, 6);
        var singleNet = NetlistBuilder.Build(single.Elements, single.Wires);
        Assert.False(singleNet.HasAcSource);
        Assert.Contains("TUNNEL IP=0.01 VP=0.1 IV=0.001 VV=0.4 VF=0.6", singleNet.Text);

        RunOnSta(() =>
        {
            var win = new MainWindow();
            win.LoadExample(three);
            win.LoadExample(single);
        });
    }
}
