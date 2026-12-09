"""
CircuitAnalyzer API — FastAPI Uygulama Giriş Noktası

Çalıştırma:
    uvicorn main:app --reload --port 8000

Endpoint'ler:
    GET  /health     → Sağlık kontrolü
    POST /analyze    → Devre analizi
    POST /parse-only → Sadece Netlist ayrıştırma (test/debug)
    POST /practice/check → Alıştırma modu: öğrenci cevaplarını değerlendir
    GET  /llm/status → İsteğe bağlı yerel yapay zekâ (Ollama) durumu
    POST /llm/ask    → Çözüm hakkında yapay zekâya soru (sayılar denetlenir)
    POST /llm/start  → Kurulu ama kapalı Ollama'yı başlat
    POST /llm/gpu/enable → Ollama'yı tümleşik ekran kartı ayarıyla yeniden başlat
    POST /llm/pull   → Modeli indir (GET: ilerleme, POST /llm/pull/cancel: iptal)
"""

import json
import threading
from contextlib import asynccontextmanager
from typing import Optional

from fastapi import FastAPI, HTTPException, Body, Request
from fastapi.responses import JSONResponse

from llm import devices, ollama, pull, system_info
from llm.assistant import answer_question
from models.request import (
    AnalysisRequest, AnalysisMode, AnalysisType, ProbeTarget,
    AnswerCheckRequest, LlmAskRequest, LlmPullRequest, ANALYSIS_REQUEST_EXAMPLES
)
from models.response import (
    AnalysisResponse, AnalysisResults, SolutionStep,
    NodeVoltage, ElementCurrent, ProbeResult, ComplexNumber,
    AnswerCheckResponse, LlmActionResult, LlmAnswerResponse, LlmDeviceOption, LlmNumberCheck,
    LlmPullStatus, LlmStatusResponse
)
from practice.checker import check_answer
from parser.netlist_parser import parse_netlist, to_lcapy_netlist, circuit_at_time
from solver.circuit_solver import solve_circuit, topology_gate, UNSOLVABLE_PREFIX
from solver.error_text import turkish_error


# ═══════════════════════════════════════════════════════
#  UYGULAMA OLUŞTURMA
# ═══════════════════════════════════════════════════════

tags_metadata = [
    {
        "name": "Sistem",
        "description": "Sunucu durumu, sürüm bilgisi ve sağlık kontrolü işlemleri.",
    },
    {
        "name": "Analiz",
        "description": "SPICE Netlist devre analizi, sembolik çözümleme ve adım adım çözüm dökümü.",
    },
    {
        "name": "Alıştırma",
        "description": "Öğrenci alıştırma modu: cevap okuma, değerlendirme ve hata teşhisi.",
    },
    {
        "name": "Yapay Zekâ",
        "description": (
            "İsteğe bağlı yerel dil modeli (Ollama). Kurulu değilse uygulama "
            "yapay zekâsız çalışır. Cevaplardaki sayılar çözümle denetlenir."
        ),
    },
]

@asynccontextmanager
async def _lifespan(_app):
    # NPU denetimi (~4 sn) açılışta arka planda yapılır; yapay zekâ kartı açılınca beklenmez
    devices.warm_up()
    yield
    # Programın açtığı NPU sunucusu ~9 GB RAM tutar; kapanırken bırakılmasın
    devices.stop_flm()


app = FastAPI(
    lifespan=_lifespan,
    title="Circuit Analyzer API",
    description=(
        "Devre analizi eğitim uygulaması — Python Backend.\n\n"
        "C# WPF Frontend'ten gelen SPICE Netlist'i alır,\n"
        "lcapy ile sembolik olarak çözer ve adım adım açıklama üretir."
    ),
    version="0.2.0",
    openapi_tags=tags_metadata,
)

# ═══════════════════════════════════════════════════════
#  YALNIZCA BU BİLGİSAYARDAKİ PROGRAM
# ═══════════════════════════════════════════════════════
# Çözücü yalnızca 127.0.0.1'de dinler, ama bilgisayarda açık bir web sayfası da
# oraya istek gönderebilir (ör. Ollama'yı yeniden başlatma, model indirme). WPF
# programı Origin başlığı göndermez; tarayıcılar başka siteden gelen her POST'ta
# gönderir. Başka bir ada yönelen istekler (DNS rebinding) de reddedilir.
# CORS izni bilerek verilmez: tarayıcı cevapları okuyamaz.

_LOCAL_HOSTS = {"127.0.0.1", "localhost", "[::1]", "testserver"}   # testserver: pytest TestClient
_FORBIDDEN_DETAIL = "Bu istek yalnızca Devre Analizi programından yapılabilir."


def _host_name(host_header: str) -> str:
    """'127.0.0.1:8123' → '127.0.0.1', '[::1]:80' → '[::1]'."""
    host = host_header.strip().lower()
    if host.startswith("["):
        return host.split("]", 1)[0] + "]"
    return host.rsplit(":", 1)[0] if ":" in host else host


def is_local_request(headers) -> bool:
    """İstek bu bilgisayardaki programdan mı (tarayıcıdaki bir siteden değil)?"""
    host = headers.get("host") or ""
    if _host_name(host) not in _LOCAL_HOSTS:
        return False
    origin = headers.get("origin")
    # Aynı adresteki /docs sayfası (geliştirici) kendi Origin'ini gönderir; ona izin var
    return origin is None or origin.lower() == f"http://{host.strip().lower()}"


@app.middleware("http")
async def _local_only(request: Request, call_next):
    if not is_local_request(request.headers):
        return JSONResponse(status_code=403, content={"detail": _FORBIDDEN_DETAIL})
    return await call_next(request)


# lcapy/SymPy çözümleri iş parçacığı havuzunda çalışır (sunucu donmaz, /health cevap
# verir) ama aynı anda tek çözüm yapılır: önbellekleri iş parçacığı güvenli değil.
_SOLVE_LOCK = threading.Lock()


# ═══════════════════════════════════════════════════════
#  ORTAK DENETİM
# ═══════════════════════════════════════════════════════

def _raise_if_netlist_invalid(parsed) -> None:
    """
    Boş netlist veya çözümü engelleyen hata (ör: bağımlı kaynağın kontrol
    elemanı yok) varsa HTTP 400 + Türkçe açıklama. Hatalı satır sessizce
    atlanıp devre eksik çözülürse yanlış sonuç çıkacağı için burada durulur.
    """
    if parsed.errors:
        raise HTTPException(
            status_code=400,
            detail="Netlist hatası: " + " ".join(parsed.errors)
        )
    if not parsed.elements:
        raise HTTPException(
            status_code=400,
            detail="Netlist'te hiçbir devre elemanı bulunamadı."
        )


def _raise_if_request_invalid(request) -> None:
    """İstekteki seçimler çelişkiliyse HTTP 400 + Türkçe açıklama."""
    t = request.thevenin_terminals
    if t is not None and t.node_positive.strip().upper() == t.node_negative.strip().upper():
        # Aynı düğüm: uçlar arası gerilim hep 0 → sahte "Rth = 0 Ω" çıkar
        raise HTTPException(
            status_code=400,
            detail="+ ve − terminaller aynı düğüm olamaz; eşdeğer devre iki farklı düğüm "
                   "arasında bulunur.")


def _topology_precheck(parsed, request, probes) -> list:
    """
    Çözümden önce hızlı yapı denetimi. Hata kesinse (yalnız R/L/C ve bağımsız kaynaklar varken
    kısa devre edilmiş gerilim kaynağı, kaynak halkası, GND'ye bağlı olmayan bölüm) HTTP 422 ile
    adıyla söyler. Döndürdüğü liste: bir ucu boşta kalan elemanlar için ⚠ uyarıları.
    Seçili Thevenin/Norton uçları ve gerilim probu düğümleri bilerek açık bırakılmış sayılır.
    """
    ignore = set()
    t = request.thevenin_terminals
    if t is not None:
        ignore.update((t.node_positive.strip(), t.node_negative.strip()))
    ignore.update(p.target for p in (probes or []) if str(getattr(p, "type", "")).upper() == "V")
    reason, warns = topology_gate(parsed, request.mode, request.analysis_type, ignore)
    if reason:
        raise HTTPException(status_code=422, detail=reason)
    return warns


# ═══════════════════════════════════════════════════════
#  ENDPOINT'LER
# ═══════════════════════════════════════════════════════

@app.get(
    "/health",
    tags=["Sistem"],
    summary="Sağlık kontrolü",
    description=(
        "Sunucunun ve sembolik çözücü servisinin çalışır durumda olduğunu doğrular.\n\n"
        "C# tarafı uygulama başladığında bu endpoint'i çağırarak "
        "Python backend'in hazır olup olmadığını kontrol eder."
    ),
    response_description="Servis sağlık durumu ve sürüm bilgisi",
)
async def health_check():
    """
    Sağlık kontrolü — sunucunun çalıştığını doğrular.

    C# tarafı uygulama başladığında bu endpoint'i çağırarak
    Python backend'in hazır olup olmadığını kontrol eder.
    """
    return {
        "status": "healthy",
        "service": "CircuitAnalyzer API",
        "version": "0.2.0",
        "solver": "lcapy (SymPy tabanlı sembolik çözücü)"
    }


@app.post(
    "/analyze",
    response_model=AnalysisResponse,
    tags=["Analiz"],
    summary="Devre analizi",
    description=(
        "Ana devre analizi endpoint'i.\n\n"
        "İş akışı:\n"
        "1. Netlist'i ayrıştır (parser)\n"
        "2. Analiz moduna göre devre çöz (solver — lcapy)\n"
        "3. Çözüm adımlarını üret\n"
        "4. Yapılandırılmış JSON yanıt döndür"
    ),
    response_description="Devre analizi sonuçları ve adım adım çözüm dökümü",
    responses={
        400: {"description": "Netlist ayrıştırma hatası"},
        422: {"description": "Doğrulama hatası"},
    },
)
def analyze_circuit(
    request: AnalysisRequest = Body(
        ...,
        openapi_examples=ANALYSIS_REQUEST_EXAMPLES,
    )
):
    """
    Ana devre analizi endpoint'i.

    İş akışı:
        1. Netlist'i ayrıştır (parser)
        2. Analiz moduna göre devre çöz (solver — lcapy)
        3. Çözüm adımlarını üret
        4. Yapılandırılmış JSON yanıt döndür

    Args:
        request: AnalysisRequest — Netlist + mod + hedefler

    Returns:
        AnalysisResponse — Sonuçlar + adım adım çözüm
    """

    # ── 1. NETLIST AYRIŞTIRMA ──
    try:
        parsed = parse_netlist(request.netlist, value_basis=request.value_display.value)
    except Exception as e:
        raise HTTPException(
            status_code=400,
            detail=f"Netlist ayrıştırma hatası: {turkish_error(e, 'netlist')}"
        )

    _raise_if_netlist_invalid(parsed)
    _raise_if_request_invalid(request)

    # Netlist'teki prob bilgilerini request'teki ile birleştir
    probes = list(request.target_probes or [])
    if parsed.probes:
        existing_ids = {p.id for p in probes}
        for pp in parsed.probes:
            if pp.id not in existing_ids:
                probes.append(
                    ProbeTarget(id=pp.id, type=pp.probe_type, target=pp.target)
                )

    # ── 2. DEVRE ÇÖZÜMÜ (lcapy) ──
    # Senkron uç nokta: FastAPI iş parçacığı havuzunda çalıştırır, uzun bir çözüm
    # sürerken sunucu öbür isteklere (/health, yapay zekâ durumu) cevap verir.
    warnings: list = _topology_precheck(parsed, request, probes)
    with _SOLVE_LOCK:
        results, solution_steps, errors = solve_circuit(
            parsed=parsed,
            mode=request.mode,
            frequency=request.frequency,
            analysis_type=request.analysis_type,
            thevenin_terminals=request.thevenin_terminals,
            target_probes=probes if probes else None,
            warnings=warnings,
            power_factor_target=request.power_factor_target,
            reciprocity_target=request.reciprocity_target,
            zener_range_target=request.zener_range_target,
            zener_range_given_min=request.zener_range_given_min,
            zener_range_given_max=request.zener_range_given_max,
            waveform_output=request.waveform_output,
        )

    # Tekil devre: sonuç yok, tek Türkçe açıklamayla "Devre çözülemedi"
    unsolvable = next((m for m in errors if m.startswith(UNSOLVABLE_PREFIX)), None)
    if unsolvable:
        raise HTTPException(status_code=422, detail=unsolvable[len(UNSOLVABLE_PREFIX):])

    has_problem = any("⚠" in m for m in errors + warnings)
    response = AnalysisResponse(
        status="warning" if has_problem else "success",
        mode=request.mode.value,
        analysis_type=request.analysis_type.value,
        value_display=request.value_display.value,
        results=results,
        solution_steps=solution_steps,
        errors=errors,
        warnings=warnings,

        transient=results.transient,
        power_summary=results.power_summary,
        resonance=results.resonance,
        transformer=results.transformer,
        three_phase=results.three_phase,
        wattmeters=results.wattmeters,
        diodes=results.diodes,
        zener_range=results.zener_range,
        waveform=results.waveform,
        load_line=results.load_line,
    )

    # Güvenlik ağı: sonsuz/NaN sayı JSON'a çevrilemez ve 500 hatası verir;
    # bunun yerine Türkçe bir açıklamayla dön.
    try:
        json.dumps(response.model_dump(mode="json"), allow_nan=False)
    except ValueError:
        raise HTTPException(
            status_code=422,
            detail="Devre çözülemedi: sonuçta sonsuz ya da tanımsız bir değer çıktı. "
                   "Devrede sıfır dirençli kol, kısa devre ya da bağlantısız düğüm olabilir; "
                   "lütfen devreyi kontrol edin."
        )
    return response


@app.post(
    "/parse-only",
    tags=["Analiz"],
    summary="Sadece Netlist ayrıştırma",
    description=(
        "Sadece Netlist ayrıştırma (debug endpoint'i).\n\n"
        "Solver'ı çağırmadan parser çıktısını ve lcapy dönüşümünü döndürür.\n"
        "C# tarafında Netlist formatını test etmek için kullanışlıdır."
    ),
    response_description="Ayrıştırılmış elemanlar ve lcapy netlist metni",
    responses={
        400: {"description": "Netlist ayrıştırma hatası"},
        422: {"description": "Doğrulama hatası"},
    },
)
def parse_only(
    request: AnalysisRequest = Body(
        ...,
        openapi_examples=ANALYSIS_REQUEST_EXAMPLES,
    )
):
    """
    Sadece Netlist ayrıştırma (debug endpoint'i).

    Solver'ı çağırmadan parser çıktısını ve lcapy dönüşümünü döndürür.
    C# tarafında Netlist formatını test etmek için kullanışlıdır.
    """
    try:
        parsed = parse_netlist(request.netlist, value_basis=request.value_display.value)
        lcapy_text = to_lcapy_netlist(parsed, request.frequency)
    except Exception as e:
        raise HTTPException(
            status_code=400,
            detail=f"Ayrıştırma hatası: {turkish_error(e, 'netlist')}"
        )

    return {
        "status": "parsed",
        "value_basis": parsed.value_basis,
        "element_count": len(parsed.elements),
        "elements": [
            {
                "id": e.id,
                "type": e.element_type.value,
                "node_positive": e.node_positive,
                "node_negative": e.node_negative,
                "value": e.value,
                "params": {
                    k: ([str(x) for x in v] if isinstance(v, list) else str(v))
                    if isinstance(v, (complex, list)) else v
                    for k, v in e.params.items()
                }
            }
            for e in parsed.elements
        ],
        "probes": [
            {"id": p.id, "type": p.probe_type, "target": p.target}
            for p in parsed.probes
        ],
        "has_ground": parsed.has_ground,
        "node_count": parsed.node_count,
        "lcapy_netlist": lcapy_text,
        "warnings": parsed.warnings,
        "errors": parsed.errors
    }


@app.post(
    "/practice/check",
    response_model=AnswerCheckResponse,
    tags=["Alıştırma"],
    summary="Öğrenci cevaplarını değerlendir",
    description=(
        "Alıştırma modunda öğrencinin yazdığı cevapları değerlendirir.\n\n"
        "Sorular /analyze yanıtındaki `results.practice` listesinden aynen gönderilir; "
        "sunucu durum tutmaz.\n\n"
        "Cevap yazımları: `4m`, `4 mA`, `0,004`, `2,5k`, `1k5`, `3,03∠-72,3`, "
        "`0,92-j2,89`, `(0,92 - j2,89) mA`.\n\n"
        "Yanlış cevaplarda sık yapılan hatalar teşhis edilir (işaret, birim öneki, "
        "tepe/etkin değer, radyan/derece, açının işareti) — doğru cevap söylenmez."
    ),
    response_description="Her soru için durum ve Türkçe geri bildirim",
)
def practice_check(request: AnswerCheckRequest):
    verdicts = [check_answer(item.question, item.answer) for item in request.items]
    return AnswerCheckResponse(
        verdicts=verdicts,
        correct_count=sum(1 for v in verdicts if v.status == "correct"),
        total=len(verdicts),
    )


_OLLAMA_INSTALL_HELP = (
    "Yerel yapay zekâ bulunamadı. İsterseniz ücretsiz Ollama programını "
    "ollama.com adresinden indirip her program gibi kurun; ardından programdaki "
    "“Modeli indir” düğmesiyle modeli indirin (terminal gerekmez). Uygulamanın "
    "geri kalanı yapay zekâ olmadan da tam çalışır."
)
_OLLAMA_STOPPED_HELP = (
    "Ollama bu bilgisayarda kurulu ama şu an kapalı. “Başlat” düğmesiyle açabilirsiniz."
)


def _device_options(selected: Optional[str]):
    """Çalıştığı yer seçenekleri, otomatik seçim ve ekran kartı ayarı gerekip gerekmediği."""
    npu = devices.npu_info(selected)
    gpu = devices.gpu_info()
    auto = devices.auto_choice(npu, gpu)
    auto_name = {"npu": "NPU", "gpu": "ekran kartı", "cpu": "işlemci"}[auto]
    if gpu.kind == "dedicated":
        gpu_note = f"{gpu.name}; Ollama kendiliğinden kullanır."
    elif gpu.kind == "integrated":
        gpu_note = f"{gpu.name}; Ollama ekran kartı ayarıyla yeniden başlatılır."
    else:
        gpu_note = "Bu bilgisayarda yapay zekâya uygun ekran kartı bulunamadı."
    options = [
        LlmDeviceOption(id="auto", label="Otomatik", available=True,
                        note=f"En hızlısını seçer. Bu bilgisayarda: {auto_name}."),
        LlmDeviceOption(id="gpu", label="Ekran kartı", available=gpu.kind != "none", note=gpu_note),
        LlmDeviceOption(id="cpu", label="İşlemci", available=True,
                        note="Her bilgisayarda çalışır; en yavaşı olabilir."),
        LlmDeviceOption(id="npu", label="NPU", available=npu.available,
                        note=("FastFlowLM ile. İşlemci ve ekran kartı boş kalır." if npu.available
                              else npu.reason)),
    ]
    needs_restart = gpu.kind == "integrated" and not devices.igpu_enabled()
    return options, auto, needs_restart


@app.get(
    "/llm/status",
    response_model=LlmStatusResponse,
    tags=["Yapay Zekâ"],
    summary="Yerel yapay zekâ durumu",
    description="Ollama çalışıyor mu ve hangi modeller kurulu? Hata fırlatmaz; en fazla ~2 sn sürer.",
)
def llm_status():
    st = ollama.get_status()
    ram = system_info.total_ram_gb()
    advice = system_info.recommend(ram)
    installed = st.available or system_info.find_ollama_app() is not None
    selected = ollama.pick_model(None, st.models, preferred=advice.model)
    if not st.available:
        message = _OLLAMA_STOPPED_HELP if installed else _OLLAMA_INSTALL_HELP
    elif not st.models:
        message = (f"Ollama çalışıyor ama kurulu model yok. “Modeli indir” düğmesiyle "
                   f"{advice.model} modelini indirin (ya da terminalde: “ollama pull {advice.model}”).")
    else:
        message = f"Yapay zekâ hazır — model: {selected}"
    disk = system_info.free_disk_gb()
    options, auto, needs_restart = _device_options(selected)
    return LlmStatusResponse(
        available=st.available, version=st.version, models=st.models,
        recommended_model=advice.model, selected_model=selected, message=message,
        ollama_installed=installed,
        ram_gb=round(ram, 1) if ram is not None else None,
        free_disk_gb=round(disk, 1) if disk is not None else None,
        fit=advice.fit, approx_size_gb=advice.approx_size_gb, advice_message=advice.message,
        device_options=options, auto_device=auto, gpu_needs_restart=needs_restart,
        placement=devices.placement_text(ollama.running_models() if st.available else None),
    )


@app.post(
    "/llm/gpu/enable",
    response_model=LlmActionResult,
    tags=["Yapay Zekâ"],
    summary="Ollama'yı tümleşik ekran kartı ayarıyla yeniden başlat",
    description=(
        "Ollama'yı kapatıp OLLAMA_IGPU_ENABLE=1 ile yeniden açar (yalnız bu oturum; Windows ayarı "
        "değişmez, program kapanınca bu Ollama da kapanır). Hazır olmasını beklemez. Model indirmesi "
        "sürerken hiçbir şey kapatılmaz (ok=false). restore_command: önceki Ollama'yı geri açacak komut; "
        "POST /llm/gpu/release bunu kendisi yapar."
    ),
)
def llm_gpu_enable():
    if pull.MANAGER.running:
        return LlmActionResult(
            ok=False,
            message="Model indirmesi sürüyor. İndirme bitince ya da iptal edilince yeniden deneyin.")
    if devices.restart_ollama_with_igpu():
        return LlmActionResult(ok=True, message="Ollama ekran kartı ayarıyla yeniden başlatılıyor…",
                               restore_command=devices.igpu_restore_command())
    return LlmActionResult(ok=False, message="Ollama bu bilgisayarda bulunamadı.")


@app.post(
    "/llm/gpu/release",
    response_model=LlmActionResult,
    tags=["Yapay Zekâ"],
    summary="Ekran kartı ayarlı Ollama'yı kapat, önceki Ollama'yı geri aç",
    description=(
        "Program kapanırken çağrılır. Bizim başlattığımız ekran kartı ayarlı Ollama'yı kapatır (en çok ~5 sn "
        "bekler) ve ayardan önce çalışan Ollama'yı aynen açar (tepsi uygulaması / yalnız sunucu / hiçbiri). "
        "Geri açılan Ollama programdan bağımsızdır. Yapılacak bir şey yoksa hemen döner."
    ),
)
def llm_gpu_release():
    ok, message = devices.release_igpu()
    return LlmActionResult(ok=ok, message=message)


@app.post(
    "/llm/start",
    response_model=LlmActionResult,
    tags=["Yapay Zekâ"],
    summary="Kurulu ama kapalı Ollama'yı başlat",
    description="Ollama'yı açar; hazır olmasını beklemez (durum /llm/status ile yoklanır).",
)
def llm_start():
    if ollama.get_status().available:
        return LlmActionResult(ok=True, message="Ollama zaten çalışıyor.")
    if system_info.start_ollama():
        return LlmActionResult(ok=True, message="Ollama başlatılıyor…")
    return LlmActionResult(ok=False, message="Ollama bu bilgisayarda bulunamadı. Önce kurmanız gerekiyor.")


def _pull_status() -> LlmPullStatus:
    s = pull.MANAGER.snapshot()
    return LlmPullStatus(
        model=s.model, state=s.state, completed_bytes=s.completed, total_bytes=s.total,
        percent=round(s.percent, 1) if s.percent is not None else None,
        speed_bps=round(s.speed_bps, 1), eta_seconds=round(s.eta_seconds) if s.eta_seconds else None,
        message=s.message,
    )


@app.post(
    "/llm/pull",
    response_model=LlmPullStatus,
    tags=["Yapay Zekâ"],
    summary="Yapay zekâ modelini indir (terminal gerekmez)",
    description=(
        "İndirmeyi arka planda başlatır ve hemen döner; ilerleme GET /llm/pull ile yoklanır. "
        "Model verilmezse bilgisayarın belleğine göre önerilen model indirilir. "
        "Diskte yer yoksa 400, zaten bir indirme sürüyorsa 409, Ollama kapalıysa 503."
    ),
    responses={400: {"description": "Diskte yer yok"}, 409: {"description": "İndirme zaten sürüyor"},
               503: {"description": "Ollama çalışmıyor"}},
)
def llm_pull(request: LlmPullRequest = Body(default=LlmPullRequest())):
    if not ollama.get_status().available:
        raise HTTPException(status_code=503, detail=_OLLAMA_INSTALL_HELP)
    advice = system_info.recommend(system_info.total_ram_gb())
    model = (request.model or advice.model).strip()
    size = system_info.APPROX_SIZE_GB.get(model, advice.approx_size_gb)
    disk = system_info.free_disk_gb()
    if disk is not None and disk < size + system_info.DISK_MARGIN_GB:
        raise HTTPException(
            status_code=400,
            detail=f"Diskte yeterli yer yok: yaklaşık {size + system_info.DISK_MARGIN_GB:.0f} GB gerekli, "
                   f"{disk:.1f}".replace(".", ",") + " GB boş.")
    if not pull.MANAGER.start(model):
        raise HTTPException(status_code=409, detail="Bir model indirmesi zaten sürüyor.")
    return _pull_status()


@app.get(
    "/llm/pull",
    response_model=LlmPullStatus,
    tags=["Yapay Zekâ"],
    summary="Model indirme durumu",
)
def llm_pull_status():
    return _pull_status()


@app.post(
    "/llm/pull/cancel",
    response_model=LlmActionResult,
    tags=["Yapay Zekâ"],
    summary="Model indirmeyi iptal et",
    description="İptal edilen indirme yeniden başlatılınca kaldığı yerden devam eder.",
)
def llm_pull_cancel():
    if pull.MANAGER.cancel():
        return LlmActionResult(ok=True, message="İndirme iptal ediliyor…")
    return LlmActionResult(ok=False, message="Süren bir indirme yok.")


@app.post(
    "/llm/ask",
    response_model=LlmAnswerResponse,
    tags=["Yapay Zekâ"],
    summary="Çözüm hakkında yapay zekâya soru",
    description=(
        "Devre yeniden çözülür ve modele yalnızca doğrulanmış anlatım verilir. "
        "Cevaptaki her sayı çözümle karşılaştırılır (doğrulanamayanlar `note` alanında). "
        "`practice: true` iken model sonuçları görmez ve cevabı veren sayılar ■■ ile gizlenir.\n\n"
        "İşlemcide çalışan modellerde cevap 1 dakikayı bulabilir."
    ),
    responses={
        400: {"description": "Netlist hatası ya da kurulu model yok"},
        503: {"description": "Ollama çalışmıyor"},
    },
)
def llm_ask(request: LlmAskRequest):
    # Senkron uç nokta: FastAPI iş parçacığı havuzunda çalıştırır, uzun model
    # cevabı beklenirken diğer istekler (ör. /health) bloklanmaz.
    st = ollama.get_status()
    preferred = system_info.recommend(system_info.total_ram_gb()).model
    npu_first = request.device in (None, devices.AUTO, devices.NPU)
    if not st.available:
        # NPU seçiliyse (ya da Otomatik NPU'yu seçecekse) Ollama'nın açık olması gerekmez
        if not (npu_first and devices.npu_info(request.model or preferred).available):
            raise HTTPException(status_code=503, detail=_OLLAMA_INSTALL_HELP)
        model = request.model or preferred
    else:
        model = ollama.pick_model(request.model, st.models, preferred=preferred)
    if model is None:
        raise HTTPException(
            status_code=400,
            detail=f"Ollama'da kurulu model yok. Terminalde “ollama pull {ollama.RECOMMENDED_MODEL}” yazın.")

    try:
        parsed = parse_netlist(request.netlist, value_basis=request.value_display.value)
    except Exception as e:
        raise HTTPException(status_code=400,
                            detail=f"Netlist ayrıştırma hatası: {turkish_error(e, 'netlist')}")
    _raise_if_netlist_invalid(parsed)
    _raise_if_request_invalid(request)

    _topology_precheck(parsed, request, None)
    with _SOLVE_LOCK:
        results, _, solve_errors = solve_circuit(
            parsed=parsed, mode=request.mode, frequency=request.frequency,
            analysis_type=request.analysis_type, thevenin_terminals=request.thevenin_terminals,
            warnings=[],
            power_factor_target=request.power_factor_target,
            reciprocity_target=request.reciprocity_target,
            zener_range_target=request.zener_range_target,
            zener_range_given_min=request.zener_range_given_min,
            zener_range_given_max=request.zener_range_given_max,
            waveform_output=request.waveform_output,
        )
    # Çözülemeyen devre: model sonuçsuz kalır ve sayı uydurur; /analyze ile aynı açıklama
    unsolvable = next((m for m in solve_errors if m.startswith(UNSOLVABLE_PREFIX)), None)
    if unsolvable:
        raise HTTPException(status_code=422, detail=unsolvable[len(UNSOLVABLE_PREFIX):])
    is_dc = request.mode == AnalysisMode.DC
    frequency = request.frequency
    if frequency is None and not is_dc:
        # Frekans boşsa çözücü kaynak frekansını kullanır; anlatımdaki ω ile aynı olsun
        frequency = next((e.params["frequency"] for e in parsed.elements
                          if e.params.get("frequency")), None)
    if results.resonance is not None:
        # Rezonansta devre f₀'da çözülür; asistan da anlatımdaki frekansı görsün
        frequency = results.resonance.f0

    # Geçici durum çözüldüyse asistan anahtarlı devreyi görür; diğer durumlarda devre t > 0
    # konumuyla çözülmüştür, asistan da aynı devreyi görsün
    shown = parsed if results.transient is not None else circuit_at_time(parsed, "after")
    if results.diodes and not request.practice:
        # Diyotların çözümdeki durumu (iletimde/yalıtımda) asistanın devre tarifine yazılır.
        # Alıştırmada yazılmaz: durum ve akım çözümün parçasıdır (I_D = I_R gibi cevabı verir).
        from solver.diode import with_diode_states
        shown = with_diode_states(shown, results.diodes)
    try:
        r = devices.route(request.device, model)
    except devices.DeviceUnavailable as e:
        raise HTTPException(status_code=400, detail=f"Seçilen yer kullanılamıyor: {e}")
    devices.make_room(r)   # önce öbür modeli RAM'den çıkar, sonra bunu yükle
    if r.where == devices.NPU and not devices.ensure_flm(r.model):
        if request.device == devices.NPU:
            raise HTTPException(status_code=503, detail="NPU programı (FastFlowLM) başlatılamadı.")
        if not st.available:
            raise HTTPException(status_code=503, detail=_OLLAMA_INSTALL_HELP)
        r = devices.Route("ollama", None, model)   # Otomatik: NPU açılmazsa Ollama ile devam
        devices.make_room(r)
    try:
        out = answer_question(
            shown, results, request.analysis_type, is_dc, frequency,
            request.thevenin_terminals, request.question,
            [t.model_dump() for t in request.history], r.model,
            practice=request.practice, practice_questions=request.practice_questions,
            base=r.base_url, options=r.options,
        )
    except ollama.OllamaTimeout:
        raise HTTPException(
            status_code=504,
            detail="Yapay zekâ zamanında cevap veremedi; model bu bilgisayarda yavaş çalışıyor olabilir. "
                   "Daha kısa bir soru deneyin ya da “Çalıştığı yer” ayarını değiştirin.")
    except ollama.OllamaUnavailable:
        if r.where == devices.NPU:
            raise HTTPException(status_code=503, detail="NPU programı (FastFlowLM) cevap vermiyor.")
        raise HTTPException(status_code=503, detail=_OLLAMA_INSTALL_HELP)
    except ollama.OllamaError as e:
        raise HTTPException(status_code=400, detail=f"Yapay zekâ hatası: {e}")
    devices.remember(r)

    return LlmAnswerResponse(
        answer=out["answer"], model=r.model,
        numbers=[LlmNumberCheck(text=t, status=s) for t, s in out["numbers"]],
        note=out["note"], device=r.where,
        placement=devices.placement_text(ollama.running_models() if r.where != devices.NPU else None),
    )
