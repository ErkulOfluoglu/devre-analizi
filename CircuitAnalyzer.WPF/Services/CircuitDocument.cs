using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using CircuitAnalyzer.WPF.Models;

namespace CircuitAnalyzer.WPF.Services
{
    /// <summary>Devre dosyası okunamadı; mesaj öğrenciye gösterilir.</summary>
    public sealed class CircuitFileException : Exception
    {
        public CircuitFileException(string message, Exception? inner = null) : base(message, inner) { }
    }

    /// <summary>
    /// Devrenin dosya biçimi (.devre, JSON). Hem "Kaydet/Aç" hem de "Geri al /
    /// Yinele" aynı biçimi kullanır: her değişiklikte devrenin JSON hâli saklanır.
    ///
    /// Elemanlar türü, kimliği, konumu, dönüşü ve değerleriyle; teller iki ucun
    /// "eleman kimliği + pin sırası" ile kaydedilir. Bilinmeyen alanlar yok
    /// sayılır, böylece ileriki sürümlerin dosyaları da açılabilir.
    /// </summary>
    public sealed class CircuitDocument
    {
        public const string FileExtension = ".devre";
        public const string FileFilter = "Devre dosyası (*.devre)|*.devre";
        public const string FormatName = "devre-analizi";
        public const int CurrentVersion = 1;

        [JsonPropertyName("format")] public string Format { get; set; } = FormatName;
        [JsonPropertyName("version")] public int Version { get; set; } = CurrentVersion;
        [JsonPropertyName("elements")] public List<ElementData> Elements { get; set; } = new();
        [JsonPropertyName("wires")] public List<WireData> Wires { get; set; } = new();

        /// <summary>Analiz ayarları (yöntem, terminaller, frekans) — açınca geri yüklenir.</summary>
        [JsonPropertyName("analysis")] public AnalysisData? Analysis { get; set; }

        /// <summary>Rastgele üretilmiş sorunun kodu (varsa).</summary>
        [JsonPropertyName("problem_code")] public int? ProblemCode { get; set; }

        public sealed class ElementData
        {
            /// <summary>"R", "C", "L", "Z", "V", "VAC", "I", "IAC", "DEP", "GND", "PROBE", "J"</summary>
            [JsonPropertyName("type")] public string Type { get; set; } = "";
            [JsonPropertyName("id")] public string Id { get; set; } = "";
            [JsonPropertyName("x")] public double X { get; set; }
            [JsonPropertyName("y")] public double Y { get; set; }
            [JsonPropertyName("rotation")] public double Rotation { get; set; }
            [JsonPropertyName("value")] public double? Value { get; set; }
            [JsonPropertyName("amplitude")] public double? Amplitude { get; set; }
            [JsonPropertyName("frequency")] public double? Frequency { get; set; }
            [JsonPropertyName("phase")] public double? Phase { get; set; }
            [JsonPropertyName("input_mode")] public string? InputMode { get; set; }
            [JsonPropertyName("re")] public double? Re { get; set; }
            [JsonPropertyName("im")] public double? Im { get; set; }
            [JsonPropertyName("probe_type")] public string? ProbeType { get; set; }
            [JsonPropertyName("target")] public string? Target { get; set; }
            [JsonPropertyName("value_kind")] public string? ValueKind { get; set; }

            // ── AC kaynak dalga biçimi ("SINE" | "SQUARE" | "TRIANGLE"); eski dosyalarda yok → sinüs ──
            [JsonPropertyName("waveform")] public string? Waveform { get; set; }
            [JsonPropertyName("v1")] public double? V1 { get; set; }
            [JsonPropertyName("v2")] public double? V2 { get; set; }
            [JsonPropertyName("vp")] public double? Vp { get; set; }

            // ── Bağımlı kaynak ("DEP"): türü, kazancı, kontrol elemanı. Eski dosyalarda yoktur (varsayılanlar geçerli). ──
            [JsonPropertyName("kind")] public string? Kind { get; set; }
            [JsonPropertyName("gain")] public double? Gain { get; set; }
            [JsonPropertyName("control")] public string? Control { get; set; }
            [JsonPropertyName("control_reversed")] public bool? ControlReversed { get; set; }

            // ── Transformatör ("T"): mod, oran, sarımlar, L1, L2, k, kuplaj girişi ──
            [JsonPropertyName("mode")] public string? Mode { get; set; }
            [JsonPropertyName("ratio")] public double? Ratio { get; set; }
            [JsonPropertyName("n1")] public double? N1 { get; set; }
            [JsonPropertyName("n2")] public double? N2 { get; set; }
            [JsonPropertyName("l1")] public double? L1 { get; set; }
            [JsonPropertyName("l2")] public double? L2 { get; set; }
            [JsonPropertyName("k")] public double? K { get; set; }
            [JsonPropertyName("coupling_input")] public string? CouplingInput { get; set; }

            // ── Üç faz ("3PS", "3PL") ve Wattmetre ("W") ──
            [JsonPropertyName("connection")] public string? Connection { get; set; }
            [JsonPropertyName("value_basis")] public string? ValueBasis { get; set; }
            [JsonPropertyName("sequence")] public string? Sequence { get; set; }
            [JsonPropertyName("balanced")] public bool? Balanced { get; set; }
            [JsonPropertyName("z")] public List<double[]>? Z { get; set; }

            // ── Diyot ("DIODE"): model ("IDEAL", "SI", "GE", "ZENER", "LED", "IRLED", "SCHOTTKY", "CUSTOM", "PHOTO", "TUNNEL") ──
            [JsonPropertyName("model")]
            [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
            public string? Model { get; set; }
            [JsonPropertyName("vz")]
            [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
            public double? Vz { get; set; }
            [JsonPropertyName("izm")]
            [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
            public double? Izm { get; set; }
            [JsonPropertyName("vf")]
            [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
            public double? Vf { get; set; }
            [JsonPropertyName("ifm")]
            [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
            public double? Ifm { get; set; }
            [JsonPropertyName("color")]
            [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
            public string? Color { get; set; }
            [JsonPropertyName("light")]
            [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
            public bool? Light { get; set; }
            [JsonPropertyName("ip")]
            [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
            public double? Ip { get; set; }
            [JsonPropertyName("iv")]
            [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
            public double? Iv { get; set; }
            [JsonPropertyName("vv")]
            [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
            public double? Vv { get; set; }
        }

        public sealed class WireData
        {
            [JsonPropertyName("from")] public string From { get; set; } = "";
            [JsonPropertyName("from_pin")] public int FromPin { get; set; }
            [JsonPropertyName("to")] public string To { get; set; } = "";
            [JsonPropertyName("to_pin")] public int ToPin { get; set; }
            [JsonPropertyName("points")]
            [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
            public List<double[]>? Points { get; set; }
            [JsonPropertyName("vertical_first")]
            [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
            public bool VerticalFirst { get; set; }
        }

        public sealed class AnalysisData
        {
            [JsonPropertyName("type")] public string? Type { get; set; }
            [JsonPropertyName("terminal_positive")] public string? TerminalPositive { get; set; }
            [JsonPropertyName("terminal_negative")] public string? TerminalNegative { get; set; }
            [JsonPropertyName("frequency")] public string? Frequency { get; set; }
            [JsonPropertyName("value_display")] public string? ValueDisplay { get; set; }
            [JsonPropertyName("power_factor_target")] public string? PowerFactorTarget { get; set; }
            [JsonPropertyName("reciprocity_target")] public string? ReciprocityTarget { get; set; }
            [JsonPropertyName("zener_range_target")] public string? ZenerRangeTarget { get; set; }
            [JsonPropertyName("zener_range_given_min")] public string? ZenerRangeGivenMin { get; set; }
            [JsonPropertyName("zener_range_given_max")] public string? ZenerRangeGivenMax { get; set; }
            [JsonPropertyName("waveform_output")] public string? WaveformOutput { get; set; }
        }

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        };

        // ═══════════════════════════════════════════════════════
        //  DEVRE → BELGE
        // ═══════════════════════════════════════════════════════

        public static CircuitDocument FromCircuit(IEnumerable<CircuitElement> elements, IEnumerable<Wire> wires)
        {
            var doc = new CircuitDocument();
            var list = elements.ToList();
            foreach (var e in list)
                doc.Elements.Add(ToData(e));

            foreach (var w in wires)
            {
                var a = w.StartPin.Owner;
                var b = w.EndPin.Owner;
                if (a == null || b == null)
                    continue;
                doc.Wires.Add(new WireData
                {
                    From = a.Id, FromPin = a.Pins.IndexOf(w.StartPin),
                    To = b.Id, ToPin = b.Pins.IndexOf(w.EndPin),
                    Points = w.Waypoints is { Count: > 0 }
                        ? w.Waypoints.Select(p => new[] { p.X, p.Y }).ToList()
                        : null,
                    VerticalFirst = w.LastLegVerticalFirst,
                });
            }
            return doc;
        }

        private static ElementData ToData(CircuitElement e)
        {
            var d = new ElementData { Id = e.Id, X = e.Position.X, Y = e.Position.Y, Rotation = e.Rotation };
            switch (e)
            {
                case DependentSource dep:
                    d.Type = "DEP"; d.Kind = dep.Kind.ToString(); d.Gain = dep.Gain;
                    d.Control = string.IsNullOrEmpty(dep.ControlElementId) ? null : dep.ControlElementId;
                    d.ControlReversed = dep.ControlReversed;
                    break;
                case AcVoltageSource ac:
                    d.Type = "VAC"; d.Amplitude = ac.Amplitude; d.Frequency = ac.Frequency; d.Phase = ac.Phase;
                    d.InputMode = ac.InputMode.ToString();
                    d.ValueKind = ac.ValueKind == AcValueKind.Rms ? "rms" : "peak";
                    if (ac.Waveform == AcWaveform.Square)
                    {
                        d.Waveform = "SQUARE";
                        d.V1 = ac.SquareV1;
                        d.V2 = ac.SquareV2;
                    }
                    else if (ac.Waveform == AcWaveform.Triangle)
                    {
                        d.Waveform = "TRIANGLE";
                        d.Vp = ac.Amplitude;
                    }
                    break;
                case AcCurrentSource aci:
                    d.Type = "IAC"; d.Amplitude = aci.Amplitude; d.Frequency = aci.Frequency; d.Phase = aci.Phase;
                    d.InputMode = aci.InputMode.ToString();
                    d.ValueKind = aci.ValueKind == AcValueKind.Rms ? "rms" : "peak";
                    break;
                case ImpedanceElement z:
                    d.Type = "Z"; d.Re = z.Impedance.Real; d.Im = z.Impedance.Imaginary; d.InputMode = z.InputMode.ToString();
                    break;
                case TestProbe p:
                    d.Type = "PROBE"; d.ProbeType = p.Type.ToString();
                    d.Target = string.IsNullOrEmpty(p.TargetElementId) ? null : p.TargetElementId;
                    break;
                case GroundElement:
                    d.Type = "GND";
                    break;
                case JunctionElement:
                    d.Type = "J";
                    d.Rotation = 0;
                    break;
                case Resistor: d.Type = "R"; d.Value = e.Value; break;
                case Capacitor: d.Type = "C"; d.Value = e.Value; break;
                case Inductor: d.Type = "L"; d.Value = e.Value; break;
                case VoltageSource: d.Type = "V"; d.Value = e.Value; break;
                case CurrentSource: d.Type = "I"; d.Value = e.Value; break;
                case SwitchElement sw:
                    d.Type = "SWITCH";
                    d.Kind = sw.Mode == SwitchMode.NormallyClosed ? "NC" : "NO";
                    break;
                case SpdtSwitch:
                    d.Type = "SPDT";
                    break;
                case TransformerElement t:
                    d.Type = "T";
                    d.Mode = t.Mode == TransformerMode.Ideal ? "ideal" : "coupled";
                    d.Ratio = t.Ratio;
                    d.N1 = t.N1;
                    d.N2 = t.N2;
                    d.L1 = t.L1;
                    d.L2 = t.L2;
                    d.K = t.K;
                    d.CouplingInput = t.CouplingInput == CouplingInput.M ? "M" : "K";
                    break;
                case CenterTapTransformer ct:
                    d.Type = "CENTERTAP";
                    d.Value = ct.Value;
                    d.Frequency = ct.Frequency;
                    d.ValueKind = ct.ValueKind == AcValueKind.Rms ? "rms" : "peak";
                    break;
                case ThreePhaseSource tps:
                    d.Type = "3PS";
                    d.Connection = tps.Connection == ThreePhaseConnection.Star ? "Y" : "D";
                    d.ValueBasis = tps.ValueBasis == ThreePhaseValueBasis.Line ? "line" : "phase";
                    d.Value = tps.Value;
                    d.Frequency = tps.Frequency;
                    d.Phase = tps.Phase;
                    d.Sequence = tps.Sequence == ThreePhaseSequence.Rst ? "RST" : "RTS";
                    d.ValueKind = tps.ValueKind == AcValueKind.Rms ? "rms" : "peak";
                    break;
                case ThreePhaseLoad tpl:
                    d.Type = "3PL";
                    d.Connection = tpl.Connection == ThreePhaseConnection.Star ? "Y" : "D";
                    d.Balanced = tpl.Balanced;
                    d.Z = new List<double[]>
                    {
                        new[] { tpl.ZR.Real, tpl.ZR.Imaginary },
                        new[] { tpl.ZS.Real, tpl.ZS.Imaginary },
                        new[] { tpl.ZT.Real, tpl.ZT.Imaginary }
                    };
                    break;
                case Wattmeter:
                    d.Type = "W";
                    break;
                case Diode diode:
                    d.Type = "DIODE";
                    d.Model = diode.NetlistModel;
                    switch (diode.Model)
                    {
                        case DiodeModel.Zener:
                            d.Vz = diode.ZenerVoltage;
                            d.Izm = diode.ZenerMaxCurrent;
                            break;
                        case DiodeModel.Led:
                        {
                            var preset = Diode.LedPreset(diode.LedColor);
                            d.Color = preset.NetlistCode;
                            d.Vf = diode.ForwardVoltage;
                            d.Ifm = diode.ForwardMaxCurrent ?? preset.MaxCurrent;
                            break;
                        }
                        case DiodeModel.IrLed:
                        case DiodeModel.Custom:
                            d.Vf = diode.ForwardVoltage;
                            d.Ifm = diode.ForwardMaxCurrent;
                            break;
                        case DiodeModel.Schottky:
                            d.Vf = diode.ForwardVoltage;
                            break;
                        case DiodeModel.Photo:
                            d.Light = diode.PhotoLit;
                            break;
                        case DiodeModel.Tunnel:
                            d.Ip = diode.PeakCurrent;
                            d.Vp = diode.PeakVoltage;
                            d.Iv = diode.ValleyCurrent;
                            d.Vv = diode.ValleyVoltage;
                            d.Vf = diode.TunnelForwardVoltage;
                            break;
                    }
                    break;
                case Varicap vc:
                    d.Type = "VARICAP";
                    d.Value = vc.Capacitance;
                    break;
                default:
                    throw new NotSupportedException($"Kaydedilemeyen eleman türü: {e.GetType().Name}");
            }
            return d;
        }

        // ═══════════════════════════════════════════════════════
        //  BELGE → DEVRE
        // ═══════════════════════════════════════════════════════

        /// <summary>
        /// Elemanları ve telleri yeniden kurar (görseller oluşturulmaz; MainWindow
        /// LoadExample ile tuvale ekler). Bozuk içerikte CircuitFileException.
        /// </summary>
        public ExampleCircuit ToCircuit(string name)
        {
            var circuit = new ExampleCircuit
            {
                Name = name,
                Description = "",
                SuggestedAnalysisType = Analysis?.Type is { Length: > 0 } t ? t : AnalysisTypes.Nodal,
                SuggestedTerminal = Analysis?.TerminalPositive,
                ProblemCode = ProblemCode,
            };

            var byId = new Dictionary<string, CircuitElement>(StringComparer.OrdinalIgnoreCase);
            foreach (var d in Elements)
            {
                if (string.IsNullOrWhiteSpace(d.Id))
                    throw new CircuitFileException("Dosyada kimliği olmayan bir eleman var.");
                if (byId.ContainsKey(d.Id))
                    throw new CircuitFileException($"Dosyada aynı kimlik iki kez geçiyor: {d.Id}");
                if (!double.IsFinite(d.X) || !double.IsFinite(d.Y) || !double.IsFinite(d.Rotation))
                    throw new CircuitFileException($"{d.Id}: konum değeri geçersiz.");
                var e = FromData(d);
                e.Id = d.Id;
                e.Position = new Point(d.X, d.Y);
                e.Rotation = e is JunctionElement ? 0 : NormalizeRotation(d.Rotation);
                circuit.Elements.Add(e);
                byId[d.Id] = e;
            }

            foreach (var w in Wires)
            {
                var wire = new Wire(PinOf(byId, w.From, w.FromPin), PinOf(byId, w.To, w.ToPin))
                {
                    LastLegVerticalFirst = w.VerticalFirst,
                };
                if (w.Points != null)
                {
                    foreach (var pt in w.Points)
                    {
                        if (pt != null && pt.Length >= 2 && double.IsFinite(pt[0]) && double.IsFinite(pt[1]))
                        {
                            wire.Waypoints.Add(new Point(pt[0], pt[1]));
                        }
                    }
                }
                circuit.Wires.Add(wire);
            }

            foreach (var j in circuit.Elements.OfType<JunctionElement>())
            {
                var pin = j.Pins[0];
                j.AttachedWireCount = circuit.Wires.Count(w => w.StartPin == pin || w.EndPin == pin);
            }

            return circuit;
        }

        private static Pin PinOf(Dictionary<string, CircuitElement> byId, string id, int index)
        {
            if (!byId.TryGetValue(id ?? "", out var e))
                throw new CircuitFileException($"Tel, dosyada olmayan bir elemana bağlı: {id}");
            if (index < 0 || index >= e.Pins.Count)
                throw new CircuitFileException($"{id} elemanının {index + 1}. ucu yok.");
            return e.Pins[index];
        }

        private static double NormalizeRotation(double r)
        {
            double n = ((r % 360) + 360) % 360;
            return Math.Round(n / 90) * 90 % 360;
        }

        private static CircuitElement FromData(ElementData d)
        {
            double V(double? x, string what) => x is { } v && double.IsFinite(v)
                ? v
                : throw new CircuitFileException($"{d.Id}: {what} değeri eksik ya da geçersiz.");

            switch ((d.Type ?? "").ToUpperInvariant())
            {
                case "R": return new Resistor { Value = V(d.Value, "direnç") };
                case "C": return new Capacitor { Value = V(d.Value, "kapasite") };
                case "L": return new Inductor { Value = V(d.Value, "endüktans") };
                case "V": return new VoltageSource { Value = V(d.Value, "gerilim") };
                case "I": return new CurrentSource { Value = V(d.Value, "akım") };
                case "DEP":
                    {
                        var kind = ParseEnum(d.Kind, DependentSourceKind.Vcvs);
                        if (!Enum.IsDefined(kind))
                            kind = DependentSourceKind.Vcvs;
                        return new DependentSource(kind)
                        {
                            // Eksik kayıtta varsayılanlar: kazanç 1, kontrol seçilmemiş, yön düz
                            Gain = d.Gain is { } g && double.IsFinite(g) ? g : 1,
                            ControlElementId = d.Control ?? string.Empty,
                            ControlReversed = d.ControlReversed ?? false,
                        };
                    }
                case "GND": return new GroundElement();
                case "J": return new JunctionElement();
                case "VAC":
                    {
                        var waveform = (d.Waveform ?? "").Trim().ToUpperInvariant() switch
                        {
                            "SQUARE" => AcWaveform.Square,
                            "TRIANGLE" => AcWaveform.Triangle,
                            _ => AcWaveform.Sine,
                        };
                        double v1 = d.V1 ?? 10.0;
                        double v2 = d.V2 ?? -10.0;
                        double amp = waveform switch
                        {
                            AcWaveform.Square => d.Amplitude ?? Math.Max(Math.Abs(v1), Math.Abs(v2)),
                            AcWaveform.Triangle => d.Vp ?? d.Amplitude ?? 10.0,
                            _ => V(d.Amplitude, "genlik"),
                        };
                        return new AcVoltageSource
                        {
                            Waveform = waveform,
                            Amplitude = amp,
                            SquareV1 = v1,
                            SquareV2 = v2,
                            Frequency = V(d.Frequency, "frekans"),
                            Phase = d.Phase ?? 0,
                            InputMode = ParseEnum(d.InputMode, AcInputMode.Physical),
                            ValueKind = string.Equals(d.ValueKind, "rms", StringComparison.OrdinalIgnoreCase)
                                ? AcValueKind.Rms
                                : AcValueKind.Peak,
                        };
                    }
                case "IAC":
                    return new AcCurrentSource
                    {
                        Amplitude = V(d.Amplitude, "genlik"), Frequency = V(d.Frequency, "frekans"),
                        Phase = d.Phase ?? 0, InputMode = ParseEnum(d.InputMode, AcInputMode.Physical),
                        ValueKind = string.Equals(d.ValueKind, "rms", StringComparison.OrdinalIgnoreCase)
                            ? AcValueKind.Rms
                            : AcValueKind.Peak,
                    };
                case "Z":
                    return new ImpedanceElement
                    {
                        Impedance = ComplexValue.FromRectangular(V(d.Re, "empedans (gerçel)"), V(d.Im, "empedans (sanal)")),
                        InputMode = ParseEnum(d.InputMode, ImpedanceInputMode.Rectangular),
                    };
                case "PROBE":
                    return new TestProbe
                    {
                        Type = ParseEnum(d.ProbeType, Models.ProbeType.Voltage),
                        TargetElementId = d.Target ?? string.Empty,
                    };
                case "SWITCH":
                case "S":
                    {
                        bool isNc = string.Equals(d.Kind, "NC", StringComparison.OrdinalIgnoreCase) ||
                                    (d.Kind ?? "").Contains("Closed", StringComparison.OrdinalIgnoreCase);
                        return new SwitchElement(isNc ? SwitchMode.NormallyClosed : SwitchMode.NormallyOpen);
                    }
                case "SPDT":
                    return new SpdtSwitch();
                case "T":
                    {
                        var mode = string.Equals(d.Mode, "coupled", StringComparison.OrdinalIgnoreCase)
                            ? TransformerMode.Coupled
                            : TransformerMode.Ideal;
                        var couplingInput = string.Equals(d.CouplingInput, "M", StringComparison.OrdinalIgnoreCase)
                            ? CouplingInput.M
                            : CouplingInput.K;
                        return new TransformerElement
                        {
                            Mode = mode,
                            Ratio = d.Ratio is { } r && r > 0 ? r : 1.0,
                            N1 = d.N1,
                            N2 = d.N2,
                            L1 = d.L1 is { } l1 && l1 > 0 ? l1 : 0.1,
                            L2 = d.L2 is { } l2 && l2 > 0 ? l2 : 0.1,
                            K = d.K is { } k && k > 0 && k <= 1.0 ? k : 1.0,
                            CouplingInput = couplingInput,
                        };
                    }
                case "CENTERTAP":
                    {
                        var vk = string.Equals(d.ValueKind, "peak", StringComparison.OrdinalIgnoreCase)
                            ? AcValueKind.Peak
                            : AcValueKind.Rms;
                        return new CenterTapTransformer
                        {
                            Value = d.Value is { } v && double.IsFinite(v) && v > 0 ? v : 12.0,
                            Frequency = d.Frequency is { } f && double.IsFinite(f) && f > 0 ? f : 50.0,
                            ValueKind = vk,
                        };
                    }
                case "3PS":
                    {
                        var conn = string.Equals(d.Connection, "D", StringComparison.OrdinalIgnoreCase) ||
                                   string.Equals(d.Connection, "delta", StringComparison.OrdinalIgnoreCase)
                            ? ThreePhaseConnection.Delta
                            : ThreePhaseConnection.Star;
                        var basis = string.Equals(d.ValueBasis, "phase", StringComparison.OrdinalIgnoreCase)
                            ? ThreePhaseValueBasis.Phase
                            : ThreePhaseValueBasis.Line;
                        var seq = string.Equals(d.Sequence, "RTS", StringComparison.OrdinalIgnoreCase)
                            ? ThreePhaseSequence.Rts
                            : ThreePhaseSequence.Rst;
                        var vk = string.Equals(d.ValueKind, "peak", StringComparison.OrdinalIgnoreCase)
                            ? AcValueKind.Peak
                            : AcValueKind.Rms;

                        return new ThreePhaseSource
                        {
                            Connection = conn,
                            ValueBasis = basis,
                            Value = d.Value is { } v && v > 0 ? v : 380.0,
                            Frequency = d.Frequency is { } f && f > 0 ? f : 50.0,
                            Phase = d.Phase ?? 0.0,
                            Sequence = seq,
                            ValueKind = vk
                        };
                    }
                case "3PL":
                    {
                        var conn = string.Equals(d.Connection, "D", StringComparison.OrdinalIgnoreCase) ||
                                   string.Equals(d.Connection, "delta", StringComparison.OrdinalIgnoreCase)
                            ? ThreePhaseConnection.Delta
                            : ThreePhaseConnection.Star;
                        bool balanced = d.Balanced ?? true;

                        ComplexValue zR, zS, zT;
                        if (d.Z != null && d.Z.Count >= 3)
                        {
                            zR = ComplexValue.FromRectangular(d.Z[0].Length > 0 ? d.Z[0][0] : 10, d.Z[0].Length > 1 ? d.Z[0][1] : 5);
                            zS = ComplexValue.FromRectangular(d.Z[1].Length > 0 ? d.Z[1][0] : 10, d.Z[1].Length > 1 ? d.Z[1][1] : 5);
                            zT = ComplexValue.FromRectangular(d.Z[2].Length > 0 ? d.Z[2][0] : 10, d.Z[2].Length > 1 ? d.Z[2][1] : 5);
                        }
                        else if (d.Z != null && d.Z.Count >= 1)
                        {
                            var z0 = ComplexValue.FromRectangular(d.Z[0].Length > 0 ? d.Z[0][0] : 10, d.Z[0].Length > 1 ? d.Z[0][1] : 5);
                            zR = z0;
                            zS = ComplexValue.FromRectangular(z0.Real, z0.Imaginary);
                            zT = ComplexValue.FromRectangular(z0.Real, z0.Imaginary);
                        }
                        else
                        {
                            zR = ComplexValue.FromRectangular(10, 5);
                            zS = ComplexValue.FromRectangular(10, 5);
                            zT = ComplexValue.FromRectangular(10, 5);
                        }

                        return new ThreePhaseLoad
                        {
                            Connection = conn,
                            Balanced = balanced,
                            ZR = zR,
                            ZS = zS,
                            ZT = zT
                        };
                    }
                case "W":
                    return new Wattmeter();
                case "DIODE":
                case "D":
                    {
                        var model = (d.Model ?? "").Trim().ToUpperInvariant() switch
                        {
                            "IDEAL"    => DiodeModel.Ideal,
                            "GE"       => DiodeModel.Ge,
                            "ZENER"    => DiodeModel.Zener,
                            "LED"      => DiodeModel.Led,
                            "IRLED"    => DiodeModel.IrLed,
                            "SCHOTTKY" => DiodeModel.Schottky,
                            "CUSTOM"   => DiodeModel.Custom,
                            "PHOTO"    => DiodeModel.Photo,
                            "TUNNEL"   => DiodeModel.Tunnel,
                            _          => DiodeModel.Si,
                        };
                        var diode = new Diode(model);
                        switch (model)
                        {
                            case DiodeModel.Zener:
                                if (d.Vz is { } vz && double.IsFinite(vz) && vz > 0)
                                    diode.ZenerVoltage = vz;
                                if (d.Izm is { } izm && double.IsFinite(izm) && izm > 0)
                                    diode.ZenerMaxCurrent = izm;
                                break;
                            case DiodeModel.Led:
                                if (Diode.TryParseLedColor(d.Color, out var color))
                                {
                                    diode.LedColor = color;
                                    var preset = Diode.LedPreset(color);
                                    diode.ForwardVoltage = preset.ForwardVoltage;
                                    diode.ForwardMaxCurrent = preset.MaxCurrent;
                                }
                                if (d.Vf is { } ledVf && double.IsFinite(ledVf) && ledVf > 0)
                                    diode.ForwardVoltage = ledVf;
                                if (d.Ifm is { } ledIfm && double.IsFinite(ledIfm) && ledIfm > 0)
                                    diode.ForwardMaxCurrent = ledIfm;
                                break;
                            case DiodeModel.IrLed:
                            case DiodeModel.Custom:
                                if (d.Vf is { } vf && double.IsFinite(vf) && vf > 0)
                                    diode.ForwardVoltage = vf;
                                if (d.Ifm is { } ifm && double.IsFinite(ifm) && ifm > 0)
                                    diode.ForwardMaxCurrent = ifm;
                                break;
                            case DiodeModel.Schottky:
                                if (d.Vf is { } sVf && double.IsFinite(sVf) && sVf > 0)
                                    diode.ForwardVoltage = sVf;
                                break;
                            case DiodeModel.Photo:
                                if (d.Light is { } lit)
                                    diode.PhotoLit = lit;
                                break;
                            case DiodeModel.Tunnel:
                                if (d.Ip is { } ip && double.IsFinite(ip) && ip > 0)
                                    diode.PeakCurrent = ip;
                                if (d.Vp is { } vp && double.IsFinite(vp) && vp > 0)
                                    diode.PeakVoltage = vp;
                                if (d.Iv is { } iv && double.IsFinite(iv) && iv > 0)
                                    diode.ValleyCurrent = iv;
                                if (d.Vv is { } vv && double.IsFinite(vv) && vv > 0)
                                    diode.ValleyVoltage = vv;
                                if (d.Vf is { } tVf && double.IsFinite(tVf) && tVf > 0)
                                    diode.TunnelForwardVoltage = tVf;
                                break;
                        }
                        return diode;
                    }
                case "VARICAP":
                    return new Varicap { Capacitance = V(d.Value, "kapasite") };
                default:
                    throw new CircuitFileException($"Tanınmayan eleman türü: “{d.Type}”. Dosya daha yeni bir sürümle kaydedilmiş olabilir.");
            }
        }

        private static T ParseEnum<T>(string? s, T fallback) where T : struct, Enum
            => Enum.TryParse(s, ignoreCase: true, out T v) ? v : fallback;

        // ═══════════════════════════════════════════════════════
        //  JSON / DOSYA
        // ═══════════════════════════════════════════════════════

        public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

        public static CircuitDocument FromJson(string json)
        {
            CircuitDocument? doc;
            try
            {
                doc = JsonSerializer.Deserialize<CircuitDocument>(json);
            }
            catch (JsonException ex)
            {
                throw new CircuitFileException("Dosya okunamadı: bir devre dosyası değil ya da bozulmuş.", ex);
            }
            if (doc == null || !string.Equals(doc.Format, FormatName, StringComparison.Ordinal))
                throw new CircuitFileException("Bu dosya bir Devre Analizi dosyası değil.");
            if (doc.Version > CurrentVersion)
                throw new CircuitFileException(
                    "Bu dosya programın daha yeni bir sürümüyle kaydedilmiş. Programı güncelleyip yeniden deneyin.");
            doc.Elements ??= new();
            doc.Wires ??= new();
            return doc;
        }

        /// <summary>Dosyaya yazar: önce geçici dosyaya, sonra yerine taşır (yarım dosya kalmasın).</summary>
        public void Save(string path)
        {
            string tmp = path + ".tmp";
            try
            {
                File.WriteAllText(tmp, ToJson());
                File.Move(tmp, path, overwrite: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                try { File.Delete(tmp); } catch (Exception) { /* yoksa sorun değil */ }
                throw new CircuitFileException($"Dosya kaydedilemedi: {ex.Message}", ex);
            }
        }

        public static CircuitDocument Load(string path)
        {
            try
            {
                return FromJson(File.ReadAllText(path));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                throw new CircuitFileException($"Dosya açılamadı: {ex.Message}", ex);
            }
        }

        /// <summary>Geri al için devrenin hafif özeti: aynı içerik → aynı metin.</summary>
        public static string Snapshot(IEnumerable<CircuitElement> elements, IEnumerable<Wire> wires)
            => JsonSerializer.Serialize(FromCircuit(elements, wires));

        public static string FormatDouble(double v) => v.ToString("R", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Geri al / Yinele geçmişi: devrenin JSON anlık görüntüleri.
    /// Her "tamamlanmış" değişiklikten SONRA Record çağrılır (sürükleme bitince,
    /// eleman eklenince/silinince, değer değişince…). İlk Record başlangıç
    /// durumudur. En fazla Capacity adım saklanır.
    /// </summary>
    public sealed class UndoHistory
    {
        private readonly List<string> _states = new();
        private int _index = -1;

        public int Capacity { get; }

        public UndoHistory(int capacity = 100)
        {
            Capacity = Math.Max(2, capacity);
        }

        public bool CanUndo => _index > 0;
        public bool CanRedo => _index >= 0 && _index < _states.Count - 1;

        /// <summary>Şu anki durum (yoksa null).</summary>
        public string? Current => _index >= 0 ? _states[_index] : null;

        public event EventHandler? Changed;

        /// <summary>Yeni durumu kaydeder; öncekiyle aynıysa yok sayar. İleri geçmiş silinir.</summary>
        public void Record(string state)
        {
            if (_index >= 0 && _states[_index] == state)
                return;
            if (_index < _states.Count - 1)
                _states.RemoveRange(_index + 1, _states.Count - _index - 1);
            _states.Add(state);
            if (_states.Count > Capacity)
                _states.RemoveAt(0);
            _index = _states.Count - 1;
            Changed?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>Bir önceki durum (geri yüklenecek JSON); yoksa null.</summary>
        public string? Undo()
        {
            if (!CanUndo)
                return null;
            _index--;
            Changed?.Invoke(this, EventArgs.Empty);
            return _states[_index];
        }

        public string? Redo()
        {
            if (!CanRedo)
                return null;
            _index++;
            Changed?.Invoke(this, EventArgs.Empty);
            return _states[_index];
        }

        /// <summary>Yeni devre / dosya açıldı: geçmişi bu durumla yeniden başlatır.</summary>
        public void Reset(string state)
        {
            _states.Clear();
            _states.Add(state);
            _index = 0;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }
}
