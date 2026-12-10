"""
Faz 4c-3 — Orta uçlu tam dalga doğrultucu (CENTERTAP) ve AC giriş sinyali büyüklükleri testleri.
"""

import json
import math

import pytest

from llm.assistant import build_messages, known_values
from models.request import AnalysisMode, AnalysisType
from parser.netlist_parser import ElementType, parse_netlist
from solver.circuit_solver import solve_circuit

GND = "\n* GND1 - Referans toprak"

CT_SI_SI = (
    "T1 1 0 3 CENTERTAP SINE(0 10 50)\n"
    "D1 1 2 SI\n"
    "D2 3 2 SI\n"
    "R1 2 0 1k"
)
CT_IDEAL_IDEAL = (
    "T1 1 0 3 CENTERTAP SINE(0 10 50)\n"
    "D1 1 2 IDEAL\n"
    "D2 3 2 IDEAL\n"
    "R1 2 0 1k"
)
CT_D2_REMOVED = (
    "T1 1 0 3 CENTERTAP SINE(0 10 50)\n"
    "D1 1 2 SI\n"
    "R1 2 0 1k"
)
CT_SI_GE = (
    "T1 1 0 3 CENTERTAP SINE(0 10 50)\n"
    "D1 1 2 SI\n"
    "D2 3 2 GE\n"
    "R1 2 0 1k"
)
CT_REVERSED = (
    "T1 1 0 3 CENTERTAP SINE(0 10 50)\n"
    "D1 2 1 SI\n"
    "D2 2 3 SI\n"
    "R1 2 0 1k"
)
CT_RMS = (
    "T1 1 0 3 CENTERTAP SINE(0 12 50) RMS\n"
    "D1 1 2 SI\n"
    "D2 3 2 SI\n"
    "R1 2 0 1k"
)
# Orta uç (düğüm 4) topraklı değil, alt uç (b = düğüm 0) topraklı; yük hâlâ çıkış (2) ile orta uç (4) arasında
CT_TAP_NOT_GROUNDED = (
    "T1 1 4 0 CENTERTAP SINE(0 10 50)\n"
    "D1 1 2 SI\n"
    "D2 0 2 SI\n"
    "R1 2 4 1k"
)


def analyze(client, netlist, analysis_type="WAVEFORM", mode="AC_TIME", status=200, **extra):
    body = {"netlist": netlist + GND, "mode": mode, "analysis_type": analysis_type}
    body.update(extra)
    r = client.post("/analyze", json=body)
    assert r.status_code == status, r.text
    return r.json()


def section_by_title(d, title):
    for s in d["results"]["explanation"]:
        if s["title"] == title:
            return "\n".join(b["text"] for b in s["blocks"])
    raise AssertionError(f"'{title}' bölümü bulunamadı")


def expl_text(d):
    parts = []
    for s in d["results"]["explanation"]:
        parts.append(s["title"])
        parts += [b["text"] for b in s["blocks"]]
    return "\n".join(parts)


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


def assert_no_hidden_ids(d, hidden="T1__B"):
    leaks = [s for s in all_strings(d) if hidden in s or "Vct_" in s or "Vdiode" in s]
    assert not leaks, f"Gizli kimlik sızıntısı: {leaks[:5]}"


# ── Ayrıştırıcı ve doğrulama ──────────────────────────────

def test_parse_center_tap_expansion_and_case_insensitive():
    p = parse_netlist("T1 1 0 3 centertap sine(0 12 50) rms\nR1 1 0 1k\nR2 3 0 1k" + GND)
    assert not p.errors
    sines = [e for e in p.elements if e.element_type == ElementType.AC_SOURCE_SINE]
    assert len(sines) == 2
    up, lo = sines
    assert up.id == "T1"
    assert (up.node_positive, up.node_negative) == ("1", "0")
    assert up.params["center_tap_of"] == "T1"
    assert up.params["half"] == "UPPER"
    assert up.params["input_basis"] == "RMS"
    assert up.params["input_value"] == pytest.approx(12.0)
    assert up.params["amplitude"] == pytest.approx(12.0 * math.sqrt(2.0))
    assert up.params.get("lcapy_name")

    assert lo.id == "T1__B"
    assert (lo.node_positive, lo.node_negative) == ("0", "3")
    assert lo.params["center_tap_of"] == "T1"
    assert lo.params["half"] == "LOWER"
    assert lo.params["input_basis"] == "RMS"
    assert lo.params["amplitude"] == pytest.approx(12.0 * math.sqrt(2.0))
    assert lo.params.get("lcapy_name")


@pytest.mark.parametrize(
    "bad_line,expected_fragment",
    [
        ("T1 1 0 1 CENTERTAP SINE(0 10 50)", "farklı üç düğüm"),
        ("T1 1 1 3 CENTERTAP SINE(0 10 50)", "farklı üç düğüm"),
        ("T1 1 0 3 CENTERTAP SINE(0 0 50)", "genliği"),
        ("T1 1 0 3 CENTERTAP SINE(0 -5 50)", "genliği"),
        ("T1 1 0 3 CENTERTAP SINE(0 10 0)", "frekansı"),
        ("T1 1 0 3 CENTERTAP SINE(0 10 -50)", "frekansı"),
        ("T1 1 0 3 CENTERTAP", "anlaşılamadı"),
    ],
)
def test_parse_center_tap_validation_rejects(bad_line, expected_fragment):
    p = parse_netlist(bad_line + "\nR1 1 0 1k" + GND)
    assert p.errors, f"Hata bekleniyordu: {bad_line}"
    assert any(expected_fragment in e for e in p.errors), p.errors


# ── Orta uçlu doğrultucu orakılları ───────────────────────

def test_center_tap_si_si_oracle(client):
    d = analyze(client, CT_SI_SI)
    wf = d["waveform"]
    assert wf is not None
    assert wf["v_out_max"] == pytest.approx(9.3, abs=1e-6)
    assert wf["v_out_min"] == pytest.approx(0.0, abs=1e-6)
    # 2 × yarım dalga (2,840902 V) = 5,681804 V (ters faz hatası olsaydı ≈2,84 V çıkardı)
    assert wf["v_dc_numeric"] == pytest.approx(5.681804, abs=5e-4)

    bf = wf["book_formula"]
    assert bf is not None
    assert bf["name"] == "Tam dalga (orta uçlu) doğrultucu"
    assert bf["value"] == pytest.approx(0.636 * 9.3, abs=1e-4)
    assert "0,636" in bf["text"]
    assert "2·V_T" not in bf["text"]

    # Her iki yarı periyotta 9,3 V tepe (k=50: T/4, k=150: 3T/4)
    assert wf["v_out"][50] == pytest.approx(9.3, abs=1e-6)
    assert wf["v_out"][150] == pytest.approx(9.3, abs=1e-6)

    # Anlatım kontrolü
    titles = [s["title"] for s in d["results"]["explanation"]]
    assert titles[0] == "Devreyi Tanıyalım"
    assert titles[1] == "Giriş Sinyalinin Büyüklükleri"

    txt = expl_text(d)
    assert "T1 orta uçlu trafonun sekonderi (her yarı" in txt
    assert (
        "Kitap tam dalga doğrultucularda 2·V_T düşer; orta uçlu devrede her alternansta "
        "yalnızca bir diyot iletimde olduğundan doğrusu V_T'dir."
    ) in txt
    qty = section_by_title(d, "Giriş Sinyalinin Büyüklükleri")
    assert "sekonderin uçları arası (a–b) tepe değer 2·V_m" in qty
    assert "Çıkış dalgasının frekansı 2f = 100 Hz (her alternansta bir tepe)" in qty

    pos_sec = section_by_title(d, "Pozitif Alternans")
    neg_sec = section_by_title(d, "Negatif Alternans")
    assert "D1 iletimde" in pos_sec and "D2 yalıtımda" in pos_sec and "a ucu +" in pos_sec
    assert "D2 iletimde" in neg_sec and "D1 yalıtımda" in neg_sec and "b ucu +" in neg_sec
    assert "aynı yönde" in neg_sec

    assert_no_hidden_ids(d)
    json.dumps(d, allow_nan=False)


def test_center_tap_ideal_ideal_oracle(client):
    d = analyze(client, CT_IDEAL_IDEAL)
    wf = d["waveform"]
    assert wf["v_out_max"] == pytest.approx(10.0, abs=1e-6)
    assert wf["v_out_min"] == pytest.approx(0.0, abs=1e-6)
    # 200 örnek/periyot sayısal ortalama: 6,36567 ≈ 20/π = 6,366198 (0,008% ayrıklaştırma farkı)
    assert wf["v_dc_numeric"] == pytest.approx(20.0 / math.pi, rel=1e-3)
    assert wf["book_formula"]["name"] == "Tam dalga (orta uçlu) doğrultucu"
    assert wf["book_formula"]["value"] == pytest.approx(6.36, abs=1e-3)
    assert_no_hidden_ids(d)


def test_center_tap_d2_removed_matches_half_wave(client):
    d = analyze(client, CT_D2_REMOVED)
    wf = d["waveform"]
    assert wf["v_out_max"] == pytest.approx(9.3, abs=1e-6)
    assert wf["v_out_min"] == pytest.approx(0.0, abs=1e-6)
    assert wf["v_dc_numeric"] == pytest.approx(2.840902, abs=5e-4)
    assert wf["book_formula"] is not None
    assert wf["book_formula"]["name"] == "Yarım dalga doğrultucu"
    assert wf["book_formula"]["value"] == pytest.approx(0.318 * 9.3, abs=1e-3)
    assert_no_hidden_ids(d)


def test_center_tap_si_plus_ge_oracle(client):
    d = analyze(client, CT_SI_GE)
    wf = d["waveform"]
    # Pozitif alternansta Si (D1) → 9,3 V; negatif alternansta Ge (D2) → 9,7 V
    assert wf["v_out"][50] == pytest.approx(9.3, abs=1e-6)
    assert wf["v_out"][150] == pytest.approx(9.7, abs=1e-6)
    assert wf["v_out_max"] == pytest.approx(9.7, abs=1e-6)
    assert wf["v_out_min"] == pytest.approx(0.0, abs=1e-6)
    assert wf["book_formula"] is None
    dc_sec = section_by_title(d, "Ortalama (DC) Değer")
    assert "farklı olduğundan" in dc_sec
    assert "kitap formülü uygulanmaz" in dc_sec
    assert_no_hidden_ids(d)


def test_center_tap_both_diodes_reversed_oracle(client):
    d = analyze(client, CT_REVERSED)
    wf = d["waveform"]
    assert wf["v_out_min"] == pytest.approx(-9.3, abs=1e-6)
    assert wf["v_out_max"] == pytest.approx(0.0, abs=1e-6)
    assert wf["v_dc_numeric"] == pytest.approx(-5.681804, abs=5e-4)
    assert wf["book_formula"] is not None
    assert wf["book_formula"]["name"] == "Tam dalga (orta uçlu) doğrultucu"
    assert wf["book_formula"]["value"] == pytest.approx(-0.636 * 9.3, abs=1e-4)
    assert_no_hidden_ids(d)


def test_center_tap_rms_input_oracle(client):
    d = analyze(client, CT_RMS)
    wf = d["waveform"]
    vm = 12.0 * math.sqrt(2.0)  # 16.9705627...
    peak_out = vm - 0.7         # 16.2705627...
    assert max(wf["v_in"]) == pytest.approx(vm, abs=1e-3)
    assert wf["v_out_max"] == pytest.approx(peak_out, abs=1e-3)
    assert wf["book_formula"] is not None
    assert wf["book_formula"]["value"] == pytest.approx(0.636 * peak_out, abs=5e-3)
    qty = section_by_title(d, "Giriş Sinyalinin Büyüklükleri")
    assert "V_m = √2·V_etkin" in qty
    assert_no_hidden_ids(d)


def test_center_tap_not_grounded_recognized_by_connectivity(client):
    d = analyze(client, CT_TAP_NOT_GROUNDED)
    wf = d["waveform"]
    assert wf["v_out_max"] == pytest.approx(9.3, abs=1e-6)
    assert wf["v_out_min"] == pytest.approx(0.0, abs=1e-6)
    assert wf["v_dc_numeric"] == pytest.approx(5.681804, abs=5e-4)
    assert wf["book_formula"] is not None
    assert wf["book_formula"]["name"] == "Tam dalga (orta uçlu) doğrultucu"
    assert wf["book_formula"]["value"] == pytest.approx(0.636 * 9.3, abs=1e-4)
    assert_no_hidden_ids(d)


def test_two_separate_sine_sources_still_refused(client):
    net = (
        "V1 1 0 SINE(0 10 50)\n"
        "V2 0 3 SINE(0 10 50)\n"
        "D1 1 2 SI\n"
        "D2 3 2 SI\n"
        "R1 2 0 1k"
    )
    d = analyze(client, net, status=422)
    assert "birden fazla zamanla değişen kaynak" in d["detail"]


def test_center_tap_with_capacitor_refused(client):
    # Faz 4c-4 ile yüke paralel tek kondansatör filtre olarak çözülür;
    # iki kondansatörlü (desteklenmeyen) yerleşim hâlâ reddedilir.
    net = CT_SI_SI + "\nC1 2 0 100u\nC2 2 0 10u"
    d = analyze(client, net, status=422)
    assert d["detail"]


def test_center_tap_nodal_ac_phasor_two_loads_and_probes(client):
    def _real(v):
        return v["real"] if isinstance(v, dict) else v

    net = (
        "T1 1 0 3 CENTERTAP SINE(0 10 50)\n"
        "R1 1 0 1k\n"
        "R2 3 0 2k\n"
        "* PROBE VP1 V(1)\n"
        "* PROBE VP3 V(3)\n"
        "* PROBE IP_HIDE I(T1__B)"
    )
    d = analyze(client, net, analysis_type="NODAL", mode="AC_PHASOR", frequency=50.0)
    nv = d["results"]["node_voltages"]
    ec = d["results"]["element_currents"]
    # Üst yarı 1→0 (+10 V) ve alt yarı 0→3 (+10 V) eşfazlı: V(1) = +10 V, V(3) = −10 V
    assert _real(nv["1"]["value"]) == pytest.approx(10.0, abs=1e-6)
    assert _real(nv["3"]["value"]) == pytest.approx(-10.0, abs=1e-6)
    assert _real(ec["R1"]["value"]) == pytest.approx(10e-3, abs=1e-6)
    assert _real(ec["R2"]["value"]) == pytest.approx(-5e-3, abs=1e-6)
    # Gizli alt yarı kimliği problara girmemeli ve hiçbir yerde sızmamalı
    probe_ids = [p["probe_id"] for p in d["results"]["probe_results"]]
    assert "VP1" in probe_ids and "VP3" in probe_ids
    assert "IP_HIDE" not in probe_ids
    assert_no_hidden_ids(d)


# ── AC giriş sinyali büyüklükleri bölümü ──────────────────

def test_ac_signal_quantities_sine_zero_offset(client):
    d = analyze(client, "V1 1 0 SINE(0 10 50)\nD1 1 2 SI\nR1 2 0 1k")
    titles = [s["title"] for s in d["results"]["explanation"]]
    assert titles[:2] == ["Devreyi Tanıyalım", "Giriş Sinyalinin Büyüklükleri"]
    qty = section_by_title(d, "Giriş Sinyalinin Büyüklükleri")
    assert "V_m = 10 V" in qty
    assert "V_PP = 2·V_m" in qty and "20 V" in qty
    assert "V_etkin = V_m/√2 = 0,707·V_m = 7,071 V" in qty
    assert "V_ort = 2·V_m/π = 6,366 V" in qty
    assert "f = 50 Hz" in qty
    assert "T = 1/f = 20 ms" in qty
    assert "ω = 2πf = 314,2 rad/s" in qty
    assert "λ = c/f = 6·10⁶ m" in qty and "c = 3·10⁸ m/s" in qty
    # Yarım dalga olduğundan 2f satırı olmamalı
    assert "2f =" not in qty


def test_ac_signal_quantities_bridge_has_2f_line(client):
    net = (
        "V1 1 2 SINE(0 10 50)\n"
        "D1 1 3 SI\n"
        "D2 2 3 SI\n"
        "D3 0 1 SI\n"
        "D4 0 2 SI\n"
        "R1 3 0 1k"
    )
    d = analyze(client, net)
    qty = section_by_title(d, "Giriş Sinyalinin Büyüklükleri")
    assert "Çıkış dalgasının frekansı 2f = 100 Hz (her alternansta bir tepe)" in qty


def test_ac_signal_quantities_square_wave(client):
    d = analyze(client, "V1 1 0 SQUARE(10 -15 1k)\nD1 1 2 SI\nR1 2 0 1k")
    qty = section_by_title(d, "Giriş Sinyalinin Büyüklükleri")
    assert "V_PP" in qty and "25 V" in qty
    assert "1 kHz" in qty
    assert "1 ms" in qty and "T/2 = 500 µs" in qty
    assert "etkin" not in qty.lower()
    assert "0,707" not in qty
    assert "V_ort" not in qty


def test_ac_signal_quantities_triangle_wave(client):
    d = analyze(client, "V1 1 0 TRIANGLE(10 1k)\nD1 1 2 SI\nR1 2 0 1k")
    qty = section_by_title(d, "Giriş Sinyalinin Büyüklükleri")
    assert "V_p = 10 V" in qty
    assert "V_PP = 2·V_p" in qty and "20 V" in qty
    assert "1 ms" in qty
    assert "etkin" not in qty.lower()
    assert "0,707" not in qty
    assert "V_ort" not in qty


def test_ac_signal_quantities_offset_sine_omits_rms_and_avg(client):
    d = analyze(client, "V1 1 0 SINE(2 10 50)\nD1 1 2 SI\nR1 2 0 1k")
    qty = section_by_title(d, "Giriş Sinyalinin Büyüklükleri")
    assert "V_max" in qty and "12 V" in qty
    assert "V_min" in qty and "−8 V" in qty
    assert "V_PP" in qty and "20 V" in qty
    assert "50 Hz" in qty and "20 ms" in qty and "314,2 rad/s" in qty
    assert "0,707" not in qty
    assert "etkin" not in qty.lower()
    assert "V_ort" not in qty
    assert "λ" not in qty


def test_center_tap_assistant_no_hidden_id_leak():
    parsed = parse_netlist(CT_SI_SI + GND)
    results, _, errs = solve_circuit(
        parsed, AnalysisMode.AC_TIME, 50.0, AnalysisType.WAVEFORM, None, None, [],
    )
    assert not errs
    msgs = build_messages(
        parsed, results, AnalysisType.WAVEFORM, False, 50.0, None,
        "V_DC neden V_T düşüyor?", [], False, [],
    )
    sys_msg = msgs[0]["content"]
    assert "T1__B" not in sys_msg
    assert "Vct_" not in sys_msg
    assert known_values(parsed, results, 50.0, [sys_msg]) is not None


def test_frequency_field_overrides_source_frequency(client):
    # Panel "boş bırakılırsa kaynaktan alınır" der: alan doluysa o frekans kullanılır ve ℹ notu çıkar
    net = "T1 1 0 2 CENTERTAP SINE(0 10 50)\nD1 1 3 SI\nD2 2 3 SI\nR1 3 0 1k"
    d = analyze(client, net, waveform_output="R1", frequency=100)
    assert d["waveform"]["frequency"] == pytest.approx(100.0)
    assert max(d["waveform"]["t"]) == pytest.approx(2 / 100, rel=0.01)
    assert "T = 1/f = 10 ms" in expl_text(d)
    assert any(e.startswith("ℹ Frekans alanındaki 100 Hz kullanıldı; T1 kaynağında 50 Hz") for e in d["errors"])
    # Aynı değer ya da boş alan: not yok, kaynağın frekansı
    for extra in ({}, {"frequency": 50}):
        d = analyze(client, net, waveform_output="R1", **extra)
        assert d["waveform"]["frequency"] == pytest.approx(50.0)
        assert not any("Frekans alanındaki" in e for e in d["errors"])
