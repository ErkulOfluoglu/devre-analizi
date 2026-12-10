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
using System.Windows.Input;
using CircuitAnalyzer.WPF;
using CircuitAnalyzer.WPF.Models;
using CircuitAnalyzer.WPF.Services;
using CircuitAnalyzer.WPF.Views;
using Xunit;

namespace CircuitAnalyzer.Tests;

[Collection(WpfUiCollection.Name)]
public class CenterTapTests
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

    private static Dictionary<Pin, int> NodeMap(CenterTapTransformer ct, int a, int c, int b) => new()
    {
        [ct.Pins[0]] = a,
        [ct.Pins[1]] = c,
        [ct.Pins[2]] = b,
    };

    private static List<string> CollectRenderedTexts(DependencyObject root)
    {
        var texts = new List<string>();
        var visited = new HashSet<DependencyObject>();

        static string ExtractInlineText(Inline inline) => inline switch
        {
            Run r => r.Text,
            Span s => string.Concat(s.Inlines.Select(ExtractInlineText)),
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

    private static string SampleCenterTapWaveformJson(string sourceId = "T1") => $$"""
    {
      "status": "success",
      "mode": "AC_PHASOR",
      "analysis_type": "WAVEFORM",
      "results": {
        "node_voltages": {
          "1": { "value": 12.0, "unit": "V" },
          "2": { "value": -12.0, "unit": "V" },
          "3": { "value": 16.27, "unit": "V" }
        },
        "element_currents": {
          "T1": { "value": -0.012, "unit": "A", "direction": "1→0" },
          "R1": { "value": 0.012, "unit": "A", "direction": "3→0" }
        },
        "waveform": {
          "source_id": "{{sourceId}}",
          "shape": "SINE",
          "frequency": 50.0,
          "period": 0.02,
          "output_id": "R1",
          "output_label": "v_O (R1)",
          "t": [0.0, 0.005, 0.01, 0.015, 0.02],
          "v_in": [0.0, 16.97, 0.0, -16.97, 0.0],
          "v_out": [0.0, 16.27, 0.0, 16.27, 0.0],
          "diodes": [
            {
              "id": "D1",
              "intervals": [
                { "t_start": 0.0, "t_end": 0.01, "state": "ON" },
                { "t_start": 0.01, "t_end": 0.02, "state": "OFF" }
              ]
            },
            {
              "id": "D2",
              "intervals": [
                { "t_start": 0.0, "t_end": 0.01, "state": "OFF" },
                { "t_start": 0.01, "t_end": 0.02, "state": "ON" }
              ]
            }
          ],
          "v_out_max": 16.27,
          "v_out_min": 0.0,
          "v_dc_numeric": 10.12,
          "book_formula": {
            "name": "Orta uçlu tam dalga doğrultucu",
            "text": "V_DC = 0,636·(V_m − V_T) = 10,35 V",
            "value": 10.35
          },
          "conduction_angle_deg": 2.36,
          "levels": null
        }
      }
    }
    """;

    // ═══════════════════════════════════════════════════════
    //  1. MODEL VE NETLİST (ETKİN VE TEPE)
    // ═══════════════════════════════════════════════════════

    [Fact]
    public void ToNetlistEntry_BothBases_AndDisplayValue_FormatCorrectly()
    {
        var rms = new CenterTapTransformer { Id = "T1" };
        Assert.Equal(12.0, rms.Value, 6);
        Assert.Equal(50.0, rms.Frequency, 6);
        Assert.Equal(AcValueKind.Rms, rms.ValueKind);
        Assert.Equal("2×12 V (etkin), 50 Hz", rms.FormatDisplayValue());
        Assert.Equal("T1 1 0 2 CENTERTAP SINE(0 12 50) RMS", rms.ToNetlistEntry(NodeMap(rms, 1, 0, 2)));

        var peak = new CenterTapTransformer
        {
            Id = "T2",
            Value = 17.5,
            Frequency = 60,
            ValueKind = AcValueKind.Peak
        };
        Assert.Equal("2×17,5 V (tepe), 60 Hz", peak.FormatDisplayValue());
        Assert.Equal("T2 3 0 4 CENTERTAP SINE(0 17.5 60)", peak.ToNetlistEntry(NodeMap(peak, 3, 0, 4)));

        Assert.Equal("T", CircuitClipboard.GetPrefixForElement(rms));
        Assert.False(DependentSource.CanBeControl(rms));

        // Yalnızca orta uçlu trafo içeren devre AC kaynaklı sayılmalı
        var gnd = new GroundElement { Id = "GND1", Position = new Point(200, 180) };
        var built = NetlistBuilder.Build(new CircuitElement[] { rms, gnd }, new[] { new Wire(rms.Pins[1], gnd.Pins[0]) });
        Assert.True(built.HasAcSource);
        Assert.Contains("CENTERTAP SINE(0 12 50) RMS", built.Text);
    }

    // ═══════════════════════════════════════════════════════
    //  2. PİNLER, DÖNDÜRME VE GÖRSEL
    // ═══════════════════════════════════════════════════════

    [Fact]
    public void Pins_ThreeSecondaryPins_CollinearGridAligned_AndRotateCleanly()
    {
        var ct = new CenterTapTransformer { Id = "T1", Position = new Point(100, 100) };

        Assert.Equal(3, ct.Pins.Count);
        Assert.Equal(new[] { "a", "c", "b" }, ct.Pins.Select(p => p.Id).ToArray());

        // 0° konumunda aynı dikey çizgide, 20 px ızgara katlarında
        Assert.Equal(new Point(120, 0), ct.Pins[0].RelativePosition);
        Assert.Equal(new Point(120, 40), ct.Pins[1].RelativePosition);
        Assert.Equal(new Point(120, 80), ct.Pins[2].RelativePosition);

        var expectedOutward = new Dictionary<double, Vector>
        {
            [0] = new Vector(1, 0),
            [90] = new Vector(0, 1),
            [180] = new Vector(-1, 0),
            [270] = new Vector(0, -1),
        };

        foreach (var (angle, dir) in expectedOutward)
        {
            ct.Rotation = angle;
            foreach (var pin in ct.Pins)
            {
                Point abs = pin.AbsolutePosition;
                // Tüm dönüşlerde 20 px ızgaraya tam oturur
                Assert.Equal(Math.Round(abs.X / 20.0) * 20.0, abs.X, 6);
                Assert.Equal(Math.Round(abs.Y / 20.0) * 20.0, abs.Y, 6);
                Assert.Equal(dir, pin.OutwardDirection);
            }

            // 0°/180°'de X aynı, 90°/270°'de Y aynı (ortak doğru üstünde)
            if (angle is 0 or 180)
            {
                Assert.Equal(ct.Pins[0].AbsolutePosition.X, ct.Pins[1].AbsolutePosition.X, 6);
                Assert.Equal(ct.Pins[1].AbsolutePosition.X, ct.Pins[2].AbsolutePosition.X, 6);
            }
            else
            {
                Assert.Equal(ct.Pins[0].AbsolutePosition.Y, ct.Pins[1].AbsolutePosition.Y, 6);
                Assert.Equal(ct.Pins[1].AbsolutePosition.Y, ct.Pins[2].AbsolutePosition.Y, 6);
            }
        }

        // Sınırlayıcı kutu 90° döndürülünce genişlik ve yükseklik yer değiştirir
        ct.Rotation = 0;
        var b0 = SelectionModel.GetElementBounds(ct);
        Assert.Equal(120, b0.Width, 6);
        Assert.Equal(80, b0.Height, 6);

        ct.Rotation = 90;
        var b90 = SelectionModel.GetElementBounds(ct);
        Assert.Equal(80, b90.Width, 6);
        Assert.Equal(120, b90.Height, 6);
    }

    [Fact]
    public void CreateVisual_RendersPrimaryLabelIdAndValue()
    {
        RunOnSta(() =>
        {
            var ct = new CenterTapTransformer
            {
                Id = "T1",
                Value = 12,
                Frequency = 50,
                ValueKind = AcValueKind.Rms
            };
            var visual = ct.CreateVisual();
            Assert.IsType<Canvas>(visual);

            var texts = CollectRenderedTexts(visual);
            Assert.Contains("220 V ~", texts);
            Assert.Contains("T1", texts);
            Assert.Contains("2×12 V (etkin), 50 Hz", texts);
            Assert.Contains("a", texts);
            Assert.Contains("c", texts);
            Assert.Contains("b", texts);
        });
    }

    // ═══════════════════════════════════════════════════════
    //  3. BELGE KAYIT / YÜKLEME, ESKİ DOSYA VE PANO
    // ═══════════════════════════════════════════════════════

    [Fact]
    public void CircuitDocument_RoundTrip_PreservesCenterTap_AndLegacyFilesLoadUnchanged()
    {
        var ctRms = new CenterTapTransformer
        {
            Id = "T1",
            Position = new Point(80, 140),
            Rotation = 0,
            Value = 12,
            Frequency = 50,
            ValueKind = AcValueKind.Rms
        };
        var ctPeak = new CenterTapTransformer
        {
            Id = "T2",
            Position = new Point(260, 140),
            Rotation = 90,
            Value = 15.5,
            Frequency = 60,
            ValueKind = AcValueKind.Peak
        };
        var r1 = new Resistor { Id = "R1", Value = 1000, Position = new Point(280, 140) };
        var wA = new Wire(ctRms.Pins[0], r1.Pins[0]);
        var wC = new Wire(ctRms.Pins[1], r1.Pins[1]);

        var doc = CircuitDocument.FromCircuit(new CircuitElement[] { ctRms, ctPeak, r1 }, new[] { wA, wC });
        string json = doc.ToJson();
        Assert.Contains("\"type\": \"CENTERTAP\"", json);

        var loaded = CircuitDocument.FromJson(json).ToCircuit("RoundTrip");
        var loadedRms = loaded.Elements.OfType<CenterTapTransformer>().Single(e => e.Id == "T1");
        Assert.Equal(12, loadedRms.Value, 6);
        Assert.Equal(50, loadedRms.Frequency, 6);
        Assert.Equal(AcValueKind.Rms, loadedRms.ValueKind);
        Assert.Equal(new Point(80, 140), loadedRms.Position);
        Assert.Equal(0, loadedRms.Rotation, 6);

        var loadedPeak = loaded.Elements.OfType<CenterTapTransformer>().Single(e => e.Id == "T2");
        Assert.Equal(15.5, loadedPeak.Value, 6);
        Assert.Equal(60, loadedPeak.Frequency, 6);
        Assert.Equal(AcValueKind.Peak, loadedPeak.ValueKind);
        Assert.Equal(90, loadedPeak.Rotation, 6);

        Assert.Equal(2, loaded.Wires.Count);
        Assert.Same(loadedRms.Pins[0], loaded.Wires[0].StartPin);
        Assert.Same(loadedRms.Pins[1], loaded.Wires[1].StartPin);

        // Eski dosya (CENTERTAP türü yok, eski 4 uçlu T trafosu + direnç var) → değişmeden yüklenir
        const string legacyJson = """
        {
          "format": "devre-analizi",
          "version": 1,
          "elements": [
            { "type": "T", "id": "T1", "x": 40, "y": 60, "rotation": 0, "mode": "ideal", "ratio": 2 },
            { "type": "R", "id": "R1", "x": 160, "y": 60, "rotation": 0, "value": 1000 }
          ],
          "wires": []
        }
        """;
        var legacy = CircuitDocument.FromJson(legacyJson).ToCircuit("Legacy");
        var oldTf = Assert.Single(legacy.Elements.OfType<TransformerElement>());
        Assert.Equal("T1", oldTf.Id);
        Assert.Equal(2.0, oldTf.Ratio, 6);
        Assert.Empty(legacy.Elements.OfType<CenterTapTransformer>());

        // Pano kopyala/yapıştır: "T" ön ekini paylaşır ve değerleri korur
        string payload = CircuitClipboard.Copy(new CircuitElement[] { ctPeak }, Array.Empty<Wire>());
        var pasted = CircuitClipboard.Paste(payload, new[] { "T1", "T2" }, new Point(40, 40));
        var pastedCt = Assert.Single(pasted.Elements.OfType<CenterTapTransformer>());
        Assert.Equal("T3", pastedCt.Id);
        Assert.Equal(15.5, pastedCt.Value, 6);
        Assert.Equal(60, pastedCt.Frequency, 6);
        Assert.Equal(AcValueKind.Peak, pastedCt.ValueKind);
    }

    // ═══════════════════════════════════════════════════════
    //  4. DÜZENLEYİCİ VE DOĞRULAMA
    // ═══════════════════════════════════════════════════════

    [Fact]
    public void Editor_ShowsDefaultsAndNote_ValidatesPositiveValues_AndSwitchesBasis()
    {
        RunOnSta(() =>
        {
            var ct = new CenterTapTransformer { Id = "T1" };
            var editor = new ElementEditorWindow(ct);

            var texts = CollectRenderedTexts(editor.PropertiesPanel);
            Assert.Contains(texts, t => t.Contains("Her yarının gerilimi", StringComparison.Ordinal));
            Assert.Contains(texts, t => t.Contains("Frekans (Hz)", StringComparison.Ordinal));
            Assert.Contains(texts, t => t.Contains("Her yarı (a–c ve c–b) bu gerilimi verir; sekonderin uçları arası iki katıdır.", StringComparison.Ordinal));

            Assert.Equal(2, editor.ValueBoxes.Count);
            Assert.Equal("12", editor.ValueBoxes[0].Text);
            Assert.Equal("50", editor.ValueBoxes[1].Text);

            // Sıfır veya negatif gerilim reddedilir
            editor.ValueBoxes[0].Text = "0";
            Assert.False(editor.TryApplyForTest());
            editor.ValueBoxes[0].Text = "-12";
            Assert.False(editor.TryApplyForTest());

            // Sıfır veya negatif frekans reddedilir
            editor.ValueBoxes[0].Text = "12";
            editor.ValueBoxes[1].Text = "0";
            Assert.False(editor.TryApplyForTest());
            editor.ValueBoxes[1].Text = "-50";
            Assert.False(editor.TryApplyForTest());

            // Geçersiz metin reddedilir
            editor.ValueBoxes[0].Text = "abc";
            Assert.False(editor.TryApplyForTest());

            // Geçerli Türkçe ondalık değer ve Tepe seçimi uygulanır
            var radios = FindDescendants<RadioButton>(editor.PropertiesPanel);
            var peakRadio = radios.Single(r => string.Equals(r.Content?.ToString(), "Tepe", StringComparison.Ordinal));
            editor.ValueBoxes[0].Text = "15,5";
            editor.ValueBoxes[1].Text = "60";
            peakRadio.IsChecked = true;

            Assert.Equal(2, editor.ValueBoxes.Count);
            Assert.True(editor.TryApplyForTest());
            Assert.Equal(15.5, ct.Value, 6);
            Assert.Equal(60.0, ct.Frequency, 6);
            Assert.Equal(AcValueKind.Peak, ct.ValueKind);
        });
    }

    // ═══════════════════════════════════════════════════════
    //  5. ÇEKMECE DÜĞMESİ VE ORTAK "T" SAYACI
    // ═══════════════════════════════════════════════════════

    [Fact]
    public void DrawerButton_PlacesCenterTap_AndSharesTransformerCounter()
    {
        RunOnSta(() =>
        {
            var win = new MainWindow();

            // İkon kaynağı tanımlı ve tooltip doğru
            var icons = new ResourceDictionary
            {
                Source = new Uri("pack://application:,,,/CircuitAnalyzer;component/Themes/Icons.xaml", UriKind.Absolute)
            };
            Assert.IsAssignableFrom<System.Windows.Media.Geometry>(icons["Icon.CenterTap"]);
            Assert.Equal("Orta uçlu trafo (tam dalga doğrultucu için)", win.BtnAddCenterTap.ToolTip);

            // Çekmeceden tıkla → yerleştirme başlar ve ilk kimlik T1 olur
            win.RailPassive.IsChecked = true;
            Assert.True(win.IsElementDrawerOpen);
            win.BtnAddCenterTap.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

            Assert.False(win.IsElementDrawerOpen);
            Assert.True(win.IsPlacing);
            var placed = Assert.IsType<CenterTapTransformer>(win.PlacingElement);
            Assert.Equal("T1", placed.Id);

            // Tuvale bırak → sayaç güncellenir, bir sonraki trafo T2 alır
            Assert.True(win.CommitPlacement(new Point(200, 200)));
            Assert.False(win.IsPlacing);

            win.RailPassive.IsChecked = true;
            win.BtnAddTransformer.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            var secondTf = Assert.IsType<TransformerElement>(win.PlacingElement);
            Assert.Equal("T2", secondTf.Id);
            Assert.True(win.CommitPlacement(new Point(400, 200)));

            win.RailPassive.IsChecked = true;
            win.BtnAddCenterTap.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            var thirdCt = Assert.IsType<CenterTapTransformer>(win.PlacingElement);
            Assert.Equal("T3", thirdCt.Id);
            Assert.True(win.HandleKeyDown(Key.Escape));
        });
    }

    // ═══════════════════════════════════════════════════════
    //  6. HAZIR ÖRNEK DEVRE
    // ═══════════════════════════════════════════════════════

    [Fact]
    public void ExampleCircuit_AcCenterTapFullWaveRectifierSi_AppendedAtEnd_LoadsAndEmitsExpectedNetlist()
    {
        // En sona eklenmeli; mevcut indeksler (ör. All[12]) kaymamalı
        Assert.Equal((Func<ExampleCircuit>)ExampleCircuits.AcClamperSiSquare, ExampleCircuits.All[12]);
        Assert.Equal((Func<ExampleCircuit>)ExampleCircuits.AcCenterTapFullWaveRectifierSi, ExampleCircuits.All[18]);

        var c = ExampleCircuits.AcCenterTapFullWaveRectifierSi();
        Assert.Equal("Orta uçlu tam dalga doğrultucu (Si)", c.Name);
        Assert.Equal(AnalysisTypes.Waveform, c.SuggestedAnalysisType);
        Assert.Equal("R1", c.SuggestedWaveformOutput);

        var t1 = Assert.Single(c.Elements.OfType<CenterTapTransformer>());
        Assert.Equal("T1", t1.Id);
        Assert.Equal(12.0, t1.Value, 6);
        Assert.Equal(50.0, t1.Frequency, 6);
        Assert.Equal(AcValueKind.Rms, t1.ValueKind);

        var diodes = c.Elements.OfType<Diode>().ToList();
        Assert.Equal(2, diodes.Count);
        Assert.All(diodes, d => Assert.Equal(DiodeModel.Si, d.Model));

        var r1 = Assert.Single(c.Elements.OfType<Resistor>());
        Assert.Equal("R1", r1.Id);
        Assert.Equal(1000.0, r1.Value, 6);

        var netlist = NetlistBuilder.Build(c.Elements, c.Wires);
        Assert.True(netlist.HasGround);
        Assert.True(netlist.HasAcSource);

        int nodeA = netlist.NodeMap[t1.Pins[0]];
        int nodeC = netlist.NodeMap[t1.Pins[1]];
        int nodeB = netlist.NodeMap[t1.Pins[2]];
        int nodeOut = netlist.NodeMap[r1.Pins[0]];

        Assert.Equal(0, nodeC);
        Assert.NotEqual(0, nodeA);
        Assert.NotEqual(0, nodeB);
        Assert.NotEqual(0, nodeOut);
        Assert.NotEqual(nodeA, nodeB);
        Assert.NotEqual(nodeA, nodeOut);
        Assert.NotEqual(nodeB, nodeOut);

        var d1 = diodes.Single(d => d.Id == "D1");
        var d2 = diodes.Single(d => d.Id == "D2");
        Assert.Equal(nodeA, netlist.NodeMap[d1.Pins[0]]);
        Assert.Equal(nodeOut, netlist.NodeMap[d1.Pins[1]]);
        Assert.Equal(nodeB, netlist.NodeMap[d2.Pins[0]]);
        Assert.Equal(nodeOut, netlist.NodeMap[d2.Pins[1]]);
        Assert.Equal(nodeOut, netlist.NodeMap[r1.Pins[0]]);
        Assert.Equal(0, netlist.NodeMap[r1.Pins[1]]);

        Assert.Contains($"T1 {nodeA} 0 {nodeB} CENTERTAP SINE(0 12 50) RMS", netlist.Text);
        Assert.Contains($"D1 {nodeA} {nodeOut} SI", netlist.Text);
        Assert.Contains($"D2 {nodeB} {nodeOut} SI", netlist.Text);
        Assert.Contains($"R1 {nodeOut} 0 1000", netlist.Text);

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

    // ═══════════════════════════════════════════════════════
    //  7. SONUÇLAR: OVERLAY, TABLO, DALGA ŞEKLİ KARTI VE YAZDIRMA
    // ═══════════════════════════════════════════════════════

    [Fact]
    public void CurrentDisplay_AndResultOverlay_ShowCenterTapUpperHalfCurrentLikeAcSource()
    {
        // AC fazörde T1 akımı gerilim kaynağı gibi yönü ve fazörü ters çevrilerek gösterilir
        var acCurrent = new ElementCurrentDto
        {
            Value = new ResultValue { Real = -0.012, Imaginary = -0.005, IsComplex = true },
            Unit = "A",
            Direction = "1→0"
        };
        var (valT1, dirT1) = CurrentDisplay.Format("T1", acCurrent);
        var (valVac1, dirVac1) = CurrentDisplay.Format("VAC1", acCurrent);
        Assert.Equal(valVac1, valT1);
        Assert.Equal("0→1", dirT1);
        Assert.Equal(dirVac1, dirT1);

        var c = ExampleCircuits.AcCenterTapFullWaveRectifierSi();
        var netlist = NetlistBuilder.Build(c.Elements, c.Wires);
        var resp = JsonSerializer.Deserialize<AnalysisResponseDto>(SampleCenterTapWaveformJson())!;

        RunOnSta(() =>
        {
            foreach (var w in c.Wires)
                w.CreateOrUpdateVisual();

            var canvas = new Canvas();
            var overlay = new ResultOverlay(canvas);
            try
            {
                overlay.ShowResults(netlist, c.Elements, c.Wires, resp);

                var texts = CollectRenderedTexts(canvas);
                string joined = string.Join("\n", texts);

                // T1 için üst yarı akımı gösterilir (12 mA (0→1)), klasik 4-pin trafo I₁/I₂ etiketi çıkmaz
                Assert.Contains("12 mA (0→1)", joined);
                Assert.DoesNotContain("I₁:", joined);
                Assert.DoesNotContain("I₂:", joined);
            }
            finally
            {
                // ThemeManager.ThemeChanged diğer test iş parçacığından bu tuvale dokunmasın
                overlay.Clear();
            }
        });
    }

    [Fact]
    public void WaveformCard_PlotLegend_AndPrint_UseCenterTapInputLabel_DetectedFromCircuit()
    {
        var circuitWithCenterTap = ExampleCircuits.AcCenterTapFullWaveRectifierSi();
        var circuitWithAcSource = ExampleCircuits.AcHalfWaveRectifierSi();

        var respT1 = JsonSerializer.Deserialize<AnalysisResponseDto>(SampleCenterTapWaveformJson("T1"))!;
        var wfT1 = respT1.WaveformResult!;

        // Devreden algılama: devre elemanlarına bakar, API metnine değil
        Assert.True(AnalysisPanel.IsCenterTapWaveformInput(circuitWithCenterTap.Elements, wfT1));
        Assert.False(AnalysisPanel.IsCenterTapWaveformInput(circuitWithAcSource.Elements, wfT1));

        // Yazdırma başlığı
        string captionCenterTap = PrintContent.WaveformCaption(wfT1, isCenterTap: true);
        string captionRegular = PrintContent.WaveformCaption(wfT1, isCenterTap: false);
        Assert.Contains("v_giriş (üst yarı, a–c)", captionCenterTap);
        Assert.DoesNotContain("v_giriş (üst yarı, a–c)", captionRegular);
        Assert.Contains("giriş v_i", captionRegular);

        RunOnSta(() =>
        {
            // 1. Orta uçlu trafo içeren devre → kart ve grafik açıklaması "v_giriş (üst yarı, a–c)"
            var panelCt = new AnalysisPanel();
            panelCt.SetAvailableWaveformOutputs(circuitWithCenterTap.Elements);
            panelCt.ShowResults(respT1);
            panelCt.SelectExplanationView(false);

            var plotViewsCt = FindDescendants<WaveformPlotView>(panelCt.ResultsCard);
            var plotViewCt = Assert.Single(plotViewsCt);
            Assert.Equal("v_giriş (üst yarı, a–c)", plotViewCt.InputLegendText);

            var cardTextsCt = string.Join("\n", CollectRenderedTexts(panelCt.ResultsCard));
            Assert.Contains("üst yarı, a–c", cardTextsCt);
            Assert.Contains("I_T1", cardTextsCt.Replace("IT1", "I_T1"));

            // 2. Normal AC kaynak içeren devre (aynı API cevabı verilse bile!) → varsayılan "Giriş v_i"
            var panelAc = new AnalysisPanel();
            panelAc.SetAvailableWaveformOutputs(circuitWithAcSource.Elements);
            panelAc.ShowResults(respT1);
            panelAc.SelectExplanationView(false);

            var plotViewAc = Assert.Single(FindDescendants<WaveformPlotView>(panelAc.ResultsCard));
            Assert.Equal("Giriş v_i", plotViewAc.InputLegendText);
            var cardTextsAc = string.Join("\n", CollectRenderedTexts(panelAc.ResultsCard));
            Assert.DoesNotContain("üst yarı, a–c", cardTextsAc);

            // 3. Yazdırma belgesi (şekil açıklaması BlockUIContainer içindedir)
            static string CollectDocText(FlowDocument doc)
            {
                var parts = new List<string> { new TextRange(doc.ContentStart, doc.ContentEnd).Text };
                foreach (var container in doc.Blocks.OfType<BlockUIContainer>())
                {
                    if (container.Child != null)
                        parts.AddRange(CollectRenderedTexts(container.Child));
                }
                return string.Join("\n", parts);
            }

            var docCt = SolutionPrinter.BuildDocument(new PrintInput
            {
                Response = respT1,
                Method = "Dalga Şekli",
                Title = "Orta uçlu tam dalga doğrultucu (Si)",
                HasCenterTapInput = true,
            });
            string printTextCt = CollectDocText(docCt);
            Assert.Contains("üst yarı, a–c", printTextCt);

            var docAc = SolutionPrinter.BuildDocument(new PrintInput
            {
                Response = respT1,
                Method = "Dalga Şekli",
                Title = "Yarım Dalga",
                HasCenterTapInput = false,
            });
            string printTextAc = CollectDocText(docAc);
            Assert.DoesNotContain("üst yarı, a–c", printTextAc);
        });
    }
}
