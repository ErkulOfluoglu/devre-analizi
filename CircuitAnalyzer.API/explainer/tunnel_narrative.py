"""
CircuitAnalyzer API — Tünel diyotlu devrelerin anlatımı (Faz 4a-3)

Bölüm sırası ("Devreyi Tanıyalım" sonrasına eklenir, ardından düğüm/çevre bölümleri gelir):
    1. Tünel Diyot Karakteristiği (3 parçalı doğrusal model: g₁, R_N, g₃)
    2. Yük Doğrusu (0 V ve 1 V test çözümleri → V_th, R_th veya R_th = ∞)
    3. Çalışma Noktası (Q1..Q3 kesişimleri, bölgeler, kararlılık, seçim gerekçesi)
    4. Elektriksel Eşdeğer Devre (V_Q değerinde kaynak; asla V_T ya da negatif direnç elemanı yok)
"""

from typing import List, Optional

from explainer.formatting import MINUS, eng, node_name, num
from models.response import ExplanationBlock, ExplanationSection
from solver.tunnel import TUNNEL_REGION_LABELS, TunnelAnalysis


class _Sec:
    def __init__(self, title: str):
        self.title = title
        self.blocks: List[ExplanationBlock] = []

    def add(self, kind: str, text: str) -> None:
        self.blocks.append(ExplanationBlock(kind=kind, text=text))

    def build(self) -> ExplanationSection:
        return ExplanationSection(title=self.title, blocks=self.blocks)


def _volts(x: float) -> str:
    """Diyot gerilimleri volt cinsinden: '0,1 V' (100 mV değil)."""
    return f"{num(x)} V"


def _characteristic_section(analysis: TunnelAnalysis) -> _Sec:
    s = _Sec("Tünel Diyot Karakteristiği")
    d = analysis.diode
    source_txt = (
        "Bu parametreler tünel diyot için örnek değerlerdir."
        if analysis.is_default
        else "Bu parametreler diyotun verilen katalog/model değerleridir."
    )
    s.add(
        "text",
        f"{d.id} doğrusal olmayan bir tünel diyottur: gerilim arttıkça akım önce tepe noktasına "
        f"(V_P = {_volts(analysis.vp)}, I_P = {eng(analysis.ip, 'A')}) yükselir, ardından çukur "
        f"noktasına (V_V = {_volts(analysis.vv)}, I_V = {eng(analysis.iv, 'A')}) düşer ve sonra "
        f"klasik diyot gibi yeniden yükselir (V_F = {_volts(analysis.vf)} noktasında akım tekrar "
        "I_P değerine ulaşır). Tünel diyot ters polarmada da iletir. Eğri, üç doğru parçasından "
        f"oluşan parçalı doğrusal model ile yaklaştırılır. {source_txt}",
    )
    s.add(
        "math",
        f"1. bölüm (V_D ≤ V_P = {_volts(analysis.vp)}): "
        f"g₁ = I_P / V_P = {eng(analysis.ip, 'A')} / {_volts(analysis.vp)} = {eng(analysis.g1, 'S')}  "
        "(ters yönde de bu doğru devam eder)",
    )
    s.add(
        "math",
        f"2. bölüm (V_P ≤ V_D ≤ V_V, {_volts(analysis.vp)} – {_volts(analysis.vv)}): "
        f"R_N = (V_V {MINUS} V_P) / (I_V {MINUS} I_P) = "
        f"({_volts(analysis.vv)} {MINUS} {_volts(analysis.vp)}) / "
        f"({eng(analysis.iv, 'A')} {MINUS} {eng(analysis.ip, 'A')}) = {eng(analysis.r_n, 'Ω')}",
    )
    s.add(
        "math",
        f"3. bölüm (V_D ≥ V_V = {_volts(analysis.vv)}): "
        f"g₃ = (I_P {MINUS} I_V) / (V_F {MINUS} V_V) = "
        f"({eng(analysis.ip, 'A')} {MINUS} {eng(analysis.iv, 'A')}) / "
        f"({_volts(analysis.vf)} {MINUS} {_volts(analysis.vv)}) = {eng(analysis.g3, 'S')}",
    )
    s.add(
        "note",
        "Negatif direnç R_N, diyot karakteristiğinin tepe ile çukur arasındaki eğiminin bir "
        "özelliğidir; devrede fiziksel bir negatif direnç elemanı bulunmaz.",
    )
    return s


def _load_line_section(analysis: TunnelAnalysis) -> _Sec:
    s = _Sec("Yük Doğrusu")
    d = analysis.diode
    s.add(
        "text",
        f"{d.id} dışındaki doğrusal devre, diyotun uçlarından (anot {node_name(d.node_positive)}, "
        f"katot {node_name(d.node_negative)}) bakıldığında Thevenin eşdeğerine (V_th ve R_th) "
        "indirgenir. Bunu bulmak için diyot yerine sırasıyla 0 V ve 1 V test kaynağı bağlanarak "
        "dış devre iki kez çözülür:",
    )
    s.add("math", f"{d.id} yerine 0 V kaynak → I(0 V) = I_sc = {eng(analysis.i_0, 'A')}")
    s.add("math", f"{d.id} yerine 1 V kaynak → I(1 V) = {eng(analysis.i_1, 'A')}")
    if analysis.r_th is None:
        s.add(
            "text",
            "İki testte de akım aynı çıktığından diyotun gördüğü eşdeğer direnç sonsuzdur "
            "(R_th = ∞): diyot doğrudan bir akım kaynağıyla sürülüyor ve yük doğrusu yataydır.",
        )
        s.add("math", f"Yük doğrusu: I_D = I_sc = {eng(analysis.i_sc, 'A')}  (R_th = ∞)")
    else:
        s.add("math", f"R_th = 1 V / (I(0 V) {MINUS} I(1 V)) = {eng(analysis.r_th, 'Ω')}")
        s.add(
            "math",
            f"V_th = I_sc · R_th = {eng(analysis.i_sc, 'A')} · {eng(analysis.r_th, 'Ω')} = "
            f"{eng(analysis.v_th, 'V')}",
        )
        s.add(
            "math",
            f"Yük doğrusu: I_D = (V_th {MINUS} V_D) / R_th = "
            f"({eng(analysis.v_th, 'V')} {MINUS} V_D) / {eng(analysis.r_th, 'Ω')}",
        )
    return s


def _stability_text(region: str, stable: Optional[bool]) -> str:
    if stable is True:
        return "kararlı"
    if stable is False:
        return "kararsız"
    if region in ("PEAK", "VALLEY"):
        return "sınırda"
    return "kararlılık devredeki L ve C'ye bağlı"


def _operating_point_section(analysis: TunnelAnalysis) -> _Sec:
    s = _Sec("Çalışma Noktası")
    pts = analysis.summary.points
    chosen_idx = analysis.summary.chosen
    q = analysis.chosen_point

    s.add("text", "Yük doğrusu ile parçalı doğrusal tünel diyot eğrisinin kesişim noktaları:")
    for idx, pt in enumerate(pts):
        reg_tr = TUNNEL_REGION_LABELS[pt.region]
        stab_tr = _stability_text(pt.region, pt.stable)
        mark = "  ← seçilen çalışma noktası" if idx == chosen_idx else ""
        s.add(
            "math",
            f"{pt.name}: V_D = {_volts(pt.v)}, I_D = {eng(pt.i, 'A')} — {reg_tr} ({stab_tr}){mark}",
        )

    s.add(
        "result",
        f"Seçilen çalışma noktası {q.name}: V_Q = {_volts(q.v)}, I_Q = {eng(q.i, 'A')} "
        f"({TUNNEL_REGION_LABELS[q.region]})",
    )

    if len(pts) > 1:
        s.add(
            "text",
            "Devre açılırken kaynak gerilimi 0'dan yükselir; diyot önce tünel bölgesinden geçer "
            "ve karşılaştığı ilk kararlı noktada kalır. Bu nedenle en düşük gerilimli kararlı "
            f"nokta ({q.name}) çalışma noktası olarak seçilir.",
        )

    if len(pts) == 3:
        s.add(
            "text",
            "Üç kesişim noktası bulunduğunda ortadaki nokta (negatif direnç bölgesi) kararsızdır; "
            "tünel ve klasik diyot bölgelerindeki iki kararlı durum, tünel diyotun bellek ve hızlı "
            "anahtar uygulamalarında kullanılmasını sağlar.",
        )

    if len(pts) == 1 and q.region == "NEGATIVE":
        s.add(
            "note",
            "ℹ Yük doğrusu eğriyi yalnızca negatif direnç bölgesinde tek noktada kesiyor. "
            "Bu noktanın kararlı olup olmadığı devredeki endüktans (L) ve kapasitanslara (C) "
            "bağlıdır; DC model tek başına karar veremez. Bu tür kutuplama, osilatör devrelerinde "
            "kullanılır.",
        )

    if any(pt.region in ("PEAK", "VALLEY") for pt in pts):
        s.add(
            "note",
            "Yük doğrusu eğriye tepe ya da çukur noktasında tam köşeden değiyor (sınırda): "
            "direnç veya kaynak değerindeki küçük bir değişiklik kesişim sayısını değiştirebilir.",
        )

    return s


def _equivalent_section(analysis: TunnelAnalysis) -> _Sec:
    s = _Sec("Elektriksel Eşdeğer Devre")
    d = analysis.diode
    vq_txt = _volts(analysis.v_q)
    s.add(
        "text",
        "Çalışma noktası bulunduktan sonra devrenin geri kalan düğüm gerilimlerini ve kol "
        "akımlarını hesaplamak için tünel diyotun yerine çalışma noktasındaki gerilim kaynağı konur:",
    )
    s.add(
        "math",
        f"{d.id} → çalışma noktasındaki gerilimi V_Q = {vq_txt} olan kaynak "
        f"(+ ucu anotta {node_name(d.node_positive)}, − ucu katotta {node_name(d.node_negative)})",
    )
    s.add(
        "text",
        f"Bundan sonraki adımlar bu eşdeğer devre üzerinde yapılır; denklemlerde {d.id} "
        f"“{d.id} ({vq_txt})” olarak görünür.",
    )
    return s


def _fallback_section(report) -> Optional[_Sec]:
    if report.refused is None:
        return None
    title, what = report.refused
    s = _Sec(title)
    s.add(
        "note",
        f"Bu devrede {what} uygulanamadı: tünel diyot doğrusal olmayan bir elemandır; {what} "
        "yalnızca doğrusal devrelerde geçerlidir. “Düğüm Gerilimleri” yöntemini seçebilirsiniz; "
        "aynı sonuçları şimdi o yöntemle (tünel diyotun çalışma noktasındaki eşdeğer devresi "
        "üzerinde) anlatıyoruz.",
    )
    return s


def build_tunnel_sections(analysis: TunnelAnalysis, report) -> List[ExplanationSection]:
    out = [
        _characteristic_section(analysis),
        _load_line_section(analysis),
        _operating_point_section(analysis),
        _equivalent_section(analysis),
    ]
    fb = _fallback_section(report)
    if fb is not None:
        out.append(fb)
    return [s.build() for s in out if s.blocks]
