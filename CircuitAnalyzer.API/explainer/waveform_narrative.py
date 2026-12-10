"""
CircuitAnalyzer API — Dalga Şekli (WAVEFORM) Türkçe anlatımı (Faz 4c-1 / 4c-2 / 4c-3)

Kitap sırası (Selek, Elektronik-1):
    1. Devreyi Tanıyalım            (kaynak biçimi, V_m/f/T, diyotlar ve V_T, çıkış V_O, tepe notu)
    2. Giriş Sinyalinin Büyüklükleri (V_m, V_PP, V_etkin, V_ort, f, T, ω, λ — dalga biçimine göre)
    3. Eşik Gerilimi                (iletim yolundaki toplam eşik ya da diyot başına V_T)
    4. Pozitif Alternans            (durumlar, eşdeğer devre, tepede KVL / V_O)
    5. Negatif Alternans            (durumlar, eşdeğer devre, tepede KVL / V_O)
    6. İletim Aralığı               (SINE/TRIANGLE: θ ve t)  /  Kare Dalga Seviyeleri (SQUARE)
    7. Çıkış Değerleri              (V_O,max ve V_O,min)
    8. Ortalama (DC) Değer          (sayısal V_DC + varsa kitap formülü ve fark açıklaması)
    9. Çıkış Dalga Şekli            (çıkışın biçimini özetleyen cümle)
"""

import math
from typing import List, Optional

from explainer.formatting import MINUS, ek, eng, num, paren
from models.response import ExplanationBlock, ExplanationSection
from solver.diode import MODEL_LABELS as _DIODE_MODEL_LABELS, diode_label

_LIGHT_SPEED_M_S = 3.0e8
_SUPERSCRIPTS = str.maketrans("0123456789-", "⁰¹²³⁴⁵⁶⁷⁸⁹⁻")


def _wavelength(lam: float) -> str:
    """Dalga boyu λ (m): büyük/küçük değerlerde 6·10⁶ m biçimi, ara değerlerde eng."""
    if lam >= 1e4 or (0.0 < lam < 1e-3):
        exp = math.floor(math.log10(lam))
        mant = lam / (10.0 ** exp)
        # Yuvarlama sınırında 10·10^k yerine 1·10^(k+1) yazılsın
        if mant >= 9.9995:
            mant = 1.0
            exp += 1
        return f"{num(mant)}·10{str(exp).translate(_SUPERSCRIPTS)} m"
    return eng(lam, "m")


class _Sec:
    def __init__(self, title: str):
        self.title = title
        self.blocks: List[ExplanationBlock] = []

    def add(self, kind: str, text: str) -> None:
        self.blocks.append(ExplanationBlock(kind=kind, text=text))

    def build(self) -> ExplanationSection:
        return ExplanationSection(title=self.title, blocks=self.blocks)


_MODEL_LABELS = dict(_DIODE_MODEL_LABELS)
_STATE_LABELS = {"ON": "iletimde", "ZENER": "ters iletimde (zener bölgesi)", "OFF": "yalıtımda"}
_SHAPE_LABELS = {"SINE": "sinüs", "SQUARE": "kare", "TRIANGLE": "üçgen"}


def _volts(x: float) -> str:
    return f"{num(x)} V"


def _diode_spec(d) -> str:
    m = d.params["model"]
    if m == "ZENER":
        return f"{d.id} (Zener, V_Z = {_volts(d.params['v_z'])}, V_F = {_volts(d.params['v_t'])})"
    lbl = diode_label(m, d.params.get("color"), d.params.get("light"))
    vt = d.params["v_t"]
    typical = (
        (m == "SCHOTTKY" and abs(vt - 0.3) < 1e-12)
        or (m == "IRLED" and abs(vt - 1.2) < 1e-12)
    )
    suffix = " — tipik değer" if typical else ""
    return f"{d.id} ({lbl}, V_T = {_volts(vt)}{suffix})"


def _and(items: List[str]) -> str:
    if len(items) <= 1:
        return "".join(items)
    return ", ".join(items[:-1]) + " ve " + items[-1]


def fallback_note(reason: str) -> str:
    """errors listesine eklenecek standart ℹ geri dönüş notu."""
    clean = reason.strip().rstrip(".")
    return f"ℹ Dalga Şekli uygulanamadı: {clean}. Sonuçlar Düğüm Gerilimleri yöntemiyle verildi."


def fallback_section(reason: str) -> ExplanationSection:
    """Anlatımın başına eklenecek geri dönüş bölümü."""
    clean = reason.strip().rstrip(".")
    return ExplanationSection(
        title="Dalga Şekli",
        blocks=[ExplanationBlock(
            kind="note",
            text=(f"Bu devrede Dalga Şekli yöntemi uygulanamadı: {clean}. "
                  "“Düğüm Gerilimleri” yöntemini seçebilirsiniz; aynı sonuçları şimdi o "
                  "yöntemle anlatıyoruz."),
        )],
    )


def _signal_quantities_section(analysis) -> _Sec:
    """Ders notları simgeleriyle 'Giriş Sinyalinin Büyüklükleri' bölümü (tüm WAVEFORM sonuçları)."""
    setup = analysis.setup
    f = setup.frequency
    t_per = setup.period
    sign = -1.0 if (setup.clamper is not None and setup.clamper.source_reversed) else 1.0

    s = _Sec("Giriş Sinyalinin Büyüklükleri")
    if setup.is_center_tap:
        s.add("text", "Aşağıdaki büyüklükler orta uçlu sekonderin her bir yarısı (a–c ve c–b) içindir:")

    if setup.shape == "SINE":
        v_m = setup.amplitude
        v_off = sign * setup.offset
        omega = 2.0 * math.pi * f
        if abs(v_off) <= 1e-12:
            # Sıfır ekseni etrafında sinüs: tüm ders notu büyüklükleri geçerlidir
            in_basis = str(setup.source.params.get("input_basis", "PEAK")).upper()
            in_val = float(setup.source.params.get("input_value", v_m))
            if in_basis == "RMS":
                s.add("math", f"V_m = √2·V_etkin = √2·{_volts(in_val)} = {_volts(v_m)}")
            else:
                s.add("math", f"V_m = {_volts(v_m)} (tepe değer)")
            s.add("math", f"V_PP = 2·V_m = 2·{_volts(v_m)} = {_volts(2.0 * v_m)}")
            v_rms = v_m / math.sqrt(2.0)
            s.add("math", f"V_etkin = V_m/√2 = 0,707·V_m = {_volts(v_rms)}")
            v_ort = 2.0 * v_m / math.pi
            s.add("math", f"V_ort = 2·V_m/π = {_volts(v_ort)} (yarım periyodun ortalaması)")
            s.add("math", f"f = {eng(f, 'Hz')}")
            s.add("math", f"T = 1/f = {eng(t_per, 's')}")
            s.add("math", f"ω = 2πf = {num(omega)} rad/s")
            s.add("math", f"λ = c/f = {_wavelength(_LIGHT_SPEED_M_S / f)}  (c = 3·10⁸ m/s)")
        else:
            # Ofsetli sinüs: 0,707 ve 2/π formülleri yalnızca sıfır eksenli sinüs içindir
            v_max = v_off + v_m
            v_min = v_off - v_m
            s.add("math", f"V_max = V_off + V_m = {_volts(v_off)} + {_volts(v_m)} = {_volts(v_max)}")
            s.add("math", f"V_min = V_off {MINUS} V_m = {_volts(v_off)} {MINUS} {_volts(v_m)} = {_volts(v_min)}")
            s.add("math", f"V_PP = 2·V_m = {_volts(2.0 * v_m)}")
            s.add("math", f"f = {eng(f, 'Hz')}")
            s.add("math", f"T = 1/f = {eng(t_per, 's')}")
            s.add("math", f"ω = 2πf = {num(omega)} rad/s")
    elif setup.shape == "SQUARE":
        v1 = sign * setup.v1
        v2 = sign * setup.v2
        v_pp = abs(v1 - v2)
        s.add("math", f"V₁ = {_volts(v1)}, V₂ = {_volts(v2)}")
        s.add("math", f"V_PP = |V₁ {MINUS} V₂| = {_volts(v_pp)}")
        s.add("math", f"f = {eng(f, 'Hz')}")
        s.add("math", f"T = 1/f = {eng(t_per, 's')} (her seviye T/2 = {eng(0.5 * t_per, 's')} sürer)")
    else:
        # TRIANGLE
        v_p = setup.amplitude
        s.add("math", f"V_p = {_volts(v_p)} (tepe değer)")
        s.add("math", f"V_PP = 2·V_p = 2·{_volts(v_p)} = {_volts(2.0 * v_p)}")
        s.add("math", f"f = {eng(f, 'Hz')}")
        s.add("math", f"T = 1/f = {eng(t_per, 's')}")

    if setup.is_center_tap:
        s.add(
            "note",
            f"Orta uçlu sekonderin uçları arası (a–b) tepe değer 2·V_m = {_volts(2.0 * setup.amplitude)} olur.",
        )
    if analysis.pattern in ("BRIDGE", "CENTER_TAP"):
        s.add(
            "note",
            f"Çıkış dalgasının frekansı 2f = {eng(2.0 * f, 'Hz')} (her alternansta bir tepe).",
        )
    return s


def _alternans_section(title: str, intro: str, setup, pt, extra_text: Optional[str] = None) -> _Sec:
    s = _Sec(title)
    s.add("text", intro)
    if extra_text:
        s.add("text", extra_text)
    on_ids = [d.id for d in setup.diodes if pt.states.get(d.id) == "ON"]
    zener_ids = [d.id for d in setup.diodes if pt.states.get(d.id) == "ZENER"]
    off_ids = [d.id for d in setup.diodes if pt.states.get(d.id) == "OFF"]

    parts = []
    if on_ids:
        parts.append(f"{_and(on_ids)} iletimde")
    if zener_ids:
        parts.append(f"{_and(zener_ids)} ters iletimde (zener bölgesi)")
    if off_ids:
        parts.append(f"{_and(off_ids)} yalıtımda")
    s.add("text", "Diyot durumları: " + "; ".join(parts) + ".")

    # Eşdeğer devre cümlesi
    eq_parts = []
    for d in setup.diodes:
        st = pt.states.get(d.id, "OFF")
        if st == "OFF":
            eq_parts.append(f"{d.id} açık devre")
        elif st == "ZENER":
            eq_parts.append(f"{d.id} yerine V_Z = {_volts(d.params['v_z'])} kaynak")
        elif d.params["v_t"] == 0.0:
            eq_parts.append(f"{d.id} kısa devre")
        else:
            eq_parts.append(f"{d.id} yerine V_T = {_volts(d.params['v_t'])} kaynak")
    s.add("text", "Eşdeğer devrede " + ", ".join(eq_parts) + " konur.")

    # KVL / V_O sonucu
    if not on_ids and not zener_ids:
        s.add("math", f"v_in = {_volts(pt.v_in)} → akım geçmez ⇒ V_O = {_volts(pt.v_out)}")
    else:
        drop = abs(pt.v_in) - abs(pt.v_out)
        if abs(drop) > 1e-6 and len(setup.resistors) == 1 and setup.output_elem.id == setup.resistors[0].id:
            s.add("math", (
                f"v_in = {_volts(pt.v_in)} → toplam düşüm {_volts(drop)} ⇒ "
                f"V_O ({setup.output_elem.id}) = {_volts(pt.v_out)}"
            ))
        else:
            s.add("math", f"v_in = {_volts(pt.v_in)} ⇒ V_O ({setup.output_elem.id}) = {_volts(pt.v_out)}")
    # Adım özeti math satırının ilk ve son parçasını alır ("v_in = 9,3 V" gibi yanıltıcı
    # bir özet çıkıyordu); tek eşitlikli sonuç satırı özette doğru büyüklüğü gösterir.
    s.add("result", f"V_O = {_volts(pt.v_out)}")
    return s


def _build_clamper_sections(analysis) -> List[ExplanationSection]:
    """Kenetleme (clamper) devresi için kitap sırasıyla Türkçe anlatım bölümleri."""
    setup = analysis.setup
    cl = setup.clamper
    sm = analysis.summary
    info = sm.clamper
    d = cl.diode
    c = cl.capacitor
    r = cl.resistor
    bias = cl.bias_source
    sections: List[_Sec] = []

    # ── 1. Devreyi Tanıyalım ──
    s1 = _Sec("Devreyi Tanıyalım")
    s1.add(
        "text",
        "Bu devre bir kenetleme devresidir (clamper): giriş dalga şeklinin biçimini "
        "bozmadan DC seviyesini aşağı ya da yukarı kaydırır.",
    )
    shape_tr = _SHAPE_LABELS[setup.shape]
    sign = -1.0 if cl.source_reversed else 1.0
    if setup.shape == "SQUARE":
        v1 = sign * setup.v1
        v2 = sign * setup.v2
        src_desc = (
            f"Giriş kaynağı {setup.source.id}: {shape_tr} dalga, "
            f"seviyeler V₁ = {_volts(v1)} ve V₂ = {_volts(v2)}, "
            f"f = {eng(setup.frequency, 'Hz')}, periyot T = 1/f = {eng(setup.period, 's')}."
        )
    else:
        offset = sign * setup.offset
        off_txt = f", ofset {_volts(offset)}" if abs(offset) > 1e-12 else ""
        src_desc = (
            f"Giriş kaynağı {setup.source.id}: {shape_tr} dalga, "
            f"tepe değeri V_m = {_volts(setup.amplitude)}{off_txt}, "
            f"f = {eng(setup.frequency, 'Hz')}, periyot T = 1/f = {eng(setup.period, 's')}."
        )
    s1.add("text", src_desc)
    if cl.source_reversed:
        if setup.shape == "SQUARE":
            s1.add(
                "text",
                f"{setup.source.id} ters bağlı: giriş düğümündeki gerilim kaynak değerinin tersidir, "
                f"seviyeler {_volts(v1)} ve {_volts(v2)}.",
            )
        else:
            s1.add(
                "text",
                f"{setup.source.id} ters bağlı: giriş düğümündeki gerilim kaynak değerinin tersidir "
                f"(v_i = {MINUS}kaynak gerilimi).",
            )
    if bias is not None:
        s1.add(
            "text",
            f"Diyot kolu: {_diode_spec(d)} ve seri DC kaynak {bias.id} = {_volts(bias.value)} "
            f"(çıkıştan toprağa katkısı V_bias = {_volts(cl.v_bias)}).",
        )
    else:
        s1.add("text", f"Diyot kolu: {_diode_spec(d)} (seri DC kaynak yok).")
    s1.add(
        "text",
        f"Kondansatör {c.id} = {eng(c.value, 'F')}, yük direnci {r.id} = {eng(r.value, 'Ω')} "
        f"(τ = R·C = {eng(info.tau, 's')}). Çıkış gerilimi {sm.output_label}, "
        f"{ek(sm.output_id, 'in')} uçlarından alınır.",
    )
    s1.add(
        "note",
        "Kitap yöntemi: kondansatör yalıtım alternansında gerilimini korur (RC ≫ T). "
        "Düğüm gerilimleri ve akımlar iletim alternansı anındaki değerlerdir.",
    )
    sections.append(s1)

    # ── 2. Giriş Sinyalinin Büyüklükleri ──
    sections.append(_signal_quantities_section(analysis))

    # ── 3. İletim Koşulu ──
    s2 = _Sec("İletim Koşulu")
    if bias is not None:
        op = "+" if cl.diode_to_gnd else MINUS
        s2.add(
            "math",
            f"V_K = V_bias {op} V_T = {_volts(cl.v_bias)} {op} {_volts(cl.v_t)} = {_volts(cl.v_k)}",
        )
    else:
        if cl.v_t == 0.0:
            s2.add("math", f"V_K = {_volts(0.0)} (ideal diyot, seri kaynak yok)")
        elif cl.diode_to_gnd:
            s2.add("math", f"V_K = +V_T = {_volts(cl.v_k)}")
        else:
            s2.add("math", f"V_K = {MINUS}V_T = {_volts(cl.v_k)}")

    if cl.diode_to_gnd:
        s2.add(
            "text",
            f"{d.id} çıkıştan toprağa doğru bağlandığından v_i > V_K = {_volts(cl.v_k)} olduğunda "
            f"(üst alternans, v_i,max = {_volts(analysis.clamper_v_i_max)}) iletime geçer.",
        )
    else:
        s2.add(
            "text",
            f"{d.id} topraktan çıkışa doğru bağlandığından v_i < V_K = {_volts(cl.v_k)} olduğunda "
            f"(alt alternans, v_i,min = {_volts(analysis.clamper_v_i_min)}) iletime geçer.",
        )
    s2.add(
        "note",
        "İncelemeye diyotu iletime götüren alternanstan başlanır, çünkü V_C önce bulunmalıdır.",
    )
    if setup.shape != "SQUARE":
        s2.add(
            "note",
            f"{shape_tr.capitalize()} girişte kararlı hâlde diyot periyot boyunca yalıtımdadır; "
            "yalnızca tepe anında sınırda iletime geçer ve kondansatörü tazeler.",
        )
    sections.append(s2)

    # ── 3. İletim Alternansı ──
    s3 = _Sec("İletim Alternansı")
    diode_eq = f"{d.id} kısa devre" if cl.v_t == 0.0 else f"{d.id} yerine V_T = {_volts(cl.v_t)} kaynak"
    if bias is not None:
        s3.add(
            "text",
            f"Eşdeğer devrede {diode_eq} konur ve seri {bias.id} ({_volts(bias.value)}) kaynağı korunur; "
            f"çıkış V_O = V_K = {_volts(cl.v_k)} değerinde sabitlenir.",
        )
    else:
        s3.add(
            "text",
            f"Eşdeğer devrede {diode_eq} konur; çıkış V_O = V_K = {_volts(cl.v_k)} değerinde sabitlenir.",
        )
    s3.add(
        "math",
        f"KVL: v_i = V_C + V_O ⇒ V_C = v_i {MINUS} V_K = "
        f"{_volts(analysis.clamper_v_in_cond)} {MINUS} {paren(_volts(cl.v_k))} = {_volts(info.v_c)}",
    )
    if info.v_c_plus_side == "INPUT":
        s3.add(
            "text",
            f"V_C = {_volts(info.v_c)} (> 0) olduğundan {ek(c.id, 'in')} + ucu giriş tarafında, "
            "− ucu çıkış tarafındadır.",
        )
    else:
        s3.add(
            "text",
            f"V_C = {_volts(info.v_c)} (büyüklük {_volts(abs(info.v_c))}) olduğundan {ek(c.id, 'in')} "
            "+ ucu çıkış tarafında, − ucu giriş tarafındadır.",
        )
    # Tek eşitlikli sonuç satırı: WPF adım özeti ilk ve son parçayı gösterir.
    s3.add("result", f"V_O = {_volts(cl.v_k)}")
    sections.append(s3)

    # ── 4. Yalıtım Alternansı ──
    s4 = _Sec("Yalıtım Alternansı")
    s4.add("text", "Diyot yalıtımda; V_C'nin polaritesi korunur.")
    if setup.shape == "SQUARE":
        v_off = analysis.clamper_v_in_off
        v_out_off = v_off - info.v_c
        s4.add(
            "math",
            f"V_O = v_i {MINUS} V_C = {_volts(v_off)} {MINUS} {paren(_volts(info.v_c))} = {_volts(v_out_off)}",
        )
        s4.add("result", f"V_O = {_volts(v_out_off)}")
    else:
        s4.add(
            "text",
            "Diyot yalnızca tepe anında sınırda iletime geçer ve kondansatörü tazeler; "
            "tüm periyot boyunca V_O(t) = v_i(t) − V_C geçerlidir.",
        )
        s4.add(
            "math",
            f"V_O,max = v_i,max {MINUS} V_C = {_volts(analysis.clamper_v_i_max)} "
            f"{MINUS} {paren(_volts(info.v_c))} = {_volts(sm.v_out_max)}",
        )
        s4.add(
            "math",
            f"V_O,min = v_i,min {MINUS} V_C = {_volts(analysis.clamper_v_i_min)} "
            f"{MINUS} {paren(_volts(info.v_c))} = {_volts(sm.v_out_min)}",
        )
        s4.add("result", f"V_O,max = {_volts(sm.v_out_max)}")
        s4.add("result", f"V_O,min = {_volts(sm.v_out_min)}")
    sections.append(s4)

    # ── 5. Kontroller (kitabın 3 kriteri) ──
    s5 = _Sec("Kontroller (kitabın 3 kriteri)")
    for ch in info.checks:
        mark = "✓ " if ch.ok is True else ("✗ " if ch.ok is False else "– ")
        s5.add("check", f"{mark}{ch.name}: {ch.text}")
    # Adım özeti tek sonuç satırını gösterir; yoksa "3 kontrol tuttu" deyip uygulanmayan
    # kriteri de tutmuş sayıyordu. Sayım ok değerine göre yapılır (tek " = " kuralı: eşittir yok).
    n_ok = sum(1 for ch in info.checks if ch.ok is True)
    n_bad = sum(1 for ch in info.checks if ch.ok is False)
    n_na = sum(1 for ch in info.checks if ch.ok is None)
    parts = [f"{n_ok} kriter uygun ✓"]
    if n_bad:
        parts.append(f"{n_bad} kriter uymuyor ✗")
    if n_na:
        parts.append(f"{n_na} kriter uygulanmaz")
    s5.add("result", ", ".join(parts))
    sections.append(s5)

    # ── 6. Çıkış Dalga Şekli ──
    s6 = _Sec("Çıkış Dalga Şekli")
    dir_word = "aşağı" if info.shift == "DOWN" else "yukarı"
    s6.add(
        "text",
        f"Çıkış, girişin {_volts(abs(info.v_c))} {dir_word} kaymış hâlidir "
        f"(V_O,max = {_volts(sm.v_out_max)}, V_O,min = {_volts(sm.v_out_min)}).",
    )
    if info.rc_note:
        s6.add("note", info.rc_note)
    s6.add("text", "Bir periyot üzerinden sayısal ortalama (DC) çıkış gerilimi:")
    s6.add("math", f"V_DC (sayısal) = {_volts(sm.v_dc_numeric)}")
    s6.add("result", f"V_DC = {_volts(sm.v_dc_numeric)}")
    sections.append(s6)

    return [s.build() for s in sections if s.blocks]


_FILTER_RECTIFIER_NAMES = {
    "HALF_WAVE": "yarım dalga doğrultucu",
    "BRIDGE": "tam dalga (köprü) doğrultucu",
    "CENTER_TAP": "tam dalga (orta uçlu) doğrultucu",
}


def _build_filter_sections(analysis) -> List[ExplanationSection]:
    """Kondansatör filtreli doğrultucu (ripıl) için Türkçe anlatım bölümleri."""
    setup = analysis.setup
    fsetup = setup.filter
    sm = analysis.summary
    fi = sm.filter
    assert fsetup is not None and fi is not None

    cap = fsetup.capacitor
    load = fsetup.load
    sections: List[_Sec] = []

    # ── 1. Devreyi Tanıyalım ──
    s1 = _Sec("Devreyi Tanıyalım")
    shape_tr = _SHAPE_LABELS[setup.shape]
    if setup.shape == "SQUARE":
        src_desc = (
            f"Giriş kaynağı {setup.source.id}: {shape_tr} dalga, "
            f"seviyeler V₁ = {_volts(setup.v1)} ve V₂ = {_volts(setup.v2)}, "
            f"f = {eng(setup.frequency, 'Hz')}, periyot T = 1/f = {eng(setup.period, 's')}."
        )
    elif setup.is_center_tap:
        off_txt = f", ofset {_volts(setup.offset)}" if abs(setup.offset) > 1e-12 else ""
        src_desc = (
            f"Giriş kaynağı: {setup.source.id} orta uçlu trafonun sekonderi "
            f"(her yarı tepe değeri V_m = {_volts(setup.amplitude)}{off_txt}, "
            f"f = {eng(setup.frequency, 'Hz')}, periyot T = 1/f = {eng(setup.period, 's')})."
        )
    else:
        off_txt = f", ofset {_volts(setup.offset)}" if abs(setup.offset) > 1e-12 else ""
        src_desc = (
            f"Giriş kaynağı {setup.source.id}: {shape_tr} dalga, "
            f"tepe değeri V_m = {_volts(setup.amplitude)}{off_txt}, "
            f"f = {eng(setup.frequency, 'Hz')}, periyot T = 1/f = {eng(setup.period, 's')}."
        )
    s1.add("text", src_desc)
    s1.add("text", "Diyotlar: " + ", ".join(_diode_spec(d) for d in setup.diodes) + ".")
    s1.add(
        "text",
        f"Filtre kondansatörü {cap.id} = {eng(cap.value, 'F')}, yük direnci "
        f"{load.id} = {eng(load.value, 'Ω')} ile paralel bağlıdır "
        f"(τ = R_L·C = {eng(fi.tau, 's')}). Çıkış gerilimi {sm.output_label}, "
        f"{ek(sm.output_id, 'in')} uçlarından alınır.",
    )
    s1.add(
        "note",
        f"Düğüm gerilimleri pozitif tepe anındaki değerlerdir; tepede dV/dt = 0 olduğundan "
        f"{cap.id} akımı 0 A, gerilimi V_O,tepe = {_volts(fi.v_peak)} ve diyot akımı yük akımına eşittir.",
    )
    sections.append(s1)

    # ── 2. Giriş Sinyalinin Büyüklükleri ──
    sections.append(_signal_quantities_section(analysis))

    # ── 3. Eşik Gerilimi ──
    s3 = _Sec("Eşik Gerilimi")
    if analysis.path_threshold_expr:
        s3.add("text", "İletim yolundaki toplam eşik gerilimi:")
        s3.add("math", analysis.path_threshold_expr)
    else:
        s3.add("text", "Devredeki diyotların eşik gerilimleri:")
        for d in setup.diodes:
            s3.add("math", _diode_spec(d))
    sections.append(s3)

    # ── 4. Kondansatörsüz Çıkış ──
    s4 = _Sec("Kondansatörsüz Çıkış")
    rect_name = _FILTER_RECTIFIER_NAMES[fsetup.pattern]
    pol_word = "pozitif" if analysis.pattern_positive else "negatif"
    s4.add("text", f"Kondansatör açık kabul edildiğinde devre {pol_word} çıkışlı bir {rect_name}dur.")
    n_diodes = 2 if fsetup.pattern == "BRIDGE" else 1
    if (
        setup.shape == "SINE"
        and abs(setup.offset) <= 1e-12
        and not fsetup.diff_thresholds
        and abs(fi.v_peak) > 1e-9
    ):
        v_t = float(setup.diodes[0].params["v_t"])
        if analysis.pattern_positive:
            if v_t == 0.0:
                s4.add("math", f"V_O,tepe = V_m = {_volts(fi.v_peak)}")
            elif n_diodes == 1:
                s4.add(
                    "math",
                    f"V_O,tepe = V_m {MINUS} V_T = {_volts(setup.amplitude)} {MINUS} {_volts(v_t)} = {_volts(fi.v_peak)}",
                )
            else:
                s4.add(
                    "math",
                    f"V_O,tepe = V_m {MINUS} 2·V_T = {_volts(setup.amplitude)} {MINUS} 2·{_volts(v_t)} = {_volts(fi.v_peak)}",
                )
        else:
            if v_t == 0.0:
                s4.add("math", f"V_O,tepe = {MINUS}V_m = {_volts(fi.v_peak)}")
            elif n_diodes == 1:
                s4.add(
                    "math",
                    f"V_O,tepe = {MINUS}(V_m {MINUS} V_T) = {MINUS}({_volts(setup.amplitude)} {MINUS} {_volts(v_t)}) = {_volts(fi.v_peak)}",
                )
            else:
                s4.add(
                    "math",
                    f"V_O,tepe = {MINUS}(V_m {MINUS} 2·V_T) = {MINUS}({_volts(setup.amplitude)} {MINUS} 2·{_volts(v_t)}) = {_volts(fi.v_peak)}",
                )
    else:
        s4.add("math", f"V_O,tepe = {_volts(fi.v_peak)}")
    if fsetup.pattern == "HALF_WAVE":
        s4.add("math", f"f_r = f = {eng(fi.ripple_frequency, 'Hz')}")
    else:
        s4.add("math", f"f_r = 2·f = {eng(fi.ripple_frequency, 'Hz')}")
    s4.add("result", f"V_O,tepe = {_volts(fi.v_peak)}")
    sections.append(s4)

    # ── 5. Kondansatörün Dolması ve Boşalması ──
    s5 = _Sec("Kondansatörün Dolması ve Boşalması")
    s5.add(
        "text",
        f"Her tepe yakınında diyotlar iletime geçer ve {cap.id} kondansatörü V_O,tepe = {_volts(fi.v_peak)} "
        f"değerine kadar dolar. Tepe geçildikten sonra diyotlar yalıtıma girer; {cap.id}, "
        f"{load.id} yük direnci üzerinden τ = R_L·C zaman sabitesiyle üstel olarak boşalır.",
    )
    s5.add("math", f"τ = R_L·C = {eng(fi.r_l, 'Ω')}·{eng(fi.c, 'F')} = {eng(fi.tau, 's')}")
    t_r = 1.0 / fi.ripple_frequency
    if fi.conduction_ratio > 0.0:
        t_cond = fi.conduction_ratio * t_r
        pct_cond = 100.0 * fi.conduction_ratio
        s5.add(
            "text",
            f"Her dalgalılık periyodunda (T_r = 1/f_r = {eng(t_r, 's')}) iletim yalnızca "
            f"{eng(t_cond, 's')} (periyodun %{num(pct_cond)}) sürer; yükün çektiği enerji bu kısa "
            "aralıkta aktarıldığı için diyot akım darbeleri (i_D = i_R + C·dv/dt) yük akımından "
            "çok daha büyüktür.",
        )
    else:
        s5.add("text", "Giriş gerilimi diyot eşik gerilimini aşmadığından iletim oluşmaz.")
    s5.add("result", f"τ = {eng(fi.tau, 's')}")
    sections.append(s5)

    # ── 6. Dalgalılık (Ripıl) ──
    s6 = _Sec("Dalgalılık (Ripıl)")
    s6.add("math", f"V_O,max = {_volts(fi.v_max)},  V_O,min = {_volts(fi.v_min)}")
    s6.add("math", f"V_r (sayısal, tepeden tepeye) = V_O,max {MINUS} V_O,min = {_volts(fi.v_r)}")
    s6.add("math", f"Rf (sayısal) = V_r / |V_DC| = {num(fi.rf)} (%{num(100.0 * fi.rf)})")
    s6.add(
        "note",
        "Ders notları dalgalılık faktörünü tepeden tepeye V_r ile Rf = V_r / V_DC olarak tanımlar.",
    )
    if fi.book is not None:
        bk = fi.book
        s6.add(
            "math",
            f"V_r (kitap) = |V_O,tepe| / (f_r·R_L·C) = {_volts(abs(fi.v_peak))} / "
            f"({eng(fi.ripple_frequency, 'Hz')}·{eng(fi.r_l, 'Ω')}·{eng(fi.c, 'F')}) = {_volts(bk.v_r)}",
        )
        s6.add("math", f"Rf (kitap) = V_r / |V_DC| = {num(bk.rf)} (%{num(100.0 * bk.rf)})")
        if not bk.within_10pct:
            s6.add(
                "note",
                f"Ders notlarına göre bu formüller V_r tepe değerin en fazla %10'u olduğunda "
                f"geçerlidir; burada %{num(100.0 * bk.ratio)} olduğundan sayısal sonuç esas alınmalıdır.",
            )
        s6.add(
            "note",
            "Kitap formülü boşalmanın tüm dalgalılık periyodu boyunca doğrusal sürdüğünü varsayar; "
            "gerçekte boşalma üstel ve daha kısa olduğundan sayısal V_r daha küçük, sayısal V_DC daha büyüktür.",
        )
    else:
        if setup.shape != "SINE" or abs(setup.offset) > 1e-12:
            s6.add(
                "note",
                "Kitap dalgalılık formülleri yalnızca sıfır eksenli sinüs giriş için geçerlidir; "
                "bu devrede yalnızca sayısal sonuç verilir.",
            )
        elif fsetup.diff_thresholds:
            s6.add(
                "note",
                "Diyotların eşik gerilimleri farklı olduğundan tek V_T'li kitap dalgalılık formülleri "
                "uygulanmaz; yalnızca sayısal sonuç verilir.",
            )
        elif abs(fi.v_peak) <= 1e-9:
            s6.add("note", "Diyotlar iletime geçmediğinden kitap dalgalılık formülü uygulanmaz.")
        else:
            s6.add(
                "note",
                "Kitap formülü V_r ≥ |V_O,tepe| verdiğinden (f_r·R_L·C ≤ 1) yaklaşık formüller "
                "geçersizdir; yalnızca sayısal sonuç verilir.",
            )
    s6.add(
        "note",
        "Ders notlarında tepe değer V_T, doğrultulmuş tepe değer V_D ile gösterilir; "
        "bu programda V_T diyotun eşik gerilimi olduğundan V_m ve V_O,tepe kullanılır.",
    )
    s6.add("result", f"V_r = {_volts(fi.v_r)}")
    sections.append(s6)

    # ── 7. Ortalama (DC) Değer ──
    s7 = _Sec("Ortalama (DC) Değer")
    s7.add("text", "Kararlı hâlde bir periyot üzerinden sayısal ortalama (DC) çıkış gerilimi:")
    s7.add("math", f"V_DC (sayısal) = {_volts(fi.v_dc)}")
    if fi.book is not None:
        s7.add(
            "math",
            f"V_DC (kitap) = (1 {MINUS} 1/(2·f_r·R_L·C))·V_O,tepe = {_volts(fi.book.v_dc)}",
        )
    s7.add("result", f"V_DC = {_volts(fi.v_dc)}")
    sections.append(s7)

    # ── 8. Çıkış Dalga Şekli ──
    s8 = _Sec("Çıkış Dalga Şekli")
    s8.add(
        "text",
        f"Çıkış gerilimi kararlı hâlde {_volts(fi.v_min)} ile {_volts(fi.v_max)} arasında dalgalanır "
        f"(V_r = {_volts(fi.v_r)}, V_DC = {_volts(fi.v_dc)}); her tepede {cap.id} dolar, arada "
        f"{load.id} üzerinden üstel olarak boşalır.",
    )
    sections.append(s8)

    return [s.build() for s in sections if s.blocks]


def build_waveform_sections(analysis) -> List[ExplanationSection]:
    """WaveformAnalysis → kitap sırasıyla Türkçe ExplanationSection listesi."""
    setup = analysis.setup
    if setup.clamper is not None and analysis.summary.clamper is not None:
        return _build_clamper_sections(analysis)
    if setup.filter is not None and analysis.summary.filter is not None:
        return _build_filter_sections(analysis)
    sm = analysis.summary
    sections: List[_Sec] = []

    # ── 1. Devreyi Tanıyalım ──
    s1 = _Sec("Devreyi Tanıyalım")
    shape_tr = _SHAPE_LABELS[setup.shape]
    if setup.shape == "SQUARE":
        src_desc = (
            f"Giriş kaynağı {setup.source.id}: {shape_tr} dalga, "
            f"seviyeler V₁ = {_volts(setup.v1)} ve V₂ = {_volts(setup.v2)}, "
            f"f = {eng(setup.frequency, 'Hz')}, periyot T = 1/f = {eng(setup.period, 's')}."
        )
    elif setup.is_center_tap:
        off_txt = f", ofset {_volts(setup.offset)}" if abs(setup.offset) > 1e-12 else ""
        src_desc = (
            f"Giriş kaynağı: {setup.source.id} orta uçlu trafonun sekonderi "
            f"(her yarı tepe değeri V_m = {_volts(setup.amplitude)}{off_txt}, "
            f"f = {eng(setup.frequency, 'Hz')}, periyot T = 1/f = {eng(setup.period, 's')})."
        )
    else:
        off_txt = f", ofset {_volts(setup.offset)}" if abs(setup.offset) > 1e-12 else ""
        src_desc = (
            f"Giriş kaynağı {setup.source.id}: {shape_tr} dalga, "
            f"tepe değeri V_m = {_volts(setup.amplitude)}{off_txt}, "
            f"f = {eng(setup.frequency, 'Hz')}, periyot T = 1/f = {eng(setup.period, 's')}."
        )
    s1.add("text", src_desc)
    s1.add("text", "Diyotlar: " + ", ".join(_diode_spec(d) for d in setup.diodes) + ".")
    if setup.dc_sources:
        dcs = ", ".join(f"{v.id} = {_volts(v.value)}" for v in setup.dc_sources)
        s1.add("text", f"Sabit DC kaynaklar: {dcs}.")
    s1.add("text", f"Çıkış gerilimi {sm.output_label}, {ek(sm.output_id, 'in')} uçlarından alınır.")
    s1.add("note", "Düğüm gerilimleri pozitif tepe anındaki değerlerdir; eleman akımları da aynı an için verilmiştir.")
    sections.append(s1)

    # ── 2. Giriş Sinyalinin Büyüklükleri ──
    sections.append(_signal_quantities_section(analysis))

    # ── 3. Eşik Gerilimi ──
    s2 = _Sec("Eşik Gerilimi")
    if analysis.path_threshold_expr:
        s2.add("text", "İletim yolundaki toplam eşik gerilimi:")
        s2.add("math", analysis.path_threshold_expr)
    else:
        s2.add("text", "Devredeki diyotların eşik gerilimleri:")
        for d in setup.diodes:
            s2.add("math", _diode_spec(d))
    sections.append(s2)

    # ── 4. Pozitif Alternans ──
    pos_extra: Optional[str] = None
    neg_extra: Optional[str] = None
    if analysis.pattern == "CENTER_TAP" and analysis.center_tap_diodes is not None:
        d_a, d_b = analysis.center_tap_diodes
        load_id = setup.output_elem.id
        pos_intro = (
            f"Pozitif alternansın tepe anında (her yarı v_in = {_volts(analysis.pos_peak.v_in)}; "
            f"a ucu +, b ucu {MINUS}):"
        )
        neg_intro = (
            f"Negatif alternansın tepe anında (her yarı v_in = {_volts(analysis.neg_peak.v_in)}; "
            f"b ucu +, a ucu {MINUS}):"
        )
        if analysis.pos_peak.states.get(d_a.id) == "ON":
            pos_extra = (
                f"a ucu pozitif olduğundan {d_a.id} iletimde, {d_b.id} yalıtımdadır; "
                f"akım {load_id} yükünden tek yönde geçer."
            )
        elif analysis.pos_peak.states.get(d_b.id) == "ON":
            pos_extra = (
                f"b ucu negatif olduğundan {d_b.id} iletimde, {d_a.id} yalıtımdadır; "
                f"akım {load_id} yükünden tek yönde geçer."
            )
        if analysis.neg_peak.states.get(d_b.id) == "ON":
            neg_extra = (
                f"b ucu pozitif olduğundan {d_b.id} iletimde, {d_a.id} yalıtımdadır; "
                f"akım {load_id} yükünden yine aynı yönde geçer."
            )
        elif analysis.neg_peak.states.get(d_a.id) == "ON":
            neg_extra = (
                f"a ucu negatif olduğundan {d_a.id} iletimde, {d_b.id} yalıtımdadır; "
                f"akım {load_id} yükünden yine aynı yönde geçer."
            )
    else:
        pos_intro = (
            f"Pozitif alternansın tepe anında (v_in = {_volts(analysis.pos_peak.v_in)}):"
            if setup.shape != "SQUARE"
            else f"Üst seviyede (v_in = {_volts(analysis.pos_peak.v_in)}):"
        )
        neg_intro = (
            f"Negatif alternansın tepe anında (v_in = {_volts(analysis.neg_peak.v_in)}):"
            if setup.shape != "SQUARE"
            else f"Alt seviyede (v_in = {_volts(analysis.neg_peak.v_in)}):"
        )
    sections.append(_alternans_section("Pozitif Alternans", pos_intro, setup, analysis.pos_peak, pos_extra))

    # ── 5. Negatif Alternans ──
    sections.append(_alternans_section("Negatif Alternans", neg_intro, setup, analysis.neg_peak, neg_extra))

    # ── 5. İletim Aralığı (SINE/TRIANGLE) veya Kare Dalga Seviyeleri (SQUARE) ──
    if setup.shape == "SQUARE" and sm.levels:
        s5 = _Sec("Kare Dalga Seviyeleri")
        s5.add("text", "Kare dalga iki sabit seviyeden oluşur; her seviyedeki çıkış gerilimi V_O ve diyot durumları:")
        for idx, lv in enumerate(sm.levels, 1):
            st_txt = ", ".join(f"{did} {_STATE_LABELS[st]}" for did, st in lv.states.items())
            s5.add("math", f"{idx}. yarı periyot: v_in = {_volts(lv.v_in)} ⇒ V_O = {_volts(lv.v_out)}  ({st_txt})")
        # Özet için her seviyenin tek eşitlikli sonucu (yukarıdaki nedenle).
        for idx, lv in enumerate(sm.levels, 1):
            s5.add("result", f"{idx}. yarı periyot V_O = {_volts(lv.v_out)}")
        sections.append(s5)
    else:
        s5 = _Sec("İletim Aralığı")
        if sm.conduction_angle_deg is not None and analysis.conduction_threshold_v is not None:
            v_th = analysis.conduction_threshold_v
            t_on = analysis.conduction_time_s or 0.0
            half_txt = "negatif" if analysis.conduction_in_neg_half else "pozitif"
            s5.add("text", (
                f"Diyotlar {half_txt} alternansta |v_in| eşik gerilimini ({_volts(v_th)}) "
                "aştığında iletime geçer:"
            ))
            if setup.shape == "SINE":
                s5.add("math", (
                    f"θ = arcsin({_volts(v_th)} / {_volts(setup.amplitude)}) = "
                    f"{num(sm.conduction_angle_deg)}°   (t = {eng(t_on, 's')})"
                ))
            else:
                s5.add("math", (
                    f"|v_in| = {_volts(v_th)} ⇒ t = {eng(t_on, 's')} "
                    f"(periyodun {num(sm.conduction_angle_deg)}° konumu)"
                ))
        else:
            s5.add("text", "Giriş gerilimi eşik gerilimini aşmadığından diyotlar periyot boyunca yalıtımdadır.")
        sections.append(s5)

    # ── 6. Çıkış Değerleri ──
    s6 = _Sec("Çıkış Değerleri")
    s6.add("math", f"V_O,max = {_volts(sm.v_out_max)}")
    s6.add("math", f"V_O,min = {_volts(sm.v_out_min)}")
    s6.add("result", f"Çıkış gerilimi {sm.output_label}: en büyük {_volts(sm.v_out_max)}, en küçük {_volts(sm.v_out_min)}.")
    sections.append(s6)

    # ── 8. Ortalama (DC) Değer ──
    s7 = _Sec("Ortalama (DC) Değer")
    s7.add("text", "Bir periyot üzerinden sayısal ortalama (DC) çıkış gerilimi:")
    s7.add("math", f"V_DC (sayısal) = {_volts(sm.v_dc_numeric)}")
    if sm.book_formula is not None:
        s7.add("text", f"Kitap formülü ({sm.book_formula.name.lower()}):")
        s7.add("math", sm.book_formula.text)
        if analysis.pattern == "CENTER_TAP":
            s7.add(
                "note",
                "Kitap tam dalga doğrultucularda 2·V_T düşer; orta uçlu devrede her alternansta "
                "yalnızca bir diyot iletimde olduğundan doğrusu V_T'dir.",
            )
        s7.add("note", (
            "Kitap formülü tüm yarım periyot boyunca iletim varsayar; sayısal ortalama değer, "
            "iletim θ açısında başladığı için biraz daha düşüktür."
        ))
    elif analysis.pattern == "CENTER_TAP" and analysis.center_tap_diff_thresholds and analysis.center_tap_diodes:
        d_a, d_b = analysis.center_tap_diodes
        s7.add(
            "note",
            f"İki diyotun eşik gerilimleri farklı olduğundan ({d_a.id}: {_volts(d_a.params['v_t'])}, "
            f"{d_b.id}: {_volts(d_b.params['v_t'])}) tek V_T'li kitap formülü uygulanmaz; "
            "yalnızca sayısal V_DC verilir.",
        )
    s7.add("result", f"V_DC = {_volts(sm.v_dc_numeric)}")
    sections.append(s7)

    # ── 9. Çıkış Dalga Şekli ──
    s8 = _Sec("Çıkış Dalga Şekli")
    if analysis.pattern == "HALF_WAVE":
        pol = "pozitif" if analysis.pattern_positive else "negatif"
        s8.add("text", (
            f"Çıkış, giriş sinüsünün yalnızca {pol} alternanslarını geçiren ve diğer yarı periyotta "
            f"sıfırda kalan yarım dalga doğrultulmuş bir işarettir (tepe {_volts(sm.v_out_max if analysis.pattern_positive else sm.v_out_min)})."
        ))
    elif analysis.pattern in ("BRIDGE", "CENTER_TAP"):
        pol = "pozitif" if analysis.pattern_positive else "negatif"
        s8.add("text", (
            f"Çıkış, giriş sinüsünün her iki alternansını da {pol} yöne çeviren tam dalga doğrultulmuş "
            f"bir işarettir (tepe {_volts(sm.v_out_max if analysis.pattern_positive else sm.v_out_min)})."
        ))
    elif setup.shape == "SQUARE" and sm.levels:
        s8.add("text", (
            f"Çıkış, her periyotta {_volts(sm.levels[0].v_out)} ile {_volts(sm.levels[1].v_out)} "
            "seviyeleri arasında gidip gelen kare dalga biçimindedir."
        ))
    else:
        s8.add("text", (
            f"Çıkış dalga şekli {_volts(sm.v_out_min)} ile {_volts(sm.v_out_max)} aralığında "
            "periyodik olarak değişir ve diyotların yalıtımda kaldığı aralıklarda kırpılır."
        ))
    sections.append(s8)

    return [s.build() for s in sections if s.blocks]
