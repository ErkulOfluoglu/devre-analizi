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
using System.Windows.Media;
using System.Windows.Shapes;
using CircuitAnalyzer.WPF;
using CircuitAnalyzer.WPF.Models;
using CircuitAnalyzer.WPF.Services;
using CircuitAnalyzer.WPF.Views;
using Xunit;

namespace CircuitAnalyzer.Tests;

[Collection(WpfUiCollection.Name)]
public class DiodeTypesTests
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

    private static Dictionary<Pin, int> MakeMap(CircuitElement el, int anode = 2, int cathode = 5) => new()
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

    // ═══════════════════════════════════════════════════════
    //  1. LED RENK TABLOSU VE MODEL NETLİSTLERİ
    // ═══════════════════════════════════════════════════════

    [Theory]
    [InlineData(LedColor.Red,    "RED",    "kırmızı", 1.8, 0.015)]
    [InlineData(LedColor.Yellow, "YELLOW", "sarı",    2.0, 0.015)]
    [InlineData(LedColor.Orange, "ORANGE", "turuncu", 2.0, 0.015)]
    [InlineData(LedColor.Green,  "GREEN",  "yeşil",   2.2, 0.015)]
    [InlineData(LedColor.Blue,   "BLUE",   "mavi",    3.0, 0.030)]
    public void LedPresetTable_MatchesClassNotes(
        LedColor color, string expectedCode, string expectedName, double expectedVf, double expectedIfm)
    {
        var preset = Diode.LedPreset(color);
        Assert.Equal(expectedCode, preset.NetlistCode);
        Assert.Equal(expectedName, preset.TurkishName);
        Assert.Equal(expectedVf, preset.ForwardVoltage, 6);
        Assert.Equal(expectedIfm, preset.MaxCurrent, 6);
        Assert.True(Diode.TryParseLedColor(expectedCode, out var parsed));
        Assert.Equal(color, parsed);
    }

    [Fact]
    public void ToNetlistEntry_Led_AlwaysWritesColorVfAndIfm()
    {
        var red = new Diode(DiodeModel.Led) { Id = "D1" };
        Assert.Equal("LED", red.ModelLabel);
        Assert.Equal("LED", red.NetlistModel);
        Assert.Equal("D1 2 5 LED COLOR=RED VF=1.8 IFM=0.015", red.ToNetlistEntry(MakeMap(red)));

        var blue = new Diode(DiodeModel.Led)
        {
            Id = "D2",
            LedColor = LedColor.Blue,
            ForwardVoltage = 3.0,
            ForwardMaxCurrent = null // null olsa bile tablodan IFM yazılır
        };
        Assert.Equal("D2 1 0 LED COLOR=BLUE VF=3 IFM=0.03", blue.ToNetlistEntry(MakeMap(blue, 1, 0)));
    }

    [Fact]
    public void ToNetlistEntry_IrLed_WritesOptionalIfmOnlyWhenSet()
    {
        var withoutIfm = new Diode(DiodeModel.IrLed) { Id = "D1" };
        Assert.Equal("IR", withoutIfm.ModelLabel);
        Assert.Equal("IRLED", withoutIfm.NetlistModel);
        Assert.Equal(1.2, withoutIfm.ForwardVoltage, 6);
        Assert.Null(withoutIfm.ForwardMaxCurrent);
        Assert.Equal("D1 2 5 IRLED VF=1.2", withoutIfm.ToNetlistEntry(MakeMap(withoutIfm)));

        var withIfm = new Diode(DiodeModel.IrLed)
        {
            Id = "D2",
            ForwardVoltage = 1.25,
            ForwardMaxCurrent = 0.05
        };
        Assert.Equal("D2 2 5 IRLED VF=1.25 IFM=0.05", withIfm.ToNetlistEntry(MakeMap(withIfm)));
    }

    [Fact]
    public void ToNetlistEntry_Schottky_FormatsVf()
    {
        var schottky = new Diode(DiodeModel.Schottky) { Id = "D1" };
        Assert.Equal("Schottky", schottky.ModelLabel);
        Assert.Equal("SCHOTTKY", schottky.NetlistModel);
        Assert.Equal(0.3, schottky.ForwardVoltage, 6);
        Assert.Equal("D1 2 5 SCHOTTKY VF=0.3", schottky.ToNetlistEntry(MakeMap(schottky)));
    }

    [Fact]
    public void ToNetlistEntry_Custom_WritesOptionalIfmOnlyWhenSet()
    {
        var withoutIfm = new Diode(DiodeModel.Custom) { Id = "D1", ForwardVoltage = 0.45 };
        Assert.Equal("Vt=0,45V", withoutIfm.ModelLabel);
        Assert.Equal("CUSTOM", withoutIfm.NetlistModel);
        Assert.Equal("D1 2 5 CUSTOM VF=0.45", withoutIfm.ToNetlistEntry(MakeMap(withoutIfm)));

        var withIfm = new Diode(DiodeModel.Custom)
        {
            Id = "D2",
            ForwardVoltage = 0.45,
            ForwardMaxCurrent = 0.02
        };
        Assert.Equal("D2 2 5 CUSTOM VF=0.45 IFM=0.02", withIfm.ToNetlistEntry(MakeMap(withIfm)));
    }

    [Fact]
    public void ToNetlistEntry_Photodiode_FormatsLightOnAndOff()
    {
        var dark = new Diode(DiodeModel.Photo) { Id = "D1" };
        Assert.False(dark.PhotoLit);
        Assert.Equal("Foto", dark.ModelLabel);
        Assert.Equal("PHOTO", dark.NetlistModel);
        Assert.Equal("D1 2 5 PHOTO LIGHT=OFF", dark.ToNetlistEntry(MakeMap(dark)));

        var lit = new Diode(DiodeModel.Photo) { Id = "D2", PhotoLit = true };
        Assert.Contains("Foto", lit.ModelLabel);
        Assert.NotEqual(dark.ModelLabel, lit.ModelLabel);
        Assert.Equal("D2 0 2 PHOTO LIGHT=ON", lit.ToNetlistEntry(MakeMap(lit, 0, 2)));
    }

    // ═══════════════════════════════════════════════════════
    //  2. SEMBOLLER
    // ═══════════════════════════════════════════════════════

    [Fact]
    public void CreateVisual_DrawsExpectedSymbolsForNewDiodeTypes()
    {
        RunOnSta(() =>
        {
            // LED: 2 dışa ok + etiket sola çekilir
            var ledCanvas = Assert.IsType<Canvas>(new Diode(DiodeModel.Led) { Id = "D1" }.CreateVisual());
            var ledTexts = ledCanvas.Children.OfType<TextBlock>().ToList();
            Assert.Contains(ledTexts, t => t.Text == "LED");
            var ledModelTb = ledTexts.First(t => t.Text == "LED");
            Assert.True(Canvas.GetLeft(ledModelTb) + ledModelTb.DesiredSize.Width <= 42);
            Assert.Equal(2, ledCanvas.Children.OfType<Polyline>().Count()); // 2 ok ucu

            // IR LED: ok gövdeleri kesikli (StrokeDashArray dolu)
            var irCanvas = Assert.IsType<Canvas>(new Diode(DiodeModel.IrLed) { Id = "D2" }.CreateVisual());
            Assert.Equal(2, irCanvas.Children.OfType<Line>().Count(l => l.StrokeDashArray is { Count: > 0 }));

            // Schottky: S kancalı katot çubuğu (6 noktalı Polyline)
            var schCanvas = Assert.IsType<Canvas>(new Diode(DiodeModel.Schottky) { Id = "D3" }.CreateVisual());
            var sHook = Assert.Single(schCanvas.Children.OfType<Polyline>());
            Assert.Equal(6, sHook.Points.Count);

            // Foto diyot: aydınlıkta oklar Brush.Warning fırçasını referanslar
            var litPhotoCanvas = Assert.IsType<Canvas>(new Diode(DiodeModel.Photo) { Id = "D4", PhotoLit = true }.CreateVisual());
            Assert.Equal(2, litPhotoCanvas.Children.OfType<Polyline>().Count());
            var litArrowHead = litPhotoCanvas.Children.OfType<Polyline>().First();
            Assert.Contains("Foto", litPhotoCanvas.Children.OfType<TextBlock>().First(t => t.Text != "D4").Text);
            Assert.NotNull(litArrowHead.ReadLocalValue(Shape.StrokeProperty));
        });
    }

    // ═══════════════════════════════════════════════════════
    //  3. VARİKAP ELEMANI VE SAYAÇ / PANO / KONTROL
    // ═══════════════════════════════════════════════════════

    [Fact]
    public void Varicap_DefaultsNetlistClipboardAndCanBeControl()
    {
        var vc = new Varicap { Id = "C3" };
        Assert.Equal(100.0, vc.Capacitance * 1e12, 6);
        Assert.Equal(100.0, vc.Value * 1e12, 6);
        Assert.Equal(2, vc.Pins.Count);
        Assert.Equal("A", vc.Pins[0].Id);
        Assert.Equal("K", vc.Pins[1].Id);
        Assert.Equal(new Point(0, 20), vc.Pins[0].RelativePosition);
        Assert.Equal(new Point(80, 20), vc.Pins[1].RelativePosition);
        Assert.Equal("C3 2 5 1E-10 VARICAP", vc.ToNetlistEntry(MakeMap(vc)));
        Assert.Equal("C", CircuitClipboard.GetPrefixForElement(vc));
        Assert.True(DependentSource.CanBeControl(vc));
    }

    [Fact]
    public void Varicap_CreateVisual_ShowsVarikapLabelIdAndPlates()
    {
        RunOnSta(() =>
        {
            var vc = new Varicap { Id = "C3" };
            var canvas = Assert.IsType<Canvas>(vc.CreateVisual());
            var texts = canvas.Children.OfType<TextBlock>().Select(t => t.Text).ToList();
            Assert.Contains("Varikap", texts);
            Assert.Contains("C3", texts);
            Assert.Single(canvas.Children.OfType<Polygon>());
            Assert.True(canvas.Children.OfType<Line>().Count() >= 5);
        });
    }

    [Fact]
    public void Varicap_SharesCapacitorCounterWithCapacitor()
    {
        RunOnSta(() =>
        {
            var win = new MainWindow();
            var c = new ExampleCircuit { Name = "CapAndVaricap" };
            c.Add(new Capacitor { Value = 10e-6 }, "C1", 100, 100);
            c.Add(new Varicap { Capacitance = 100e-12 }, "C2", 220, 100);
            c.Add(new GroundElement(), "GND1", 100, 220);

            win.LoadExample(c);
            win.BtnAddVaricap.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Assert.Contains("C3", win.TxtStatus.Text);
            Assert.True(win.HandleKeyDown(System.Windows.Input.Key.Escape));

            win.BtnAddCapacitor.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Assert.Contains("C3", win.TxtStatus.Text);
            Assert.True(win.HandleKeyDown(System.Windows.Input.Key.Escape));
        });
    }

    // ═══════════════════════════════════════════════════════
    //  4. ÇEKMECE DÜĞMELERİ VE İKONLAR
    // ═══════════════════════════════════════════════════════

    [Fact]
    public void SemiconductorDrawer_HasExpectedSixButtonsInOrder_AndIconsExist()
    {
        RunOnSta(() =>
        {
            var win = new MainWindow();
            var buttons = win.DrawerSemiconductor.Children.OfType<Button>().ToList();
            Assert.Equal(7, buttons.Count);

            var labels = buttons
                .Select(b => ((StackPanel)b.Content).Children.OfType<TextBlock>().Single().Text)
                .ToList();
            Assert.Equal(new[] { "Diyot", "Zener", "LED", "Schottky", "Foto diyot", "Tünel diyot", "Varikap" }, labels);

            // Tüm yeni ikonlar Icons.xaml içinde tanımlı olmalı
            var icons = new ResourceDictionary
            {
                Source = new Uri("pack://application:,,,/CircuitAnalyzer;component/Themes/Icons.xaml", UriKind.Absolute)
            };
            Assert.IsAssignableFrom<Geometry>(icons["Icon.Led"]);
            Assert.IsAssignableFrom<Geometry>(icons["Icon.Schottky"]);
            Assert.IsAssignableFrom<Geometry>(icons["Icon.Photodiode"]);
            Assert.IsAssignableFrom<Geometry>(icons["Icon.Tunnel"]);
            Assert.IsAssignableFrom<Geometry>(icons["Icon.Varicap"]);
        });
    }

    // ═══════════════════════════════════════════════════════
    //  5. DÜZENLEYİCİ DOĞRULAMASI VE FORMLAR
    // ═══════════════════════════════════════════════════════

    [Fact]
    public void Editor_ValidateForwardFields_AcceptsValidAndRejectsInvalidWithTurkishMessages()
    {
        Assert.Null(ElementEditorWindow.ValidateForwardFields("1,8", "15 mA", out double vf1, out double? ifm1));
        Assert.Equal(1.8, vf1, 6);
        Assert.Equal(0.015, ifm1!.Value, 6);

        Assert.Null(ElementEditorWindow.ValidateForwardFields("0,45", "", out double vf2, out double? ifm2));
        Assert.Equal(0.45, vf2, 6);
        Assert.Null(ifm2);

        Assert.Null(ElementEditorWindow.ValidateForwardFields("10", "0,03", out double vf3, out double? ifm3));
        Assert.Equal(10.0, vf3, 6);
        Assert.Equal(0.03, ifm3!.Value, 6);

        var errEmpty = ElementEditorWindow.ValidateForwardFields("", "", out _, out _);
        Assert.NotNull(errEmpty);
        Assert.Contains("V_F", errEmpty);

        var errZero = ElementEditorWindow.ValidateForwardFields("0", "", out _, out _);
        Assert.NotNull(errZero);
        Assert.Contains("10", errZero);

        var errTooBig = ElementEditorWindow.ValidateForwardFields("10,1", "", out _, out _);
        Assert.NotNull(errTooBig);
        Assert.Contains("10", errTooBig);

        var errBadVf = ElementEditorWindow.ValidateForwardFields("abc", "", out _, out _);
        Assert.NotNull(errBadVf);

        var errZeroIfm = ElementEditorWindow.ValidateForwardFields("1,8", "0", out _, out _);
        Assert.NotNull(errZeroIfm);
        Assert.Contains("I_FM", errZeroIfm);

        var errNegIfm = ElementEditorWindow.ValidateForwardFields("1,8", "-5 mA", out _, out _);
        Assert.NotNull(errNegIfm);
        Assert.Contains("I_FM", errNegIfm);

        var errBadIfm = ElementEditorWindow.ValidateForwardFields("1,8", "xyz", out _, out _);
        Assert.NotNull(errBadIfm);
        Assert.Contains("I_FM", errBadIfm);
    }

    [Fact]
    public void Editor_DiodeForm_SupportsLedPresetFillAndPhotoCheckbox()
    {
        RunOnSta(() =>
        {
            // LED rengi Mavi seçilince V_F = 3,0 V ve I_FM = 30 mA dolmalı
            var led = new Diode(DiodeModel.Led) { Id = "D1" };
            var editor = new ElementEditorWindow(led);
            var combos = editor.PropertiesPanel.Children.OfType<ComboBox>().ToList();
            var modelCombo = Assert.Single(combos);
            Assert.Equal(10, modelCombo.Items.Count);
            Assert.Equal(4, modelCombo.SelectedIndex);

            var ledPanel = editor.PropertiesPanel.Children.OfType<StackPanel>().ElementAt(1);
            var colorCombo = ledPanel.Children.OfType<ComboBox>().Single();
            var ledBoxes = ledPanel.Children.OfType<TextBox>().ToList();
            Assert.Equal(2, ledBoxes.Count);
            Assert.Equal("1,8", ledBoxes[0].Text);
            Assert.Equal("15 mA", ledBoxes[1].Text);

            colorCombo.SelectedIndex = 4; // Mavi
            Assert.Equal("3", ledBoxes[0].Text);
            Assert.Equal("30 mA", ledBoxes[1].Text);

            // Kullanıcı değeri kataloğa göre düzenleyebilir
            ledBoxes[0].Text = "3,2";
            Assert.True(editor.TryApplyForTest());
            Assert.Equal(DiodeModel.Led, led.Model);
            Assert.Equal(LedColor.Blue, led.LedColor);
            Assert.Equal(3.2, led.ForwardVoltage, 6);
            Assert.Equal(0.030, led.ForwardMaxCurrent!.Value, 6);

            // Foto diyot onay kutusu
            var photo = new Diode(DiodeModel.Photo) { Id = "D2", PhotoLit = false };
            var photoEditor = new ElementEditorWindow(photo);
            var photoPanel = photoEditor.PropertiesPanel.Children.OfType<StackPanel>()
                .Single(p => p.Children.OfType<CheckBox>().Any());
            var chk = photoPanel.Children.OfType<CheckBox>().Single();
            Assert.False(chk.IsChecked);
            chk.IsChecked = true;
            Assert.True(photoEditor.TryApplyForTest());
            Assert.True(photo.PhotoLit);
        });
    }

    [Fact]
    public void Editor_VaricapForm_UpdatesCapacitanceInPicofaradsAndRejectsNonPositive()
    {
        RunOnSta(() =>
        {
            var vc = new Varicap { Id = "C1", Capacitance = 100e-12 };
            var editor = new ElementEditorWindow(vc);
            Assert.Single(editor.ValueBoxes);
            Assert.Equal("100", editor.ValueBoxes[0].Text);

            editor.ValueBoxes[0].Text = "47,5";
            Assert.True(editor.TryApplyForTest());
            Assert.Equal(47.5, vc.Capacitance * 1e12, 6);

            editor.ValueBoxes[0].Text = "0";
            Assert.False(editor.TryApplyForTest());
        });
    }

    // ═══════════════════════════════════════════════════════
    //  6. BELGE KAYIT / YÜKLEME (ROUND-TRIP)
    // ═══════════════════════════════════════════════════════

    [Fact]
    public void CircuitDocument_RoundTrip_PreservesAllNewDiodeModelsAndVaricap()
    {
        var led = new Diode(DiodeModel.Led)
        {
            Id = "D1",
            LedColor = LedColor.Green,
            ForwardVoltage = 2.3,
            ForwardMaxCurrent = 0.02,
            Position = new Point(100, 100),
            Rotation = 90
        };
        var ir = new Diode(DiodeModel.IrLed)
        {
            Id = "D2",
            ForwardVoltage = 1.2,
            ForwardMaxCurrent = 0.05,
            Position = new Point(200, 100)
        };
        var irNoIfm = new Diode(DiodeModel.IrLed)
        {
            Id = "D3",
            ForwardVoltage = 1.15,
            ForwardMaxCurrent = null,
            Position = new Point(300, 100)
        };
        var schottky = new Diode(DiodeModel.Schottky)
        {
            Id = "D4",
            ForwardVoltage = 0.28,
            Position = new Point(400, 100)
        };
        var custom = new Diode(DiodeModel.Custom)
        {
            Id = "D5",
            ForwardVoltage = 0.45,
            ForwardMaxCurrent = 0.025,
            Position = new Point(500, 100)
        };
        var photoLit = new Diode(DiodeModel.Photo)
        {
            Id = "D6",
            PhotoLit = true,
            Position = new Point(600, 100),
            Rotation = 270
        };
        var photoDark = new Diode(DiodeModel.Photo)
        {
            Id = "D7",
            PhotoLit = false,
            Position = new Point(700, 100)
        };
        var varicap = new Varicap
        {
            Id = "C1",
            Capacitance = 220e-12,
            Position = new Point(800, 100),
            Rotation = 270
        };

        var elements = new CircuitElement[] { led, ir, irNoIfm, schottky, custom, photoLit, photoDark, varicap };
        var doc = CircuitDocument.FromCircuit(elements, Array.Empty<Wire>());
        string json = doc.ToJson();

        Assert.Contains("\"model\": \"LED\"", json);
        Assert.Contains("\"color\": \"GREEN\"", json);
        Assert.Contains("\"model\": \"IRLED\"", json);
        Assert.Contains("\"model\": \"SCHOTTKY\"", json);
        Assert.Contains("\"model\": \"CUSTOM\"", json);
        Assert.Contains("\"model\": \"PHOTO\"", json);
        Assert.Contains("\"light\": true", json);
        Assert.Contains("\"type\": \"VARICAP\"", json);

        var loaded = CircuitDocument.FromJson(json).ToCircuit("RoundTrip");

        var rLed = loaded.Elements.OfType<Diode>().Single(d => d.Id == "D1");
        Assert.Equal(DiodeModel.Led, rLed.Model);
        Assert.Equal(LedColor.Green, rLed.LedColor);
        Assert.Equal(2.3, rLed.ForwardVoltage, 6);
        Assert.Equal(0.02, rLed.ForwardMaxCurrent!.Value, 6);
        Assert.Equal(90, rLed.Rotation);

        var rIr = loaded.Elements.OfType<Diode>().Single(d => d.Id == "D2");
        Assert.Equal(DiodeModel.IrLed, rIr.Model);
        Assert.Equal(1.2, rIr.ForwardVoltage, 6);
        Assert.Equal(0.05, rIr.ForwardMaxCurrent!.Value, 6);

        var rIrNoIfm = loaded.Elements.OfType<Diode>().Single(d => d.Id == "D3");
        Assert.Equal(DiodeModel.IrLed, rIrNoIfm.Model);
        Assert.Equal(1.15, rIrNoIfm.ForwardVoltage, 6);
        Assert.Null(rIrNoIfm.ForwardMaxCurrent);

        var rSch = loaded.Elements.OfType<Diode>().Single(d => d.Id == "D4");
        Assert.Equal(DiodeModel.Schottky, rSch.Model);
        Assert.Equal(0.28, rSch.ForwardVoltage, 6);

        var rCustom = loaded.Elements.OfType<Diode>().Single(d => d.Id == "D5");
        Assert.Equal(DiodeModel.Custom, rCustom.Model);
        Assert.Equal(0.45, rCustom.ForwardVoltage, 6);
        Assert.Equal(0.025, rCustom.ForwardMaxCurrent!.Value, 6);

        var rPhotoLit = loaded.Elements.OfType<Diode>().Single(d => d.Id == "D6");
        Assert.Equal(DiodeModel.Photo, rPhotoLit.Model);
        Assert.True(rPhotoLit.PhotoLit);
        Assert.Equal(270, rPhotoLit.Rotation);

        var rPhotoDark = loaded.Elements.OfType<Diode>().Single(d => d.Id == "D7");
        Assert.Equal(DiodeModel.Photo, rPhotoDark.Model);
        Assert.False(rPhotoDark.PhotoLit);

        var rVc = Assert.Single(loaded.Elements.OfType<Varicap>());
        Assert.Equal("C1", rVc.Id);
        Assert.Equal(220.0, rVc.Capacitance * 1e12, 6);
        Assert.Equal(270, rVc.Rotation);
    }

    [Fact]
    public void CircuitDocument_SiDiode_DoesNotWriteNewModelFields()
    {
        var si = new Diode(DiodeModel.Si) { Id = "D1" };
        string json = CircuitDocument.FromCircuit(new[] { si }, Array.Empty<Wire>()).ToJson();
        Assert.DoesNotContain("\"vf\"", json);
        Assert.DoesNotContain("\"ifm\"", json);
        Assert.DoesNotContain("\"color\"", json);
        Assert.DoesNotContain("\"light\"", json);
    }

    // ═══════════════════════════════════════════════════════
    //  7. DTO, SONUÇ TABLOSU, YAZDIRMA VE OVERLAY PARILTISI
    // ═══════════════════════════════════════════════════════

    [Fact]
    public void ApiModels_AndFormatting_ParseAndFormatNewDiodeDtos()
    {
        const string json = """
        {
          "status": "success",
          "mode": "DC",
          "analysis_type": "NODAL",
          "results": { "node_voltages": {}, "element_currents": {} },
          "diodes": [
            { "id": "D1", "model": "LED", "color": "RED", "v_t": 1.8, "i_fm": 0.015, "state": "ON", "v_ak": 1.8, "i": 0.0145 },
            { "id": "D2", "model": "IRLED", "v_t": 1.2, "state": "ON", "v_ak": 1.2, "i": 0.01 },
            { "id": "D3", "model": "SCHOTTKY", "v_t": 0.3, "state": "ON", "v_ak": 0.3, "i": 0.005 },
            { "id": "D4", "model": "CUSTOM", "v_t": 0.45, "i_fm": 0.02, "state": "OFF", "v_ak": -1.0, "i": 0.0 },
            { "id": "D5", "model": "PHOTO", "light": true, "v_t": 0.7, "state": "ZENER", "v_ak": 0.0, "i": 0.009 }
          ]
        }
        """;

        var dto = JsonSerializer.Deserialize<AnalysisResponseDto>(json);
        Assert.NotNull(dto?.DiodeResults);
        var list = dto!.DiodeResults!;
        Assert.Equal(5, list.Count);

        Assert.Equal("RED", list[0].Color);
        Assert.Equal(0.015, list[0].IFm!.Value, 6);
        Assert.True(list[4].Light!.Value);

        Assert.Contains("kırmızı LED (I_FM 15 mA)", AnalysisPanel.FormatDiodeLine(list[0]));
        Assert.Contains("yanıyor", AnalysisPanel.FormatDiodeLine(list[0]));

        Assert.Contains("IR LED", AnalysisPanel.FormatDiodeLine(list[1]));
        Assert.Contains("iletimde (görünmez ışık)", AnalysisPanel.FormatDiodeLine(list[1]));

        Assert.Contains("Schottky", AnalysisPanel.FormatDiodeLine(list[2]));
        Assert.Contains("iletimde", AnalysisPanel.FormatDiodeLine(list[2]));

        Assert.Contains("özel (I_FM 20 mA)", AnalysisPanel.FormatDiodeLine(list[3]));
        Assert.Contains("yalıtımda", AnalysisPanel.FormatDiodeLine(list[3]));

        Assert.Contains("foto diyot (aydınlık)", AnalysisPanel.FormatDiodeLine(list[4]));
        Assert.Contains("aydınlık: ters iletimde", AnalysisPanel.FormatDiodeLine(list[4]));

        var printRows = PrintContent.DiodeRows(list);
        Assert.Equal("D1 (kırmızı LED (I_FM 15 mA))", printRows[0].Name);
        Assert.Equal("yanıyor", printRows[0].State);
        Assert.Equal("D5 (foto diyot (aydınlık))", printRows[4].Name);
        Assert.Equal("aydınlık: ters iletimde", printRows[4].State);
    }

    [Fact]
    public void ResultOverlay_LedGlowAndOverCurrentOutline_RenderAndClearCleanly()
    {
        RunOnSta(() =>
        {
            var c = ExampleCircuits.DcRedLedWithResistor();
            var netlist = NetlistBuilder.Build(c.Elements, c.Wires);
            var canvas = new Canvas();
            var overlay = new ResultOverlay(canvas);

            // Normal çalışma (I = 14,5 mA < I_FM = 15 mA): hale + üçgen dolgusu var, uyarı halkası yok
            var respNormal = new AnalysisResponseDto
            {
                Status = "success",
                Mode = AnalysisModes.Dc,
                Diodes = new List<DiodeResultDto>
                {
                    new() { Id = "D1", Model = "LED", Color = "RED", VT = 1.8, IFm = 0.015, State = "ON", VAk = 1.8, I = 0.0145 }
                }
            };
            overlay.ShowResults(netlist, c.Elements, c.Wires, respNormal);

            Assert.Single(canvas.Children.OfType<Ellipse>().Where(el => Equals(el.Tag, "LedHalo")));
            Assert.Single(canvas.Children.OfType<Canvas>().Where(el => Equals(el.Tag, "LedTriangleFill")));
            Assert.Empty(canvas.Children.OfType<Ellipse>().Where(el => Equals(el.Tag, "LedOverCurrentOutline")));
            Assert.Contains("yanıyor", string.Join(" ", CollectRenderedTexts(canvas)));

            // Aşırı akım (I > I_FM veya ⚠ satırı): uyarı halkası görünür
            var respOver = new AnalysisResponseDto
            {
                Status = "warning",
                Mode = AnalysisModes.Dc,
                Errors = new List<string> { "⚠ D1 akımı I_FM sınırını aştı." },
                Diodes = new List<DiodeResultDto>
                {
                    new() { Id = "D1", Model = "LED", Color = "RED", VT = 1.8, IFm = 0.015, State = "ON", VAk = 1.8, I = 0.030 }
                }
            };
            overlay.ShowResults(netlist, c.Elements, c.Wires, respOver);
            Assert.Single(canvas.Children.OfType<Ellipse>().Where(el => Equals(el.Tag, "LedOverCurrentOutline")));

            // Sönük LED: hale yok, metin "sönük (yalıtımda)"
            var respOff = new AnalysisResponseDto
            {
                Status = "success",
                Mode = AnalysisModes.Dc,
                Diodes = new List<DiodeResultDto>
                {
                    new() { Id = "D1", Model = "LED", Color = "RED", VT = 1.8, IFm = 0.015, State = "OFF", VAk = -1.0, I = 0.0 }
                }
            };
            overlay.ShowResults(netlist, c.Elements, c.Wires, respOff);
            Assert.Empty(canvas.Children.OfType<Ellipse>().Where(el => Equals(el.Tag, "LedHalo")));
            Assert.Contains("sönük (yalıtımda)", string.Join(" ", CollectRenderedTexts(canvas)));

            // Clear() tüm overlay öğelerini temizler
            overlay.Clear();
            Assert.Empty(canvas.Children);
        });
    }

    // ═══════════════════════════════════════════════════════
    //  8. YENİ ÖRNEK DEVRELER (EN SONDA 3 ADET)
    // ═══════════════════════════════════════════════════════

    [Fact]
    public void ExampleCircuits_AppendsThreeNewExamplesAtEndWithExpectedNetlists()
    {
        Assert.Equal(20, ExampleCircuits.All.Count);
        Assert.Equal((Func<ExampleCircuit>)ExampleCircuits.DcRedLedWithResistor, ExampleCircuits.All[13]);
        Assert.Equal((Func<ExampleCircuit>)ExampleCircuits.DcPhotodiodeLightSwitch, ExampleCircuits.All[14]);
        Assert.Equal((Func<ExampleCircuit>)ExampleCircuits.AcVaricapResonance, ExampleCircuits.All[15]);

        var ledEx = ExampleCircuits.DcRedLedWithResistor();
        Assert.Equal("LED: kırmızı LED ve ön direnç", ledEx.Name);
        var ledNet = NetlistBuilder.Build(ledEx.Elements, ledEx.Wires);
        Assert.Contains("LED COLOR=RED VF=1.8 IFM=0.015", ledNet.Text);

        var photoEx = ExampleCircuits.DcPhotodiodeLightSwitch();
        Assert.Equal("Foto diyot: ışıkla çalışan anahtar", photoEx.Name);
        var photoNet = NetlistBuilder.Build(photoEx.Elements, photoEx.Wires);
        Assert.Contains("PHOTO LIGHT=ON", photoNet.Text);
        var photoDiode = photoEx.Elements.OfType<Diode>().Single();
        Assert.True(photoDiode.PhotoLit);
        // Ters bağlı: anot toprakta (0), katot dirençte (düğüm != 0)
        Assert.Equal(0, photoNet.NodeMap[photoDiode.Pins[0]]);
        Assert.NotEqual(0, photoNet.NodeMap[photoDiode.Pins[1]]);

        var varicapEx = ExampleCircuits.AcVaricapResonance();
        Assert.Equal("Varikap: istasyon ayarı (rezonans)", varicapEx.Name);
        Assert.Equal(AnalysisTypes.Resonance, varicapEx.SuggestedAnalysisType);
        var varicapNet = NetlistBuilder.Build(varicapEx.Elements, varicapEx.Wires);
        Assert.True(varicapNet.HasAcSource);
        Assert.Contains("1E-10 VARICAP", varicapNet.Text);
    }
}
