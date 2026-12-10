"""
Faz 4a-2 — Özel diyot çeşitleri (LED, IR LED, Schottky, özel diyot, foto diyot, varikap).

Ayrıştırıcı, sayısal orakıllar, anlatım, Dalga Şekli, AC rezonans (varikap),
JSON alanları, gizli kimlik sızıntısı ve asistan testleri.
"""

import math

import pytest

from llm.assistant import build_messages, describe_element, known_values
from models.request import AnalysisMode, AnalysisType
from parser.netlist_parser import ElementType, parse_netlist
from solver.circuit_solver import solve_circuit
from solver.diode import with_diode_states

GND = "\n* GND1 - Referans toprak"


def analyze(client, netlist, mode="DC", analysis_type="NODAL", status=200, **extra):
    body = {"netlist": netlist + GND, "mode": mode, "analysis_type": analysis_type}
    body.update(extra)
    r = client.post("/analyze", json=body)
    assert r.status_code == status, r.text
    return r.json()


def nv(d, node):
    return d["results"]["node_voltages"][node]["value"]


def cur(d, eid):
    return d["results"]["element_currents"][eid]["value"]


def diode(d, did):
    return next(x for x in d["diodes"] if x["id"] == did)


def text(d):
    parts = []
    for s in d["results"]["explanation"]:
        parts.append(s["title"])
        parts += [b["text"] for b in s["blocks"]]
    return "\n".join(parts)


def titles(d):
    return [s["title"] for s in d["results"]["explanation"]]


def strings(obj):
    if isinstance(obj, str):
        yield obj
    elif isinstance(obj, dict):
        for k, v in obj.items():
            yield str(k)
            yield from strings(v)
    elif isinstance(obj, list):
        for v in obj:
            yield from strings(v)


# ── Ayrıştırıcı: geçerli satırlar ────────────────────────

@pytest.mark.parametrize("line,color,vt,ifm", [
    ("D1 2 0 LED", "RED", 1.8, 15e-3),
    ("D1 2 0 led color=red", "RED", 1.8, 15e-3),
    ("D1 2 0 LED COLOR=YELLOW", "YELLOW", 2.0, 15e-3),
    ("D1 2 0 LED COLOR=ORANGE", "ORANGE", 2.0, 15e-3),
    ("D1 2 0 LED COLOR=GREEN", "GREEN", 2.2, 15e-3),
    ("D1 2 0 LED COLOR=BLUE", "BLUE", 3.0, 30e-3),
    ("D1 2 0 LED color=blue vf=3.2 ifm=25m", "BLUE", 3.2, 25e-3),
    ("D1 2 0 LED VF=1.9", "RED", 1.9, 15e-3),
    ("D1 2 0 LED IFM=20m", "RED", 1.8, 20e-3),
])
def test_parse_led(line, color, vt, ifm):
    p = parse_netlist(f"V1 1 0 DC 5\nR1 1 2 220\n{line}" + GND)
    assert not p.errors
    d = next(e for e in p.elements if e.id == "D1")
    assert d.element_type == ElementType.DIODE
    assert d.params["model"] == "LED"
    assert d.params["color"] == color
    assert d.params["v_t"] == pytest.approx(vt)
    assert d.params["i_fm"] == pytest.approx(ifm)


@pytest.mark.parametrize("line,vt,ifm", [
    ("D1 2 0 IRLED", 1.2, None),
    ("D1 2 0 irled vf=1.4 ifm=50m", 1.4, 50e-3),
])
def test_parse_irled(line, vt, ifm):
    p = parse_netlist(f"V1 1 0 DC 5\nR1 1 2 220\n{line}" + GND)
    assert not p.errors
    d = next(e for e in p.elements if e.id == "D1")
    assert d.params["model"] == "IRLED"
    assert d.params["v_t"] == pytest.approx(vt)
    assert d.params["i_fm"] == (None if ifm is None else pytest.approx(ifm))


@pytest.mark.parametrize("line,vt", [
    ("D1 2 0 SCHOTTKY", 0.3),
    ("D1 2 0 schottky vf=0.25", 0.25),
])
def test_parse_schottky(line, vt):
    p = parse_netlist(f"V1 1 0 DC 5\nR1 1 2 1k\n{line}" + GND)
    assert not p.errors
    d = next(e for e in p.elements if e.id == "D1")
    assert d.params["model"] == "SCHOTTKY"
    assert d.params["v_t"] == pytest.approx(vt)


@pytest.mark.parametrize("line,vt,ifm", [
    ("D1 2 0 CUSTOM VF=0.45", 0.45, None),
    ("D1 2 0 custom vf=0.45 ifm=10m", 0.45, 10e-3),
])
def test_parse_custom(line, vt, ifm):
    p = parse_netlist(f"V1 1 0 DC 5\nR1 1 2 1k\n{line}" + GND)
    assert not p.errors
    d = next(e for e in p.elements if e.id == "D1")
    assert d.params["model"] == "CUSTOM"
    assert d.params["v_t"] == pytest.approx(vt)
    assert d.params["i_fm"] == (None if ifm is None else pytest.approx(ifm))


@pytest.mark.parametrize("line,light,has_vz", [
    ("D1 0 2 PHOTO", False, False),
    ("D1 0 2 photo light=off", False, False),
    ("D1 0 2 PHOTO LIGHT=ON", True, True),
])
def test_parse_photo(line, light, has_vz):
    p = parse_netlist(f"V1 1 0 DC 9\nR1 1 2 1k\n{line}" + GND)
    assert not p.errors
    d = next(e for e in p.elements if e.id == "D1")
    assert d.params["model"] == "PHOTO"
    assert d.params["v_t"] == pytest.approx(0.7)
    assert d.params["light"] is light
    if has_vz:
        assert d.params["v_z"] == pytest.approx(0.0)
    else:
        assert "v_z" not in d.params


def test_parse_varikap_and_plain_capacitor():
    p = parse_netlist("V1 1 0 DC 5\nR1 1 2 1k\nC1 2 0 10u\nC3 2 0 100p VARICAP\nC4 0 2 47p varicap" + GND)
    assert not p.errors
    by_id = {e.id: e for e in p.elements}
    assert by_id["C1"].element_type == ElementType.CAPACITOR
    assert by_id["C1"].value == pytest.approx(10e-6)
    assert by_id["C1"].params == {}
    assert by_id["C3"].element_type == ElementType.CAPACITOR
    assert by_id["C3"].node_positive == "2" and by_id["C3"].node_negative == "0"
    assert by_id["C3"].value == pytest.approx(100e-12)
    assert by_id["C3"].params.get("varicap") is True
    assert by_id["C4"].params.get("varicap") is True

    # Bilinmeyen ek token reddedilmeye devam etmeli
    bad = parse_netlist("V1 1 0 DC 5\nC1 1 0 100p FOOBAR" + GND)
    assert bad.errors


# ── Ayrıştırıcı: reddedilen satırlar ─────────────────────

@pytest.mark.parametrize("line,needle", [
    ("D1 1 2 LED FOO=1", "tanınmadı"),
    ("D1 1 2 LED RED", "anahtar=değer"),
    ("D1 1 2 LED VF=2 VF=3", "birden fazla"),
    ("D1 1 2 LED COLOR=RED COLOR=BLUE", "birden fazla"),
    ("D1 1 2 SCHOTTKY COLOR=RED", "kullanılamaz"),
    ("D1 1 2 SCHOTTKY IFM=10m", "kullanılamaz"),
    ("D1 1 2 PHOTO IFM=10m", "kullanılamaz"),
    ("D1 1 2 LED LIGHT=ON", "kullanılamaz"),
    ("D1 1 2 CUSTOM LIGHT=OFF", "kullanılamaz"),
    ("D1 1 2 LED VF=0", "0 ile 10 V"),
    ("D1 1 2 LED VF=-1", "0 ile 10 V"),
    ("D1 1 2 LED VF=10.1", "0 ile 10 V"),
    ("D1 1 2 LED VF=abc", "0 ile 10 V"),
    ("D1 1 2 LED IFM=0", "pozitif"),
    ("D1 1 2 LED IFM=-5m", "pozitif"),
    ("D1 1 2 LED IFM=xyz", "pozitif"),
    ("D1 1 2 CUSTOM", "zorunludur"),
    ("D1 1 2 CUSTOM IFM=10m", "zorunludur"),
    ("D1 1 2 LED COLOR=PURPLE", "rengi tanınmadı"),
    ("D1 1 2 PHOTO LIGHT=YES", "ON"),
    ("D1 2 2 LED", "aynı düğüme"),
    ("D1 2 2 SCHOTTKY", "aynı düğüme"),
    ("D1 2 2 PHOTO LIGHT=ON", "aynı düğüme"),
])
def test_parse_rejects(client, line, needle):
    r = client.post("/analyze", json={
        "netlist": f"V1 1 0 DC 5\nR1 1 2 1k\n{line}" + GND,
        "mode": "DC", "analysis_type": "NODAL",
    })
    assert r.status_code == 400
    assert needle in r.json()["detail"]


def test_unknown_model_lists_all_models(client):
    r = client.post("/analyze", json={
        "netlist": "V1 1 0 DC 5\nR1 1 2 1k\nD1 2 0 UNKNOWN" + GND,
        "mode": "DC", "analysis_type": "NODAL",
    })
    assert r.status_code == 400
    detail = r.json()["detail"]
    for name in ("IDEAL", "SI", "GE", "ZENER", "LED", "IRLED", "SCHOTTKY", "CUSTOM", "PHOTO"):
        assert name in detail


# ── Orakıl 1 & 2: Kırmızı LED (güvenli ve aşırı akım) ────

def test_oracle_1_red_led_safe(client):
    d = analyze(client, "V1 1 0 DC 5\nR1 1 2 220\nD1 2 0 LED COLOR=RED")
    assert d["status"] == "success"
    assert not any("⚠" in m for m in d["errors"] + d["warnings"])
    i_exp = 3.2 / 220.0
    dd = diode(d, "D1")
    assert dd["model"] == "LED" and dd["state"] == "ON"
    assert dd["v_t"] == pytest.approx(1.8)
    assert dd["v_ak"] == pytest.approx(1.8)
    assert dd["i"] == pytest.approx(i_exp)
    assert cur(d, "D1") == pytest.approx(i_exp)
    assert nv(d, "2") == pytest.approx(1.8)
    pw = d["results"]["power"]["elements"]
    assert pw["D1"]["active_power"] == pytest.approx(1.8 * i_exp)
    assert sum(p["active_power"] for p in pw.values()) == pytest.approx(0.0, abs=1e-9)

    t = text(d)
    assert "LED Akımı ve Ön Direnç" in titles(d)
    assert "D1 (kırmızı LED, V_T = 1,8 V)" in t
    assert "→ LED ışık verir" in t
    assert "I_D1 = 14,55 mA < I_FM = 15 mA ✓ LED güvenle yanar" in t
    assert "Ön direnç hesabı: R = (V_K − ΣV_T) / I" in t
    assert "213,3 Ω" in t and "320 Ω" in t
    assert "10 mA ile I_FM (15 mA) arası için R = 213,3 Ω – 320 Ω arasında seçilir." in t


def test_oracle_2_red_led_over_ifm(client):
    d = analyze(client, "V1 1 0 DC 5\nR1 1 2 150\nD1 2 0 LED COLOR=RED")
    assert d["status"] == "warning"
    i_exp = 3.2 / 150.0
    assert diode(d, "D1")["i"] == pytest.approx(i_exp)
    warns = [m for m in d["errors"] if "⚠" in m]
    assert warns
    assert "21,33 mA" in warns[0]
    assert "I_FM = 15 mA" in warns[0]
    assert "zarar görebilir" in warns[0]
    assert "Seri direnci büyütün" in warns[0]
    assert "LED Akımı ve Ön Direnç" in titles(d)


# ── Orakıl 3: Mavi LED sınırda (V_AK = V_T → OFF) ────────

def test_oracle_3_blue_led_equality_is_off(client):
    d = analyze(client, "V1 1 0 DC 3\nR1 1 2 100\nD1 2 0 LED COLOR=BLUE")
    assert d["status"] == "success"
    dd = diode(d, "D1")
    assert dd["state"] == "OFF"
    assert dd["i"] == 0.0
    assert dd["v_ak"] == pytest.approx(3.0)
    assert cur(d, "R1") == pytest.approx(0.0, abs=1e-12)
    t = text(d)
    assert "D1 (mavi LED, V_T = 3 V)" in t
    assert "→ LED yanmaz" in t
    assert "LED Akımı ve Ön Direnç" not in titles(d)


# ── Orakıl 4 & 5: Foto diyot (ters ve doğru polarma) ─────

def test_oracle_4_photodiode_reverse_dark_and_lit(client):
    dark = analyze(client, "V1 1 0 DC 9\nR1 1 2 1k\nD1 0 2 PHOTO LIGHT=OFF")
    assert dark["status"] == "success"
    assert nv(dark, "2") == pytest.approx(9.0)
    assert cur(dark, "D1") == pytest.approx(0.0, abs=1e-12)
    dd_dark = diode(dark, "D1")
    assert dd_dark["state"] == "OFF" and dd_dark["i"] == 0.0
    assert dd_dark["light"] is False
    t_dark = text(dark)
    assert "D1 (foto diyot, karanlık)" in t_dark
    assert "karanlıkta: ters polarmada açık devre" in t_dark
    assert "zener" not in t_dark.lower()

    for method in ("NODAL", "MESH"):
        lit = analyze(client, "V1 1 0 DC 9\nR1 1 2 1k\nD1 0 2 PHOTO LIGHT=ON", analysis_type=method)
        assert lit["status"] == "success"
        assert nv(lit, "2") == pytest.approx(0.0, abs=1e-9)
        assert cur(lit, "D1") == pytest.approx(-9e-3)
        dd_lit = diode(lit, "D1")
        assert dd_lit["state"] == "ZENER"
        assert dd_lit["i"] == pytest.approx(9e-3)
        assert dd_lit["light"] is True
        assert dd_lit["vz"] is None
        pw = lit["results"]["power"]["elements"]
        assert pw["D1"]["active_power"] == pytest.approx(0.0, abs=1e-12)
        assert sum(p["active_power"] for p in pw.values()) == pytest.approx(0.0, abs=1e-9)
        t_lit = text(lit)
        assert "aydınlıkta" in t_lit
        assert "D1 (foto diyot, aydınlık)" in t_lit
        assert "zener" not in t_lit.lower(), f"MESH/NODAL anlatımında 'zener' geçti ({method}):\n{t_lit}"


@pytest.mark.parametrize("light", ["OFF", "ON"])
def test_oracle_5_photodiode_forward(client, light):
    d = analyze(client, f"V1 1 0 DC 5\nR1 1 2 1k\nD1 2 0 PHOTO LIGHT={light}")
    assert d["status"] == "success"
    dd = diode(d, "D1")
    assert dd["state"] == "ON"
    assert dd["i"] == pytest.approx(4.3e-3)
    assert nv(d, "2") == pytest.approx(0.7)


# ── Orakıl 6: Ge ‖ Schottky ve Kırmızı LED ‖ Yeşil LED ──

def test_oracle_6_ge_parallel_schottky_and_diff_color_leds(client):
    d = analyze(client, "V1 1 0 DC 5\nR1 1 2 1k\nD1 2 0 GE\nD2 2 0 SCHOTTKY")
    assert d["status"] == "success"
    assert diode(d, "D1")["state"] == "ON"
    assert diode(d, "D2")["state"] == "ON"
    assert diode(d, "D1")["i"] == pytest.approx(2.35e-3)
    assert diode(d, "D2")["i"] == pytest.approx(2.35e-3)
    assert any("özdeş (aynı eşik gerilimi, aynı uçlar, aynı yön)" in m for m in d["errors"])
    t = text(d)
    assert "D2 (Schottky, V_T = 0,3 V — tipik değer)" in t

    # Farklı renkli LED'ler birleşmez: düşük eşikli (kırmızı 1,8 V) iletimde, yeşil (2,2 V) yalıtımda
    leds = analyze(client, "V1 1 0 DC 5\nR1 1 2 1k\nD1 2 0 LED COLOR=RED\nD2 2 0 LED COLOR=GREEN")
    assert diode(leds, "D1")["state"] == "ON"
    assert diode(leds, "D1")["i"] == pytest.approx(3.2e-3)
    assert diode(leds, "D2")["state"] == "OFF"
    assert diode(leds, "D2")["i"] == 0.0
    assert nv(leds, "2") == pytest.approx(1.8)
    assert not any("özdeş" in m for m in leds["errors"])


# ── Orakıl 7: Özel diyot (CUSTOM) ────────────────────────

def test_oracle_7_custom_diode(client):
    ok = analyze(client, "V1 1 0 DC 5\nR1 1 2 1k\nD1 2 0 CUSTOM VF=0.45 IFM=10m")
    assert ok["status"] == "success"
    assert not any("⚠" in m for m in ok["errors"])
    assert diode(ok, "D1")["i"] == pytest.approx(4.55e-3)
    assert ok["results"]["power"]["elements"]["D1"]["active_power"] == pytest.approx(0.45 * 4.55e-3)

    over = analyze(client, "V1 1 0 DC 5\nR1 1 2 300\nD1 2 0 CUSTOM VF=0.45 IFM=10m")
    assert over["status"] == "warning"
    assert diode(over, "D1")["i"] == pytest.approx(4.55 / 300.0)
    warns = [m for m in over["errors"] if "⚠" in m]
    assert warns and "diyotun" in warns[0] and "I_FM = 10 mA" in warns[0]


# ── Orakıl 8: Varikap DC uyarısı ─────────────────────────

def test_oracle_8_varikap_dc_forward_and_reverse(client):
    fwd = analyze(client, "V1 1 0 DC 5\nR1 1 2 1k\nC1 2 0 100p VARICAP")
    assert fwd["status"] == "warning"
    warns = [m for m in fwd["errors"] if "⚠" in m]
    assert warns
    assert "C1 varikap doğru polarmada (V_AK = 5 V)" in warns[0]
    assert "Varikap ters polarmada kondansatör gibi çalışır" in warns[0]

    rev = analyze(client, "V1 1 0 DC 5\nR1 1 2 1k\nC1 0 2 100p VARICAP")
    assert rev["status"] == "success"
    assert not any("⚠" in m for m in rev["errors"] + rev["warnings"])

    # Diyotlu DC devrede de varikap uyarısı çalışmalı
    with_d = analyze(client, "V1 1 0 DC 5\nR1 1 2 1k\nD1 2 3 SI\nR2 3 0 1k\nC1 3 0 100p VARICAP")
    assert with_d["status"] == "warning"
    assert any("C1 varikap doğru polarmada" in m for m in with_d["errors"])


# ── Orakıl 9: Varikap AC rezonans ────────────────────────

def test_oracle_9_varikap_ac_resonance(client):
    net = "V1 1 0 AC_PHASOR(10, 0)\nR1 1 2 1k\nL1 2 0 100u\nC1 2 0 100p VARICAP"
    d = analyze(client, net, mode="AC_PHASOR", analysis_type="RESONANCE")
    assert d["status"] == "success"
    assert not any("⚠" in m for m in d["errors"] + d["warnings"])
    f0_exp = 1.0 / (2.0 * math.pi * math.sqrt(100e-6 * 100e-12))   # ≈ 1,59155 MHz
    assert d["resonance"]["f0"] == pytest.approx(f0_exp, rel=1e-6)


# ── Orakıl 10: Dalga Şekli (LED, Schottky, PHOTO reddi) ──

def test_oracle_10_waveform_led_schottky_and_photo_refusal(client):
    led = analyze(client, "V1 1 0 SINE(0 10 50)\nD1 1 2 LED COLOR=RED\nR1 2 0 1k",
                  mode="AC_TIME", analysis_type="WAVEFORM")
    wf_led = led["waveform"]
    assert wf_led["v_out_max"] == pytest.approx(8.2, abs=1e-4)
    assert wf_led["book_formula"] is not None
    assert wf_led["book_formula"]["value"] == pytest.approx(0.318 * 8.2, rel=1e-4)
    assert "kırmızı LED" in text(led)

    sch = analyze(client, "V1 1 0 SINE(0 10 50)\nD1 1 2 SCHOTTKY\nR1 2 0 1k",
                  mode="AC_TIME", analysis_type="WAVEFORM")
    wf_sch = sch["waveform"]
    assert wf_sch["v_out_max"] == pytest.approx(9.7, abs=1e-4)
    assert wf_sch["book_formula"] is not None
    assert wf_sch["book_formula"]["value"] == pytest.approx(0.318 * 9.7, rel=1e-4)
    assert "Schottky" in text(sch)

    # Kenetleme (clamper) devresinde sabit eşikli yeni modeller (ör. Schottky) desteklenmeli
    cl = analyze(client, "V1 1 0 SQUARE(10 -15 1k)\nC1 1 2 100u\nD1 0 2 SCHOTTKY\nR1 2 0 100k",
                 mode="AC_TIME", analysis_type="WAVEFORM")
    assert cl["waveform"]["clamper"]["v_k"] == pytest.approx(-0.3, abs=1e-6)

    # Foto diyot Dalga Şekli yönteminde reddedilir
    ph = analyze(client, "V1 1 0 SINE(0 10 50)\nD1 1 2 PHOTO LIGHT=ON\nR1 2 0 1k",
                 mode="AC_TIME", analysis_type="WAVEFORM", status=422)
    assert "Foto diyot şimdilik yalnızca DC devrelerde çözülür." in ph["detail"]


# ── Orakıl 11: JSON alanları, gizli adlar, IR LED, asistan ─

def test_oracle_11_json_fields_hidden_ids_and_irled(client):
    led = analyze(client, "V1 1 0 DC 5\nR1 1 2 220\nD1 2 0 LED COLOR=GREEN")
    d0 = led["diodes"][0]
    assert d0["model"] == "LED"
    assert d0["color"] == "GREEN"
    assert d0["i_fm"] == pytest.approx(15e-3)
    assert d0["light"] is None
    assert d0["vz"] is None

    ph = analyze(client, "V1 1 0 DC 9\nR1 1 2 1k\nD1 0 2 PHOTO LIGHT=ON")
    p0 = ph["diodes"][0]
    assert p0["model"] == "PHOTO"
    assert p0["light"] is True
    assert p0["color"] is None
    assert p0["i_fm"] is None
    assert p0["vz"] is None

    # IR LED anlatımı ve i_fm <= 10 mA aralığının atlanması
    ir = analyze(client, "V1 1 0 DC 5\nR1 1 2 1k\nD1 2 0 IRLED IFM=8m")
    t_ir = text(ir)
    assert "→ kızılötesi ışık verir, göze görünmez" in t_ir
    assert "LED Akımı ve Ön Direnç" in titles(ir)
    assert "10 mA ile I_FM" not in t_ir

    # Gizli Vdiode adları hiçbir yerde sızmamalı
    nets = [
        "V1 1 0 DC 5\nR1 1 2 220\nD1 2 0 LED COLOR=RED",
        "V1 1 0 DC 5\nR1 1 2 1k\nD1 2 0 IRLED",
        "V1 1 0 DC 5\nR1 1 2 1k\nD1 2 0 SCHOTTKY",
        "V1 1 0 DC 5\nR1 1 2 1k\nD1 2 0 CUSTOM VF=0.45 IFM=10m",
        "V1 1 0 DC 9\nR1 1 2 1k\nD1 0 2 PHOTO LIGHT=ON",
    ]
    for net in nets:
        for method in ("NODAL", "MESH"):
            resp = analyze(client, net, analysis_type=method)
            assert not [s for s in strings(resp) if "Vdiode" in s]


def test_assistant_new_diode_types_and_varikap():
    net = (
        "V1 1 0 DC 5\n"
        "R1 1 2 220\n"
        "D1 2 0 LED COLOR=RED\n"
        "C1 0 2 100p VARICAP"
    )
    parsed = parse_netlist(net + GND)
    results, _, _ = solve_circuit(
        parsed=parsed, mode=AnalysisMode.DC, frequency=None,
        analysis_type=AnalysisType.NODAL, thevenin_terminals=None,
    )
    shown = with_diode_states(parse_netlist(net + GND), results.diodes)
    d1 = next(e for e in shown.elements if e.id == "D1")
    c1 = next(e for e in shown.elements if e.id == "C1")
    assert "kırmızı LED" in describe_element(d1) and "I_FM = 15 mA" in describe_element(d1)
    assert "varikap diyot" in describe_element(c1)

    msgs = build_messages(
        shown, results, AnalysisType.NODAL, True, None, None,
        "LED için ön direnç nasıl seçilir?", [], False, [],
    )
    system = msgs[0]["content"]
    assert "Schottky" in system and "Foto diyot" in system and "Varikap" in system
    kv = known_values(shown, results, None, [])
    assert any(abs(v - 15e-3) < 1e-12 for v in kv._typed.get("A", ()))


def test_photodiode_forward_bias_note(client):
    # Doğru polarmada ışık bir şey değiştirmez: öğrenciye nedenini söyleyen ℹ notu çıkmalı
    for light in ("ON", "OFF"):
        d = analyze(client, f"V1 1 0 DC 9\nR1 1 2 1k\nD1 2 0 PHOTO LIGHT={light}")
        assert cur(d, "D1") == pytest.approx(8.3e-3)
        assert any(m.startswith("ℹ D1 (foto diyot) doğru polarmada") for m in d["errors"])
    # Ters polarmada (asıl kullanım) not çıkmaz; ışık sonucu değiştirir
    dark = analyze(client, "V1 1 0 DC 9\nR1 1 2 1k\nD1 0 2 PHOTO LIGHT=OFF")
    lit = analyze(client, "V1 1 0 DC 9\nR1 1 2 1k\nD1 0 2 PHOTO LIGHT=ON")
    for d in (dark, lit):
        assert not any("foto diyot) doğru polarmada" in m for m in d["errors"])
    assert nv(dark, "2") == pytest.approx(9.0) and nv(lit, "2") == pytest.approx(0.0)
