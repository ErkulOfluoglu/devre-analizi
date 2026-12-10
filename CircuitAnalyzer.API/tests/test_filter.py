"""
Faz 4c-4 — Doğrultucu sonrası kondansatörlü filtre (dalgalılık / ripıl) testleri.

Ders notları s. 275 orakılları ve uç durumlar:
  - Orta uçlu, yarım dalga ve köprü doğrultucular (Si, 10 V tepe ve 12 V RMS)
  - Panel frekans geçersiz kılma (frequency=100)
  - Küçük (1 nF → filtresiz V_DC) ve büyük (1 F → neredeyse düz DC) sığalar
  - Ters diyotlu negatif çıkış ve orta ucu topraklı olmayan (T1 1 5 0) bağlantılar
  - Karışık eşikli (Si + Ge) doğrultucu (yalnızca sayısal, kitap formülü yok)
  - Kare ve üçgen dalga girişleri (yalnızca sayısal)
  - Kapı reddi (seri direnç, seri bobin, varikap) ve 6 kenetleme (clamper) probu
  - Anlatım bölümleri, tek '=' kuralı, tuval anlık görüntüsü (I_C = 0, V_C = V_O,tepe),
    gizli kimlik sızıntısı yok, yapay zekâ bilinen değerleri
"""

import json
import math

import pytest

from llm.assistant import build_messages, known_values
from models.request import AnalysisMode, AnalysisType
from parser.netlist_parser import parse_netlist
from solver.circuit_solver import solve_circuit

GND = "\n* GND1 - Referans toprak"

CT_100U = (
    "T1 1 0 2 CENTERTAP SINE(0 10 50)\n"
    "D1 1 3 SI\n"
    "D2 2 3 SI\n"
    "R1 3 0 1k\n"
    "C1 3 0 100u"
)
HW_100U = (
    "V1 1 0 SINE(0 10 50)\n"
    "D1 1 2 SI\n"
    "R1 2 0 1k\n"
    "C1 2 0 100u"
)
BR_100U = (
    "V1 1 2 SINE(0 10 50)\n"
    "D1 1 3 SI\n"
    "D2 2 3 SI\n"
    "D3 0 1 SI\n"
    "D4 0 2 SI\n"
    "R1 3 0 1k\n"
    "C1 3 0 100u"
)
BR_RMS_470U = (
    "V1 1 2 SINE(0 12 50) RMS\n"
    "D1 1 3 SI\n"
    "D2 2 3 SI\n"
    "D3 0 1 SI\n"
    "D4 0 2 SI\n"
    "R1 3 0 1k\n"
    "C1 3 0 470u"
)
CT_REV_100U = (
    "T1 1 0 2 CENTERTAP SINE(0 10 50)\n"
    "D1 3 1 SI\n"
    "D2 3 2 SI\n"
    "R1 3 0 1k\n"
    "C1 3 0 100u"
)
CT_BOTTOM_GND_100U = (
    "T1 1 5 0 CENTERTAP SINE(0 10 50)\n"
    "D1 1 3 SI\n"
    "D2 0 3 SI\n"
    "R1 3 5 1k\n"
    "C1 3 5 100u"
)
CT_SI_GE_100U = (
    "T1 1 0 2 CENTERTAP SINE(0 10 50)\n"
    "D1 1 3 SI\n"
    "D2 2 3 GE\n"
    "R1 3 0 1k\n"
    "C1 3 0 100u"
)


def analyze(client, netlist, analysis_type="WAVEFORM", mode="AC_TIME", status=200, **extra):
    body = {"netlist": netlist + GND, "mode": mode, "analysis_type": analysis_type}
    body.update(extra)
    r = client.post("/analyze", json=body)
    assert r.status_code == status, r.text
    return r.json()


def expl_text(d):
    parts = []
    for s in d["results"]["explanation"]:
        parts.append(s["title"])
        parts += [b["text"] for b in s["blocks"]]
    return "\n".join(parts)


def section_by_title(d, title):
    for s in d["results"]["explanation"]:
        if s["title"] == title:
            return "\n".join(b["text"] for b in s["blocks"])
    raise AssertionError(f"'{title}' bölümü bulunamadı")


def all_strings(obj):
    if isinstance(obj, str):
        yield obj
    elif isinstance(obj, dict):
        for k, v in obj.items():
            yield str(k)
            yield from all_strings(v)
    elif isinstance(obj, list):
        for v in obj:
            yield from all_strings(v)


def exact_sine_ode(vm, drop, f, r_l, c, full_wave=True):
    """
    Bağımsız kesin ODE referansı: iletim bitişi i_D = i_R + C·u'(t_off) = 0,
    yeniden iletim u(t_on) = u(t_off)·exp(−(t_on − t_off)/(R_L·C)).
    """
    tau = r_l * c
    T = 1.0 / f
    Tr = 0.5 * T if full_wave else T
    w = 2.0 * math.pi * f

    def u(t):
        s = abs(math.sin(w * t)) if full_wave else max(0.0, math.sin(w * t))
        return max(0.0, vm * s - drop)

    def du(t):
        return vm * w * math.cos(w * t)

    t_zero = (math.pi - math.asin(drop / vm)) / w
    lo, hi = 0.25 * T, t_zero
    for _ in range(80):
        mid = 0.5 * (lo + hi)
        if du(mid) + u(mid) / tau > 0.0:
            lo = mid
        else:
            hi = mid
    t_off = 0.5 * (lo + hi)
    v_off = u(t_off)

    t_rise = Tr + math.asin(drop / vm) / w
    lo, hi = t_rise, Tr + 0.25 * T
    if u(lo) >= v_off * math.exp(-(lo - t_off) / tau):
        t_on = lo
    else:
        for _ in range(80):
            mid = 0.5 * (lo + hi)
            if u(mid) < v_off * math.exp(-(mid - t_off) / tau):
                lo = mid
            else:
                hi = mid
        t_on = 0.5 * (lo + hi)

    v_min = v_off * math.exp(-(t_on - t_off) / tau)
    v_max = vm - drop
    v_r = v_max - v_min
    a, b = w * (t_on - Tr), w * t_off
    int_decay = tau * (v_off - v_min)
    int_charge = (vm * (-math.cos(b) + math.cos(a)) - drop * (b - a)) / w
    v_dc = (int_decay + int_charge) / Tr
    return v_max, v_min, v_r, v_dc


# ── Ana sinüs orakılları ──────────────────────────────────

def test_filter_center_tap_100u_oracle(client):
    d = analyze(client, CT_100U)
    wf = d["waveform"]
    assert wf is not None
    assert wf["book_formula"] is None
    assert wf["conduction_angle_deg"] is None
    assert wf["clamper"] is None
    assert wf["levels"] is None

    fl = wf["filter"]
    assert fl is not None
    assert fl["capacitor_id"] == "C1"
    assert fl["load_id"] == "R1"
    assert fl["c"] == pytest.approx(100e-6, rel=1e-6)
    assert fl["r_l"] == pytest.approx(1000.0, rel=1e-6)
    assert fl["tau"] == pytest.approx(0.1, rel=1e-6)
    assert fl["ripple_frequency"] == pytest.approx(100.0, rel=1e-6)
    assert fl["drop"] == pytest.approx(0.7, abs=1e-6)
    assert fl["v_peak"] == pytest.approx(9.3, abs=1e-6)

    vmax, vmin, vr, vdc = exact_sine_ode(10.0, 0.7, 50.0, 1000.0, 100e-6, full_wave=True)
    assert fl["v_max"] == pytest.approx(vmax, abs=1e-4)
    assert fl["v_min"] == pytest.approx(vmin, abs=1e-4)
    assert fl["v_r"] == pytest.approx(vr, abs=1e-4)
    assert fl["v_dc"] == pytest.approx(vdc, abs=1e-4)
    assert fl["rf"] == pytest.approx(vr / vdc, rel=1e-4)
    assert 0.05 < fl["conduction_ratio"] < 0.25

    assert wf["v_out_max"] == pytest.approx(fl["v_max"], abs=1e-6)
    assert wf["v_out_min"] == pytest.approx(fl["v_min"], abs=1e-6)
    assert wf["v_dc_numeric"] == pytest.approx(fl["v_dc"], abs=1e-6)

    bk = fl["book"]
    assert bk is not None
    assert bk["v_r"] == pytest.approx(0.93, rel=1e-4)
    assert bk["v_dc"] == pytest.approx(8.835, rel=1e-4)
    assert bk["rf"] == pytest.approx(0.93 / 8.835, rel=1e-4)
    assert bk["ratio"] == pytest.approx(0.10, rel=1e-4)
    assert bk["within_10pct"] is True

    # Sayısal V_r < kitap V_r ve sayısal V_DC > kitap V_DC
    assert fl["v_r"] < bk["v_r"]
    assert fl["v_dc"] > bk["v_dc"]

    # Kararlı hâl periyodikliği: t=0 anı 0 V değil, 1. ve 2. periyot birebir aynı
    assert wf["v_out"][0] > 8.5
    assert wf["v_out"][:200] == pytest.approx(wf["v_out"][200:], abs=1e-5)

    # Diyotlar yalnızca şarj darbelerinde ON
    assert len(wf["diodes"]) == 2
    for tr in wf["diodes"]:
        on_dur = sum(iv["t_end"] - iv["t_start"] for iv in tr["intervals"] if iv["state"] == "ON")
        assert 0.001 < on_dur < 0.006  # 2 periyotta 2 kısa şarj darbesi

    # Tuval anlık görüntüsü: I_C1 = 0, V_C1 = V_O,tepe = 9,3 V, I_D1 = I_R1 = 9,3 mA
    assert d["results"]["node_voltages"]["3"]["value"] == pytest.approx(9.3, abs=1e-6)
    assert d["results"]["element_currents"]["C1"]["value"] == pytest.approx(0.0, abs=1e-12)
    assert d["results"]["element_currents"]["R1"]["value"] == pytest.approx(9.3e-3, abs=1e-6)
    assert d["results"]["element_currents"]["D1"]["value"] == pytest.approx(9.3e-3, abs=1e-6)

    # Anlatım kontrolü
    titles = [s["title"] for s in d["results"]["explanation"]]
    assert titles == [
        "Devreyi Tanıyalım",
        "Giriş Sinyalinin Büyüklükleri",
        "Eşik Gerilimi",
        "Kondansatörsüz Çıkış",
        "Kondansatörün Dolması ve Boşalması",
        "Dalgalılık (Ripıl)",
        "Ortalama (DC) Değer",
        "Çıkış Dalga Şekli",
    ]
    txt = expl_text(d)
    assert "filtre kondansatörü" in txt.lower()
    assert "0,636" not in txt
    assert "0,318" not in txt
    assert "arcsin" not in txt
    assert "en fazla %10'u olduğunda geçerlidir" not in txt
    notation_note = (
        "Ders notlarında tepe değer V_T, doğrultulmuş tepe değer V_D ile gösterilir; "
        "bu programda V_T diyotun eşik gerilimi olduğundan V_m ve V_O,tepe kullanılır."
    )
    assert txt.count(notation_note) == 1
    assert "tepeden tepeye V_r ile Rf = V_r / V_DC" in txt
    for s in d["results"]["explanation"]:
        for b in s["blocks"]:
            if b["kind"] == "result":
                assert b["text"].count(" = ") <= 1, b["text"]

    leaks = [s for s in all_strings(d) if "T1__B" in s or "Vct_" in s or "Vdiode" in s]
    assert not leaks
    json.dumps(d, allow_nan=False)


def test_filter_half_wave_100u_oracle_and_10pct_note(client):
    d = analyze(client, HW_100U)
    fl = d["waveform"]["filter"]
    assert fl["ripple_frequency"] == pytest.approx(50.0, rel=1e-6)
    assert fl["drop"] == pytest.approx(0.7, abs=1e-6)

    vmax, vmin, vr, vdc = exact_sine_ode(10.0, 0.7, 50.0, 1000.0, 100e-6, full_wave=False)
    assert fl["v_max"] == pytest.approx(vmax, abs=1e-4)
    assert fl["v_min"] == pytest.approx(vmin, abs=1e-4)
    assert fl["v_r"] == pytest.approx(vr, abs=1e-4)
    assert fl["v_dc"] == pytest.approx(vdc, abs=1e-4)

    bk = fl["book"]
    assert bk is not None
    assert bk["v_r"] == pytest.approx(1.86, rel=1e-4)
    assert bk["v_dc"] == pytest.approx(8.37, rel=1e-4)
    assert bk["rf"] == pytest.approx(1.86 / 8.37, rel=1e-4)
    assert bk["ratio"] == pytest.approx(0.20, rel=1e-4)
    assert bk["within_10pct"] is False
    assert fl["v_r"] < bk["v_r"]
    assert fl["v_dc"] > bk["v_dc"]

    rip = section_by_title(d, "Dalgalılık (Ripıl)")
    assert (
        "Ders notlarına göre bu formüller V_r tepe değerin en fazla %10'u olduğunda geçerlidir; "
        "burada %20 olduğundan sayısal sonuç esas alınmalıdır."
    ) in rip


def test_filter_bridge_10v_oracle(client):
    d = analyze(client, BR_100U)
    fl = d["waveform"]["filter"]
    assert fl["ripple_frequency"] == pytest.approx(100.0, rel=1e-6)
    assert fl["drop"] == pytest.approx(1.4, abs=1e-6)
    assert fl["v_peak"] == pytest.approx(8.6, abs=1e-6)

    vmax, vmin, vr, vdc = exact_sine_ode(10.0, 1.4, 50.0, 1000.0, 100e-6, full_wave=True)
    assert fl["v_max"] == pytest.approx(vmax, abs=1e-4)
    assert fl["v_min"] == pytest.approx(vmin, abs=1e-4)
    assert fl["v_r"] == pytest.approx(vr, abs=1e-4)
    assert fl["v_dc"] == pytest.approx(vdc, abs=1e-4)

    bk = fl["book"]
    assert bk is not None
    assert bk["v_r"] == pytest.approx(0.86, rel=1e-4)
    assert bk["v_dc"] == pytest.approx(8.17, rel=1e-4)
    assert bk["rf"] == pytest.approx(0.86 / 8.17, rel=1e-4)
    assert bk["within_10pct"] is True
    assert fl["v_r"] < bk["v_r"]
    assert fl["v_dc"] > bk["v_dc"]

    # Köprü anlık görüntüsü: I_C1 = 0, iletimdeki iki diyot da I_R = 8,6 mA taşır
    assert d["results"]["element_currents"]["C1"]["value"] == pytest.approx(0.0, abs=1e-12)
    assert d["results"]["node_voltages"]["3"]["value"] == pytest.approx(8.6, abs=1e-6)
    assert d["results"]["element_currents"]["D1"]["value"] == pytest.approx(8.6e-3, abs=1e-6)
    assert d["results"]["element_currents"]["D4"]["value"] == pytest.approx(8.6e-3, abs=1e-6)


def test_filter_center_tap_frequency_override_100hz(client):
    d = analyze(client, CT_100U, frequency=100)
    fl = d["waveform"]["filter"]
    assert d["waveform"]["frequency"] == pytest.approx(100.0)
    assert fl["ripple_frequency"] == pytest.approx(200.0)

    vmax, vmin, vr, vdc = exact_sine_ode(10.0, 0.7, 100.0, 1000.0, 100e-6, full_wave=True)
    assert fl["v_max"] == pytest.approx(vmax, abs=1e-4)
    assert fl["v_min"] == pytest.approx(vmin, abs=0.003)
    assert fl["v_r"] == pytest.approx(vr, abs=0.003)
    assert fl["v_dc"] == pytest.approx(vdc, abs=0.003)
    # 100 Hz'de tepe-başlangıç yaklaşımıyla da 0,003 V içinde uyumlu
    assert fl["v_min"] == pytest.approx(8.8871, abs=0.003)
    assert fl["v_r"] == pytest.approx(0.4129, abs=0.003)
    assert fl["v_dc"] == pytest.approx(9.0984, abs=0.003)

    bk = fl["book"]
    assert bk is not None
    assert bk["v_r"] == pytest.approx(0.465, rel=1e-4)
    assert bk["v_dc"] == pytest.approx(9.0675, rel=1e-4)
    assert any("Frekans alanındaki 100 Hz kullanıldı" in e for e in d["errors"])


def test_filter_center_tap_1nf_matches_unfiltered_no_book(client):
    net = CT_100U.replace("100u", "1n")
    d = analyze(client, net)
    fl = d["waveform"]["filter"]
    assert fl["book"] is None
    assert fl["v_dc"] == pytest.approx(5.6818, abs=0.003)
    assert d["waveform"]["v_dc_numeric"] == pytest.approx(5.6818, abs=0.003)


def test_filter_center_tap_1f_nearly_flat_dc(client):
    net = CT_100U.replace("100u", "1")
    d = analyze(client, net)
    fl = d["waveform"]["filter"]
    assert fl["v_max"] == pytest.approx(9.3, abs=1e-4)
    assert fl["v_min"] == pytest.approx(9.3, abs=0.001)
    assert fl["v_r"] < 0.001
    assert fl["v_dc"] == pytest.approx(9.3, abs=0.001)
    assert fl["book"] is not None
    assert fl["book"]["v_r"] < 0.001


def test_filter_bridge_12v_rms_470u_oracle(client):
    d = analyze(client, BR_RMS_470U)
    fl = d["waveform"]["filter"]
    vm = 12.0 * math.sqrt(2.0)
    vmax, vmin, vr, vdc = exact_sine_ode(vm, 1.4, 50.0, 1000.0, 470e-6, full_wave=True)

    assert fl["v_max"] == pytest.approx(15.5706, abs=0.003)
    assert fl["v_min"] == pytest.approx(15.2625, abs=0.003)
    assert fl["v_r"] == pytest.approx(0.3081, abs=0.003)
    assert fl["v_dc"] == pytest.approx(15.4192, abs=0.003)
    assert fl["v_min"] == pytest.approx(vmin, abs=1e-4)
    assert fl["v_dc"] == pytest.approx(vdc, abs=1e-4)

    bk = fl["book"]
    assert bk is not None
    assert bk["v_r"] == pytest.approx(vmax / (100.0 * 1000.0 * 470e-6), rel=1e-4)
    assert bk["v_dc"] == pytest.approx((1.0 - 1.0 / (2.0 * 100.0 * 1000.0 * 470e-6)) * vmax, rel=1e-4)
    assert bk["rf"] == pytest.approx(bk["v_r"] / bk["v_dc"], rel=1e-4)
    assert bk["within_10pct"] is True
    assert fl["v_r"] < bk["v_r"]
    assert fl["v_dc"] > bk["v_dc"]


def test_filter_center_tap_reversed_diodes_mirrored(client):
    d_pos = analyze(client, CT_100U)
    d_neg = analyze(client, CT_REV_100U)
    fp = d_pos["waveform"]["filter"]
    fn = d_neg["waveform"]["filter"]

    assert fn["v_peak"] == pytest.approx(-fp["v_peak"], abs=1e-6)
    assert fn["v_max"] == pytest.approx(-fp["v_min"], abs=1e-6)
    assert fn["v_min"] == pytest.approx(-fp["v_max"], abs=1e-6)
    assert fn["v_r"] == pytest.approx(fp["v_r"], abs=1e-6)
    assert fn["v_dc"] == pytest.approx(-fp["v_dc"], abs=1e-6)
    assert fn["rf"] == pytest.approx(fp["rf"], abs=1e-6)

    assert fn["book"] is not None
    assert fn["book"]["v_r"] == pytest.approx(fp["book"]["v_r"], rel=1e-4)
    assert fn["book"]["v_dc"] == pytest.approx(-fp["book"]["v_dc"], rel=1e-4)
    assert fn["book"]["rf"] == pytest.approx(fp["book"]["rf"], rel=1e-4)
    assert fn["book"]["ratio"] == pytest.approx(fp["book"]["ratio"], rel=1e-4)
    assert fn["book"]["within_10pct"] is True

    # Anlık görüntü: V(3) = −9,3 V, I_C1 = 0
    assert d_neg["results"]["node_voltages"]["3"]["value"] == pytest.approx(-9.3, abs=1e-6)
    assert d_neg["results"]["element_currents"]["C1"]["value"] == pytest.approx(0.0, abs=1e-12)


def test_filter_center_tap_bottom_grounded_matches_row1(client):
    d1 = analyze(client, CT_100U)
    d2 = analyze(client, CT_BOTTOM_GND_100U)
    f1 = d1["waveform"]["filter"]
    f2 = d2["waveform"]["filter"]

    assert f2["v_max"] == pytest.approx(f1["v_max"], abs=1e-6)
    assert f2["v_min"] == pytest.approx(f1["v_min"], abs=1e-6)
    assert f2["v_r"] == pytest.approx(f1["v_r"], abs=1e-6)
    assert f2["v_dc"] == pytest.approx(f1["v_dc"], abs=1e-6)
    assert f2["book"] == f1["book"]

    nv = d2["results"]["node_voltages"]
    assert nv["3"]["value"] - nv["5"]["value"] == pytest.approx(9.3, abs=1e-6)
    assert d2["results"]["element_currents"]["C1"]["value"] == pytest.approx(0.0, abs=1e-12)


def test_filter_si_plus_ge_numeric_only_no_book(client):
    d = analyze(client, CT_SI_GE_100U)
    fl = d["waveform"]["filter"]
    assert fl is not None
    assert fl["book"] is None
    assert fl["v_max"] == pytest.approx(9.7, abs=1e-4)
    assert fl["v_min"] > 8.0
    assert fl["v_dc"] > 9.0
    assert "farklı olduğundan" in section_by_title(d, "Dalgalılık (Ripıl)")


def test_filter_square_and_triangle_numeric_no_book(client):
    # Kare dalga yarım dalga + C: T/2 = 10 ms sabit 9,3 V, T/2 = 10 ms üstel boşalma
    sq = analyze(client, "V1 1 0 SQUARE(10 -10 50)\nD1 1 2 SI\nR1 2 0 1k\nC1 2 0 100u")
    fl_sq = sq["waveform"]["filter"]
    assert fl_sq is not None
    assert fl_sq["book"] is None
    assert sq["waveform"]["levels"] is None
    exp_min_sq = 9.3 * math.exp(-0.01 / 0.1)
    exp_vdc_sq = 0.5 * 9.3 + 0.5 * (0.1 / 0.01) * (9.3 - exp_min_sq)
    assert fl_sq["v_max"] == pytest.approx(9.3, abs=1e-4)
    assert fl_sq["v_min"] == pytest.approx(exp_min_sq, abs=1e-4)
    assert fl_sq["v_dc"] == pytest.approx(exp_vdc_sq, abs=1e-4)

    # Üçgen dalga yarım dalga + C
    tri = analyze(client, "V1 1 0 TRIANGLE(10 50)\nD1 1 2 SI\nR1 2 0 1k\nC1 2 0 100u")
    fl_tri = tri["waveform"]["filter"]
    assert fl_tri is not None
    assert fl_tri["book"] is None
    assert fl_tri["v_max"] == pytest.approx(9.3, abs=1e-4)
    assert 7.5 < fl_tri["v_min"] < 7.8
    assert fl_tri["v_r"] == pytest.approx(fl_tri["v_max"] - fl_tri["v_min"], abs=1e-5)


# ── Kapı redleri ──────────────────────────────────────────

@pytest.mark.parametrize(
    "net",
    [
        # Doğrultucu çıkışı ile C arasında seri direnç
        "V1 1 0 SINE(0 10 50)\nD1 1 2 SI\nR0 2 3 100\nR1 3 0 1k\nC1 3 0 100u",
        # Doğrultucu çıkışı ile C arasında seri bobin
        "V1 1 0 SINE(0 10 50)\nD1 1 2 SI\nL1 2 3 10m\nR1 3 0 1k\nC1 3 0 100u",
        # Varikap kondansatör filtre yoluna girmemeli
        "V1 1 0 SINE(0 10 50)\nD1 1 2 SI\nR1 2 0 1k\nC1 2 0 100u VARICAP",
    ],
    ids=["series_resistor", "series_inductor", "varicap_not_filter"],
)
def test_filter_gate_refusals(client, net):
    d = analyze(client, net, status=422)
    assert d["detail"]
    if "VARICAP" not in net:
        assert "Kondansatörlü filtre" in d["detail"]


# ── 6 kenetleme (clamper) probu değişmeden kalır ──────────

CLAMPER_SIX_PROBES = [
    (
        "plain",
        "V1 1 0 SQUARE(10 -10 1k)\nC1 1 2 1u\nD1 2 0 SI\nR1 2 0 100k",
        0.7, 9.3, 0.7, -19.3,
    ),
    (
        "bias_pos5_diode_to_bias",
        "V1 1 0 SQUARE(10 -10 1k)\nC1 1 2 1u\nD1 2 3 SI\nV2 3 0 DC 5\nR1 2 0 100k",
        5.7, 4.3, 5.7, -14.3,
    ),
    (
        "bias_reversed",
        "V1 1 0 SQUARE(10 -10 1k)\nC1 1 2 1u\nD1 2 3 SI\nV2 0 3 DC 5\nR1 2 0 100k",
        -4.3, 14.3, -4.3, -24.3,
    ),
    (
        "diode_reversed",
        "V1 1 0 SQUARE(10 -10 1k)\nC1 1 2 1u\nD1 0 2 SI\nR1 2 0 100k",
        -0.7, -9.3, 19.3, -0.7,
    ),
    (
        "bias_first_then_diode",
        "V1 1 0 SQUARE(10 -10 1k)\nC1 1 2 1u\nV2 2 3 DC 5\nD1 3 0 SI\nR1 2 0 100k",
        5.7, 4.3, 5.7, -14.3,
    ),
    (
        "input_reversed_and_bias_reversed",
        "V1 0 1 SQUARE(10 -10 1k)\nC1 1 2 1u\nD1 2 3 SI\nV2 0 3 DC 5\nR1 2 0 100k",
        -4.3, 14.3, -4.3, -24.3,
    ),
]


@pytest.mark.parametrize(
    "name,net,exp_vk,exp_vc,exp_max,exp_min",
    CLAMPER_SIX_PROBES,
    ids=[x[0] for x in CLAMPER_SIX_PROBES],
)
def test_six_clamper_probes_unchanged(client, name, net, exp_vk, exp_vc, exp_max, exp_min):
    d = analyze(client, net)
    wf = d["waveform"]
    assert wf["filter"] is None
    cl = wf["clamper"]
    assert cl is not None
    assert cl["v_k"] == pytest.approx(exp_vk, abs=1e-6)
    assert cl["v_c"] == pytest.approx(exp_vc, abs=1e-6)
    assert wf["v_out_max"] == pytest.approx(exp_max, abs=1e-6)
    assert wf["v_out_min"] == pytest.approx(exp_min, abs=1e-6)


def test_filter_assistant_known_values():
    parsed = parse_netlist(CT_100U + GND)
    results, _, errs = solve_circuit(
        parsed, AnalysisMode.AC_TIME, None, AnalysisType.WAVEFORM, None, None, [],
    )
    assert not errs
    assert results.waveform is not None and results.waveform.filter is not None
    msgs = build_messages(
        parsed, results, AnalysisType.WAVEFORM, False, 50.0, None,
        "Dalgalılık gerilimi V_r nasıl bulunur?", [], False, [],
    )
    sys_msg = msgs[0]["content"]
    assert "T1__B" not in sys_msg
    assert known_values(parsed, results, 50.0, [sys_msg]) is not None


# Bağımsız (işçiden ayrı yazılmış) kesin hesapla bulunmuş sabit değerler: test kendi
# yardımcı fonksiyonuna dayanmasın diye rakamlar doğrudan yazıldı (V_max, V_min, V_r, V_DC)
PINNED = [
    (HW_100U.replace("100u", "1u"), 9.3, 0.00003, 9.29997, 2.91632),
    (HW_100U.replace("100u", "10u"), 9.3, 1.99292, 7.30708, 5.25571),
    (HW_100U.replace("100u", "22u"), 9.3, 4.39533, 4.90467, 6.74824),
    (HW_100U, 9.3, 7.75558, 1.54442, 8.53097),
    (CT_100U.replace("100u", "1u"), 9.3, 0.59418, 8.70582, 5.76758),
    (CT_100U.replace("100u", "10u"), 9.3, 4.89158, 4.40842, 7.25770),
    (CT_100U.replace("100u", "22u"), 9.3, 6.64048, 2.65952, 8.04443),
    (CT_100U, 9.3, 8.52577, 0.77423, 8.92593),
    (BR_100U.replace("100u", "1u"), 8.6, 0.39656, 8.20344, 5.13409),
    (BR_100U.replace("100u", "10u"), 8.6, 4.46088, 4.13912, 6.66381),
    (BR_100U.replace("100u", "22u"), 8.6, 6.11331, 2.48669, 7.41967),
    (BR_100U, 8.6, 7.88017, 0.71983, 8.25150),
    (BR_RMS_470U, 15.5706, 15.26280, 0.30776, 15.41946),
]


@pytest.mark.parametrize("net, vmax, vmin, vr, vdc", PINNED)
def test_filter_pinned_independent_values(client, net, vmax, vmin, vr, vdc):
    fl = analyze(client, net, waveform_output="R1")["waveform"]["filter"]
    assert fl["v_max"] == pytest.approx(vmax, abs=1e-4)
    assert fl["v_min"] == pytest.approx(vmin, abs=1e-4)
    assert fl["v_r"] == pytest.approx(vr, abs=1e-4)
    assert fl["v_dc"] == pytest.approx(vdc, abs=1e-4)


def test_filter_output_capacitor_shows_load_voltage(client):
    # Çıkış olarak C1 seçilirse aynı iki düğümdeki R1'in gerilimi gösterilir ve ℹ notu çıkar
    for net in (BR_RMS_470U, BR_RMS_470U.replace("C1 3 0 470u", "C1 0 3 470u")):
        d = analyze(client, net, waveform_output="C1")
        assert d["waveform"]["output_id"] == "R1"
        assert d["waveform"]["filter"]["v_min"] == pytest.approx(15.26280, abs=1e-4)
        assert any(e.startswith("ℹ C1 kondansatörü R1 yük direnciyle aynı iki düğüme") for e in d["errors"])
    # R1 seçilince not yok
    d = analyze(client, BR_RMS_470U, waveform_output="R1")
    assert not any("aynı iki düğüme bağlı olduğundan" in e for e in d["errors"])


def test_filter_output_other_element_gets_filter_reason(client):
    # Diyot ya da kaynak seçilirse kenetleyici mesajı değil, doğru çıkış elemanını söyleyen mesaj
    for out in ("D1", "V1"):
        d = analyze(client, BR_RMS_470U, waveform_output=out, status=422)
        assert "kondansatörlü filtrede çıkış elemanı olarak R1 yük direncini seçin" in d["detail"]
        assert "kenetleme" not in d["detail"]
