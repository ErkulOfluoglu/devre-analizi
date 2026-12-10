using System;
using System.Collections.Generic;
using System.Windows;
using CircuitAnalyzer.WPF.Models;

namespace CircuitAnalyzer.WPF.Services
{
    /// <summary>Hazır örnek devre: elemanlar (konum/dönüş ayarlı) + teller.</summary>
    public sealed class ExampleCircuit
    {
        public string Name { get; init; } = "";
        public string Description { get; init; } = "";
        public List<CircuitElement> Elements { get; } = new();
        public List<Wire> Wires { get; } = new();

        /// <summary>Önerilen analiz (ör: Thevenin örneği için port).</summary>
        public string SuggestedAnalysisType { get; init; } = AnalysisTypes.Nodal;
        public string? SuggestedTerminal { get; init; }
        public string? SuggestedWaveformOutput { get; init; }

        /// <summary>Rastgele üretilmiş sorunun kodu (hazır örneklerde null).</summary>
        public int? ProblemCode { get; init; }

        internal T Add<T>(T element, string id, double x, double y, double rotation = 0)
            where T : CircuitElement
        {
            element.Id = id;
            element.Position = new Point(x, y);
            element.Rotation = rotation;
            Elements.Add(element);
            return element;
        }

        /// <summary>
        /// Tel: önce yatay, sonra dikey çizilir (Wire.CreateOrUpdateVisual).
        /// Köşenin üstte kalması için başlangıç pini üstteki pindir.
        /// </summary>
        internal void Connect(Pin from, Pin to) => Wires.Add(new Wire(from, to));
    }

    /// <summary>
    /// Öğrenciler için hazır örnek devreler — ders kitaplarındaki klasik sorular.
    ///
    /// Yerleşim (grid = 20 px): 80×40'lık elemanlar 90° döndürülünce pinleri
    /// merkezin 40 px üstüne/altına gelir. Kaynak 90° döndürülünce (+) üstte olur.
    ///   Kaynak  @ (100,200) rot 90 → (+) (140,180), (−) (140,260)
    ///   Üst R   @ (200,100)        → pinler (200,120), (280,120)
    ///   Dikey R @ (300,200) rot 90 → pinler (340,180), (340,260)
    ///   GND     @ (220,300)        → pin (240,300)
    ///
    /// Yerleşimler (Layout…) eleman örneklerini dışarıdan alır; hem hazır
    /// örnekler hem de rastgele soru üreticisi (ProblemGenerator) kullanır.
    /// </summary>
    public static class ExampleCircuits
    {
        public static IReadOnlyList<Func<ExampleCircuit>> All { get; } = new Func<ExampleCircuit>[]
        {
            DcVoltageDivider,
            DcLadderThevenin,
            AcRcLowPass,
            AcRlSeries,
            DcMeshWithCurrentSource,
            DcSuperpositionTwoSources,
            DcWheatstoneBridgeThevenin,
            DcMillmanThreeSources,
            DcLadderSourceTransform,
            DcSeriesParallelDiodes,
            DcZenerVoltageRegulator,
            AcHalfWaveRectifierSi,
            AcClamperSiSquare,
            DcRedLedWithResistor,
            DcPhotodiodeLightSwitch,
            AcVaricapResonance,
            DcTunnelDiodeThreePoints,
            DcTunnelDiodeSinglePoint,
            AcCenterTapFullWaveRectifierSi,
            AcBridgeRectifierWithCapacitorFilter,
        };

        // ═══════════════════════════════════════════════════════
        //  YERLEŞİMLER
        // ═══════════════════════════════════════════════════════

        /// <summary>
        /// Kaynak – üst eleman – dikey eleman (tek düğüm: 2).
        ///   source rot 90, top @ (200,100), shunt @ (300,200) rot 90
        /// </summary>
        internal static ExampleCircuit LayoutSeriesShunt(
            ExampleCircuit c, CircuitElement source, string sourceId,
            CircuitElement top, string topId, CircuitElement shunt, string shuntId)
        {
            var src = c.Add(source, sourceId, 100, 200, 90);
            var t = c.Add(top, topId, 200, 100);
            var sh = c.Add(shunt, shuntId, 300, 200, 90);
            var gnd = c.Add(new GroundElement(), "GND1", 220, 300);

            c.Connect(t.Pins[0], src.Pins[0]);
            c.Connect(t.Pins[1], sh.Pins[0]);
            c.Connect(src.Pins[1], gnd.Pins[0]);
            c.Connect(sh.Pins[1], gnd.Pins[0]);
            return c;
        }

        /// <summary>
        /// Merdiven: kaynak – üst1 – dikey1 – üst2 – dikey2 (düğümler 1, 2, 3).
        /// </summary>
        internal static ExampleCircuit LayoutLadder(
            ExampleCircuit c, CircuitElement source, string sourceId,
            CircuitElement top1, string top1Id, CircuitElement shunt1, string shunt1Id,
            CircuitElement top2, string top2Id, CircuitElement shunt2, string shunt2Id)
        {
            var src = c.Add(source, sourceId, 100, 200, 90);
            var t1 = c.Add(top1, top1Id, 200, 100);
            var s1 = c.Add(shunt1, shunt1Id, 300, 200, 90);
            var t2 = c.Add(top2, top2Id, 400, 100);
            var s2 = c.Add(shunt2, shunt2Id, 500, 200, 90);
            var gnd = c.Add(new GroundElement(), "GND1", 220, 300);

            c.Connect(t1.Pins[0], src.Pins[0]);
            c.Connect(t1.Pins[1], s1.Pins[0]);
            c.Connect(t2.Pins[0], s1.Pins[0]);
            c.Connect(t2.Pins[1], s2.Pins[0]);
            c.Connect(src.Pins[1], gnd.Pins[0]);
            c.Connect(s1.Pins[1], gnd.Pins[0]);
            c.Connect(s2.Pins[1], gnd.Pins[0]);
            return c;
        }

        /// <summary>
        /// İki gözlü devre: sol kaynak – üst1 – orta dikey – üst2 – sağ kaynak.
        /// Sağ kaynak 90° (gerilim kaynağı, (+) üstte) ya da 270° (akım kaynağı,
        /// ok yukarı → akımı üst düğüme verir) döndürülür.
        /// </summary>
        internal static ExampleCircuit LayoutTwoLoop(
            ExampleCircuit c, CircuitElement left, string leftId,
            CircuitElement top1, string top1Id, CircuitElement middle, string middleId,
            CircuitElement top2, string top2Id, CircuitElement right, string rightId,
            double rightRotation)
        {
            var l = c.Add(left, leftId, 100, 200, 90);
            var t1 = c.Add(top1, top1Id, 200, 100);
            var m = c.Add(middle, middleId, 300, 200, 90);
            var t2 = c.Add(top2, top2Id, 400, 100);
            var r = c.Add(right, rightId, 500, 200, rightRotation);
            var gnd = c.Add(new GroundElement(), "GND1", 220, 300);

            // 270°'de pinlerin yeri yer değiştirir: Pins[1] üstte
            bool flipped = Math.Abs(rightRotation - 270) < 1e-9;
            Pin rightTop = flipped ? r.Pins[1] : r.Pins[0];
            Pin rightBottom = flipped ? r.Pins[0] : r.Pins[1];

            c.Connect(t1.Pins[0], l.Pins[0]);
            c.Connect(t1.Pins[1], m.Pins[0]);
            c.Connect(t2.Pins[0], m.Pins[0]);
            c.Connect(t2.Pins[1], rightTop);
            c.Connect(l.Pins[1], gnd.Pins[0]);
            c.Connect(m.Pins[1], gnd.Pins[0]);
            c.Connect(rightBottom, gnd.Pins[0]);
            return c;
        }

        /// <summary>
        /// Dikdörtgen Wheatstone köprüsü: kaynak + seri direnç solda,
        /// iki dikey kolda dörder direnç, ortada yatay köprü direnci (Düğüm 3 = Va, Düğüm 4 = Vb).
        /// </summary>
        internal static ExampleCircuit LayoutWheatstoneBridge(
            ExampleCircuit c, CircuitElement source, string sourceId,
            CircuitElement series, string seriesId,
            CircuitElement r1, string r1Id, CircuitElement r2, string r2Id,
            CircuitElement r3, string r3Id, CircuitElement r4, string r4Id,
            CircuitElement r5, string r5Id)
        {
            var src = c.Add(source, sourceId, 100, 240, 90);
            var rs = c.Add(series, seriesId, 200, 100);
            var topL = c.Add(r1, r1Id, 300, 140, 90);
            var botL = c.Add(r2, r2Id, 300, 240, 90);
            var topR = c.Add(r3, r3Id, 500, 140, 90);
            var botR = c.Add(r4, r4Id, 500, 240, 90);
            var mid = c.Add(r5, r5Id, 400, 180);
            var gnd = c.Add(new GroundElement(), "GND1", 220, 340);

            // Üst hat
            c.Connect(rs.Pins[0], src.Pins[0]);
            c.Connect(rs.Pins[1], topL.Pins[0]);
            c.Connect(topL.Pins[0], topR.Pins[0]);

            // Sol kol ve orta köprü (Düğüm Va)
            c.Connect(topL.Pins[1], botL.Pins[0]);
            c.Connect(topL.Pins[1], mid.Pins[0]);

            // Sağ kol ve orta köprü (Düğüm Vb)
            c.Connect(topR.Pins[1], botR.Pins[0]);
            c.Connect(mid.Pins[1], topR.Pins[1]);

            // Alt hat (GND)
            c.Connect(src.Pins[1], gnd.Pins[0]);
            c.Connect(botL.Pins[1], gnd.Pins[0]);
            c.Connect(botR.Pins[1], gnd.Pins[0]);
            return c;
        }

        /// <summary>
        /// Üç paralel kol: her kolda üstte direnç, altta gerilim kaynağı ((+) üstte).
        /// </summary>
        internal static ExampleCircuit LayoutParallelBranches(
            ExampleCircuit c,
            CircuitElement r1, string r1Id, CircuitElement v1, string v1Id,
            CircuitElement r2, string r2Id, CircuitElement v2, string v2Id,
            CircuitElement r3, string r3Id, CircuitElement v3, string v3Id)
        {
            var res1 = c.Add(r1, r1Id, 100, 80, 90);
            var src1 = c.Add(v1, v1Id, 100, 200, 90);
            var res2 = c.Add(r2, r2Id, 300, 80, 90);
            var src2 = c.Add(v2, v2Id, 300, 200, 90);
            var res3 = c.Add(r3, r3Id, 500, 80, 90);
            var src3 = c.Add(v3, v3Id, 500, 200, 90);
            var gnd = c.Add(new GroundElement(), "GND1", 320, 300);

            c.Connect(res1.Pins[0], res2.Pins[0]);
            c.Connect(res2.Pins[0], res3.Pins[0]);
            c.Connect(res1.Pins[1], src1.Pins[0]);
            c.Connect(res2.Pins[1], src2.Pins[0]);
            c.Connect(res3.Pins[1], src3.Pins[0]);
            c.Connect(src1.Pins[1], gnd.Pins[0]);
            c.Connect(src2.Pins[1], gnd.Pins[0]);
            c.Connect(src3.Pins[1], gnd.Pins[0]);
            return c;
        }

        // ═══════════════════════════════════════════════════════
        //  HAZIR ÖRNEKLER
        // ═══════════════════════════════════════════════════════

        /// <summary>
        /// İki gözlü devre, sağ dış kolda akım kaynağı (çevre akımları yöntemi).
        /// El hesabı: V₂ = 8 V, V₃ = 10 V; sağ çevrenin akımı doğrudan I1 = 2 mA.
        /// Akım kaynağı 270° döndürülür: (+) uç altta, ok yukarı → akımı Düğüm 3'e verir.
        /// </summary>
        public static ExampleCircuit DcMeshWithCurrentSource() => LayoutTwoLoop(
            new ExampleCircuit
            {
                Name = "Akım Kaynaklı İki Gözlü Devre (Çevre Akımları)",
                Description = "10 V gerilim kaynağı ve 2 mA akım kaynağı. Çevre akımları yöntemiyle çözün.",
                SuggestedAnalysisType = AnalysisTypes.Mesh,
            },
            new VoltageSource { Value = 10 }, "V1",
            new Resistor { Value = 1000 }, "R1",
            new Resistor { Value = 2000 }, "R2",
            new Resistor { Value = 1000 }, "R3",
            new CurrentSource { Value = 0.002 }, "I1", 270);

        /// <summary>
        /// İki gerilim kaynaklı devre (süperpozisyon).
        /// El hesabı: V₂′ = 4.8 V (yalnız V1), V₂″ = 2.4 V (yalnız V2), V₂ = 7.2 V.
        /// </summary>
        public static ExampleCircuit DcSuperpositionTwoSources() => LayoutTwoLoop(
            new ExampleCircuit
            {
                Name = "İki Kaynaklı Devre (Süperpozisyon)",
                Description = "12 V ve 6 V kaynaklar. Her kaynağın etkisini ayrı bulup toplayın.",
                SuggestedAnalysisType = AnalysisTypes.Superposition,
            },
            new VoltageSource { Value = 12 }, "V1",
            new Resistor { Value = 1000 }, "R1",
            new Resistor { Value = 2000 }, "R2",
            new Resistor { Value = 1000 }, "R3",
            new VoltageSource { Value = 6 }, "V2", 90);

        /// <summary>V1 = 12 V, R1 = 1 kΩ, R2 = 2 kΩ → V(2) = 8 V, I = 4 mA.</summary>
        public static ExampleCircuit DcVoltageDivider()
        {
            var c = LayoutSeriesShunt(
                new ExampleCircuit
                {
                    Name = "DC Gerilim Bölücü",
                    Description = "12 V kaynak, 1 kΩ ve 2 kΩ seri dirençler. Orta noktanın gerilimi probla ölçülür.",
                },
                new VoltageSource { Value = 12 }, "V1",
                new Resistor { Value = 1000 }, "R1",
                new Resistor { Value = 2000 }, "R2");
            var r2 = c.Elements.Find(e => e.Id == "R2")!;
            var vp1 = c.Add(new TestProbe { Type = ProbeType.Voltage }, "VP1", 360, 120);
            c.Connect(vp1.Pins[0], r2.Pins[0]);
            return c;
        }

        /// <summary>
        /// Merdiven devre: Thevenin eşdeğeri düğüm 3'te.
        /// Vth = 12·(2k∥2k)/(1k+2k∥2k) · 1/2 = 3 V,  Zth = ((1k∥2k)+1k) ∥ 1k = 625 Ω
        /// </summary>
        public static ExampleCircuit DcLadderThevenin() => LayoutLadder(
            new ExampleCircuit
            {
                Name = "DC Merdiven Devre (Thevenin)",
                Description = "Thevenin eşdeğerini Düğüm 3 – GND arasında bulun.",
                SuggestedAnalysisType = AnalysisTypes.Thevenin,
                SuggestedTerminal = "3",
            },
            new VoltageSource { Value = 12 }, "V1",
            new Resistor { Value = 1000 }, "R1",
            new Resistor { Value = 2000 }, "R2",
            new Resistor { Value = 1000 }, "R3",
            new Resistor { Value = 1000 }, "R4");

        /// <summary>VAC = 10 V, 50 Hz; R = 100 Ω, C = 100 µF → |V(2)| = 3.033 V ∠ −72.34°.</summary>
        public static ExampleCircuit AcRcLowPass() => LayoutSeriesShunt(
            new ExampleCircuit
            {
                Name = "AC RC Alçak Geçiren Filtre",
                Description = "10 V, 50 Hz kaynak; çıkış kondansatör üzerinden alınır.",
            },
            new AcVoltageSource { Amplitude = 10, Frequency = 50, Phase = 0, ValueKind = AcValueKind.Rms }, "VAC1",
            new Resistor { Value = 100 }, "R1",
            new Capacitor { Value = 100e-6 }, "C1");

        /// <summary>VAC = 20 V ∠45°, 60 Hz; R = 50 Ω, L = 100 mH → |I| = 0.3194 A, cos φ = 0.80 geri.</summary>
        public static ExampleCircuit AcRlSeries() => LayoutSeriesShunt(
            new ExampleCircuit
            {
                Name = "AC RL Seri Devre (Güç)",
                Description = "20 V ∠45°, 60 Hz kaynak; R–L seri. Güç üçgenini ve güç faktörünü inceleyin.",
            },
            new AcVoltageSource { Amplitude = 20, Frequency = 60, Phase = 45, ValueKind = AcValueKind.Rms }, "VAC1",
            new Resistor { Value = 50 }, "R1",
            new Inductor { Value = 0.1 }, "L1");

        /// <summary>
        /// Wheatstone köprüsü: V1 = 20 V, Rs = 100 Ω, R1 = 200 Ω, R2 = 300 Ω,
        /// R3 = 400 Ω, R4 = 500 Ω, R5 = 600 Ω. Uçlardan görünen direnç için Δ→Y dönüşümü.
        /// </summary>
        public static ExampleCircuit DcWheatstoneBridgeThevenin() => LayoutWheatstoneBridge(
            new ExampleCircuit
            {
                Name = "Wheatstone Köprüsü (Thevenin, Δ-Y)",
                Description = "Uçlardan görünen direnç yalnızca seri/paralel ile bulunamaz; program üçgen–yıldız (Δ–Y) dönüşümü kullanır.",
                SuggestedAnalysisType = AnalysisTypes.Thevenin,
                SuggestedTerminal = "3",
            },
            new VoltageSource { Value = 20 }, "V1",
            new Resistor { Value = 100 }, "Rs",
            new Resistor { Value = 200 }, "R1",
            new Resistor { Value = 300 }, "R2",
            new Resistor { Value = 400 }, "R3",
            new Resistor { Value = 500 }, "R4",
            new Resistor { Value = 600 }, "R5");

        /// <summary>
        /// Millman: Üç paralel kaynak kolu (12 V / 1 kΩ, 6 V / 3 kΩ, 9 V / 2 kΩ).
        /// </summary>
        public static ExampleCircuit DcMillmanThreeSources() => LayoutParallelBranches(
            new ExampleCircuit
            {
                Name = "Millman: Üç Paralel Kaynak",
                Description = "Tüm kollar aynı iki düğüm arasında olduğundan Millman formülü gerilimi doğrudan verir.",
                SuggestedAnalysisType = AnalysisTypes.Millman,
            },
            new Resistor { Value = 1000 }, "R1",
            new VoltageSource { Value = 12 }, "V1",
            new Resistor { Value = 3000 }, "R2",
            new VoltageSource { Value = 6 }, "V2",
            new Resistor { Value = 2000 }, "R3",
            new VoltageSource { Value = 9 }, "V3");

        /// <summary>
        /// Merdiven devre: V1 = 24 V, R1 = 2 kΩ, R2 = 4 kΩ, R3 = 2 kΩ, R4 = 4 kΩ.
        /// Kaynak dönüşümleri ile Thevenin eşdeğeri bulunur.
        /// </summary>
        public static ExampleCircuit DcLadderSourceTransform() => LayoutLadder(
            new ExampleCircuit
            {
                Name = "Merdiven Devre (Kaynak Dönüşümü)",
                Description = "Devre, kaynak dönüşümleriyle adım adım Thevenin eşdeğerine indirgenir.",
                SuggestedAnalysisType = AnalysisTypes.SourceTransform,
                SuggestedTerminal = "3",
            },
            new VoltageSource { Value = 24 }, "V1",
            new Resistor { Value = 2000 }, "R1",
            new Resistor { Value = 4000 }, "R2",
            new Resistor { Value = 2000 }, "R3",
            new Resistor { Value = 4000 }, "R4");

        /// <summary>
        /// Seri ve paralel diyotlar: V1 = 12 V → D3 (Si, 0,7 V) → [D2 (Ge, 0,3 V) ∥ ters yönlü D1 (Si)] → R1 = 3 kΩ → GND.
        /// D3 ve D2 iletimde, D1 yalıtımda; V_O = 12 − 0,7 − 0,3 = 11 V.
        /// </summary>
        public static ExampleCircuit DcSeriesParallelDiodes()
        {
            var c = new ExampleCircuit
            {
                Name = "Diyot: Seri ve Paralel Diyotlar",
                Description = "Si diyot 0,7 V, Ge diyot 0,3 V düşürür; ters yönlü diyot yalıtımdadır. V_O = 11 V.",
                SuggestedAnalysisType = AnalysisTypes.Nodal,
            };

            var v1 = c.Add(new VoltageSource { Value = 12 }, "V1", 100, 200, 90);
            var d3 = c.Add(new Diode(DiodeModel.Si), "D3", 200, 120);
            var d2 = c.Add(new Diode(DiodeModel.Ge), "D2", 340, 80);
            var d1 = c.Add(new Diode(DiodeModel.Si), "D1", 340, 180, 180);
            var r1 = c.Add(new Resistor { Value = 3000 }, "R1", 460, 200, 90);
            var gnd = c.Add(new GroundElement(), "GND1", 300, 300);

            c.Connect(d3.Pins[0], v1.Pins[0]);
            c.Connect(d2.Pins[0], d3.Pins[1]);
            c.Connect(d1.Pins[1], d3.Pins[1]);
            c.Connect(d2.Pins[1], r1.Pins[0]);
            c.Connect(d1.Pins[0], r1.Pins[0]);
            c.Connect(v1.Pins[1], gnd.Pins[0]);
            c.Connect(r1.Pins[1], gnd.Pins[0]);
            return c;
        }

        /// <summary>
        /// Zener gerilim regülatörü: V1 = 100 V → RX = 1 kΩ → [D1 (Zener, V_Z = 20 V, I_ZM = 30 mA, ters bağlı) ∥ RY = 300 Ω] → GND.
        /// D1 ters iletimde: V_Y = V_Z = 20 V, I_RX = 80 mA, I_RY = 66,67 mA, I_Z = 13,33 mA.
        /// </summary>
        public static ExampleCircuit DcZenerVoltageRegulator()
        {
            var c = new ExampleCircuit
            {
                Name = "Zener: Gerilim Regülatörü",
                Description = "Zener ters iletimde; çıkış V_Y = V_Z = 20 V, I_Z = 13,33 mA.",
                SuggestedAnalysisType = AnalysisTypes.Nodal,
            };

            var v1 = c.Add(new VoltageSource { Value = 100 }, "V1", 100, 200, 90);
            var rx = c.Add(new Resistor { Value = 1000 }, "RX", 200, 100);
            // 270° döndürme: Pins[1] (Katot) üstte çıkış düğümünde, Pins[0] (Anot) altta GND'de
            var d1 = c.Add(new Diode(DiodeModel.Zener) { ZenerVoltage = 20, ZenerMaxCurrent = 0.03 }, "D1", 320, 200, 270);
            var ry = c.Add(new Resistor { Value = 300 }, "RY", 560, 200, 90);
            var gnd = c.Add(new GroundElement(), "GND1", 340, 320);

            c.Connect(rx.Pins[0], v1.Pins[0]);
            c.Connect(rx.Pins[1], d1.Pins[1]);
            c.Connect(d1.Pins[1], ry.Pins[0]);
            c.Connect(v1.Pins[1], gnd.Pins[0]);
            c.Connect(d1.Pins[0], gnd.Pins[0]);
            c.Connect(ry.Pins[1], gnd.Pins[0]);
            return c;
        }

        /// <summary>
        /// Yarım dalga doğrultucu: 10 V tepe, 50 Hz sinüs kaynak → seri Si diyot (0,7 V) → R1 = 1 kΩ yük.
        /// Pozitif yarı periyotta iletim (V_O,max = 9,3 V), negatif yarı periyotta yalıtım (V_O,min = 0 V).
        /// </summary>
        public static ExampleCircuit AcHalfWaveRectifierSi() => LayoutSeriesShunt(
            new ExampleCircuit
            {
                Name = "Doğrultucu: Yarım Dalga (Si)",
                Description = "10 V tepe, 50 Hz sinüs → Si diyot (0,7 V) → R1 = 1 kΩ yük. V_O,max = 9,3 V, V_O,min = 0 V.",
                SuggestedAnalysisType = AnalysisTypes.Waveform,
                SuggestedWaveformOutput = "R1",
            },
            new AcVoltageSource
            {
                Waveform = AcWaveform.Sine,
                Amplitude = 10,
                Frequency = 50,
                Phase = 0,
                InputMode = AcInputMode.Physical,
                ValueKind = AcValueKind.Peak,
            }, "VAC1",
            new Diode(DiodeModel.Si), "D1",
            new Resistor { Value = 1000 }, "R1");

        /// <summary>
        /// Kenetleyici (kitap s. 154): kare dalga (10 V / −15 V, 250 Hz, T = 4 ms) → C1 = 10 µF →
        /// [D1 (Si, anodu GND'de, katodu çıkışta) ∥ R1 = 10 kΩ]. τ = 100 ms ≫ T;
        /// V_C = 14,3 V (+ ucu çıkış tarafında), çıkış seviyeleri 24,3 V ve −0,7 V.
        /// </summary>
        public static ExampleCircuit AcClamperSiSquare()
        {
            var c = new ExampleCircuit
            {
                Name = "Kenetleyici: Si Diyot (kare dalga)",
                Description = "Kare dalga (10/−15 V, 250 Hz) → C1 = 10 µF → [D1 (Si) ∥ R1 = 10 kΩ]. V_O: 24,3 V / −0,7 V; V_C = 14,3 V.",
                SuggestedAnalysisType = AnalysisTypes.Waveform,
                SuggestedWaveformOutput = "R1",
            };

            var src = c.Add(new AcVoltageSource
            {
                Waveform = AcWaveform.Square,
                SquareV1 = 10,
                SquareV2 = -15,
                Frequency = 250,
                InputMode = AcInputMode.Physical,
                ValueKind = AcValueKind.Peak,
            }, "VAC1", 100, 200, 90);
            var c1 = c.Add(new Capacitor { Value = 10e-6 }, "C1", 200, 100);
            // 270° döndürme: Pins[1] (Katot) üstte çıkış düğümünde, Pins[0] (Anot) altta GND'de
            var d1 = c.Add(new Diode(DiodeModel.Si), "D1", 320, 200, 270);
            var r1 = c.Add(new Resistor { Value = 10_000 }, "R1", 500, 200, 90);
            var gnd = c.Add(new GroundElement(), "GND1", 320, 320);

            c.Connect(c1.Pins[0], src.Pins[0]);
            c.Connect(c1.Pins[1], d1.Pins[1]);
            c.Connect(d1.Pins[1], r1.Pins[0]);
            c.Connect(src.Pins[1], gnd.Pins[0]);
            c.Connect(d1.Pins[0], gnd.Pins[0]);
            c.Connect(r1.Pins[1], gnd.Pins[0]);
            return c;
        }

        /// <summary>
        /// Kırmızı LED ve ön direnç: V1 = 5 V → R1 = 220 Ω → D1 (kırmızı LED, V_F = 1,8 V, I_FM = 15 mA) → GND.
        /// I = (5 − 1,8) / 220 ≈ 14,55 mA (I_FM sınırının altında, LED yanar).
        /// </summary>
        public static ExampleCircuit DcRedLedWithResistor() => LayoutSeriesShunt(
            new ExampleCircuit
            {
                Name = "LED: kırmızı LED ve ön direnç",
                Description = "5 V DC kaynak, 220 Ω ön direnç ve kırmızı LED (V_F = 1,8 V, I_FM = 15 mA). I ≈ 14,5 mA.",
                SuggestedAnalysisType = AnalysisTypes.Nodal,
            },
            new VoltageSource { Value = 5 }, "V1",
            new Resistor { Value = 220 }, "R1",
            new Diode(DiodeModel.Led), "D1");

        /// <summary>
        /// Foto diyot anahtarı: V1 = 9 V → R1 = 1 kΩ → ters bağlı aydınlık foto diyot (katot dirençte, anot GND'de).
        /// Aydınlıkta ters kısa devre (I = 9 mA); ışığı kapatınca yalıtımda (I = 0 A).
        /// </summary>
        public static ExampleCircuit DcPhotodiodeLightSwitch()
        {
            var c = new ExampleCircuit
            {
                Name = "Foto diyot: ışıkla çalışan anahtar",
                Description = "9 V DC kaynak, 1 kΩ direnç ve ters bağlı aydınlık foto diyot (I = 9 mA). Işığı kapatıp sonucu karşılaştırın.",
                SuggestedAnalysisType = AnalysisTypes.Nodal,
            };

            var v1 = c.Add(new VoltageSource { Value = 9 }, "V1", 100, 200, 90);
            var r1 = c.Add(new Resistor { Value = 1000 }, "R1", 200, 100);
            // 270° döndürme: Pins[1] (Katot) üstte dirençte, Pins[0] (Anot) altta GND'de (ters polarma)
            var d1 = c.Add(new Diode(DiodeModel.Photo) { PhotoLit = true }, "D1", 300, 200, 270);
            var gnd = c.Add(new GroundElement(), "GND1", 220, 300);

            c.Connect(r1.Pins[0], v1.Pins[0]);
            c.Connect(r1.Pins[1], d1.Pins[1]);
            c.Connect(v1.Pins[1], gnd.Pins[0]);
            c.Connect(d1.Pins[0], gnd.Pins[0]);
            return c;
        }

        /// <summary>
        /// Varikap istasyon ayarı (rezonans): AC kaynak → R1 = 10 kΩ → [L1 = 100 µH ∥ C1 = 100 pF (varikap)] → GND.
        /// Rezonans frekansı f₀ = 1 / (2π√(L·C)) ≈ 1,59 MHz.
        /// </summary>
        public static ExampleCircuit AcVaricapResonance()
        {
            var c = new ExampleCircuit
            {
                Name = "Varikap: istasyon ayarı (rezonans)",
                Description = "AC kaynak → R1 = 10 kΩ → L1 = 100 µH ∥ C1 = 100 pF (varikap). Rezonans frekansı f₀ ≈ 1,59 MHz.",
                SuggestedAnalysisType = AnalysisTypes.Resonance,
            };

            var vac = c.Add(new AcVoltageSource
            {
                Amplitude = 1,
                Frequency = 1_590_000,
                Phase = 0,
                InputMode = AcInputMode.Physical,
                ValueKind = AcValueKind.Rms,
            }, "VAC1", 100, 200, 90);
            var r1 = c.Add(new Resistor { Value = 10_000 }, "R1", 200, 100);
            var l1 = c.Add(new Inductor { Value = 100e-6 }, "L1", 320, 200, 90);
            // 270° döndürme: ters polarma yönü (Katot üstte, Anot GND'de)
            var c1 = c.Add(new Varicap { Capacitance = 100e-12 }, "C1", 460, 200, 270);
            var gnd = c.Add(new GroundElement(), "GND1", 300, 320);

            c.Connect(r1.Pins[0], vac.Pins[0]);
            c.Connect(r1.Pins[1], l1.Pins[0]);
            c.Connect(l1.Pins[0], c1.Pins[1]);
            c.Connect(vac.Pins[1], gnd.Pins[0]);
            c.Connect(l1.Pins[1], gnd.Pins[0]);
            c.Connect(c1.Pins[0], gnd.Pins[0]);
            return c;
        }

        /// <summary>
        /// Tünel diyot (üç çalışma noktası): V1 = 1 V → R1 = 100 Ω → D1 (tünel diyot, örnek değerler) → GND.
        /// Yük doğrusu eğriyi üç noktada keser: Q1 (kararlı, tünel), Q2 (kararsız, negatif direnç), Q3 (kararlı, klasik diyot).
        /// </summary>
        public static ExampleCircuit DcTunnelDiodeThreePoints() => LayoutSeriesShunt(
            new ExampleCircuit
            {
                Name = "Tünel diyot: üç çalışma noktası (yük doğrusu)",
                Description = "1 V DC kaynak, 100 Ω direnç ve tünel diyot (I_P = 10 mA, V_P = 0,1 V, I_V = 1 mA, V_V = 0,4 V, V_F = 0,6 V). Yük doğrusu eğriyi üç noktada keser.",
                SuggestedAnalysisType = AnalysisTypes.Nodal,
            },
            new VoltageSource { Value = 1 }, "V1",
            new Resistor { Value = 100 }, "R1",
            new Diode(DiodeModel.Tunnel), "D1");

        /// <summary>
        /// Tünel diyot (tek çalışma noktası): V1 = 1 V → R1 = 50 Ω → D1 (tünel diyot, örnek değerler) → GND.
        /// Yük doğrusu tepe noktasının üstünden geçer ve eğriyi yalnızca klasik diyot bölgesinde tek noktada keser.
        /// </summary>
        public static ExampleCircuit DcTunnelDiodeSinglePoint() => LayoutSeriesShunt(
            new ExampleCircuit
            {
                Name = "Tünel diyot: tek çalışma noktası",
                Description = "1 V DC kaynak, 50 Ω direnç ve tünel diyot (örnek değerler). Yük doğrusu eğriyi tek noktada keser.",
                SuggestedAnalysisType = AnalysisTypes.Nodal,
            },
            new VoltageSource { Value = 1 }, "V1",
            new Resistor { Value = 50 }, "R1",
            new Diode(DiodeModel.Tunnel), "D1");

        /// <summary>
        /// Orta uçlu tam dalga doğrultucu (Si): T1 (2×12 V etkin, 50 Hz) → D1 (a→çıkış), D2 (b→çıkış) →
        /// R1 = 1 kΩ (çıkış→orta uç c), GND1 orta uçta. Her iki yarı periyotta da yükten aynı yönde akım geçer.
        /// </summary>
        public static ExampleCircuit AcCenterTapFullWaveRectifierSi()
        {
            var c = new ExampleCircuit
            {
                Name = "Orta uçlu tam dalga doğrultucu (Si)",
                Description = "2×12 V etkin (50 Hz) orta uçlu trafo, D1–D2 Si diyotları ve R1 = 1 kΩ yük. Dalga Şekli ile tam dalga doğrultmayı inceleyin.",
                SuggestedAnalysisType = AnalysisTypes.Waveform,
                SuggestedWaveformOutput = "R1",
            };

            var t1 = c.Add(new CenterTapTransformer
            {
                Value = 12,
                Frequency = 50,
                ValueKind = AcValueKind.Rms,
            }, "T1", 80, 140);
            var d1 = c.Add(new Diode(DiodeModel.Si), "D1", 280, 80);
            // 180° döndürme: Pins[0] sağdaki çıkış düğümünde, Pins[1] soldaki orta uçta (v_O = V_çıkış − V_c ≥ 0)
            var r1 = c.Add(new Resistor { Value = 1000 }, "R1", 280, 160, 180);
            var d2 = c.Add(new Diode(DiodeModel.Si), "D2", 280, 240);
            var gnd = c.Add(new GroundElement(), "GND1", 220, 200);

            c.Connect(d1.Pins[0], t1.Pins[0]);
            c.Connect(d2.Pins[0], t1.Pins[2]);
            c.Connect(d1.Pins[1], r1.Pins[0]);
            c.Connect(d2.Pins[1], r1.Pins[0]);
            c.Connect(t1.Pins[1], r1.Pins[1]);
            c.Connect(r1.Pins[1], gnd.Pins[0]);
            return c;
        }

        /// <summary>
        /// Köprü doğrultucu + kondansatörlü filtre: VAC1 (12 V etkin, 50 Hz) → D1–D4 Si köprü →
        /// [C1 = 470 µF ∥ R1 = 1 kΩ] → GND (köprünün eksi çıkış düğümü toprakta).
        /// </summary>
        public static ExampleCircuit AcBridgeRectifierWithCapacitorFilter()
        {
            var c = new ExampleCircuit
            {
                Name = "Köprü doğrultucu + kondansatörlü filtre",
                Description = "12 V etkin (50 Hz) AC kaynak, 4 Si diyotlu köprü, R1 = 1 kΩ yük ve C1 = 470 µF filtre kondansatörü. Dalga Şekli ile süzülmüş çıkışı ve dalgalılığı inceleyin.",
                SuggestedAnalysisType = AnalysisTypes.Waveform,
                SuggestedWaveformOutput = "R1",
            };

            var vac = c.Add(new AcVoltageSource
            {
                Waveform = AcWaveform.Sine,
                Amplitude = 12,
                Frequency = 50,
                Phase = 0,
                InputMode = AcInputMode.Physical,
                ValueKind = AcValueKind.Rms,
            }, "VAC1", 80, 180, 90);

            // 270° döndürme: Pins[0] (Anot) altta, Pins[1] (Katot) üstte — tüm diyotlar yukarı bakar
            var d1 = c.Add(new Diode(DiodeModel.Si), "D1", 220, 100, 270);
            var d3 = c.Add(new Diode(DiodeModel.Si), "D3", 220, 220, 270);
            var d2 = c.Add(new Diode(DiodeModel.Si), "D2", 340, 100, 270);
            var d4 = c.Add(new Diode(DiodeModel.Si), "D4", 340, 220, 270);

            var c1 = c.Add(new Capacitor { Value = 470e-6 }, "C1", 460, 160, 90);
            var r1 = c.Add(new Resistor { Value = 1000 }, "R1", 580, 160, 90);
            var gnd = c.Add(new GroundElement(), "GND1", 480, 320);

            // AC+ düğümü (VAC1+ ↔ D1 anodu ↔ D3 katodu)
            c.Connect(vac.Pins[0], d1.Pins[0]);
            c.Connect(d1.Pins[0], d3.Pins[1]);

            // AC− düğümü (VAC1− ↔ D2 anodu ↔ D4 katodu)
            c.Connect(vac.Pins[1], d4.Pins[1]);
            c.Connect(d2.Pins[0], d4.Pins[1]);

            // Pozitif çıkış düğümü (D1 katodu ↔ D2 katodu ↔ C1 üst ↔ R1 üst)
            c.Connect(d1.Pins[1], d2.Pins[1]);
            c.Connect(d2.Pins[1], c1.Pins[0]);
            c.Connect(c1.Pins[0], r1.Pins[0]);

            // Negatif çıkış / toprak düğümü (D3 anodu ↔ D4 anodu ↔ C1 alt ↔ R1 alt ↔ GND1)
            c.Connect(d3.Pins[0], d4.Pins[0]);
            c.Connect(d4.Pins[0], c1.Pins[1]);
            c.Connect(c1.Pins[1], r1.Pins[1]);
            c.Connect(c1.Pins[1], gnd.Pins[0]);
            return c;
        }
    }
}
