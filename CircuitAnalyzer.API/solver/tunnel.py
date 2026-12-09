"""
CircuitAnalyzer API — Tünel diyot ve yük doğrusu çözücüsü (Faz 4a-3)

Tünel diyotun I–V eğrisi üç doğru parçasından oluşan parçalı doğrusal modelle temsil edilir:
    1. V ≤ V_P:          I = g₁·V                          (g₁ = I_P / V_P > 0; ters bölgede devam eder)
    2. V_P ≤ V ≤ V_V:    I = I_P + g₂·(V − V_P)            (g₂ = (I_V − I_P) / (V_V − V_P) < 0, R_N = 1/g₂)
    3. V ≥ V_V:          I = I_V + g₃·(V − V_V)            (g₃ = (I_P − I_V) / (V_F − V_V) > 0)

Dış devre, diyot uçlarından 0 V ve 1 V test kaynaklarıyla iki sayısal DC çözümü yapılarak
Thevenin eşdeğerine (V_th, R_th) ya da yatay akım kaynağı yük doğrusuna (R_th = ∞) indirgenir.
Yük doğrusu ile üç bölümün kesişimleri bulunur, kararlılıkları sınıflandırılır, çalışma noktası
seçilir ve devre bu noktadaki eşdeğer gerilim kaynağı (V_Q) ile çözülür.
"""

from dataclasses import dataclass
import math
import re
from typing import Dict, List, Optional, Tuple

from models.request import AnalysisMode, AnalysisType
from models.response import (
    ExplanationBlock, ExplanationSection, LoadLinePoint, LoadLineSummary, LoadLineXY,
)
from parser.netlist_parser import (
    DIODE_TYPES, PHASOR_SOURCES, SINE_SOURCES, SWITCH_NOTE, TUNNEL_DEFAULTS,
    WAVEFORM_ONLY_SOURCES, ElementType, ParsedCircuit, ParsedElement,
    circuit_at_time, has_switches,
)


TUNNEL_REGION_LABELS: Dict[str, str] = {
    "REVERSE": "ters yönde (tünel iletimi)",
    "TUNNEL": "tünel bölgesi",
    "PEAK": "tepe noktası",
    "NEGATIVE": "negatif direnç bölgesi",
    "VALLEY": "çukur noktası",
    "DIFFUSION": "klasik diyot bölgesi",
}

TUNNEL_SINGLE_REASON = (
    "Tünel diyot şimdilik tek başına çözülür: devrede tek bir tünel diyot olmalı ve başka diyot "
    "olmamalı (yük doğrusu yöntemi tek diyot için kurulur)."
)
TUNNEL_DC_ONLY_REASON = (
    "Tünel diyot şimdilik yalnızca DC devrelerde çözülür (Düğüm Gerilimleri veya Çevre Akımları yöntemiyle)."
)
TUNNEL_RTH_ZERO_REASON = (
    "Tünel diyot arada direnç olmadan doğrudan bir gerilim kaynağına bağlı: diyotun gerilimini "
    "kaynak belirler, yük doğrusu dikey olur ve çalışma noktası bulunamaz. Diyota seri bir direnç ekleyin."
)
TUNNEL_NEG_RTH_REASON = (
    "Diyotun uçlarından görülen eşdeğer direnç negatif (bağımlı kaynaklar nedeniyle); "
    "yük doğrusu yöntemi uygulanamaz."
)
TUNNEL_COINCIDE_REASON = (
    "Yük doğrusu eğrinin negatif direnç bölümüyle çakışıyor; sonsuz çalışma noktası var. "
    "Direnci ya da kaynağı biraz değiştirin."
)


@dataclass
class TunnelAnalysis:
    """Tünel diyot yük doğrusu hesabının anlatım ve sonuç için tüm ara değerleri."""
    diode: ParsedElement
    ip: float
    vp: float
    iv: float
    vv: float
    vf: float
    g1: float
    g2: float
    r_n: float
    g3: float
    is_default: bool
    i_0: float
    i_1: float
    b: float
    i_sc: float
    v_th: Optional[float]
    r_th: Optional[float]
    summary: LoadLineSummary
    chosen_point: LoadLinePoint
    v_q: float
    i_q: float


def _r10(x: float) -> float:
    if not math.isfinite(x):
        return x
    if abs(x) < 1e-15:
        return 0.0
    return float(f"{x:.10g}")


def pwl_slopes(ip: float, vp: float, iv: float, vv: float, vf: float) -> Tuple[float, float, float, float]:
    """Parçalı doğrusal modelin üç eğimi ve negatif direnci: (g1, g2, r_n, g3)."""
    g1 = ip / vp
    g2 = (iv - ip) / (vv - vp)
    r_n = 1.0 / g2
    g3 = (ip - iv) / (vf - vv)
    return g1, g2, r_n, g3


def eval_pwl(v: float, ip: float, vp: float, iv: float, vv: float, vf: float) -> float:
    """Verilen V_D geriliminde parçalı doğrusal tünel diyot akımı I_D (A)."""
    g1, g2, _, g3 = pwl_slopes(ip, vp, iv, vv, vf)
    if v <= vp:
        return g1 * v
    if v <= vv:
        return ip + g2 * (v - vp)
    return iv + g3 * (v - vv)


def tunnel_gate_reason(
    parsed: ParsedCircuit, mode: AnalysisMode, analysis_type: AnalysisType,
) -> Optional[str]:
    """Tünel diyot içeren devre için giriş kapısı (diğer diyotlar, AC/WAVEFORM, desteklenmeyen elemanlar)."""
    diodes = [e for e in parsed.elements if e.element_type in DIODE_TYPES]
    if len(diodes) != 1 or diodes[0].params.get("model") != "TUNNEL":
        return TUNNEL_SINGLE_REASON

    has_non_dc_source = any(
        e.element_type in SINE_SOURCES + PHASOR_SOURCES + WAVEFORM_ONLY_SOURCES
        or e.element_type == ElementType.THREE_PHASE_SOURCE
        for e in parsed.elements
    )
    if analysis_type == AnalysisType.WAVEFORM or mode != AnalysisMode.DC or has_non_dc_source:
        return TUNNEL_DC_ONLY_REASON

    odd = [
        e.id for e in parsed.elements
        if e.element_type in (
            ElementType.TRANSFORMER, ElementType.THREE_PHASE_LOAD, ElementType.WATTMETER,
        )
    ]
    if odd:
        return (
            f"Diyotlu devrelerde transformatör, üç fazlı yük ve wattmetre şimdilik "
            f"kullanılamaz ({', '.join(odd)})."
        )
    return None


def _compute_load_line(circuit: ParsedCircuit, diode: ParsedElement) -> Tuple[float, float, float, Optional[float], Optional[float]]:
    """
    Diyot yerine 0 V ve 1 V test kaynağı koyup iki sayısal DC çözümüyle yük doğrusunu bulur.
    Dönüş: (i_0, i_1, b, v_th, r_th). Hata durumunda DiodeUnsolvable.
    """
    from solver.diode import DiodeUnsolvable, _Singular, _Unsupported, _dc_solve, _search_base, _voltage_loop

    base = _search_base(circuit)
    used = {e.id.upper() for e in base}
    test_id = "__Vtunnel_test__"
    while test_id.upper() in used:
        test_id += "_"

    def make_test(voltage: float) -> ParsedElement:
        return ParsedElement(
            id=test_id,
            element_type=ElementType.DC_SOURCE,
            node_positive=diode.node_positive,
            node_negative=diode.node_negative,
            value=voltage,
        )

    test0 = make_test(0.0)
    if _voltage_loop(base + [test0]):
        raise DiodeUnsolvable(TUNNEL_RTH_ZERO_REASON)

    try:
        _, cur0 = _dc_solve(base + [test0])
        _, cur1 = _dc_solve(base + [make_test(1.0)])
    except _Unsupported as e:
        raise DiodeUnsolvable(
            f"{e} elemanı tünel diyotlu devrelerde şimdilik kullanılamıyor (tünel diyotlu devrede "
            "direnç, DC kaynak, bobin, kondansatör ve bağımlı kaynak kullanılabilir)."
        )
    except _Singular:
        raise DiodeUnsolvable(
            "Diyotun uçlarından görülen devre çözülemedi (tekil sistem): devrede GND'ye bağlı "
            "olmayan bir bölüm, kısa devre edilmiş bir gerilim kaynağı ya da çelişen kaynaklar olabilir."
        )

    i_0 = float(cur0[test_id])
    i_1 = float(cur1[test_id])
    b = i_1 - i_0
    b_tol = 1e-11 * max(1.0, abs(i_0), abs(i_1))
    if b > b_tol:
        raise DiodeUnsolvable(TUNNEL_NEG_RTH_REASON)
    if abs(b) <= b_tol:
        return i_0, i_1, 0.0, None, None
    r_th = -1.0 / b
    v_th = i_0 * r_th
    return i_0, i_1, b, v_th, r_th


def _classify_region(v: float, vp: float, vv: float, pt_tol: float) -> str:
    if abs(v - vp) <= pt_tol:
        return "PEAK"
    if abs(v - vv) <= pt_tol:
        return "VALLEY"
    if v < -pt_tol:
        return "REVERSE"
    if v < vp:
        return "TUNNEL"
    if v < vv:
        return "NEGATIVE"
    return "DIFFUSION"


def _intersect_load_line(
    i_sc: float, b: float, ip: float, vp: float, iv: float, vv: float, vf: float,
) -> Tuple[List[Tuple[float, float, str, Optional[bool]]], int]:
    """
    Yük doğrusu I = i_sc + b·V ile üç parçalı eğrinin kesişimlerini bulur.
    Dönüş: ([(v, i, region, stable), ...], chosen_index).
    """
    from solver.diode import DiodeUnsolvable

    g1, g2, _, g3 = pwl_slopes(ip, vp, iv, vv, vf)
    seg_tol = 1e-9 * max(1.0, vf)
    raw_roots: List[Tuple[float, float]] = []

    segments = [
        (g1, 0.0, 0.0, -math.inf, vp, False),
        (g2, vp, ip, vp, vv, True),
        (g3, vv, iv, vv, math.inf, False),
    ]
    for g, v0, i0, lo, hi, is_neg in segments:
        denom = g - b
        if abs(denom) <= 1e-9 * max(abs(g), abs(b), 1.0):
            # Eğimler eşit: negatif direnç bölümüyle çakışıyorsa sonsuz çözüm vardır
            if is_neg and abs((i_sc + b * vp) - ip) <= 1e-9 * max(ip, abs(i_sc), 1.0):
                raise DiodeUnsolvable(TUNNEL_COINCIDE_REASON)
            continue
        v_root = (i_sc - i0 + g * v0) / denom
        if lo - seg_tol <= v_root <= hi + seg_tol:
            # Köşe noktalarına sayısal tolerans içindeyse tam köşe değerine oturt
            if abs(v_root - vp) <= seg_tol:
                v_root, i_root = vp, ip
            elif abs(v_root - vv) <= seg_tol:
                v_root, i_root = vv, iv
            else:
                i_root = i_sc + b * v_root
            raw_roots.append((v_root, i_root))

    raw_roots.sort(key=lambda pair: pair[0])

    # Köşe noktalarında (tepe/çukur) iki komşu bölümün aynı kökü vermesini tekilleştir
    deduped: List[Tuple[float, float]] = []
    for v_r, i_r in raw_roots:
        if deduped and abs(v_r - deduped[-1][0]) <= seg_tol:
            continue
        deduped.append((v_r, i_r))

    if not deduped:
        raise DiodeUnsolvable(
            "Yük doğrusu ile tünel diyot eğrisinin kesişim noktası hesaplanamadı."
        )

    n = len(deduped)
    classified: List[Tuple[float, float, str, Optional[bool]]] = []
    for v_r, i_r in deduped:
        region = _classify_region(v_r, vp, vv, seg_tol)
        if region in ("REVERSE", "TUNNEL", "DIFFUSION"):
            stable: Optional[bool] = True
        elif region in ("PEAK", "VALLEY"):
            stable = None
        else:
            # 3 kesişimde ortadaki (negatif direnç) kararsızdır; tek noktada L ve C'ye bağlıdır
            stable = False if n == 3 else None
        classified.append((v_r, i_r, region, stable))

    chosen = next((idx for idx, item in enumerate(classified) if item[3] is True), 0)
    return classified, chosen


def analyze_tunnel(circuit: ParsedCircuit, diode: ParsedElement) -> TunnelAnalysis:
    """Tünel diyot yük doğrusu analizini hesaplar ve LoadLineSummary üretir."""
    ip = float(diode.params["ip"])
    vp = float(diode.params["vp"])
    iv = float(diode.params["iv"])
    vv = float(diode.params["vv"])
    vf = float(diode.params["vf"])
    g1, g2, r_n, g3 = pwl_slopes(ip, vp, iv, vv, vf)

    is_default = (
        abs(ip - TUNNEL_DEFAULTS["IP"]) <= 1e-12
        and abs(vp - TUNNEL_DEFAULTS["VP"]) <= 1e-12
        and abs(iv - TUNNEL_DEFAULTS["IV"]) <= 1e-12
        and abs(vv - TUNNEL_DEFAULTS["VV"]) <= 1e-12
        and abs(vf - TUNNEL_DEFAULTS["VF"]) <= 1e-12
    )

    i_0, i_1, b, v_th, r_th = _compute_load_line(circuit, diode)
    i_sc = i_0
    raw_points, chosen = _intersect_load_line(i_sc, b, ip, vp, iv, vv, vf)

    # Eksen aralığı: diyot eğrisine ve kesişim noktalarına göre (V_th'e göre DEĞİL)
    v_lo_pt = min(p[0] for p in raw_points)
    v_hi_pt = max(p[0] for p in raw_points)
    v_margin = 0.1 * max(vf, v_hi_pt - v_lo_pt)
    v_min = min(-0.1 * vf, v_lo_pt - v_margin)
    v_max = max(1.15 * vf, v_hi_pt + v_margin)

    # Parçalı doğrusal eğrinin eksen aralığındaki köşe noktaları (artan V)
    curve_vs = [v_min]
    if v_min < vp < v_max:
        curve_vs.append(vp)
    if v_min < vv < v_max:
        curve_vs.append(vv)
    curve_vs.append(v_max)
    curve_raw = [(vx, eval_pwl(vx, ip, vp, iv, vv, vf)) for vx in curve_vs]

    all_is = [iy for _, iy in curve_raw] + [p[1] for p in raw_points]
    i_lo = min(all_is)
    i_hi = max(all_is)
    i_margin = 0.1 * max(i_hi - i_lo, ip, 1e-12)
    i_min = i_lo - i_margin
    i_max = i_hi + i_margin

    points = [
        LoadLinePoint(
            name=f"Q{k}",
            v=_r10(v_r),
            i=_r10(i_r),
            region=reg,
            stable=stab,
        )
        for k, (v_r, i_r, reg, stab) in enumerate(raw_points, 1)
    ]
    curve = [LoadLineXY(v=_r10(vx), i=_r10(iy)) for vx, iy in curve_raw]

    summary = LoadLineSummary(
        device_id=diode.id,
        v_th=None if v_th is None else _r10(v_th),
        r_th=None if r_th is None else _r10(r_th),
        i_sc=_r10(i_sc),
        curve=curve,
        v_min=_r10(v_min),
        v_max=_r10(v_max),
        i_min=_r10(i_min),
        i_max=_r10(i_max),
        peak=LoadLineXY(v=_r10(vp), i=_r10(ip)),
        valley=LoadLineXY(v=_r10(vv), i=_r10(iv)),
        points=points,
        chosen=chosen,
    )

    v_q, i_q = raw_points[chosen][0], raw_points[chosen][1]
    return TunnelAnalysis(
        diode=diode,
        ip=ip, vp=vp, iv=iv, vv=vv, vf=vf,
        g1=g1, g2=g2, r_n=r_n, g3=g3,
        is_default=is_default,
        i_0=i_0, i_1=i_1, b=b, i_sc=i_sc,
        v_th=v_th, r_th=r_th,
        summary=summary,
        chosen_point=points[chosen],
        v_q=v_q,
        i_q=i_q,
    )


def solve_tunnel_circuit(
    parsed: ParsedCircuit,
    mode: AnalysisMode,
    frequency,
    analysis_type: AnalysisType,
    target_probes,
    warnings,
):
    """Tünel diyotlu devre tam akışı: kapı → yük doğrusu → V_Q eşdeğer devre → _solve_core → sonuçlar."""
    from solver.circuit_solver import UNSOLVABLE_PREFIX, _solve_core
    from solver.diode import (
        _REFUSED, DiodeInfo, DiodeReport, DiodeUnsolvable,
        _complete_results, _scrub_steps, _scrub_text, _unsolvable,
    )

    why = tunnel_gate_reason(parsed, mode, analysis_type)
    if why:
        return _unsolvable(why)

    switched = has_switches(parsed)
    circuit = circuit_at_time(parsed, "after") if switched else parsed
    diode = next(e for e in circuit.elements if e.element_type in DIODE_TYPES)

    try:
        analysis = analyze_tunnel(circuit, diode)
    except DiodeUnsolvable as e:
        return _unsolvable(str(e))

    q_pt = analysis.chosen_point
    info = DiodeInfo(
        id=diode.id,
        model="TUNNEL",
        v_t=0.0,
        anode=diode.node_positive,
        cathode=diode.node_negative,
        state="TUNNEL",
        group=[diode.id],
        rep=diode.id,
        v_ak=analysis.v_q,
        region=q_pt.region,
        ip=analysis.ip,
        vp=analysis.vp,
        iv=analysis.iv,
        vv=analysis.vv,
        vf=analysis.vf,
    )
    report = DiodeReport(diodes=[info], combos_tried=0, circuit=circuit)

    # Eşdeğer devre: tünel diyot yerine çalışma noktası gerilimi V_Q olan gizli DC kaynağı
    used = {e.id.upper() for e in circuit.elements}
    lcapy_hidden = f"Vdiode_{diode.id}"
    while lcapy_hidden.upper() in used:
        lcapy_hidden += "_"
    sub = ParsedElement(
        id=diode.id,
        element_type=ElementType.DC_SOURCE,
        node_positive=diode.node_positive,
        node_negative=diode.node_negative,
        value=analysis.v_q,
        params={
            "diode_of": diode.id,
            "model": "TUNNEL",
            "lcapy_name": lcapy_hidden,
            "tunnel_region": q_pt.region,
        },
    )
    equiv_elems = [sub if e.id == diode.id else e for e in circuit.elements]
    equiv_probes = [
        p for p in circuit.probes
        if not (p.probe_type == "I" and p.target == diode.id)
    ]
    equiv = ParsedCircuit(
        elements=equiv_elems,
        probes=equiv_probes,
        has_ground=circuit.has_ground,
        raw_netlist=circuit.raw_netlist,
        warnings=list(circuit.warnings),
        errors=list(circuit.errors),
        node_positions=dict(circuit.node_positions),
        value_basis=circuit.value_basis,
        diode_report=report,
    )
    equiv.node_count = circuit.node_count
    report.equivalent = equiv

    core_type = analysis_type
    if analysis_type not in (AnalysisType.NODAL, AnalysisType.MESH):
        refused_map = dict(_REFUSED)
        refused_map[AnalysisType.ZENER_RANGE] = ("Zener Aralığı", "Zener Aralığı yöntemi")
        report.refused = refused_map.get(analysis_type, (analysis_type.value, analysis_type.value))
        core_type = AnalysisType.NODAL

    probes = [
        p for p in (target_probes or [])
        if not (str(getattr(p, "type", "")).upper() == "I" and p.target == diode.id)
    ]

    results, steps, errors = _solve_core(
        equiv, mode, frequency, core_type, None, probes or None, warnings,
    )
    names = {lcapy_hidden: diode.id}
    _scrub_steps(steps, names)
    errors = [_scrub_text(m, names) for m in errors]
    if any(m.startswith(UNSOLVABLE_PREFIX) for m in errors) or not results.node_voltages:
        return results, steps, errors

    _complete_results(results, report, equiv, circuit, target_probes, errors)
    results.load_line = analysis.summary

    from explainer.tunnel_narrative import build_tunnel_sections
    try:
        head = build_tunnel_sections(analysis, report)
    except Exception as e:
        from solver.error_text import turkish_error
        errors.append(f"ℹ Tünel diyot anlatımı oluşturulamadı: {turkish_error(e, 'tünel diyot anlatımı')}")
        head = []

    rest = list(results.explanation)
    at = next((k + 1 for k, sec in enumerate(rest) if sec.title == "Devreyi Tanıyalım"), 0)
    results.explanation = rest[:at] + head + rest[at:]
    if switched:
        results.explanation.insert(0, ExplanationSection(
            title="Anahtar Konumu", blocks=[ExplanationBlock(kind="note", text=SWITCH_NOTE)],
        ))

    if report.refused is not None:
        title, what = report.refused
        errors.append(
            f"ℹ {title} uygulanamadı: tünel diyot doğrusal olmayan bir elemandır; {what} "
            "yalnızca doğrusal devrelerde geçerlidir. Sonuçlar Düğüm Gerilimleri yöntemiyle verildi."
        )

    # Alıştırma: tünel diyot adını geçen soruları ve V_Q·I_Q ≠ 0 iken P_TOTAL sorusunu çıkar
    pat = re.compile(r"(?<![\w])(" + re.escape(diode.id) + r")(?![\w])")
    lossy = abs(analysis.v_q * analysis.i_q) > 1e-15
    results.practice = [
        q for q in results.practice
        if not (pat.search(q.id) or pat.search(q.label) or pat.search(q.description)
                or (lossy and q.id == "P_TOTAL"))
    ]
    return results, steps, errors
