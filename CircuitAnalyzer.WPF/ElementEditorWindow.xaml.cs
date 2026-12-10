using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using CircuitAnalyzer.WPF.Models;
using CircuitAnalyzer.WPF.Services;

namespace CircuitAnalyzer.WPF
{
    /// <summary>
    /// Devre elemanı düzenleme diyaloğu.
    /// 
    /// ★ Fazör Desteği:
    /// Standart sayısal alanların yanı sıra, karmaşık sayı girişi
    /// ve mod seçimi (RadioButton) desteği vardır.
    /// 
    /// Form tipleri:
    ///   Resistor       → Direnç (Ω)                    [sayısal]
    ///   Capacitor      → Kapasitans (µF)                [sayısal]
    ///   Inductor       → İndüktans (mH)                 [sayısal]
    ///   VoltageSource  → Gerilim (V)                    [sayısal]
    ///   AcVoltageSource→ Mod seçimi: Fiziksel / Fazör   [mod + sayısal/karmaşık]
    ///   ImpedanceElement→ Mod seçimi: Dik.sel / Kutupsal [mod + karmaşık]
    /// </summary>
    public partial class ElementEditorWindow : Window
    {
        private readonly CircuitElement _element;

        // ── Standart sayısal alanlar ──
        private readonly List<TextBox> _valueBoxes = new();
        private readonly List<Action<double>> _setters = new();
        private readonly List<double> _unitScales = new();

        // Faz gibi işareti serbest alanlar: 0 ve eksi değer kabul edilir
        private readonly HashSet<TextBox> _anySignBoxes = new();

        // ── Ad alanları: Uygula'da her şeyden önce denetlenir ──
        private readonly List<(TextBox Box, Func<string?> Check)> _nameChecks = new();
        private readonly List<Func<bool>> _customValidations = new();

        // ── Pencere açıldığındaki eleman durumu: Uygula başarıyla bitmezse geri yüklenir ──
        private readonly List<(PropertyInfo Property, object? Value)> _originalState;

        // ── Karmaşık sayı alanları ──
        private readonly List<(TextBox Box, Action<ComplexValue> Setter)> _complexInputs = new();
        private TextBox? _complexInputBox = null;
        private Action<ComplexValue>? _complexSetter = null;
        private TextBlock? _previewText = null;

        // ── Dinamik alan paneli (mod değiştiğinde yeniden oluşturulur) ──
        private StackPanel? _dynamicPanel = null;
        private ComboBox? _waveformCombo = null;
        private bool _transformerIdealUseRatio = true;
        private bool _transformerCoupledUseK = true;

        internal ComboBox? WaveformCombo => _waveformCombo;
        internal IReadOnlyList<TextBox> ValueBoxes => _valueBoxes;

        // ── Bağımlı kaynak formu: kontrol listesi, işaret kutusu ve onaylanınca uygulanacak işlemler ──
        private readonly IReadOnlyList<CircuitElement> _circuitElements;
        private readonly List<Action> _commitActions = new();
        private ComboBox? _controlCombo = null;
        private CheckBox? _reversedCheck = null;
        private readonly List<string> _controlIds = new();

        /// <summary>
        /// circuitElements: tuvaldaki tüm elemanlar. Bağımlı kaynağın "Kontrol eden eleman" listesi
        /// bunlardan doldurulur (verilmezse liste boş kalır). Diğer eleman türleri bunu kullanmaz.
        /// </summary>
        public ElementEditorWindow(CircuitElement element, IEnumerable<CircuitElement>? circuitElements = null)
        {
            InitializeComponent();
            CircuitAnalyzer.WPF.Services.ThemeManager.ApplyTitleBar(this);
            _element = element;
            _circuitElements = circuitElements?.ToList() ?? new List<CircuitElement>();
            _originalState = CaptureState(element);
            BuildForm();
        }

        /// <summary>Elemanın herkese açık, yazılabilir özelliklerinin o anki değerlerini saklar.</summary>
        internal static List<(PropertyInfo Property, object? Value)> CaptureState(CircuitElement element) =>
            element.GetType()
                .GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(p => p.CanRead && p.GetSetMethod() != null && p.GetIndexParameters().Length == 0)
                .Select(p => (p, p.GetValue(element)))
                .ToList();

        /// <summary>CaptureState ile saklanan değerleri elemana geri yazar.</summary>
        internal static void RestoreState(CircuitElement element, IEnumerable<(PropertyInfo Property, object? Value)> state)
        {
            foreach (var (property, value) in state)
            {
                try { property.SetValue(element, value); }
                catch (TargetInvocationException) { /* geçersiz sayılan eski değer: olduğu gibi kalır */ }
            }
        }

        private void RestoreOriginalState() => RestoreState(_element, _originalState);

        /// <summary>
        /// Uygula başarıyla bitmediyse (İptal, Esc, ×) pencerede yapılan her değişiklik geri alınır:
        /// mod/radyo seçimleri ve hatalı bir Uygula'dan önce yazılmış alanlar dahil.
        /// </summary>
        protected override void OnClosed(EventArgs e)
        {
            if (DialogResult != true)
                RestoreOriginalState();
            base.OnClosed(e);
        }

        // ═══════════════════════════════════════════════════════
        //  FORM OLUŞTURMA
        // ═══════════════════════════════════════════════════════

        private void BuildForm()
        {
            TxtTitle.Text = $"{_element.Id} — Düzenle";

            switch (_element)
            {
                case ImpedanceElement z:
                    BuildImpedanceForm(z);
                    break;

                case AcVoltageSource ac:
                    BuildAcSourceForm(ac);
                    break;

                case AcCurrentSource acCurrent:
                    BuildAcSourceForm(acCurrent);
                    break;

                case DependentSource dep:
                    BuildDependentSourceForm(dep);
                    break;

                case VoltageSource vs:
                    Title = $"{vs.Id} — DC Kaynak Düzenle";
                    AddField("Gerilim (V)", vs.Value, v => vs.Value = v);
                    break;

                case CurrentSource cs:
                    Title = $"{cs.Id} — DC Akım Kaynağı Düzenle";
                    AddField("Akım (A)", cs.Value, v => cs.Value = v);
                    break;

                case Resistor r:
                    Title = $"{r.Id} — Direnç Düzenle";
                    AddField("Direnç (Ω)", r.Value, v => r.Value = v);
                    break;

                case Capacitor c:
                    Title = $"{c.Id} — Kapasitör Düzenle";
                    AddField("Kapasitans (µF)", c.Value * 1e6,
                        v => c.Value = v * 1e-6, unitScale: 1e6);
                    break;

                case Inductor l:
                    Title = $"{l.Id} — Bobin Düzenle";
                    AddField("İndüktans (mH)", l.Value * 1e3,
                        v => l.Value = v * 1e-3, unitScale: 1e3);
                    break;

                case TestProbe probe:
                    BuildProbeForm(probe);
                    break;

                case GroundElement gnd:
                    Title = $"{gnd.Id} — Toprak Referansı";
                    AddHintText("Toprak (GND) referans noktasıdır.\n" +
                        "Bağlı olduğu ağ otomatik olarak Node 0 atanır.\n" +
                        "Düzenlenecek parametresi yoktur.");
                    break;

                case SwitchElement sw:
                    BuildSwitchForm(sw);
                    break;

                case SpdtSwitch spdt:
                    BuildSpdtSwitchForm(spdt);
                    break;

                case TransformerElement tf:
                    BuildTransformerForm(tf);
                    break;

                case CenterTapTransformer ct:
                    BuildCenterTapForm(ct);
                    break;

                case ThreePhaseSource tps:
                    BuildThreePhaseSourceForm(tps);
                    break;

                case ThreePhaseLoad tpl:
                    BuildThreePhaseLoadForm(tpl);
                    break;

                case Wattmeter wm:
                    BuildWattmeterForm(wm);
                    break;

                case Diode diode:
                    BuildDiodeForm(diode);
                    break;

                case Varicap varicap:
                    BuildVaricapForm(varicap);
                    break;
            }

            // İlk TextBox'a odaklan
            if (_valueBoxes.Count > 0)
            {
                _valueBoxes[0].Focus();
                _valueBoxes[0].SelectAll();
            }
            else if (_complexInputBox != null)
            {
                _complexInputBox.Focus();
                _complexInputBox.SelectAll();
            }
        }

        // ═══════════════════════════════════════════════════════
        //  EMPEDANS FORMU (Dikdörtgensel / Kutupsal mod seçimi)
        // ═══════════════════════════════════════════════════════

        /// <summary>
        /// Empedans düzenleme formu:
        /// - Mod seçici (RadioButton): Dikdörtgensel (a+jb) / Kutupsal (r∠θ)
        /// - Tek metin kutusu: Kullanıcı istediği formatta yazar
        /// - Canlı önizleme: Her iki formatta değeri gösterir
        /// </summary>
        private void BuildImpedanceForm(ImpedanceElement z)
        {
            Title = $"{z.Id} — Empedans Düzenle";

            // Mod seçici
            AddModeSelector(
                "Giriş Modu:",
                "Dikdörtgensel (a + jb)",
                "Kutupsal (r∠θ)",
                z.InputMode == ImpedanceInputMode.Rectangular,
                isFirst =>
                {
                    z.InputMode = isFirst
                        ? ImpedanceInputMode.Rectangular
                        : ImpedanceInputMode.Polar;
                });

            // Dinamik alanlar paneli
            _dynamicPanel = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
            PropertiesPanel.Children.Add(_dynamicPanel);

            // Metin giriş alanı
            string currentText = z.InputMode == ImpedanceInputMode.Rectangular
                ? z.Impedance.ToRectangularString("G10")
                : z.Impedance.ToPolarString("G10");

            AddComplexField("Empedans değeri:", currentText, cv =>
            {
                z.Impedance = cv;
            });

            // Önizleme
            AddPreview(z.Impedance);

            // İpuçları
            AddHintText("Kabul edilen formatlar: 50+j30, 50+30j, 4+3i, j30, 10∠30, 10<30°");
        }

        // ═══════════════════════════════════════════════════════
        //  AC KAYNAK FORMU (Fiziksel / Fazör mod seçimi)
        // ═══════════════════════════════════════════════════════

        /// <summary>
        /// AC kaynak düzenleme formu:
        /// - Dalga biçimi seçici: Sinüs / Kare / Üçgen
        /// - Sinüs: Fiziksel (Genlik, Frekans, Faz) veya Fazör (V∠θ°)
        /// - Kare: V₁, V₂, Frekans f
        /// - Üçgen: Tepe değeri V_p, Frekans f
        /// </summary>
        private void BuildAcSourceForm(AcVoltageSource ac)
        {
            Title = $"{ac.Id} — AC Kaynak Düzenle";

            var lblShape = new TextBlock
            {
                Text = "Dalga biçimi:",
                Style = TryFindResource("Text.Caption") as Style,
                Margin = new Thickness(0, 8, 0, 4)
            };
            var cmbShape = new ComboBox
            {
                Margin = new Thickness(0, 0, 0, 8),
                ItemsSource = new[] { "Sinüs", "Kare", "Üçgen" },
                SelectedIndex = ac.Waveform switch
                {
                    AcWaveform.Square => 1,
                    AcWaveform.Triangle => 2,
                    _ => 0,
                }
            };
            System.Windows.Automation.AutomationProperties.SetName(cmbShape, "Dalga biçimi");
            _waveformCombo = cmbShape;

            cmbShape.SelectionChanged += (_, _) =>
            {
                SyncValuesBeforeRebuild(ac);
                var prev = ac.Waveform;
                ac.Waveform = cmbShape.SelectedIndex switch
                {
                    1 => AcWaveform.Square,
                    2 => AcWaveform.Triangle,
                    _ => AcWaveform.Sine,
                };
                // Sinüs varsayılanı (50 Hz) dokunulmadan Kare/Üçgen seçildiyse varsayılan 1 kHz olsun
                if (prev == AcWaveform.Sine && ac.Waveform != AcWaveform.Sine && Math.Abs(ac.Frequency - 50.0) < 1e-9)
                    ac.Frequency = 1000.0;
                RebuildAcFields(ac);
            };

            PropertiesPanel.Children.Add(lblShape);
            PropertiesPanel.Children.Add(cmbShape);

            // Dinamik alanlar paneli
            _dynamicPanel = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
            PropertiesPanel.Children.Add(_dynamicPanel);

            RebuildAcFields(ac);
        }

        private void SyncValuesBeforeRebuild(AcVoltageSource ac)
        {
            if (ac.Waveform == AcWaveform.Square && _valueBoxes.Count >= 3)
            {
                if (TryParseFieldValue(_valueBoxes[0].Text, _unitScales[0], out double v1)) ac.SquareV1 = v1;
                if (TryParseFieldValue(_valueBoxes[1].Text, _unitScales[1], out double v2)) ac.SquareV2 = v2;
                if (TryParseFieldValue(_valueBoxes[2].Text, _unitScales[2], out double f)) ac.Frequency = f;
            }
            else if (ac.Waveform == AcWaveform.Triangle && _valueBoxes.Count >= 2)
            {
                if (TryParseFieldValue(_valueBoxes[0].Text, _unitScales[0], out double vp)) ac.Amplitude = vp;
                if (TryParseFieldValue(_valueBoxes[1].Text, _unitScales[1], out double f)) ac.Frequency = f;
            }
            else if (ac.InputMode == AcInputMode.Physical && _valueBoxes.Count >= 3)
            {
                if (TurkishNumber.TryParse(_valueBoxes[0].Text, out double a)) ac.Amplitude = a;
                if (TurkishNumber.TryParse(_valueBoxes[1].Text, out double f)) ac.Frequency = f;
                if (TurkishNumber.TryParse(_valueBoxes[2].Text, out double p)) ac.Phase = p;
            }
            else if (ac.InputMode == AcInputMode.Phasor && _complexInputBox != null)
            {
                if (ComplexValue.TryParse(_complexInputBox.Text, out var cv))
                {
                    ac.Amplitude = cv.Magnitude;
                    ac.Phase = cv.AngleDegrees;
                }
                if (_valueBoxes.Count >= 1 && TurkishNumber.TryParse(_valueBoxes[0].Text, out double f))
                    ac.Frequency = f;
            }
        }

        /// <summary>
        /// AC kaynak alanlarını dalga biçimi veya mod değişikliğinde yeniden oluşturur.
        /// </summary>
        private void RebuildAcFields(AcVoltageSource ac)
        {
            if (_dynamicPanel == null) return;

            _dynamicPanel.Children.Clear();
            _valueBoxes.Clear();
            _setters.Clear();
            _unitScales.Clear();
            _anySignBoxes.Clear();
            _complexInputs.Clear();
            _complexInputBox = null;
            _complexSetter = null;

            if (ac.Waveform == AcWaveform.Square)
            {
                AddFieldTo(_dynamicPanel, "Birinci yarı periyot V₁ (V)", ac.SquareV1,
                    v => ac.SquareV1 = v, anySign: true);
                AddFieldTo(_dynamicPanel, "İkinci yarı periyot V₂ (V)", ac.SquareV2,
                    v => ac.SquareV2 = v, anySign: true);
                AddFieldTo(_dynamicPanel, "Frekans f (Hz)", ac.Frequency,
                    v => ac.Frequency = v);
            }
            else if (ac.Waveform == AcWaveform.Triangle)
            {
                AddFieldTo(_dynamicPanel, "Tepe değeri V_p (V)", ac.Amplitude,
                    v => ac.Amplitude = v);
                AddFieldTo(_dynamicPanel, "Frekans f (Hz)", ac.Frequency,
                    v => ac.Frequency = v);
            }
            else
            {
                // Sinüs: mevcut giriş modu ve değer türü seçicileri
                AddModeSelectorTo(
                    _dynamicPanel,
                    "Giriş Modu:",
                    "Fiziksel (Genlik, Frekans, Faz)",
                    "Fazör (V∠θ°)",
                    ac.InputMode == AcInputMode.Physical,
                    isFirst =>
                    {
                        SyncValuesBeforeRebuild(ac);
                        ac.InputMode = isFirst ? AcInputMode.Physical : AcInputMode.Phasor;
                        RebuildAcFields(ac);
                    },
                    "InputMode_" + ac.Id);

                AddModeSelectorTo(
                    _dynamicPanel,
                    "Değer türü:",
                    "Etkin",
                    "Tepe",
                    ac.ValueKind == AcValueKind.Rms,
                    isEtkin =>
                    {
                        SyncValuesBeforeRebuild(ac);
                        ac.ValueKind = isEtkin ? AcValueKind.Rms : AcValueKind.Peak;
                        RebuildAcFields(ac);
                    },
                    "ValueKind_" + ac.Id);

                if (ac.InputMode == AcInputMode.Physical)
                {
                    // ── Fiziksel mod: üç ayrı sayısal alan ──
                    string ampLabel = ac.ValueKind == AcValueKind.Rms ? "Etkin değer (V)" : "Tepe değer Um (V)";
                    AddFieldTo(_dynamicPanel, ampLabel, ac.Amplitude,
                        v => ac.Amplitude = v);
                    AddFieldTo(_dynamicPanel, "Frekans (Hz)", ac.Frequency,
                        v => ac.Frequency = v);
                    AddFieldTo(_dynamicPanel, "Faz (°)", ac.Phase,
                        v => ac.Phase = v, anySign: true);
                }
                else
                {
                    // ── Fazör mod: kutupsal metin girişi ──
                    string phasorLabel = ac.ValueKind == AcValueKind.Rms
                        ? "Fazör değeri, etkin (V∠θ°)"
                        : "Fazör değeri, tepe (Um∠θ°)";

                    string currentText = $"{TurkishNumber.Format(ac.Amplitude, "G10")}∠{TurkishNumber.Format(ac.Phase, "G10")}";

                    AddComplexFieldTo(_dynamicPanel, phasorLabel,
                        currentText, cv =>
                        {
                            ac.Amplitude = cv.Magnitude;
                            ac.Phase = cv.AngleDegrees;
                        });

                    AddFieldTo(_dynamicPanel, "Frekans (Hz)", ac.Frequency,
                        v => ac.Frequency = v);

                    AddHintTextTo(_dynamicPanel,
                        "Örnek: 10∠30, 12<45, 7,07+j7,07");
                }
            }

            // İlk kutuya odaklan
            if (_valueBoxes.Count > 0)
            {
                _valueBoxes[0].Focus();
                _valueBoxes[0].SelectAll();
            }
            else if (_complexInputBox != null)
            {
                _complexInputBox.Focus();
                _complexInputBox.SelectAll();
            }
        }

        /// <summary>
        /// AC akım kaynağı düzenleme formu:
        /// - Fiziksel mod: Genlik (A) + Frekans (Hz) + Faz (°)
        /// - Fazör mod: Tek metin kutusuna "10∠30" veya "0.01<45" yazılır
        /// </summary>
        private void BuildAcSourceForm(AcCurrentSource ac)
        {
            Title = $"{ac.Id} — AC Akım Kaynağı Düzenle";

            AddModeSelector(
                "Giriş Modu:",
                "Fiziksel (Genlik, Frekans, Faz)",
                "Fazör (A∠θ°)",
                ac.InputMode == AcInputMode.Physical,
                isFirst =>
                {
                    SyncValuesBeforeRebuild(ac);
                    ac.InputMode = isFirst ? AcInputMode.Physical : AcInputMode.Phasor;
                    RebuildAcFields(ac);
                },
                "InputMode_" + ac.Id);

            AddModeSelector(
                "Değer türü:",
                "Etkin",
                "Tepe",
                ac.ValueKind == AcValueKind.Rms,
                isEtkin =>
                {
                    SyncValuesBeforeRebuild(ac);
                    ac.ValueKind = isEtkin ? AcValueKind.Rms : AcValueKind.Peak;
                    RebuildAcFields(ac);
                },
                "ValueKind_" + ac.Id);

            _dynamicPanel = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
            PropertiesPanel.Children.Add(_dynamicPanel);

            RebuildAcFields(ac);
        }

        private void SyncValuesBeforeRebuild(AcCurrentSource ac)
        {
            if (ac.InputMode == AcInputMode.Physical && _valueBoxes.Count >= 3)
            {
                if (TurkishNumber.TryParse(_valueBoxes[0].Text, out double a)) ac.Amplitude = a;
                if (TurkishNumber.TryParse(_valueBoxes[1].Text, out double f)) ac.Frequency = f;
                if (TurkishNumber.TryParse(_valueBoxes[2].Text, out double p)) ac.Phase = p;
            }
            else if (ac.InputMode == AcInputMode.Phasor && _complexInputBox != null)
            {
                if (ComplexValue.TryParse(_complexInputBox.Text, out var cv))
                {
                    ac.Amplitude = cv.Magnitude;
                    ac.Phase = cv.AngleDegrees;
                }
                if (_valueBoxes.Count >= 1 && TurkishNumber.TryParse(_valueBoxes[0].Text, out double f))
                    ac.Frequency = f;
            }
        }

        private void RebuildAcFields(AcCurrentSource ac)
        {
            if (_dynamicPanel == null) return;

            _dynamicPanel.Children.Clear();
            _valueBoxes.Clear();
            _setters.Clear();
            _unitScales.Clear();
            _complexInputs.Clear();
            _complexInputBox = null;
            _complexSetter = null;

            if (ac.InputMode == AcInputMode.Physical)
            {
                string ampLabel = ac.ValueKind == AcValueKind.Rms ? "Etkin değer (A)" : "Tepe değer Im (A)";
                AddFieldTo(_dynamicPanel, ampLabel, ac.Amplitude,
                    v => ac.Amplitude = v);
                AddFieldTo(_dynamicPanel, "Frekans (Hz)", ac.Frequency,
                    v => ac.Frequency = v);
                AddFieldTo(_dynamicPanel, "Faz (°)", ac.Phase,
                    v => ac.Phase = v, anySign: true);
            }
            else
            {
                string phasorLabel = ac.ValueKind == AcValueKind.Rms
                    ? "Fazör değeri, etkin (A∠θ°)"
                    : "Fazör değeri, tepe (Im∠θ°)";

                string currentText = $"{TurkishNumber.Format(ac.Amplitude, "G10")}∠{TurkishNumber.Format(ac.Phase, "G10")}";

                AddComplexFieldTo(_dynamicPanel, phasorLabel,
                    currentText, cv =>
                    {
                        ac.Amplitude = cv.Magnitude;
                        ac.Phase = cv.AngleDegrees;
                    });

                AddFieldTo(_dynamicPanel, "Frekans (Hz)", ac.Frequency,
                    v => ac.Frequency = v);

                AddHintTextTo(_dynamicPanel,
                    "Örnek: 10∠30, 0,01<45, 0,007+j0,007");
            }

            if (_complexInputBox == null && _valueBoxes.Count > 0)
            {
                _valueBoxes[0].Focus();
                _valueBoxes[0].SelectAll();
            }
            else if (_complexInputBox != null)
            {
                _complexInputBox.Focus();
                _complexInputBox.SelectAll();
            }
        }

        // ═══════════════════════════════════════════════════════
        //  BAĞIMLI KAYNAK FORMU
        // ═══════════════════════════════════════════════════════

        /// <summary>
        /// Bağımlı kaynak formu: tür adı, kazanç (sıfırdan farklı herhangi bir gerçel sayı, birim ipucuyla),
        /// "Kontrol eden eleman" listesi (kaynağın kendisi, GND, prob ve bağlantı noktaları hariç)
        /// ve "Yönü ters çevir" kutusu.
        /// </summary>
        private void BuildDependentSourceForm(DependentSource dep)
        {
            Title = $"{dep.Id} — Bağımlı Kaynak Düzenle";

            var kindText = new TextBlock
            {
                Text = dep.KindName,
                FontWeight = FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 4)
            };
            kindText.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text.Primary");
            PropertiesPanel.Children.Add(kindText);

            AddField($"Kazanç ({dep.GainUnit})", dep.Gain, v => dep.Gain = v);

            string output = dep.IsVoltageOutput ? "gerilimi" : "akımı";
            string control = dep.IsVoltageControlled ? "gerilimi" : "akımı";
            AddHintText($"Çıkış {output} = kazanç · kontrol eden elemanın {control}. " +
                        "Kazanç sıfırdan farklı herhangi bir gerçel sayıdır (negatif olabilir; ondalık için nokta ya da virgül).");

            // Kontrol eden eleman listesi
            var lbl = new TextBlock
            {
                Text = "Kontrol eden eleman",
                Style = TryFindResource("Text.Caption") as Style,
                Margin = new Thickness(0, 8, 0, 4)
            };
            _controlCombo = new ComboBox { Margin = new Thickness(0, 0, 0, 8) };

            var choices = BuildControlChoices(dep, _circuitElements);
            _controlIds.Clear();
            _controlIds.AddRange(choices.Ids);
            foreach (string label in choices.Labels)
                _controlCombo.Items.Add(label);
            _controlCombo.SelectedIndex = choices.SelectedIndex;

            PropertiesPanel.Children.Add(lbl);
            PropertiesPanel.Children.Add(_controlCombo);

            _reversedCheck = new CheckBox
            {
                Content = "Yönü ters çevir",
                IsChecked = dep.ControlReversed,
                Margin = new Thickness(0, 0, 0, 4)
            };
            _reversedCheck.SetResourceReference(Control.ForegroundProperty, "Brush.Text.Primary");
            PropertiesPanel.Children.Add(_reversedCheck);

            AddHintText(dep.IsVoltageControlled
                ? "Kontrol gerilimi, o elemanın 1. ucu (+) ile 2. ucu (−) arasındaki gerilimdir. Ters çevirirseniz işareti değişir."
                : "Kontrol akımı, o elemanın içinden 1. uçtan 2. uca doğru akan akımdır. Ters çevirirseniz işareti değişir.");

            _commitActions.Add(() =>
            {
                int index = _controlCombo.SelectedIndex;
                dep.ControlElementId = index >= 0 && index < _controlIds.Count ? _controlIds[index] : string.Empty;
                dep.ControlReversed = _reversedCheck.IsChecked == true;
            });
        }

        /// <summary>
        /// "Kontrol eden eleman" listesi: ilk satır "(seçilmedi)", sonra tuvaldeki diğer iki uçlu elemanların
        /// kimlikleri (kaynağın kendisi, GND, prob ve bağlantı noktaları hariç). Kayıtlı kontrol elemanı
        /// artık devrede yoksa "(devrede yok)" notuyla sona eklenir ki öğrenci fark etsin.
        /// </summary>
        internal static (List<string> Labels, List<string> Ids, int SelectedIndex) BuildControlChoices(
            DependentSource dep, IEnumerable<CircuitElement> circuitElements)
        {
            var labels = new List<string> { "(seçilmedi)" };
            var ids = new List<string> { string.Empty };

            foreach (var candidate in circuitElements)
            {
                if (ReferenceEquals(candidate, dep) || !DependentSource.CanBeControl(candidate))
                    continue;
                if (string.IsNullOrEmpty(candidate.Id) || ids.Contains(candidate.Id))
                    continue;
                labels.Add(candidate.Id);
                ids.Add(candidate.Id);
            }

            int selected = string.IsNullOrEmpty(dep.ControlElementId)
                ? 0
                : ids.FindIndex(id => string.Equals(id, dep.ControlElementId, StringComparison.OrdinalIgnoreCase));
            if (selected < 0)
            {
                labels.Add($"{dep.ControlElementId} (devrede yok)");
                ids.Add(dep.ControlElementId);
                selected = ids.Count - 1;
            }
            return (labels, ids, selected);
        }

        private static readonly Regex ValidNameRegex = new("^[A-Za-z][A-Za-z0-9_]{0,15}$", RegexOptions.Compiled);

        /// <summary>
        /// Yeni eleman adını denetler; sorun yoksa null, varsa öğrenciye gösterilecek mesajı döndürür.
        /// Çözücü elemanın türünü adın ilk harfinden anlar (S anahtar, W wattmetre…): ilk harf korunur.
        /// Boş ad değişiklik sayılmaz (eski ad kalır).
        /// </summary>
        internal static string? CheckElementName(string? text, string currentId, CircuitElement self,
            IEnumerable<CircuitElement> circuitElements)
        {
            text = (text ?? string.Empty).Trim();
            if (text.Length == 0 || string.Equals(text, currentId, StringComparison.Ordinal))
                return null;
            char prefix = currentId.Length > 0 ? char.ToUpperInvariant(currentId[0]) : 'X';
            if (!ValidNameRegex.IsMatch(text) || char.ToUpperInvariant(text[0]) != prefix)
                return $"Ad “{prefix}” harfiyle başlamalı; yalnızca harf, rakam ve _ içerebilir " +
                       $"(Türkçe karakter olmadan, en çok 16 karakter). Örnek: {prefix}2";
            if (circuitElements.Any(other => !ReferenceEquals(other, self) &&
                                             string.Equals(other.Id, text, StringComparison.OrdinalIgnoreCase)))
                return $"“{text}” adı devrede zaten kullanılıyor. Başka bir ad seçin.";
            return null;
        }

        private TextBox AddNameField(string currentId, Action<string> setter)
        {
            var lbl = new TextBlock
            {
                Text = "Eleman Adı (ID)",
                Style = TryFindResource("Text.Caption") as Style,
                Margin = new Thickness(0, 4, 0, 4)
            };

            var textBox = new TextBox
            {
                Text = currentId,
                Margin = new Thickness(0, 0, 0, 8)
            };

            PropertiesPanel.Children.Add(lbl);
            PropertiesPanel.Children.Add(textBox);

            _nameChecks.Add((textBox, () => CheckElementName(textBox.Text, currentId, _element, _circuitElements)));

            _commitActions.Add(() =>
            {
                string text = textBox.Text.Trim();
                if (!string.IsNullOrEmpty(text))
                {
                    setter(text);
                }
            });

            return textBox;
        }

        private void BuildSwitchForm(SwitchElement sw)
        {
            Title = $"{sw.Id} — Anahtar Düzenle";
            AddNameField(sw.Id, id => sw.Id = id);

            var lbl = new TextBlock
            {
                Text = "Konum Değişimi (t = 0 anında)",
                Style = TryFindResource("Text.Caption") as Style,
                Margin = new Thickness(0, 8, 0, 4)
            };

            var combo = new ComboBox
            {
                Margin = new Thickness(0, 0, 0, 8)
            };
            combo.Items.Add(new ComboBoxItem { Content = "t = 0'da kapanır (Normalde Açık — NO)" });
            combo.Items.Add(new ComboBoxItem { Content = "t = 0'da açılır (Normalde Kapalı — NC)" });
            combo.SelectedIndex = sw.Mode == SwitchMode.NormallyOpen ? 0 : 1;

            PropertiesPanel.Children.Add(lbl);
            PropertiesPanel.Children.Add(combo);

            _commitActions.Add(() =>
            {
                sw.Mode = combo.SelectedIndex == 1 ? SwitchMode.NormallyClosed : SwitchMode.NormallyOpen;
            });

            AddHintText("NO (Normalde Açık): t < 0 açık, t ≥ 0 kapalı.\n" +
                        "NC (Normalde Kapalı): t < 0 kapalı, t ≥ 0 açık.");
        }

        /// <summary>
        /// Zener gerilimi V_Z (zorunlu, &gt; 0) ve isteğe bağlı I_ZM (&gt; 0) girişlerini doğrular.
        /// Sorun yoksa null, varsa öğrenciye gösterilecek Türkçe hata mesajını döndürür.
        /// </summary>
        internal static string? ValidateZenerFields(string? vzText, string? izmText, out double vz, out double? izm)
        {
            vz = 0;
            izm = null;

            string vzTrimmed = (vzText ?? string.Empty).Trim();
            if (vzTrimmed.Length == 0)
                return "Zener gerilimi V_Z boş bırakılamaz.";
            if (!TryParseFieldValue(vzTrimmed, 1.0, out vz))
                return "Zener gerilimi V_Z geçerli bir sayı olmalıdır.";
            if (vz <= 0)
                return "Zener gerilimi V_Z sıfırdan büyük olmalıdır.";

            string izmTrimmed = (izmText ?? string.Empty).Trim();
            if (izmTrimmed.Length > 0)
            {
                if (!TryParseFieldValue(izmTrimmed, 1.0, out double parsedIzm))
                    return "Maks. zener akımı I_ZM geçerli bir sayı olmalıdır.";
                if (parsedIzm <= 0)
                    return "Maks. zener akımı I_ZM sıfırdan büyük olmalıdır.";
                izm = parsedIzm;
            }

            return null;
        }

        /// <summary>
        /// İleri eşik gerilimi V_F (zorunlu, 0 &lt; V_F ≤ 10 V) ve isteğe bağlı maks. ileri akım
        /// I_FM (&gt; 0) girişlerini doğrular. Sorun yoksa null, varsa Türkçe hata mesajı döndürür.
        /// </summary>
        internal static string? ValidateForwardFields(string? vfText, string? ifmText, out double vf, out double? ifm)
        {
            vf = 0;
            ifm = null;

            string vfTrimmed = (vfText ?? string.Empty).Trim();
            if (vfTrimmed.Length == 0)
                return "Eşik gerilimi V_F boş bırakılamaz.";
            if (!TryParseFieldValue(vfTrimmed, 1.0, out vf))
                return "Eşik gerilimi V_F geçerli bir sayı olmalıdır.";
            if (vf <= 0 || vf > 10.0)
                return "Eşik gerilimi V_F, 0 ile 10 V arasında olmalıdır (0 < V_F ≤ 10).";

            string ifmTrimmed = (ifmText ?? string.Empty).Trim();
            if (ifmTrimmed.Length > 0)
            {
                if (!TryParseFieldValue(ifmTrimmed, 1.0, out double parsedIfm))
                    return "Maks. ileri akım I_FM geçerli bir sayı olmalıdır.";
                if (parsedIfm <= 0)
                    return "Maks. ileri akım I_FM sıfırdan büyük olmalıdır.";
                ifm = parsedIfm;
            }

            return null;
        }

        /// <summary>
        /// Tünel diyot parametrelerini doğrular: I_P ve I_V (mA cinsinden girilir, A döner),
        /// V_P, V_V, V_F (V). Koşullar: hepsi &gt; 0, V_P &lt; V_V &lt; V_F ≤ 10 V, I_V &lt; I_P.
        /// Sorun yoksa null, varsa Türkçe hata mesajı döndürür.
        /// </summary>
        internal static string? ValidateTunnelFields(
            string? ipText, string? vpText, string? ivText, string? vvText, string? vfText,
            out double ip, out double vp, out double iv, out double vv, out double vf)
        {
            ip = vp = iv = vv = vf = 0;

            static string? ParsePositive(string? raw, string label, double unitScale, out double si)
            {
                si = 0;
                string trimmed = (raw ?? string.Empty).Trim();
                if (trimmed.Length == 0)
                    return $"{label} boş bırakılamaz.";
                if (!TryParseFieldValue(trimmed, unitScale, out double scaled))
                    return $"{label} geçerli bir sayı olmalıdır.";
                double value = scaled / unitScale;
                if (!double.IsFinite(value) || value <= 0)
                    return $"{label} sıfırdan büyük olmalıdır.";
                si = value;
                return null;
            }

            string? err;
            if ((err = ParsePositive(ipText, "Tepe akımı I_P", 1e3, out ip)) != null) return err;
            if ((err = ParsePositive(vpText, "Tepe gerilimi V_P", 1.0, out vp)) != null) return err;
            if ((err = ParsePositive(ivText, "Çukur akımı I_V", 1e3, out iv)) != null) return err;
            if ((err = ParsePositive(vvText, "Çukur gerilimi V_V", 1.0, out vv)) != null) return err;
            if ((err = ParsePositive(vfText, "İleri gerilim V_F", 1.0, out vf)) != null) return err;

            if (vf > 10.0)
                return "İleri gerilim V_F en fazla 10 V olabilir (V_F ≤ 10 V).";
            if (!(vp < vv))
                return "Tepe gerilimi V_P, çukur gerilimi V_V'den küçük olmalıdır (V_P < V_V).";
            if (!(vv < vf))
                return "Çukur gerilimi V_V, ileri gerilim V_F'den küçük olmalıdır (V_V < V_F).";
            if (!(iv < ip))
                return "Çukur akımı I_V, tepe akımı I_P'den küçük olmalıdır (I_V < I_P).";

            return null;
        }

        private void BuildDiodeForm(Diode diode)
        {
            Title = $"{diode.Id} — Diyot Düzenle";
            AddNameField(diode.Id, id => diode.Id = id);

            var lbl = new TextBlock
            {
                Text = "Diyot Modeli",
                Style = TryFindResource("Text.Caption") as Style,
                Margin = new Thickness(0, 8, 0, 4)
            };

            var combo = new ComboBox
            {
                Margin = new Thickness(0, 0, 0, 8)
            };
            combo.Items.Add(new ComboBoxItem { Content = "İdeal (0 V)" });
            combo.Items.Add(new ComboBoxItem { Content = "Silisyum – Si (0,7 V)" });
            combo.Items.Add(new ComboBoxItem { Content = "Germanyum – Ge (0,3 V)" });
            combo.Items.Add(new ComboBoxItem { Content = "Zener" });
            combo.Items.Add(new ComboBoxItem { Content = "LED" });
            combo.Items.Add(new ComboBoxItem { Content = "IR LED (kızılötesi)" });
            combo.Items.Add(new ComboBoxItem { Content = "Schottky" });
            combo.Items.Add(new ComboBoxItem { Content = "Özel (V_T girilir)" });
            combo.Items.Add(new ComboBoxItem { Content = "Foto diyot" });
            combo.Items.Add(new ComboBoxItem { Content = "Tünel diyot" });
            combo.SelectedIndex = diode.Model switch
            {
                DiodeModel.Ideal    => 0,
                DiodeModel.Ge       => 2,
                DiodeModel.Zener    => 3,
                DiodeModel.Led      => 4,
                DiodeModel.IrLed    => 5,
                DiodeModel.Schottky => 6,
                DiodeModel.Custom   => 7,
                DiodeModel.Photo    => 8,
                DiodeModel.Tunnel   => 9,
                _                   => 1,
            };

            PropertiesPanel.Children.Add(lbl);
            PropertiesPanel.Children.Add(combo);

            TextBlock MakeCaption(string text) => new()
            {
                Text = text,
                Style = TryFindResource("Text.Caption") as Style,
                Margin = new Thickness(0, 4, 0, 4)
            };

            static string FormatIfmForBox(double? ifm) =>
                ifm.HasValue ? EngFormat.Format(ifm.Value, "A") : string.Empty;

            // ── Zener parametreleri ──
            var zenerPanel = new StackPanel();
            var txtVz = new TextBox
            {
                Text = diode.ZenerVoltage.ToString("G12", TurkishNumber.Culture),
                Margin = new Thickness(0, 0, 0, 8)
            };
            var txtIzm = new TextBox
            {
                Text = diode.ZenerMaxCurrent.HasValue
                    ? diode.ZenerMaxCurrent.Value.ToString("G12", TurkishNumber.Culture)
                    : string.Empty,
                Margin = new Thickness(0, 0, 0, 8)
            };
            zenerPanel.Children.Add(MakeCaption("Zener gerilimi V_Z (V)"));
            zenerPanel.Children.Add(txtVz);
            zenerPanel.Children.Add(MakeCaption("Maks. zener akımı I_ZM (isteğe bağlı)"));
            zenerPanel.Children.Add(txtIzm);
            PropertiesPanel.Children.Add(zenerPanel);

            // ── LED parametreleri ──
            var ledPanel = new StackPanel();
            var cmbLedColor = new ComboBox { Margin = new Thickness(0, 0, 0, 8) };
            cmbLedColor.Items.Add(new ComboBoxItem { Content = "Kırmızı" });
            cmbLedColor.Items.Add(new ComboBoxItem { Content = "Sarı" });
            cmbLedColor.Items.Add(new ComboBoxItem { Content = "Turuncu" });
            cmbLedColor.Items.Add(new ComboBoxItem { Content = "Yeşil" });
            cmbLedColor.Items.Add(new ComboBoxItem { Content = "Mavi" });
            cmbLedColor.SelectedIndex = diode.LedColor switch
            {
                LedColor.Yellow => 1,
                LedColor.Orange => 2,
                LedColor.Green  => 3,
                LedColor.Blue   => 4,
                _               => 0,
            };

            var initialLedPreset = Diode.LedPreset(diode.LedColor);
            double initLedVf = diode.Model == DiodeModel.Led ? diode.ForwardVoltage : initialLedPreset.ForwardVoltage;
            double? initLedIfm = diode.Model == DiodeModel.Led
                ? (diode.ForwardMaxCurrent ?? initialLedPreset.MaxCurrent)
                : initialLedPreset.MaxCurrent;

            var txtLedVf = new TextBox
            {
                Text = initLedVf.ToString("G12", TurkishNumber.Culture),
                Margin = new Thickness(0, 0, 0, 8)
            };
            var txtLedIfm = new TextBox
            {
                Text = FormatIfmForBox(initLedIfm),
                Margin = new Thickness(0, 0, 0, 8)
            };
            // Renk seçilince ders notları tablosundaki V_F ve I_FM kutulara yazılır; kullanıcı isterse değiştirebilir
            cmbLedColor.SelectionChanged += (_, _) =>
            {
                var chosen = SelectedLedColor(cmbLedColor.SelectedIndex);
                var preset = Diode.LedPreset(chosen);
                txtLedVf.Text = preset.ForwardVoltage.ToString("G12", TurkishNumber.Culture);
                txtLedIfm.Text = EngFormat.Format(preset.MaxCurrent, "A");
            };
            ledPanel.Children.Add(MakeCaption("LED Rengi"));
            ledPanel.Children.Add(cmbLedColor);
            ledPanel.Children.Add(MakeCaption("İleri gerilim V_F (V)"));
            ledPanel.Children.Add(txtLedVf);
            ledPanel.Children.Add(MakeCaption("Maks. ileri akım I_FM"));
            ledPanel.Children.Add(txtLedIfm);
            AddHintTextTo(ledPanel, "Değerler ders notlarındaki LED tablosundan; kataloğa göre değiştirebilirsiniz.");
            PropertiesPanel.Children.Add(ledPanel);

            // ── IR LED parametreleri ──
            var irPanel = new StackPanel();
            var txtIrVf = new TextBox
            {
                Text = (diode.Model == DiodeModel.IrLed ? diode.ForwardVoltage : 1.2).ToString("G12", TurkishNumber.Culture),
                Margin = new Thickness(0, 0, 0, 8)
            };
            var txtIrIfm = new TextBox
            {
                Text = diode.Model == DiodeModel.IrLed ? FormatIfmForBox(diode.ForwardMaxCurrent) : string.Empty,
                Margin = new Thickness(0, 0, 0, 8)
            };
            irPanel.Children.Add(MakeCaption("İleri gerilim V_F (V)"));
            irPanel.Children.Add(txtIrVf);
            irPanel.Children.Add(MakeCaption("Maks. ileri akım I_FM (isteğe bağlı)"));
            irPanel.Children.Add(txtIrIfm);
            AddHintTextTo(irPanel, "tipik değer");
            PropertiesPanel.Children.Add(irPanel);

            // ── Schottky parametreleri ──
            var schottkyPanel = new StackPanel();
            var txtSchottkyVf = new TextBox
            {
                Text = (diode.Model == DiodeModel.Schottky ? diode.ForwardVoltage : 0.3).ToString("G12", TurkishNumber.Culture),
                Margin = new Thickness(0, 0, 0, 8)
            };
            schottkyPanel.Children.Add(MakeCaption("İleri gerilim V_F (V)"));
            schottkyPanel.Children.Add(txtSchottkyVf);
            AddHintTextTo(schottkyPanel, "tipik değer (kaynaklarda sayı verilmiyor)");
            PropertiesPanel.Children.Add(schottkyPanel);

            // ── Özel diyot parametreleri ──
            var customPanel = new StackPanel();
            var txtCustomVt = new TextBox
            {
                Text = (diode.Model == DiodeModel.Custom ? diode.ForwardVoltage : 0.7).ToString("G12", TurkishNumber.Culture),
                Margin = new Thickness(0, 0, 0, 8)
            };
            var txtCustomIfm = new TextBox
            {
                Text = diode.Model == DiodeModel.Custom ? FormatIfmForBox(diode.ForwardMaxCurrent) : string.Empty,
                Margin = new Thickness(0, 0, 0, 8)
            };
            customPanel.Children.Add(MakeCaption("Eşik gerilimi V_T (V)"));
            customPanel.Children.Add(txtCustomVt);
            customPanel.Children.Add(MakeCaption("Maks. ileri akım I_FM (isteğe bağlı)"));
            customPanel.Children.Add(txtCustomIfm);
            PropertiesPanel.Children.Add(customPanel);

            // ── Foto diyot parametreleri ──
            var photoPanel = new StackPanel();
            var chkPhotoLit = new CheckBox
            {
                Content = "Işık var (aydınlık)",
                IsChecked = diode.PhotoLit,
                Margin = new Thickness(0, 4, 0, 4)
            };
            chkPhotoLit.SetResourceReference(Control.ForegroundProperty, "Brush.Text.Primary");
            photoPanel.Children.Add(chkPhotoLit);
            AddHintTextTo(photoPanel, "Ders notlarındaki ideal model: karanlıkta ters yönde açık devre, aydınlıkta kısa devre; doğru yönde normal diyot gibi (0,7 V).");
            PropertiesPanel.Children.Add(photoPanel);

            // ── Tünel diyot parametreleri (I_P, I_V mA cinsinden; V_P, V_V, V_F V cinsinden) ──
            var tunnelPanel = new StackPanel();
            bool isTunnel = diode.Model == DiodeModel.Tunnel;
            var txtTunnelIp = new TextBox
            {
                Text = ((isTunnel ? diode.PeakCurrent : Diode.DefaultTunnelPeakCurrent) * 1e3).ToString("G12", TurkishNumber.Culture),
                Margin = new Thickness(0, 0, 0, 8)
            };
            var txtTunnelVp = new TextBox
            {
                Text = (isTunnel ? diode.PeakVoltage : Diode.DefaultTunnelPeakVoltage).ToString("G12", TurkishNumber.Culture),
                Margin = new Thickness(0, 0, 0, 8)
            };
            var txtTunnelIv = new TextBox
            {
                Text = ((isTunnel ? diode.ValleyCurrent : Diode.DefaultTunnelValleyCurrent) * 1e3).ToString("G12", TurkishNumber.Culture),
                Margin = new Thickness(0, 0, 0, 8)
            };
            var txtTunnelVv = new TextBox
            {
                Text = (isTunnel ? diode.ValleyVoltage : Diode.DefaultTunnelValleyVoltage).ToString("G12", TurkishNumber.Culture),
                Margin = new Thickness(0, 0, 0, 8)
            };
            var txtTunnelVf = new TextBox
            {
                Text = (isTunnel ? diode.TunnelForwardVoltage : Diode.DefaultTunnelForwardVoltage).ToString("G12", TurkishNumber.Culture),
                Margin = new Thickness(0, 0, 0, 8)
            };
            tunnelPanel.Children.Add(MakeCaption("Tepe akımı I_P (mA)"));
            tunnelPanel.Children.Add(txtTunnelIp);
            tunnelPanel.Children.Add(MakeCaption("Tepe gerilimi V_P (V)"));
            tunnelPanel.Children.Add(txtTunnelVp);
            tunnelPanel.Children.Add(MakeCaption("Çukur akımı I_V (mA)"));
            tunnelPanel.Children.Add(txtTunnelIv);
            tunnelPanel.Children.Add(MakeCaption("Çukur gerilimi V_V (V)"));
            tunnelPanel.Children.Add(txtTunnelVv);
            tunnelPanel.Children.Add(MakeCaption("İleri gerilim V_F (V)"));
            tunnelPanel.Children.Add(txtTunnelVf);
            AddHintTextTo(tunnelPanel, "Örnek değerler; kendi diyotunuzun kataloğundaki değerleri girin.");
            PropertiesPanel.Children.Add(tunnelPanel);

            void UpdatePanels()
            {
                int idx = combo.SelectedIndex;
                zenerPanel.Visibility = idx == 3 ? Visibility.Visible : Visibility.Collapsed;
                ledPanel.Visibility = idx == 4 ? Visibility.Visible : Visibility.Collapsed;
                irPanel.Visibility = idx == 5 ? Visibility.Visible : Visibility.Collapsed;
                schottkyPanel.Visibility = idx == 6 ? Visibility.Visible : Visibility.Collapsed;
                customPanel.Visibility = idx == 7 ? Visibility.Visible : Visibility.Collapsed;
                photoPanel.Visibility = idx == 8 ? Visibility.Visible : Visibility.Collapsed;
                tunnelPanel.Visibility = idx == 9 ? Visibility.Visible : Visibility.Collapsed;
            }
            UpdatePanels();
            combo.SelectionChanged += (_, _) => UpdatePanels();

            double validatedVz = diode.ZenerVoltage;
            double? validatedIzm = diode.ZenerMaxCurrent;
            double validatedVf = diode.ForwardVoltage;
            double? validatedIfm = diode.ForwardMaxCurrent;
            double validatedIp = diode.PeakCurrent;
            double validatedVp = diode.PeakVoltage;
            double validatedIv = diode.ValleyCurrent;
            double validatedVv = diode.ValleyVoltage;
            double validatedTunnelVf = diode.TunnelForwardVoltage;

            _customValidations.Add(() =>
            {
                int idx = combo.SelectedIndex;
                if (idx == 3)
                {
                    string? err = ValidateZenerFields(txtVz.Text, txtIzm.Text, out validatedVz, out validatedIzm);
                    if (err != null)
                    {
                        ShowInputError(err);
                        var focusTarget = err.Contains("I_ZM", StringComparison.Ordinal) ? txtIzm : txtVz;
                        focusTarget.Focus();
                        focusTarget.SelectAll();
                        return false;
                    }
                }
                else if (idx is 4 or 5 or 6 or 7)
                {
                    TextBox vfBox = idx switch
                    {
                        4 => txtLedVf,
                        5 => txtIrVf,
                        6 => txtSchottkyVf,
                        _ => txtCustomVt,
                    };
                    TextBox? ifmBox = idx switch
                    {
                        4 => txtLedIfm,
                        5 => txtIrIfm,
                        7 => txtCustomIfm,
                        _ => null,
                    };
                    string? err = ValidateForwardFields(vfBox.Text, ifmBox?.Text, out validatedVf, out validatedIfm);
                    if (err != null)
                    {
                        ShowInputError(err);
                        var focusTarget = ifmBox != null && err.Contains("I_FM", StringComparison.Ordinal) ? ifmBox : vfBox;
                        focusTarget.Focus();
                        focusTarget.SelectAll();
                        return false;
                    }
                }
                else if (idx == 9)
                {
                    string? err = ValidateTunnelFields(
                        txtTunnelIp.Text, txtTunnelVp.Text, txtTunnelIv.Text, txtTunnelVv.Text, txtTunnelVf.Text,
                        out validatedIp, out validatedVp, out validatedIv, out validatedVv, out validatedTunnelVf);
                    if (err != null)
                    {
                        ShowInputError(err);
                        TextBox focusTarget =
                            err.Contains("I_V", StringComparison.Ordinal) ? txtTunnelIv :
                            err.Contains("I_P", StringComparison.Ordinal) ? txtTunnelIp :
                            err.Contains("V_P", StringComparison.Ordinal) ? txtTunnelVp :
                            err.Contains("V_V", StringComparison.Ordinal) ? txtTunnelVv :
                            txtTunnelVf;
                        focusTarget.Focus();
                        focusTarget.SelectAll();
                        return false;
                    }
                }
                return true;
            });

            _commitActions.Add(() =>
            {
                diode.Model = combo.SelectedIndex switch
                {
                    0 => DiodeModel.Ideal,
                    2 => DiodeModel.Ge,
                    3 => DiodeModel.Zener,
                    4 => DiodeModel.Led,
                    5 => DiodeModel.IrLed,
                    6 => DiodeModel.Schottky,
                    7 => DiodeModel.Custom,
                    8 => DiodeModel.Photo,
                    9 => DiodeModel.Tunnel,
                    _ => DiodeModel.Si,
                };
                switch (diode.Model)
                {
                    case DiodeModel.Zener:
                        diode.ZenerVoltage = validatedVz;
                        diode.ZenerMaxCurrent = validatedIzm;
                        break;
                    case DiodeModel.Led:
                        diode.LedColor = SelectedLedColor(cmbLedColor.SelectedIndex);
                        diode.ForwardVoltage = validatedVf;
                        diode.ForwardMaxCurrent = validatedIfm ?? Diode.LedPreset(diode.LedColor).MaxCurrent;
                        break;
                    case DiodeModel.IrLed:
                    case DiodeModel.Custom:
                        diode.ForwardVoltage = validatedVf;
                        diode.ForwardMaxCurrent = validatedIfm;
                        break;
                    case DiodeModel.Schottky:
                        diode.ForwardVoltage = validatedVf;
                        diode.ForwardMaxCurrent = null;
                        break;
                    case DiodeModel.Photo:
                        diode.PhotoLit = chkPhotoLit.IsChecked == true;
                        break;
                    case DiodeModel.Tunnel:
                        diode.PeakCurrent = validatedIp;
                        diode.PeakVoltage = validatedVp;
                        diode.ValleyCurrent = validatedIv;
                        diode.ValleyVoltage = validatedVv;
                        diode.TunnelForwardVoltage = validatedTunnelVf;
                        break;
                }
            });

            AddHintText("Anot sol uçta, katot çizgili uçta. Si 0,7 V, Ge 0,3 V eşik gerilimi; Zener ters yönde V_Z geriliminde iletime geçer (akım sınırları için ör. 0,015 veya 15 mA).");
        }

        private static LedColor SelectedLedColor(int index) => index switch
        {
            1 => LedColor.Yellow,
            2 => LedColor.Orange,
            3 => LedColor.Green,
            4 => LedColor.Blue,
            _ => LedColor.Red,
        };

        private void BuildVaricapForm(Varicap varicap)
        {
            Title = $"{varicap.Id} — Varikap Düzenle";
            AddNameField(varicap.Id, id => varicap.Id = id);
            AddField("Kapasitans (pF)", varicap.Capacitance * 1e12,
                v => varicap.Capacitance = v * 1e-12, unitScale: 1e12);
            AddHintText("Ters polarma altındaki eşdeğer kapasitans (ör. 100, 47 pF veya 1 nF).");
        }

        private void BuildSpdtSwitchForm(SpdtSwitch spdt)
        {
            Title = $"{spdt.Id} — İki Konumlu Anahtar";
            AddNameField(spdt.Id, id => spdt.Id = id);

            AddHintText("İki konumlu anahtar (SPDT — tek kutuplu çift yönlü).\n" +
                        "Ortak uç (c): t < 0 anında 1. uca (a), t ≥ 0 anında 2. uca (b) bağlıdır.\n" +
                        "İsim dışında düzenlenecek parametresi yoktur.");
        }

        private void BuildTransformerForm(TransformerElement tf)
        {
            Title = $"{tf.Id} — Transformatör";
            AddNameField(tf.Id, id => tf.Id = id);

            _transformerIdealUseRatio = !tf.N1.HasValue || !tf.N2.HasValue;
            _transformerCoupledUseK = tf.CouplingInput == CouplingInput.K;

            AddModeSelector("Mod:", "İdeal", "Kuplajlı", tf.Mode == TransformerMode.Ideal, isIdeal =>
            {
                tf.Mode = isIdeal ? TransformerMode.Ideal : TransformerMode.Coupled;
                RebuildTransformerFields(tf);
            }, "TfModeGroup");

            _dynamicPanel = new StackPanel();
            PropertiesPanel.Children.Add(_dynamicPanel);

            RebuildTransformerFields(tf);

            AddHintText("Nokta işaretli uçlar aynı anda pozitiftir.");
        }

        private void RebuildTransformerFields(TransformerElement tf)
        {
            if (_dynamicPanel == null) return;

            _dynamicPanel.Children.Clear();
            _valueBoxes.Clear();
            _setters.Clear();
            _unitScales.Clear();
            _complexInputs.Clear();
            _complexInputBox = null;
            _complexSetter = null;

            if (tf.Mode == TransformerMode.Ideal)
            {
                AddModeSelectorTo(_dynamicPanel, "Giriş türü:", "Oran", "Sarım sayısı", _transformerIdealUseRatio, isRatio =>
                {
                    _transformerIdealUseRatio = isRatio;
                    RebuildTransformerFields(tf);
                }, "TfIdealTypeGroup");

                if (_transformerIdealUseRatio)
                {
                    AddFieldTo(_dynamicPanel, "Oran a = N₂/N₁", tf.Ratio, v =>
                    {
                        tf.Ratio = v;
                        tf.N1 = null;
                        tf.N2 = null;
                    });
                }
                else
                {
                    double n1 = tf.N1 ?? 100;
                    double n2 = tf.N2 ?? (n1 * tf.Ratio);
                    double tempN1 = n1;
                    double tempN2 = n2;

                    AddFieldTo(_dynamicPanel, "Primer sarım sayısı (N₁)", n1, v =>
                    {
                        tempN1 = v;
                        tf.N1 = v;
                        if (tempN1 > 0 && tempN2 > 0) tf.Ratio = tempN2 / tempN1;
                    });
                    AddFieldTo(_dynamicPanel, "Sekonder sarım sayısı (N₂)", n2, v =>
                    {
                        tempN2 = v;
                        tf.N2 = v;
                        if (tempN1 > 0 && tempN2 > 0) tf.Ratio = tempN2 / tempN1;
                    });
                }
            }
            else
            {
                AddFieldTo(_dynamicPanel, "L₁ (mH)", tf.L1 * 1e3, v => tf.L1 = v * 1e-3, unitScale: 1e3);
                AddFieldTo(_dynamicPanel, "L₂ (mH)", tf.L2 * 1e3, v => tf.L2 = v * 1e-3, unitScale: 1e3);

                AddModeSelectorTo(_dynamicPanel, "Kuplaj parametresi:", "k", "M (mH)", _transformerCoupledUseK, isK =>
                {
                    _transformerCoupledUseK = isK;
                    RebuildTransformerFields(tf);
                }, "TfCouplingParamGroup");

                if (_transformerCoupledUseK)
                {
                    AddFieldTo(_dynamicPanel, "Kuplaj katsayısı k (0 < k ≤ 1)", tf.K, v =>
                    {
                        tf.K = v;
                        tf.CouplingInput = CouplingInput.K;
                    });
                }
                else
                {
                    double currentM = (tf.K * Math.Sqrt(tf.L1 * tf.L2)) * 1e3;
                    AddFieldTo(_dynamicPanel, "Ortak endüktans M (mH)", currentM, v =>
                    {
                        double mInH = v * 1e-3;
                        tf.K = TransformerElement.CalculateKFromM(mInH, tf.L1, tf.L2);
                        tf.CouplingInput = CouplingInput.M;
                    }, unitScale: 1e3);
                }
            }

            if (_valueBoxes.Count > 0)
            {
                _valueBoxes[0].Focus();
                _valueBoxes[0].SelectAll();
            }
        }

        private void BuildCenterTapForm(CenterTapTransformer ct)
        {
            Title = $"{ct.Id} — Orta Uçlu Trafo Düzenle";

            AddModeSelector(
                "Değer türü:",
                "Etkin",
                "Tepe",
                ct.ValueKind == AcValueKind.Rms,
                isEtkin =>
                {
                    SyncValuesBeforeRebuild(ct);
                    ct.ValueKind = isEtkin ? AcValueKind.Rms : AcValueKind.Peak;
                    RebuildCenterTapFields(ct);
                },
                "ValueKind_" + ct.Id);

            _dynamicPanel = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
            PropertiesPanel.Children.Add(_dynamicPanel);

            RebuildCenterTapFields(ct);

            AddHintText("Her yarı (a–c ve c–b) bu gerilimi verir; sekonderin uçları arası iki katıdır.");
        }

        private void SyncValuesBeforeRebuild(CenterTapTransformer ct)
        {
            if (_valueBoxes.Count >= 1 && TryParseFieldValue(_valueBoxes[0].Text, _unitScales[0], out double v))
                ct.Value = v;
            if (_valueBoxes.Count >= 2 && TryParseFieldValue(_valueBoxes[1].Text, _unitScales[1], out double f))
                ct.Frequency = f;
        }

        private void RebuildCenterTapFields(CenterTapTransformer ct)
        {
            if (_dynamicPanel == null) return;

            _dynamicPanel.Children.Clear();
            _valueBoxes.Clear();
            _setters.Clear();
            _unitScales.Clear();
            _anySignBoxes.Clear();

            string voltLabel = ct.ValueKind == AcValueKind.Rms
                ? "Her yarının gerilimi — etkin (V)"
                : "Her yarının gerilimi — tepe (V)";
            AddFieldTo(_dynamicPanel, voltLabel, ct.Value, v => ct.Value = v);
            AddFieldTo(_dynamicPanel, "Frekans (Hz)", ct.Frequency, f => ct.Frequency = f);

            if (_valueBoxes.Count > 0)
            {
                _valueBoxes[0].Focus();
                _valueBoxes[0].SelectAll();
            }
        }

        private void BuildThreePhaseSourceForm(ThreePhaseSource src)
        {
            Title = $"{src.Id} — Üç Fazlı Kaynak";
            AddNameField(src.Id, id => src.Id = id);

            AddModeSelector("Bağlantı:", "Yıldız (Y)", "Üçgen (Δ)", src.Connection == ThreePhaseConnection.Star, isStar =>
            {
                src.Connection = isStar ? ThreePhaseConnection.Star : ThreePhaseConnection.Delta;
            }, "3psConnGroup");

            AddModeSelector("Değer:", "Hat gerilimi", "Faz gerilimi", src.ValueBasis == ThreePhaseValueBasis.Line, isLine =>
            {
                src.ValueBasis = isLine ? ThreePhaseValueBasis.Line : ThreePhaseValueBasis.Phase;
            }, "3psBasisGroup");

            AddModeSelector("Değer türü:", "Etkin", "Tepe", src.ValueKind == AcValueKind.Rms, isEtkin =>
            {
                src.ValueKind = isEtkin ? AcValueKind.Rms : AcValueKind.Peak;
            }, "3psValueKindGroup");

            AddField("Değer (V)", src.Value, v => src.Value = v);
            AddField("Frekans (Hz)", src.Frequency, f => src.Frequency = f);
            AddField("Faz (°)", src.Phase, p => src.Phase = p, anySign: true);

            AddModeSelector("Sıra:", "RST", "RTS", src.Sequence == ThreePhaseSequence.Rst, isRst =>
            {
                src.Sequence = isRst ? ThreePhaseSequence.Rst : ThreePhaseSequence.Rts;
            }, "3psSeqGroup");
        }

        private void BuildThreePhaseLoadForm(ThreePhaseLoad load)
        {
            Title = $"{load.Id} — Üç Fazlı Yük";
            AddNameField(load.Id, id => load.Id = id);

            AddModeSelector("Bağlantı:", "Yıldız (Y)", "Üçgen (Δ)", load.Connection == ThreePhaseConnection.Star, isStar =>
            {
                load.Connection = isStar ? ThreePhaseConnection.Star : ThreePhaseConnection.Delta;
                RebuildThreePhaseLoadFields(load);
            }, "3plConnGroup");

            var chkBalanced = new CheckBox
            {
                Content = "Dengeli",
                IsChecked = load.Balanced,
                Margin = new Thickness(0, 8, 0, 8)
            };
            chkBalanced.SetResourceReference(TextBlock.FontFamilyProperty, "Font.UI");
            chkBalanced.Checked += (s, e) =>
            {
                load.Balanced = true;
                RebuildThreePhaseLoadFields(load);
            };
            chkBalanced.Unchecked += (s, e) =>
            {
                load.Balanced = false;
                RebuildThreePhaseLoadFields(load);
            };
            PropertiesPanel.Children.Add(chkBalanced);

            _dynamicPanel = new StackPanel();
            PropertiesPanel.Children.Add(_dynamicPanel);

            RebuildThreePhaseLoadFields(load);

            AddHintText("N ucu bağlı değilse üç iletkenli çalışır.");
        }

        private void RebuildThreePhaseLoadFields(ThreePhaseLoad load)
        {
            if (_dynamicPanel == null) return;

            _dynamicPanel.Children.Clear();
            _valueBoxes.Clear();
            _setters.Clear();
            _unitScales.Clear();
            _complexInputs.Clear();
            _complexInputBox = null;
            _complexSetter = null;

            if (load.Balanced)
            {
                AddComplexFieldTo(_dynamicPanel, "Empedans Z:", load.ZR.ToRectangularString("G10"), cv =>
                {
                    load.ZR = cv;
                    load.ZS = ComplexValue.FromRectangular(cv.Real, cv.Imaginary);
                    load.ZT = ComplexValue.FromRectangular(cv.Real, cv.Imaginary);
                });
            }
            else
            {
                var labels = ThreePhaseLoad.GetPhaseLabels(load.Connection);
                AddComplexFieldTo(_dynamicPanel, $"{labels[0]}:", load.ZR.ToRectangularString("G10"), cv => load.ZR = cv);
                AddComplexFieldTo(_dynamicPanel, $"{labels[1]}:", load.ZS.ToRectangularString("G10"), cv => load.ZS = cv);
                AddComplexFieldTo(_dynamicPanel, $"{labels[2]}:", load.ZT.ToRectangularString("G10"), cv => load.ZT = cv);
            }

            if (_complexInputBox != null)
            {
                _complexInputBox.Focus();
                _complexInputBox.SelectAll();
            }
        }

        private void BuildWattmeterForm(Wattmeter wm)
        {
            Title = $"{wm.Id} — Wattmetre";
            AddNameField(wm.Id, id => wm.Id = id);
            AddHintText("Akım bobinini hatta seri, gerilim bobinini ölçülecek iki noktaya bağlayın.");
        }

        // ═══════════════════════════════════════════════════════
        //  FORM BİLEŞENLERİ
        // ═══════════════════════════════════════════════════════

        /// <summary>Standart sayısal alan ekler (ana panele).</summary>
        /// <param name="unitScale">Alan birimi SI biriminin kaçta biriyse (µF için 1e6). Önekli
        /// girişler ("100µ", "47 mH") SI değeri olarak okunup alan birimine çevrilir.</param>
        private void AddField(string label, double currentValue, Action<double> setter, double unitScale = 1,
            bool anySign = false)
        {
            AddFieldTo(PropertiesPanel, label, currentValue, setter, unitScale, anySign);
        }

        /// <summary>Standart sayısal alan ekler (belirtilen panele).</summary>
        private void AddFieldTo(Panel panel, string label, double currentValue,
            Action<double> setter, double unitScale = 1, bool anySign = false)
        {
            var lbl = new TextBlock
            {
                Text = label,
                Style = TryFindResource("Text.Caption") as Style,
                Margin = new Thickness(0, 8, 0, 4)
            };

            var textBox = new TextBox
            {
                // G12: pencereyi açıp hiçbir şeyi değiştirmeden Uygula'ya basınca değer yuvarlanmasın
                Text = currentValue.ToString("G12", TurkishNumber.Culture),
                Margin = new Thickness(0, 0, 0, 8)
            };
            if (anySign)
                _anySignBoxes.Add(textBox);

            panel.Children.Add(lbl);
            panel.Children.Add(textBox);

            _valueBoxes.Add(textBox);
            _setters.Add(setter);
            _unitScales.Add(unitScale);
        }

        /// <summary>
        /// Karmaşık sayı giriş alanı ekler (ana panele).
        /// Tek metin kutusu + canlı önizleme.
        /// </summary>
        private void AddComplexField(string label, string currentText,
            Action<ComplexValue> setter)
        {
            AddComplexFieldTo(PropertiesPanel, label, currentText, setter);
        }

        /// <summary>Karmaşık sayı giriş alanı ekler (belirtilen panele).</summary>
        private void AddComplexFieldTo(Panel panel, string label, string currentText,
            Action<ComplexValue> setter)
        {
            var lbl = new TextBlock
            {
                Text = label,
                Style = TryFindResource("Text.Caption") as Style,
                Margin = new Thickness(0, 8, 0, 4)
            };

            var textBox = new TextBox
            {
                Text = currentText,
                Margin = new Thickness(0, 0, 0, 8)
            };

            // Önizleme alanı
            var previewBlock = new TextBlock
            {
                FontSize = 12,
                Margin = new Thickness(0, 2, 0, 8),
                TextWrapping = TextWrapping.Wrap
            };
            previewBlock.SetResourceReference(TextBlock.FontFamilyProperty, "Font.UI");
            _previewText = previewBlock;

            void UpdatePreview(string input)
            {
                if (ComplexValue.TryParse(input, out var cv))
                {
                    previewBlock.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Success");
                    string unit = _element switch
                    {
                        AcVoltageSource => "V",
                        AcCurrentSource => "A",
                        _ => "Ω",
                    };
                    previewBlock.Text =
                        $"Dikdörtgensel: {cv.ToRectangularString()} {unit}\n" +
                        $"Kutupsal: {cv.ToPolarString()} {unit}";
                }
                else
                {
                    previewBlock.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Error");
                    previewBlock.Text = "Geçersiz format — Örnek: 50+j30, 10∠30, 4+3i";
                }
            }

            // Yazarken canlı önizleme güncelle
            textBox.TextChanged += (s, e) => UpdatePreview(textBox.Text);

            panel.Children.Add(lbl);
            panel.Children.Add(textBox);
            panel.Children.Add(previewBlock);

            _complexInputs.Add((textBox, setter));
            _complexInputBox = textBox;
            _complexSetter = setter;

            // Başlangıç önizlemesi
            UpdatePreview(currentText);
        }

        /// <summary>Empedans için başlangıç önizlemesi.</summary>
        private void AddPreview(ComplexValue cv)
        {
            // Zaten AddComplexField içinde oluşturuluyor
            // Bu metot ek bir statik önizleme eklemek için kullanılabilir
        }

        /// <summary>Mod seçici RadioButton çifti ekler (ana panele).</summary>
        private void AddModeSelector(string label, string option1, string option2,
            bool isFirstSelected, Action<bool> onChanged, string groupName = "InputMode")
        {
            AddModeSelectorTo(PropertiesPanel, label, option1, option2, isFirstSelected, onChanged, groupName);
        }

        /// <summary>Mod seçici RadioButton çifti ekler (belirtilen panele).</summary>
        private void AddModeSelectorTo(Panel panel, string label, string option1, string option2,
            bool isFirstSelected, Action<bool> onChanged, string groupName = "InputMode")
        {
            var lbl = new TextBlock
            {
                Text = label,
                Style = TryFindResource("Text.Caption") as Style,
                Margin = new Thickness(0, 8, 0, 6)
            };

            var radioPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 0, 0, 8)
            };

            var radio1 = new RadioButton
            {
                Content = option1,
                IsChecked = isFirstSelected,
                GroupName = groupName,
                Margin = new Thickness(0, 0, 16, 0)
            };
            radio1.SetResourceReference(Control.ForegroundProperty, "Brush.Text.Primary");

            var radio2 = new RadioButton
            {
                Content = option2,
                IsChecked = !isFirstSelected,
                GroupName = groupName
            };
            radio2.SetResourceReference(Control.ForegroundProperty, "Brush.Text.Primary");

            radio1.Checked += (s, e) => onChanged(true);
            radio2.Checked += (s, e) => onChanged(false);

            radioPanel.Children.Add(radio1);
            radioPanel.Children.Add(radio2);

            panel.Children.Add(lbl);
            panel.Children.Add(radioPanel);
        }

        /// <summary>İpucu metni ekler (ana panele).</summary>
        private void AddHintText(string text)
        {
            AddHintTextTo(PropertiesPanel, text);
        }

        /// <summary>İpucu metni ekler (belirtilen panele).</summary>
        private void AddHintTextTo(Panel panel, string text)
        {
            var tb = new TextBlock
            {
                Text = text,
                Style = TryFindResource("Text.Caption") as Style,
                FontStyle = FontStyles.Italic,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 0)
            };
            panel.Children.Add(tb);
        }

        // ═══════════════════════════════════════════════════════
        //  DOĞRULAMA VE UYGULAMA
        // ═══════════════════════════════════════════════════════

        /// <summary>
        /// Alan değerini okur. Düz sayı ("2,2") alanın kendi birimindedir (ör. µF);
        /// önekli/birimli giriş ("100µ", "47 mH") SI değeri olarak okunup alan birimine çevrilir.
        /// </summary>
        internal static bool TryParseFieldValue(string text, double unitScale, out double val)
        {
            if (TurkishNumber.TryParse(text, out val))
                return true;
            if (!TurkishNumber.TryParseSpice(text, out double si))
                return false;
            val = si * unitScale;
            return true;
        }

        /// <summary>Giriş hatasını pencerenin içinde, Uygula düğmesinin üstünde gösterir.</summary>
        private void ShowInputError(string message)
        {
            TxtError.Text = message;
            ErrorBar.Visibility = Visibility.Visible;
        }

        private void BtnApply_Click(object sender, RoutedEventArgs e)
        {
            if (!TryApplyCore())
                return;
            DialogResult = true;
            Close();
        }

        /// <summary>Birim testlerde pencereyi göstermeden doğrulama ve uygulamayı çalıştırır.</summary>
        internal bool TryApplyForTest() => TryApplyCore();

        private bool TryApplyCore()
        {
            ErrorBar.Visibility = Visibility.Collapsed;
            // ── 0. Ad alanları (aynı ad iki elemanda olursa geri al ve dosya açma bozulur) ──
            foreach (var (nameBox, check) in _nameChecks)
            {
                string? nameError = check();
                if (nameError != null)
                {
                    ShowInputError(nameError);
                    nameBox.Focus();
                    nameBox.SelectAll();
                    return false;
                }
            }

            // ── 1. Standart sayısal alanları doğrula ──
            for (int i = 0; i < _valueBoxes.Count; i++)
            {
                string text = _valueBoxes[i].Text.Trim();

                if (!TryParseFieldValue(text, _unitScales[i], out double val))
                {
                    ShowInputError($"Geçersiz sayı: \"{text}\"\n\n" +
                        "Lütfen geçerli bir ondalıklı sayı girin.\n" +
                        "Örnek: 1000, 4,7, 0,01");

                    _valueBoxes[i].Focus();
                    _valueBoxes[i].SelectAll();
                    return false;
                }

                // Faz açısı ve kare dalga gerilimleri dışındaki değerler pozitif olmalı (DC kaynaklar hariç: eksi serbest, sıfır yasak)
                bool isAnySignField = _anySignBoxes.Contains(_valueBoxes[i]);

                if (_element is CurrentSource || _element is VoltageSource)
                {
                    if (Math.Abs(val) < 1e-15)
                    {
                        ShowInputError(_element is VoltageSource
                            ? "Gerilim değeri sıfır olamaz."
                            : "Akım değeri sıfır olamaz.");

                        _valueBoxes[i].Focus();
                        _valueBoxes[i].SelectAll();
                        return false;
                    }
                }
                else if (_element is DependentSource)
                {
                    // Kazanç: negatif serbest, yalnızca sıfır yasak
                    if (Math.Abs(val) < 1e-15)
                    {
                        ShowInputError("Kazanç sıfır olamaz.");

                        _valueBoxes[i].Focus();
                        _valueBoxes[i].SelectAll();
                        return false;
                    }
                }
                else if (val <= 0 && !isAnySignField)
                {
                    ShowInputError("Değer sıfırdan büyük olmalıdır.");

                    _valueBoxes[i].Focus();
                    _valueBoxes[i].SelectAll();
                    return false;
                }

                try
                {
                    _setters[i](val);
                }
                catch (InvalidOperationException ex)
                {
                    ShowInputError(ex.Message);

                    _valueBoxes[i].Focus();
                    _valueBoxes[i].SelectAll();
                    return false;
                }
            }

            if (_element is TransformerElement tfCheck && tfCheck.Mode == TransformerMode.Coupled && _transformerCoupledUseK)
            {
                if (tfCheck.K <= 0 || tfCheck.K > 1.0)
                {
                    ShowInputError("Kuplaj katsayısı k, 0 ile 1 arasında olmalıdır (0 < k ≤ 1).");
                    return false;
                }
            }

            // ── 2. Karmaşık sayı alanını doğrula ──
            if (_complexInputs.Count > 0)
            {
                var validated = new List<(Action<ComplexValue> Setter, ComplexValue Value)>();
                foreach (var (box, setter) in _complexInputs)
                {
                    string complexText = box.Text.Trim();
                    if (!ComplexValue.TryParse(complexText, out var cv))
                    {
                        ShowInputError($"Geçersiz karmaşık sayı: \"{complexText}\"\n\n" +
                            "Kabul edilen formatlar:\n" +
                            "  Dikdörtgensel: 50+j30, 50+30j, 4+3i, 4+i3\n" +
                            "  Kutupsal: 10∠30, 10<30°\n" +
                            "  Saf reel: 100\n" +
                            "  Saf sanal: j50, -j30");

                        box.Focus();
                        box.SelectAll();
                        return false;
                    }
                    if (cv.Magnitude < 1e-12)
                    {
                        ShowInputError("Değer sıfır olamaz.");
                        box.Focus();
                        box.SelectAll();
                        return false;
                    }
                    validated.Add((setter, cv));
                }

                foreach (var (setter, cv) in validated)
                {
                    setter(cv);
                }
            }
            else if (_complexInputBox != null && _complexSetter != null)
            {
                string complexText = _complexInputBox.Text.Trim();

                if (!ComplexValue.TryParse(complexText, out var cv))
                {
                    ShowInputError($"Geçersiz karmaşık sayı: \"{complexText}\"\n\n" +
                        "Kabul edilen formatlar:\n" +
                        "  Dikdörtgensel: 50+j30, 50+30j, 4+3i, 4+i3\n" +
                        "  Kutupsal: 10∠30, 10<30°\n" +
                        "  Saf reel: 100\n" +
                        "  Saf sanal: j50, -j30");

                    _complexInputBox.Focus();
                    _complexInputBox.SelectAll();
                    return false;
                }

                _complexSetter(cv);
            }

            // ── 3. Üç fazlı kaynak ek doğrulaması ──
            if (_element is ThreePhaseSource tpsCheck)
            {
                if (tpsCheck.Value <= 0)
                {
                    ShowInputError("Gerilim sıfırdan büyük olmalıdır.");
                    return false;
                }
                if (tpsCheck.Frequency <= 0)
                {
                    ShowInputError("Frekans sıfırdan büyük olmalıdır.");
                    return false;
                }
            }

            // ── 3b. Orta uçlu trafo ek doğrulaması ──
            if (_element is CenterTapTransformer ctCheck)
            {
                if (ctCheck.Value <= 0)
                {
                    ShowInputError("Gerilim sıfırdan büyük olmalıdır.");
                    return false;
                }
                if (ctCheck.Frequency <= 0)
                {
                    ShowInputError("Frekans sıfırdan büyük olmalıdır.");
                    return false;
                }
            }

            // ── 3. AC kaynak ek doğrulaması ──
            if (_element is AcVoltageSource acSrc)
            {
                if (acSrc.Waveform == AcWaveform.Square)
                {
                    if (acSrc.Frequency <= 0)
                    {
                        ShowInputError("Frekans sıfırdan büyük olmalıdır.");
                        return false;
                    }
                    if (Math.Abs(acSrc.SquareV1 - acSrc.SquareV2) < 1e-15)
                    {
                        ShowInputError("V₁ ve V₂ birbirinden farklı olmalıdır.");
                        return false;
                    }
                }
                else if (acSrc.Waveform == AcWaveform.Triangle)
                {
                    if (acSrc.Amplitude <= 0)
                    {
                        ShowInputError("Tepe değeri sıfırdan büyük olmalıdır.");
                        return false;
                    }
                    if (acSrc.Frequency <= 0)
                    {
                        ShowInputError("Frekans sıfırdan büyük olmalıdır.");
                        return false;
                    }
                }
                else
                {
                    if (acSrc.Amplitude <= 0)
                    {
                        ShowInputError("Genlik sıfırdan büyük olmalıdır.");
                        return false;
                    }
                    if (acSrc.InputMode == AcInputMode.Physical && acSrc.Frequency <= 0)
                    {
                        ShowInputError("Frekans sıfırdan büyük olmalıdır.");
                        return false;
                    }
                }
            }
            if (_element is AcCurrentSource acCurrentSrc)
            {
                if (acCurrentSrc.Amplitude <= 0)
                {
                    ShowInputError("Genlik sıfırdan büyük olmalıdır.");
                    return false;
                }
                if (acCurrentSrc.InputMode == AcInputMode.Physical && acCurrentSrc.Frequency <= 0)
                {
                    ShowInputError("Frekans sıfırdan büyük olmalıdır.");
                    return false;
                }
            }

            // ── 4. Metin alanını uygula (Probe hedef ID) ──
            if (_stringInputBox != null && _stringSetter != null)
            {
                _stringSetter(_stringInputBox.Text.Trim());
            }

            // ── 4b. Eleman-özel doğrulamalar (ör. Zener V_Z / I_ZM) ──
            foreach (var validate in _customValidations)
            {
                if (!validate())
                    return false;
            }

            // ── 5. Bağımlı kaynağın liste/işaret kutusu ──
            foreach (var commit in _commitActions)
                commit();

            return true;
        }

        private void BtnCancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
        // ═══════════════════════════════════════════════════════
        //  ÖLÇÜM PROBU FORMU
        // ═══════════════════════════════════════════════════════

        /// <summary>
        /// Ölçüm probu düzenleme formu:
        /// - Mod seçici: Gerilim (V) / Akım (I)
        /// - Gerilim modunda: bilgi mesajı (düğüm otomatik algılanır)
        /// - Akım modunda: hedef eleman ID'si giriş alanı
        /// </summary>
        private void BuildProbeForm(TestProbe probe)
        {
            Title = $"{probe.Id} — Ölçüm Probu Düzenle";

            AddModeSelector(
                "Ölçüm Tipi:",
                "Gerilim (V) — Düğüm gerilimi",
                "Akım (I) — Eleman akımı",
                probe.Type == ProbeType.Voltage,
                isVoltage =>
                {
                    probe.Type = isVoltage ? ProbeType.Voltage : ProbeType.Current;
                    // ID önekini güncelle (VP / IP)
                    string num = probe.Id.Replace("VP", "").Replace("IP", "");
                    probe.Id = (isVoltage ? "VP" : "IP") + num;
                    RebuildProbeFields(probe);
                });

            _dynamicPanel = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
            PropertiesPanel.Children.Add(_dynamicPanel);

            RebuildProbeFields(probe);
        }

        private void RebuildProbeFields(TestProbe probe)
        {
            if (_dynamicPanel == null) return;

            _dynamicPanel.Children.Clear();
            _valueBoxes.Clear();
            _setters.Clear();
            _unitScales.Clear();
            _stringInputBox = null;
            _stringSetter = null;

            if (probe.Type == ProbeType.Current)
            {
                AddStringFieldTo(_dynamicPanel,
                    "Hedef Eleman ID (ör: R1, L1, C1):",
                    probe.TargetElementId,
                    v => probe.TargetElementId = v);

                AddHintTextTo(_dynamicPanel,
                    "Akım probu, belirtilen elemandan geçen akımı ölçer.\n" +
                    "Canvas'taki elemanın ID'sini yazın.");
            }
            else
            {
                AddHintTextTo(_dynamicPanel,
                    "Gerilim probu, bağlı olduğu düğümün\n" +
                    "GND'ye göre gerilimini ölçer.\n" +
                    "Probu bir pine tel ile bağlayın.");
            }
        }

        // ═══════════════════════════════════════════════════════
        //  METİN (STRING) ALAN DESTEĞİ
        // ═══════════════════════════════════════════════════════

        private TextBox? _stringInputBox = null;
        private Action<string>? _stringSetter = null;

        /// <summary>Metin alanı ekler (belirtilen panele).</summary>
        private void AddStringFieldTo(Panel panel, string label, string currentValue,
            Action<string> setter)
        {
            var lbl = new TextBlock
            {
                Text = label,
                Style = TryFindResource("Text.Caption") as Style,
                Margin = new Thickness(0, 8, 0, 4)
            };

            var textBox = new TextBox
            {
                Text = currentValue ?? "",
                Margin = new Thickness(0, 0, 0, 8)
            };

            panel.Children.Add(lbl);
            panel.Children.Add(textBox);

            _stringInputBox = textBox;
            _stringSetter = setter;
        }
    }
}
