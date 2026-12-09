"""
Faz 4a-3 — Tünel diyot ve yük doğrusu testleri (API tarafı).

Ayrıştırıcı doğrulaması, tüm sayısal orakıllar, kapılar, JSON şeması (DiodeResult ve load_line),
güç, alıştırma filtresi, MESH, problar, anlatım kuralları (V_T ve negatif direnç yasağı),
gizli kimlik sızıntısı ve asistan desteği.
"""

import pytest

from llm.assistant import build_messages, describe_element, known_values
from models.request import AnalysisMode, AnalysisType
from parser.netlist_parser import ElementType, parse_netlist
from solver.circuit_solver import solve_circuit
from solver.diode import with_diode_states
from solver.tunnel import pwl_slopes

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


def diode(d, did="D1"):
    return next(x for x in d["diodes"] if x["id"] == did)


def full_text(d):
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


def assert_load_line_shape(ll, expected_device="D1"):
    assert ll is not None
    assert ll["device_id"] == expected_device
    assert ll["v_min"] < ll["v_max"]
    assert ll["i_min"] < ll["i_max"]
    assert len(ll["curve"]) >= 2
    vs = [p["v"] for p in ll["curve"]]
    assert vs == sorted(vs)
    assert vs[0] == pytest.approx(ll["v_min"], rel=1e-6, abs=1e-9)
    assert vs[-1] == pytest.approx(ll["v_max"], rel=1e-6, abs=1e-9)
    assert ll["v_min"] < ll["peak"]["v"] < ll["valley"]["v"] < ll["v_max"]
    assert 0 <= ll["chosen"] < len(ll["points"])
    for pt in ll["points"]:
        assert ll["v_min"] < pt["v"] < ll["v_max"]
        assert ll["i_min"] < pt["i"] < ll["i_max"]


# ── Ayrıştırıcı: geçerli ve reddedilen satırlar ──────────

def test_parse_tunnel_defaults_and_custom():
    p = parse_netlist("V1 1 0 DC 1\nR1 1 2 100\nD1 2 0 TUNNEL" + GND)
    assert not p.errors
    d = next(e for e in p.elements if e.id == "D1")
    assert d.element_type == ElementType.DIODE
    assert d.params["model"] == "TUNNEL"
    assert d.params["v_t"] == 0.0
    assert d.params["ip"] == pytest.approx(10e-3)
    assert d.params["vp"] == pytest.approx(0.1)
    assert d.params["iv"] == pytest.approx(1e-3)
    assert d.params["vv"] == pytest.approx(0.4)
    assert d.params["vf"] == pytest.approx(0.6)

    g1, g2, r_n, g3 = pwl_slopes(
        d.params["ip"], d.params["vp"], d.params["iv"], d.params["vv"], d.params["vf"],
    )
    assert g1 == pytest.approx(0.1)
    assert r_n == pytest.approx(-100.0 / 3.0)
    assert g3 == pytest.approx(0.045)

    p2 = parse_netlist(
        "V1 1 0 DC 1\nR1 1 2 100\nD1 2 0 tunnel ip=5m vp=0.08 iv=0.5m vv=0.35 vf=0.5" + GND
    )
    assert not p2.errors
    d2 = next(e for e in p2.elements if e.id == "D1")
    assert d2.params["ip"] == pytest.approx(5e-3)
    assert d2.params["vp"] == pytest.approx(0.08)
    assert d2.params["iv"] == pytest.approx(0.5e-3)
    assert d2.params["vv"] == pytest.approx(0.35)
    assert d2.params["vf"] == pytest.approx(0.5)


@pytest.mark.parametrize("line,needle", [
    ("D1 2 0 TUNNEL FOO=1", "tanınmadı"),
    ("D1 2 0 TUNNEL IP", "anahtar=değer"),
    ("D1 2 0 TUNNEL IP=5m IP=6m", "birden fazla"),
    ("D1 2 0 TUNNEL COLOR=RED", "kullanılamaz"),
    ("D1 2 0 TUNNEL IFM=10m", "kullanılamaz"),
    ("D1 2 0 TUNNEL LIGHT=ON", "kullanılamaz"),
    ("D1 2 0 TUNNEL VZ=5", "kullanılamaz"),
    ("D1 2 0 TUNNEL IZM=10m", "kullanılamaz"),
    ("D1 2 0 TUNNEL IP=0", "I_P (tepe akımı)"),
    ("D1 2 0 TUNNEL IP=-5m", "I_P (tepe akımı)"),
    ("D1 2 0 TUNNEL VP=0", "V_P (tepe gerilimi)"),
    ("D1 2 0 TUNNEL IV=-1m", "I_V (çukur akımı)"),
    ("D1 2 0 TUNNEL VV=abc", "V_V (çukur gerilimi)"),
    ("D1 2 0 TUNNEL VF=0", "V_F"),
    ("D1 2 0 TUNNEL VF=10.1", "V_F"),
    ("D1 2 0 TUNNEL VP=0.4 VV=0.4 VF=0.6", "V_P (tepe gerilimi) < V_V (çukur gerilimi) < V_F"),
    ("D1 2 0 TUNNEL VP=0.1 VV=0.6 VF=0.5", "V_P (tepe gerilimi) < V_V (çukur gerilimi) < V_F"),
    ("D1 2 0 TUNNEL IP=11", "I_P (tepe akımı)"),
    ("D1 2 0 TUNNEL IP=5m IV=5m", "I_V (çukur akımı) < I_P (tepe akımı)"),
    ("D1 2 0 TUNNEL IP=5m IV=6m", "I_V (çukur akımı) < I_P (tepe akımı)"),
    ("D1 2 2 TUNNEL", "aynı düğüme"),
    ("D1 2 0 LED IP=10m", "kullanılamaz"),
])
def test_parse_tunnel_rejects(client, line, needle):
    r = client.post("/analyze", json={
        "netlist": f"V1 1 0 DC 1\nR1 1 2 100\n{line}" + GND,
        "mode": "DC", "analysis_type": "NODAL",
    })
    assert r.status_code == 400
    assert needle in r.json()["detail"]


def test_unknown_model_lists_tunnel(client):
    r = client.post("/analyze", json={
        "netlist": "V1 1 0 DC 1\nR1 1 2 100\nD1 2 0 UNKNOWN" + GND,
        "mode": "DC", "analysis_type": "NODAL",
    })
    assert r.status_code == 400
    assert "TUNNEL" in r.json()["detail"]


# ── Sayısal orakıllar ────────────────────────────────────

def test_oracle_1_three_intersections_v1_r100(client):
    d = analyze(client, "V1 1 0 DC 1\nR1 1 2 100\nD1 2 0 TUNNEL")
    assert d["status"] == "success"
    ll = d["load_line"]
    assert_load_line_shape(ll)
    assert ll["v_th"] == pytest.approx(1.0)
    assert ll["r_th"] == pytest.approx(100.0)
    assert ll["i_sc"] == pytest.approx(10e-3)
    assert ll["chosen"] == 0

    pts = ll["points"]
    assert len(pts) == 3
    assert [p["name"] for p in pts] == ["Q1", "Q2", "Q3"]
    assert pts[0]["v"] == pytest.approx(1.0 / 11.0, abs=1e-6)
    assert pts[0]["i"] == pytest.approx(0.1 / 11.0, abs=1e-6)
    assert pts[0]["region"] == "TUNNEL" and pts[0]["stable"] is True

    assert pts[1]["v"] == pytest.approx(0.15, abs=1e-6)
    assert pts[1]["i"] == pytest.approx(8.5e-3, abs=1e-6)
    assert pts[1]["region"] == "NEGATIVE" and pts[1]["stable"] is False

    assert pts[2]["v"] == pytest.approx(27.0 / 55.0, abs=1e-6)
    assert pts[2]["i"] == pytest.approx(28.0 / 5500.0, abs=1e-6)
    assert pts[2]["region"] == "DIFFUSION" and pts[2]["stable"] is True

    # DiodeResult alanları
    dd = diode(d)
    assert dd["model"] == "TUNNEL"
    assert dd["state"] == "TUNNEL"
    assert dd["region"] == "TUNNEL"
    assert dd["v_t"] == 0.0
    assert dd["ip"] == pytest.approx(10e-3)
    assert dd["vp"] == pytest.approx(0.1)
    assert dd["iv"] == pytest.approx(1e-3)
    assert dd["vv"] == pytest.approx(0.4)
    assert dd["vf"] == pytest.approx(0.6)
    assert dd["v_ak"] == pytest.approx(1.0 / 11.0, abs=1e-6)
    assert dd["i"] == pytest.approx(0.1 / 11.0, abs=1e-6)
    assert nv(d, "2") == pytest.approx(1.0 / 11.0, abs=1e-6)
    assert cur(d, "D1") == pytest.approx(0.1 / 11.0, abs=1e-6)

    # Güç: P = V_Q · I_Q ve güç dengesi
    pw = d["results"]["power"]["elements"]
    p_expected = (1.0 / 11.0) * (0.1 / 11.0)
    assert pw["D1"]["role"] == "load"
    assert pw["D1"]["active_power"] == pytest.approx(p_expected, rel=1e-5)
    assert sum(p["active_power"] for p in pw.values()) == pytest.approx(0.0, abs=1e-9)

    # Alıştırma: D1 ve P_TOTAL çıkarılmış olmalı
    practice_ids = [q["id"] for q in d["results"]["practice"]]
    assert "P_TOTAL" not in practice_ids
    for q in d["results"]["practice"]:
        assert "D1" not in q["id"] and "D1" not in q["label"] and "D1" not in q["description"]

    # Anlatım kontrolleri: V_T hiç geçmemeli; "−33" yalnızca Karakteristik bölümünün R_N satırında
    t = full_text(d)
    assert "V_T" not in t
    for st in d["solution_steps"]:
        assert "V_T" not in st["description"]
        assert all("V_T" not in eq for eq in st["equations"])

    secs = titles(d)
    assert secs[:5] == [
        "Devreyi Tanıyalım",
        "Tünel Diyot Karakteristiği",
        "Yük Doğrusu",
        "Çalışma Noktası",
        "Elektriksel Eşdeğer Devre",
    ]
    assert "D1 (tünel diyot: I_P = 10 mA, V_P = 0,1 V, I_V = 1 mA, V_V = 0,4 V, V_F = 0,6 V)" in t
    assert "D1 → çalışma noktasındaki gerilimi V_Q =" in t
    assert "P_D1 = V_Q·I_Q = 0,09091 V · 9,091 mA = 826,4 µW" in t
    assert "D1: çalışma noktası V_Q = 0,09091 V, I_Q = 9,091 mA (tünel bölgesi)" in t
    assert "V_Q = —" not in t
    assert "bellek" in t and "anahtar" in t
    assert not [s for s in strings(d) if "Vdiode" in s]

    # "−33" yalnızca "Tünel Diyot Karakteristiği" içindeki R_N satırında görünmeli
    found_rn = False
    for sec in d["results"]["explanation"]:
        for blk in sec["blocks"]:
            if "−33" in blk["text"] or "-33" in blk["text"]:
                assert sec["title"] == "Tünel Diyot Karakteristiği"
                assert "R_N" in blk["text"]
                found_rn = True
    assert found_rn


def test_oracle_2_diffusion_v1_r50(client):
    d = analyze(client, "V1 1 0 DC 1\nR1 1 2 50\nD1 2 0 TUNNEL")
    ll = d["load_line"]
    assert_load_line_shape(ll)
    assert len(ll["points"]) == 1
    assert ll["chosen"] == 0
    q = ll["points"][0]
    assert q["v"] == pytest.approx(37.0 / 65.0, abs=1e-6)
    assert q["i"] == pytest.approx(28.0 / 3250.0, abs=1e-6)
    assert q["region"] == "DIFFUSION" and q["stable"] is True
    assert diode(d)["region"] == "DIFFUSION"


def test_oracle_3_lone_negative_oscillator(client):
    d = analyze(client, "V1 1 0 DC 0.3\nR1 1 2 10\nD1 2 0 TUNNEL")
    ll = d["load_line"]
    assert_load_line_shape(ll)
    assert len(ll["points"]) == 1
    assert ll["chosen"] == 0
    q = ll["points"][0]
    assert q["v"] == pytest.approx(17.0 / 70.0, abs=1e-6)
    assert q["i"] == pytest.approx(4.0 / 700.0, abs=1e-6)
    assert q["region"] == "NEGATIVE" and q["stable"] is None
    t = full_text(d)
    assert "osilatör" in t and "L" in t and "C" in t
    assert "V_T" not in t


def test_oracle_4_valley_touch_deduped(client):
    d = analyze(client, "V1 1 0 DC 0.5\nR1 1 2 100\nD1 2 0 TUNNEL")
    ll = d["load_line"]
    assert_load_line_shape(ll)
    pts = ll["points"]
    assert len(pts) == 2
    assert ll["chosen"] == 0
    assert pts[0]["v"] == pytest.approx(0.005 / 0.11, abs=1e-6)
    assert pts[0]["i"] == pytest.approx(0.005 / 1.1, abs=1e-6)
    assert pts[0]["region"] == "TUNNEL" and pts[0]["stable"] is True
    assert pts[1]["v"] == pytest.approx(0.4, abs=1e-6)
    assert pts[1]["i"] == pytest.approx(1e-3, abs=1e-6)
    assert pts[1]["region"] == "VALLEY" and pts[1]["stable"] is None
    assert "sınırda" in full_text(d)


def test_oracle_5_peak_touch_chooses_q2(client):
    d = analyze(client, "V1 1 0 DC 1.1\nR1 1 2 100\nD1 2 0 TUNNEL")
    ll = d["load_line"]
    assert_load_line_shape(ll)
    pts = ll["points"]
    assert len(pts) == 2
    assert ll["chosen"] == 1
    assert pts[0]["v"] == pytest.approx(0.1, abs=1e-6)
    assert pts[0]["i"] == pytest.approx(10e-3, abs=1e-6)
    assert pts[0]["region"] == "PEAK" and pts[0]["stable"] is None
    assert pts[1]["v"] == pytest.approx(28.0 / 55.0, abs=1e-6)
    assert pts[1]["i"] == pytest.approx(32.5 / 5500.0, abs=1e-6)
    assert pts[1]["region"] == "DIFFUSION" and pts[1]["stable"] is True
    assert diode(d)["region"] == "DIFFUSION"
    assert nv(d, "2") == pytest.approx(28.0 / 55.0, abs=1e-6)
    assert "sınırda" in full_text(d)


def test_oracle_6_reverse_bias(client):
    d = analyze(client, "V1 1 0 DC -1\nR1 1 2 100\nD1 2 0 TUNNEL")
    ll = d["load_line"]
    assert_load_line_shape(ll)
    assert len(ll["points"]) == 1
    assert ll["chosen"] == 0
    q = ll["points"][0]
    assert q["v"] == pytest.approx(-1.0 / 11.0, abs=1e-6)
    assert q["i"] == pytest.approx(-0.1 / 11.0, abs=1e-6)
    assert q["region"] == "REVERSE" and q["stable"] is True

    dd = diode(d)
    assert dd["v_ak"] == pytest.approx(-1.0 / 11.0, abs=1e-6)
    assert dd["i"] == pytest.approx(-0.1 / 11.0, abs=1e-6)
    assert cur(d, "D1") == pytest.approx(-0.1 / 11.0, abs=1e-6)
    # Ters bölgede V_Q < 0 ve I_Q < 0 → P = V_Q·I_Q > 0 (yük olarak harcanan güç)
    pw = d["results"]["power"]["elements"]
    assert pw["D1"]["active_power"] == pytest.approx((1.0 / 11.0) * (0.1 / 11.0), rel=1e-5)
    assert sum(p["active_power"] for p in pw.values()) == pytest.approx(0.0, abs=1e-9)
    assert "V_T" not in full_text(d)


def test_oracle_7_current_source_drive(client):
    # SPICE: I1 0 2 DC 5m → kaynak içinde 0 → 2, dış devreye düğüm 2'den (anot) 5 mA akar
    d = analyze(client, "I1 0 2 DC 5m\nD1 2 0 TUNNEL")
    ll = d["load_line"]
    assert_load_line_shape(ll)
    assert ll["v_th"] is None
    assert ll["r_th"] is None
    assert ll["i_sc"] == pytest.approx(5e-3)
    assert ll["chosen"] == 0
    pts = ll["points"]
    assert len(pts) == 3
    assert pts[0]["v"] == pytest.approx(0.05, abs=1e-6)
    assert pts[1]["v"] == pytest.approx(8.0 / 30.0, abs=1e-6)
    assert pts[2]["v"] == pytest.approx(22.0 / 45.0, abs=1e-6)
    assert [p["i"] for p in pts] == pytest.approx([5e-3, 5e-3, 5e-3])
    assert [p["region"] for p in pts] == ["TUNNEL", "NEGATIVE", "DIFFUSION"]
    assert [p["stable"] for p in pts] == [True, False, True]
    assert "R_th = ∞" in full_text(d)
    assert "V_T" not in full_text(d)


def test_oracle_8_voltage_divider(client):
    d = analyze(client, "V1 1 0 DC 2\nR1 1 2 100\nR2 2 0 100\nD1 2 0 TUNNEL")
    ll = d["load_line"]
    assert_load_line_shape(ll)
    assert ll["v_th"] == pytest.approx(1.0)
    assert ll["r_th"] == pytest.approx(50.0)
    assert ll["chosen"] == 0
    v2_exp = 37.0 / 65.0
    assert nv(d, "2") == pytest.approx(v2_exp, abs=1e-6)
    assert cur(d, "R1") == pytest.approx((2.0 - v2_exp) / 100.0, abs=1e-6)
    assert cur(d, "R2") == pytest.approx(v2_exp / 100.0, abs=1e-6)
    assert cur(d, "D1") == pytest.approx(28.0 / 3250.0, abs=1e-6)


def test_oracle_9_custom_parameters(client):
    d = analyze(
        client,
        "V1 1 0 DC 1\nR1 1 2 100\nD1 2 0 TUNNEL IP=5m VP=0.08 IV=0.5m VV=0.35 VF=0.5",
    )
    ll = d["load_line"]
    assert_load_line_shape(ll)
    assert len(ll["points"]) == 1
    assert ll["chosen"] == 0
    q = ll["points"][0]
    assert q["v"] == pytest.approx(0.5, abs=1e-6)
    assert q["i"] == pytest.approx(5e-3, abs=1e-6)
    assert q["region"] == "DIFFUSION" and q["stable"] is True
    assert diode(d)["ip"] == pytest.approx(5e-3)
    assert diode(d)["vf"] == pytest.approx(0.5)


# ── Kapılar ve hata durumları ────────────────────────────

def test_gate_rth_zero_direct_voltage_source(client):
    d = analyze(client, "V1 1 0 DC 0.5\nD1 1 0 TUNNEL", status=422)
    assert "arada direnç olmadan doğrudan bir gerilim kaynağına bağlı" in d["detail"]
    assert "Diyota seri bir direnç ekleyin" in d["detail"]


def test_gate_multiple_or_mixed_diodes(client):
    d1 = analyze(client, "V1 1 0 DC 2\nR1 1 2 100\nD1 2 3 TUNNEL\nD2 3 0 SI", status=422)
    assert "tek bir tünel diyot olmalı" in d1["detail"]
    d2 = analyze(client, "V1 1 0 DC 2\nR1 1 2 100\nD1 2 3 TUNNEL\nD2 3 0 TUNNEL", status=422)
    assert "tek bir tünel diyot olmalı" in d2["detail"]


def test_gate_waveform_and_ac_modes(client):
    wf = analyze(
        client,
        "V1 1 0 SINE(0 1 50)\nR1 1 2 100\nD1 2 0 TUNNEL",
        mode="AC_TIME", analysis_type="WAVEFORM", status=422,
    )
    assert "yalnızca DC devrelerde çözülür" in wf["detail"]
    assert "Dalga Şekli" not in wf["detail"]

    ac = analyze(
        client,
        "V1 1 0 AC_PHASOR(1, 0)\nR1 1 2 100\nD1 2 0 TUNNEL",
        mode="AC_PHASOR", analysis_type="NODAL", status=422,
    )
    assert "yalnızca DC devrelerde çözülür" in ac["detail"]

    sq = analyze(
        client,
        "V1 1 0 SQUARE(1 -1 1k)\nR1 1 2 100\nD1 2 0 TUNNEL",
        mode="DC", analysis_type="NODAL", status=422,
    )
    assert "yalnızca DC devrelerde çözülür" in sq["detail"]


def test_gate_thevenin_falls_back_to_nodal(client):
    d = analyze(
        client,
        "V1 1 0 DC 1\nR1 1 2 100\nD1 2 0 TUNNEL",
        analysis_type="THEVENIN",
        thevenin_terminals={"node_positive": "2", "node_negative": "0"},
    )
    assert d["status"] == "success"
    assert d["load_line"] is not None
    assert any(
        m.startswith("ℹ Thevenin Eşdeğeri uygulanamadı: tünel diyot doğrusal olmayan bir elemandır")
        for m in d["errors"]
    )
    assert "V_T" not in full_text(d)


def test_gate_coinciding_load_line_and_negative_rth(client):
    # Negatif direnç bölümüyle çakışan yük doğrusu: R_th = 100/3 Ω, V_th = 13/30 V
    coinc = analyze(
        client,
        f"V1 1 0 DC {13.0 / 30.0:.15g}\nR1 1 2 {100.0 / 3.0:.15g}\nD1 2 0 TUNNEL",
        status=422,
    )
    assert "çakışıyor" in coinc["detail"]

    # Bağımlı kaynakla R_th < 0 (F1 akımı pozitif geri besleme yapar: R_th = -100 Ω)
    neg = analyze(
        client,
        "V1 1 0 DC 1\nR1 1 2 100\nF1 2 0 I(R1) 2\nD1 2 0 TUNNEL",
        status=422,
    )
    assert "negatif" in neg["detail"] and "bağımlı kaynaklar" in neg["detail"]


# ── MESH, problar, anahtar, diğer diyotlarda null, asistan ─

def test_tunnel_mesh_and_probes(client):
    net = (
        "V1 1 0 DC 1\n"
        "R1 1 2 100\n"
        "D1 2 0 TUNNEL\n"
        "* PROBE VP1 V(2)\n"
        "* PROBE IP1 I(D1)"
    )
    d = analyze(client, net, analysis_type="MESH")
    assert d["status"] == "success"
    assert d["load_line"] is not None
    assert nv(d, "2") == pytest.approx(1.0 / 11.0, abs=1e-6)
    assert cur(d, "D1") == pytest.approx(0.1 / 11.0, abs=1e-6)
    probes = {p["probe_id"]: p["value"] for p in d["results"]["probe_results"]}
    assert probes["VP1"] == pytest.approx(1.0 / 11.0, abs=1e-6)
    assert probes["IP1"] == pytest.approx(0.1 / 11.0, abs=1e-6)
    t = full_text(d)
    assert "V_T" not in t
    assert "tünel diyot" in t
    assert not [s for s in strings(d) if "Vdiode" in s]


def test_tunnel_with_switch(client):
    d = analyze(client, "V1 1 0 DC 1\nS1 1 2 NO\nR1 2 3 50\nD1 3 0 TUNNEL")
    assert d["status"] == "success"
    assert titles(d)[0] == "Anahtar Konumu"
    assert diode(d)["region"] == "DIFFUSION"
    assert nv(d, "3") == pytest.approx(37.0 / 65.0, abs=1e-6)


def test_non_tunnel_diode_has_null_tunnel_fields_and_load_line(client):
    d = analyze(client, "V1 1 0 DC 5\nR1 1 2 1k\nD1 2 0 SI")
    assert d["load_line"] is None
    dd = diode(d)
    for field in ("region", "ip", "vp", "iv", "vv", "vf"):
        assert dd[field] is None


def test_assistant_tunnel_diode():
    net = "V1 1 0 DC 1\nR1 1 2 100\nD1 2 0 TUNNEL"
    parsed = parse_netlist(net + GND)
    results, _, _ = solve_circuit(
        parsed=parsed, mode=AnalysisMode.DC, frequency=None,
        analysis_type=AnalysisType.NODAL, thevenin_terminals=None,
    )
    shown = with_diode_states(parse_netlist(net + GND), results.diodes)
    d1 = next(e for e in shown.elements if e.id == "D1")
    desc = describe_element(d1)
    assert "tünel diyot" in desc
    assert "tünel bölgesi" in desc
    assert "V_Q =" in desc and "I_Q =" in desc
    assert "V_T" not in desc

    msgs = build_messages(
        shown, results, AnalysisType.NODAL, True, None, None,
        "Çalışma noktası nasıl seçildi?", [], False, [],
    )
    system = msgs[0]["content"]
    assert "tünel diyot" in system.lower()
    assert "V_T" not in system

    kv = known_values(shown, results, None, [])
    assert any(abs(v - 1.0 / 11.0) < 1e-6 for v in kv._typed.get("V", ()))
    assert any(abs(v - 10e-3) < 1e-9 for v in kv._typed.get("A", ()))
