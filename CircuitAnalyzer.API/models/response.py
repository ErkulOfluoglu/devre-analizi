"""
CircuitAnalyzer API — Yanıt (Response) Şemaları

Python backend'in C# Frontend'e döndürdüğü yapılandırılmış çıktı.

★ Halüsinasyon Önleme Stratejisi:
   solution_steps alanı, LLM'in kendi matematik üretmesini önler.
   AI bu adımları okuyup pedagojik dille öğrenciye anlatır —
   tüm denklemler ve sonuçlar SymPy/lcapy'den gelir.
"""

from typing import Optional, List, Dict, Any, Union, Literal
from pydantic import BaseModel, Field, ConfigDict
from pydantic.json_schema import SkipJsonSchema


# ═══════════════════════════════════════════════════════
#  DEĞER TİPLERİ
# ═══════════════════════════════════════════════════════

class ComplexNumber(BaseModel):
    """
    Karmaşık sayı gösterimi — AC analiz sonuçları için.

    İki form arasında tam dönüşüm sağlar:
        Dikdörtgensel: Z = a + jb
        Kutupsal:      Z = r∠θ°

    Dönüşüm formülleri:
        r = √(a² + b²)       θ = atan2(b, a) × 180/π
        a = r·cos(θ·π/180)   b = r·sin(θ·π/180)
    """
    model_config = ConfigDict(
        json_schema_extra={
            "examples": [
                {
                    "real": 3.0,
                    "imaginary": 4.0,
                    "magnitude": 5.0,
                    "phase_degrees": 53.1301,
                    "rectangular_str": "3+j4",
                    "polar_str": "5∠53.13°",
                }
            ]
        }
    )

    real: float = Field(..., description="Reel kısım (a)")
    imaginary: float = Field(..., description="Sanal kısım (b)")
    magnitude: float = Field(..., description="Büyüklük: |Z| = √(a²+b²)")
    phase_degrees: float = Field(..., description="Faz açısı (derece): θ = atan2(b,a)")
    rectangular_str: str = Field(..., description="Dikdörtgensel gösterim: '50+j30'")
    polar_str: str = Field(..., description="Kutupsal gösterim: '58.31∠30.96°'")


# ═══════════════════════════════════════════════════════
#  SONUÇ BİLEŞENLERİ
# ═══════════════════════════════════════════════════════

class NodeVoltage(BaseModel):
    """
    Düğüm gerilimi sonucu.

    DC modda: saf float (ör: 6.0 V)
    AC modda: ComplexNumber (ör: 7.07+j7.07 V = 10∠45° V)
    """
    value: Union[float, ComplexNumber] = Field(
        ..., description="Gerilim değeri (DC: float, AC: karmaşık)")
    unit: str = Field(default="V", description="Birim (Volt)")
    label: Optional[str] = Field(
        default=None, description="Düğüm etiketi (ör: Düğüm 0 için 'GND')")


class ElementCurrent(BaseModel):
    """
    Eleman akımı sonucu.

    direction alanı pasif işaret kuralına (PSC) göre akım yönünü belirtir:
        "1→2" = node_positive'den node_negative'e doğru
    """
    value: Union[float, ComplexNumber] = Field(
        ..., description="Akım değeri (DC: float, AC: karmaşık)")
    unit: str = Field(default="A", description="Birim (Amper)")
    direction: str = Field(
        ..., description="Akım yönü (ör: '1→2')")


class ProbeResult(BaseModel):
    """Ölçüm probu sonucu — C#'taki TestProbe elemanının cevabı."""
    probe_id: str = Field(..., description="Prob kimliği (ör: VP1)")
    type: str = Field(..., description="V=Gerilim, I=Akım")
    value: Union[float, ComplexNumber] = Field(
        ..., description="Ölçüm sonucu")
    unit: str = Field(..., description="Birim (V veya A)")


class TheveninResult(BaseModel):
    """
    Thevenin eşdeğer devresi sonucu.

    İki terminal (port) arasındaki devrenin eşdeğeri:
        Vth: Açık devre gerilimi (Open Circuit Voltage)
        Zth: Thevenin empedansı (tüm bağımsız kaynaklar sıfırlanır)

    Thevenin Eşdeğer Devre:
        ┌──── Zth ────┐
        │              │
       (+)            (+)
       Vth        Terminal Çifti
       (−)            (−)
        │              │
        └──────────────┘
    """
    model_config = ConfigDict(
        json_schema_extra={
            "examples": [
                {
                    "vth": {
                        "real": 6.0,
                        "imaginary": 0.0,
                        "magnitude": 6.0,
                        "phase_degrees": 0.0,
                        "rectangular_str": "6",
                        "polar_str": "6∠0°",
                    },
                    "zth": {
                        "real": 666.67,
                        "imaginary": 0.0,
                        "magnitude": 666.67,
                        "phase_degrees": 0.0,
                        "rectangular_str": "666.67",
                        "polar_str": "666.67∠0°",
                    },
                    "node_positive": "2",
                    "node_negative": "0",
                }
            ]
        }
    )

    vth: ComplexNumber = Field(
        ..., description="Thevenin gerilimi (Vth)")
    zth: ComplexNumber = Field(
        ..., description="Thevenin empedansı (Zth)")
    node_positive: str = Field(
        ..., description="Pozitif terminal düğümü")
    node_negative: str = Field(
        ..., description="Negatif terminal düğümü")


class NortonResult(BaseModel):
    """
    Norton eşdeğer devresi sonucu — Thevenin'in dual'i.

        In: Kısa devre akımı (Short Circuit Current) — terminaller
            kısa devre edildiğinde (+)'dan (−)'ye dış yoldan akan akım.
        Zn: Norton empedansı = Zth (kaynaklar sıfırlanmış port empedansı)
        Yn: Norton admitansı = 1 / Zn

    Thevenin ↔ Norton dönüşümü:
        In = Vth / Zth      Zn = Zth

    Norton Eşdeğer Devre (akım kaynağı (+) terminale doğru akıtır):
        ┌───────┬───────┐
        │       │       │
       (↑)In   Zn     (+)
        │       │   Terminal Çifti
        │       │     (−)
        └───────┴───────┘
    """
    model_config = ConfigDict(
        json_schema_extra={
            "examples": [
                {
                    "i_n": {
                        "real": 0.009,
                        "imaginary": 0.0,
                        "magnitude": 0.009,
                        "phase_degrees": 0.0,
                        "rectangular_str": "0.009",
                        "polar_str": "0.009∠0°",
                    },
                    "z_n": {
                        "real": 666.67,
                        "imaginary": 0.0,
                        "magnitude": 666.67,
                        "phase_degrees": 0.0,
                        "rectangular_str": "666.67",
                        "polar_str": "666.67∠0°",
                    },
                    "y_n": {
                        "real": 0.0015,
                        "imaginary": 0.0,
                        "magnitude": 0.0015,
                        "phase_degrees": 0.0,
                        "rectangular_str": "0.0015",
                        "polar_str": "0.0015∠0°",
                    },
                    "node_positive": "2",
                    "node_negative": "0",
                }
            ]
        }
    )

    i_n: ComplexNumber = Field(
        ..., description="Norton akımı (In) — kısa devre akımı")
    z_n: Optional[ComplexNumber] = Field(
        default=None,
        description="Norton empedansı (Zn = Zth). Yn = 0 ise sonsuzdur ve null döner.")
    y_n: ComplexNumber = Field(
        ..., description="Norton admitansı (Yn = 1/Zn), birim: S (Siemens)")
    node_positive: str = Field(
        ..., description="Pozitif terminal düğümü")
    node_negative: str = Field(
        ..., description="Negatif terminal düğümü")


class SourceContribution(BaseModel):
    """Süperpozisyon: yalnızca bir kaynak aktifken bulunan değerler."""
    source_id: str = Field(..., description="Aktif kaynağın kimliği (ör: V1, I1)")
    frequency: Optional[float] = Field(
        default=None, description="Kaynağın frekansı (Hz); DC kaynak için null")
    zeroed_sources: List[str] = Field(
        default_factory=list,
        description="Sıfırlanan diğer kaynaklar ve nasıl sıfırlandıkları")
    node_voltages: Dict[str, ComplexNumber] = Field(
        default_factory=dict, description="Bu kaynağın düğüm gerilimlerine katkısı")
    element_currents: Dict[str, ComplexNumber] = Field(
        default_factory=dict, description="Bu kaynağın eleman akımlarına katkısı")
    error: Optional[str] = Field(
        default=None, description="Alt devre çözülemediyse sebebi")


class MeshInfo(BaseModel):
    """Çevre akımları yönteminde bir çevre (göz)."""
    index: int = Field(..., description="Çevre numarası (I₁ için 1)")
    current: ComplexNumber = Field(..., description="Çevre akımı (A)")
    nodes: List[str] = Field(
        ..., description="Çevrenin dolaştığı düğümler (ilk düğüm sonda tekrar eder)")
    elements: List[str] = Field(
        ..., description="Çevredeki elemanlar (dolaşma sırasıyla)")


class ExplanationBlock(BaseModel):
    """
    Anlatımın tek bir parçası.

    kind:
        text   → düz açıklama paragrafı
        math   → denklem / formül satırı (eşit aralıklı yazı tipiyle gösterilir)
        result → bölümün vardığı sonuç (vurgulanır)
        note   → ek bilgi / ipucu
        check  → doğrulama (✓) satırı
    """
    kind: Literal["text", "math", "result", "note", "check"] = Field(
        ..., description="Blok türü: text, math, result, note veya check")
    text: str = Field(..., description="Blok metni (Türkçe; formüller düz metin)")


class ExplanationSection(BaseModel):
    """Anlatımın bir bölümü (ör: 'Düğüm Denklemleri (KCL)')."""
    title: str = Field(..., description="Bölüm başlığı")
    blocks: List[ExplanationBlock] = Field(
        default_factory=list, description="Bölümün sıralı içerik blokları")


class SeriesParallelReduction(BaseModel):
    """
    Tek bir seri/paralel indirgeme adımı (topoloji analizi).

    Örnek: R1 ∥ R2 → Req1 = R1·R2/(R1+R2) = 666.7 Ω
    """
    type: Literal["series", "parallel"] = Field(
        ..., description="Bağlantı tipi: 'series' (seri) veya 'parallel' (paralel)")
    elements: List[str] = Field(
        ..., description="Birleştirilen iki kol (orijinal eleman veya önceki eşdeğer, ör: ['R1', 'Req1'])")
    result_name: str = Field(
        ..., description="Oluşan eşdeğer kolun adı (ör: Req1, Ceq1, Zeq1)")
    nodes: List[str] = Field(
        ..., description="Eşdeğer kolun bağlandığı iki düğüm")
    formula: str = Field(
        ..., description="Sayısal formül (ör: 'Req1 = R1·R2/(R1+R2) = 1000·2000/(1000+2000) = 666.7 Ω')")
    latex: str = Field(..., description="Formülün LaTeX gösterimi")
    impedance: Optional[ComplexNumber] = Field(
        default=None,
        description="Eşdeğer empedans (Ω); AC'de frekans yoksa null")
    original_elements: List[str] = Field(
        ..., description="Eşdeğerin kapsadığı tüm orijinal elemanlar")


class ElementPower(BaseModel):
    """
    Tek bir elemanın gücü — pasif işaret kuralıyla (PSC) EMİLEN güç.

    V = V(+) − V(−), I = (+)'dan (−)'ye eleman içinden akan akım.
        AC (PEAK): S = ½ · V · I*   (fazör genlikleri tepe değerdir)
        AC (RMS):  S = V · I*       (fazör genlikleri etkin değerdir)
        DC:        S = V · I        (Q = 0)

    Güç veren kaynaklarda P negatiftir (emilen güç < 0).
    """
    element_id: str = Field(..., description="Eleman kimliği (ör: R1, VAC1)")
    role: Literal["source", "load"] = Field(
        ..., description="'source' = bağımsız kaynak, 'load' = pasif eleman")
    complex_power: ComplexNumber = Field(
        ..., description="Karmaşık güç S = P + jQ (emilen, VA)")
    active_power: float = Field(
        ..., description="Aktif güç P = Re(S) [W] — negatifse eleman güç verir")
    reactive_power: float = Field(
        ..., description="Reaktif güç Q = Im(S) [VAR] — L: Q>0, C: Q<0")
    apparent_power: float = Field(
        ..., description="Görünür güç |S| = √(P²+Q²) [VA]")
    power_factor: Optional[float] = Field(
        default=None,
        description="Güç faktörü cos φ = |P|/|S| (|S| = 0 ise null)")
    power_factor_type: Optional[Literal["geri", "ileri", "birim"]] = Field(
        default=None,
        description="'geri' = endüktif (akım gerilimin gerisinde), "
                    "'ileri' = kapasitif, 'birim' = saf direnç")


class PowerAnalysis(BaseModel):
    """
    Güç analizi — eleman güçleri + kaynak/yük toplamları + güç dengesi.

    Tellegen teoremi: Σ S (tüm elemanlar, emilen) = 0
        → kaynakların verdiği karmaşık güç = yüklerin çektiği karmaşık güç
    """
    convention: str = Field(
        ..., description="Kullanılan formül: AC'de 'S = ½·V·I* (tepe fazör)' veya 'S = V·I* (etkin/RMS fazör)', DC'de 'P = V·I'")
    elements: Dict[str, ElementPower] = Field(
        default_factory=dict, description="Eleman bazında güçler")
    total_supplied: ComplexNumber = Field(
        ..., description="Kaynakların verdiği toplam karmaşık güç (Σ −S_kaynak)")
    total_absorbed: ComplexNumber = Field(
        ..., description="Pasif elemanların çektiği toplam karmaşık güç (Σ S_yük)")
    power_factor: Optional[float] = Field(
        default=None,
        description="Kaynaklardan görülen devre güç faktörü cos φ = P/|S|")
    power_factor_type: Optional[Literal["geri", "ileri", "birim"]] = Field(
        default=None, description="Devre güç faktörü tipi")
    balance_error: float = Field(
        ..., description="Güç dengesi hatası |S_verilen − S_çekilen| (≈0 olmalı)")


# ═══════════════════════════════════════════════════════
#  ÇÖZÜM ADIMLARI (LLM Halüsinasyon Kalkanı)
# ═══════════════════════════════════════════════════════

class SolutionStep(BaseModel):
    """
    Çözümün tek bir adımı.

    Bu yapı, LLM'e (yapay zekaya) hazır matematik verir:
    - equations: Python/sembolik denklemler (SymPy çıktısı)
    - latex_formula: LaTeX formülü (doğrudan render edilebilir)
    - result_snapshot: Bu adımdaki ara sonuçlar

    LLM bu adımı alır ve pedagojik dille öğrenciye anlatır:
    "Adım 2'de KCL uygulayarak şu denklemi elde ederiz: ..."
    """
    model_config = ConfigDict(
        json_schema_extra={
            "examples": [
                {
                    "step_number": 1,
                    "title": "KCL — Düğüm 2 Denklemi",
                    "description": "Düğüm 2'ye bağlı kolların akımları toplamı Kirchhoff Akım Yasası (KCL) gereği sıfıra eşitlenir.",
                    "equations": ["(V2 - 12)/1000 + V2/2000 = 0"],
                    "latex_formula": r"\frac{V_2 - 12}{1000} + \frac{V_2}{2000} = 0",
                    "result_snapshot": {"V2": 8.0},
                }
            ]
        }
    )

    step_number: int = Field(..., description="Adım sırası (1, 2, 3...)")
    title: str = Field(
        ..., description="Adım başlığı (ör: 'KCL — Düğüm 2 Denklemi')")
    description: str = Field(
        ..., description="Açıklayıcı metin (Türkçe)")
    equations: List[str] = Field(
        default_factory=list,
        description="Sembolik denklemler (ör: ['V2/1000 + V2/2000 = 0.012'])")
    latex_formula: Optional[str] = Field(
        default=None,
        description="LaTeX formülü (ör: '\\frac{V_2}{1000} + ...')")
    result_snapshot: Optional[Dict[str, Any]] = Field(
        default=None,
        description="Bu adımdaki ara sonuçlar (ör: {'V2': 8.0})")


# ═══════════════════════════════════════════════════════
#  BİRLEŞİK SONUÇLAR
# ═══════════════════════════════════════════════════════

class PracticeAlternative(BaseModel):
    """Yaygın bir hatanın vereceği değer ve öğrenciye söylenecek açıklama."""
    value: ComplexNumber = Field(..., description="Hatalı yolun verdiği değer")
    message: str = Field(..., description="Bu değer girilirse gösterilecek Türkçe açıklama")
    accepted: bool = Field(
        default=False,
        description=("True ise hata değil, kabul edilen eşdeğer bir doğru biçimdir "
                     "(ör. rezonansta f₁ için tam yarım güç değeri); girilirse 'doğru' sayılır"))


class PracticeQuestion(BaseModel):
    """
    Alıştırma modunda öğrenciye sorulan tek bir büyüklük.

    Cevap 'expected' ile karşılaştırılır; arayüz bu değeri öğrenci
    'Çözümü Göster' diyene kadar göstermez.
    """
    id: str = Field(..., description="Soru kimliği (ör: V2, I_R1, MESH1, VTH, RTH)")
    label: str = Field(..., description="Gösterim sembolü (ör: V₂, I_R1, I₁, Vth)")
    description: str = Field(..., description="Türkçe soru metni")
    unit: Literal["V", "A", "Ω", "W", "VAR", "VA", "F", "H", "s", "Hz", ""] = Field(
        ..., description=("Beklenen birim (s: saniye — geçici durum sorularında zaman sabitesi / süre; "
                          "Hz: rezonans sorularında frekans)"))
    group: Literal["main", "extra"] = Field(
        ..., description="main: yöntemin asıl bilinmeyenleri; extra: ek sorular")
    is_ac: bool = Field(..., description="True → cevap fazör (karmaşık) olmalı")
    frequency: Optional[float] = Field(
        default=None, description="AC sorularında fazörün frekansı (Hz)")
    expected: ComplexNumber = Field(..., description="Doğru cevap")
    scale: float = Field(
        ..., description="Aynı türdeki büyüklüklerin tipik değeri — beklenen 0 iken tolerans için")
    hint: str = Field(..., description="Yanlış cevapta gösterilecek genel ipucu (cevabı vermez)")
    sign_hint: str = Field(..., description="İşaret ters girildiğinde gösterilecek açıklama")
    alternatives: List[PracticeAlternative] = Field(
        default_factory=list, description="Yaygın hataların değerleri ve açıklamaları")


class AnswerVerdict(BaseModel):
    """Bir cevabın değerlendirmesi."""
    question_id: str = Field(..., description="Soru kimliği")
    status: Literal["correct", "close", "partial", "wrong", "invalid", "empty"] = Field(
        ..., description=(
            "correct: doğru (±%1) · close: çok yakın (±%5, yuvarlama) · "
            "partial: kısmen (ör. büyüklük doğru açı eksik, birim yanlış) · "
            "wrong: yanlış · invalid: okunamadı · empty: boş"))
    message: str = Field(..., description="Öğrenciye gösterilecek Türkçe geri bildirim")
    understood_as: Optional[str] = Field(
        default=None, description="Cevabın nasıl okunduğu (ör: '4 mA')")


class AnswerCheckResponse(BaseModel):
    """POST /practice/check yanıtı."""
    verdicts: List[AnswerVerdict] = Field(default_factory=list, description="Soru sırasıyla değerlendirmeler")
    correct_count: int = Field(..., description="Doğru cevap sayısı")
    total: int = Field(..., description="Değerlendirilen soru sayısı")


class LlmDeviceOption(BaseModel):
    """'Çalıştığı yer' seçeneklerinden biri."""
    id: str = Field(..., description="auto | gpu | cpu | npu")
    label: str = Field(..., description="Görünen ad")
    available: bool = Field(..., description="Bu bilgisayarda seçilebilir mi")
    note: str = Field(default="", description="Seçeneğin altındaki Türkçe açıklama ya da kullanılamama sebebi")


class LlmStatusResponse(BaseModel):
    """GET /llm/status — yerel yapay zekâ (Ollama) durumu."""
    available: bool = Field(..., description="Ollama çalışıyor mu")
    version: Optional[str] = Field(default=None, description="Ollama sürümü")
    models: List[str] = Field(default_factory=list, description="Kurulu modeller")
    recommended_model: str = Field(..., description="Önerilen model adı")
    selected_model: Optional[str] = Field(
        default=None, description="Model belirtilmezse kullanılacak model")
    message: str = Field(..., description="Öğrenciye gösterilecek Türkçe durum / kurulum bilgisi")
    ollama_installed: bool = Field(
        default=False, description="Ollama programı bu bilgisayarda kurulu mu (çalışmıyor olsa bile)")
    ram_gb: Optional[float] = Field(default=None, description="Toplam bellek (GB)")
    free_disk_gb: Optional[float] = Field(default=None, description="Modellerin ineceği diskteki boş yer (GB)")
    fit: str = Field(
        default="unknown",
        description="Belleğe göre uygunluk: good (≥16 GB), ok (8–16 GB), low (<8 GB), unknown")
    approx_size_gb: float = Field(default=0.0, description="Önerilen modelin yaklaşık indirme boyutu (GB)")
    advice_message: str = Field(default="", description="Belleğe göre Türkçe tavsiye cümlesi")
    device_options: List[LlmDeviceOption] = Field(
        default_factory=list, description="Çalıştığı yer seçenekleri (Otomatik, Ekran kartı, İşlemci, NPU)")
    auto_device: str = Field(default="cpu", description="Otomatik seçilince kullanılacak yer: npu | gpu | cpu")
    placement: Optional[str] = Field(
        default=None, description="Modelin şu an çalıştığı yer (ör. 'ekran kartında'); bilinmiyorsa boş")
    gpu_needs_restart: bool = Field(
        default=False,
        description="Tümleşik ekran kartı var ama Ollama onu kullanacak ayarla açılmadı (POST /llm/gpu/enable)")


class LlmPullStatus(BaseModel):
    """GET/POST /llm/pull — model indirme durumu."""
    model: Optional[str] = Field(default=None, description="İndirilen model")
    state: Literal["idle", "running", "done", "error", "cancelled"] = Field(..., description="İndirme durumu")
    completed_bytes: int = Field(default=0, description="İnen bayt")
    total_bytes: int = Field(default=0, description="Toplam bayt (bilinmiyorsa 0)")
    percent: Optional[float] = Field(default=None, description="Yüzde (toplam bilinmiyorsa null)")
    speed_bps: float = Field(default=0.0, description="Hız (bayt/sn)")
    eta_seconds: Optional[float] = Field(default=None, description="Tahmini kalan süre (sn)")
    message: str = Field(default="", description="Türkçe durum mesajı")


class LlmActionResult(BaseModel):
    """POST /llm/start, /llm/pull/cancel, /llm/gpu/enable ve /llm/gpu/release yanıtı."""
    ok: bool = Field(..., description="İşlem yapıldı mı")
    message: str = Field(..., description="Türkçe açıklama")
    restore_command: Optional[List[str]] = Field(
        default=None,
        description=("Yalnız /llm/gpu/enable: ayar için kapatılan Ollama'yı eski hâliyle açacak komut; "
                     "çözücü ölmüşse program bunu kendisi çalıştırır. Kapalıydıysa boş"))


class LlmNumberCheck(BaseModel):
    """Cevaptaki bir sayının denetimi."""
    text: str = Field(..., description="Sayının cevaptaki hâli (ör. '4 mA')")
    status: Literal["verified", "unverified", "redacted"] = Field(
        ..., description="verified: çözümle uyuşuyor · unverified: doğrulanamadı · redacted: alıştırmada gizlendi")


class LlmAnswerResponse(BaseModel):
    """POST /llm/ask yanıtı."""
    answer: str = Field(..., description="Modelin cevabı (alıştırmada cevap sayıları ■■ ile gizlenmiş)")
    model: str = Field(..., description="Kullanılan model")
    numbers: List[LlmNumberCheck] = Field(default_factory=list, description="Cevaptaki sayıların denetimi")
    note: Optional[str] = Field(
        default=None, description="Doğrulanamayan / gizlenen sayılar için Türkçe uyarı")
    device: str = Field(default="ollama", description="Cevabın üretildiği yer: npu | gpu | cpu | ollama")
    placement: Optional[str] = Field(
        default=None, description="Cevaptan sonra modelin çalıştığı yer (ör. 'ekran kartında')")


class TransientQuantityResult(BaseModel):
    """
    Geçici durumda bir büyüklüğün zaman fonksiyonu.

    t < 0 iken değer `before` (sabit); t ≥ 0 iken
    x(t) = final + (start − final)·e^(−t/τ).
    """
    id: str = Field(..., description="Büyüklük kimliği (ör: V_C1, I_C1)")
    label: str = Field(..., description="Gösterim etiketi (ör: V_C1)")
    unit: Literal["V", "A"] = Field(..., description="Birim (SI)")
    before: float = Field(..., description="x(0⁻): anahtar değişmeden önceki sabit değer")
    start: float = Field(..., description="x(0⁺): anahtar değiştikten hemen sonraki değer")
    final: float = Field(..., description="x(∞): kararlı hâl değeri")


class TransientResult(BaseModel):
    """
    Geçici durum sonucu (analysis_type = TRANSIENT ve devre uygunsa dolu, yoksa null).

    quantities: ilk iki büyüklük depolayıcı elemanın gerilimi (V) ve akımı (I)'dır;
    sonrasında isteğe bağlı olarak diğer elemanlar gelebilir. Yönler elemanın netlistteki
    düğüm sırasıyla aynıdır (akım n1 → n2, V = V(n1) − V(n2)).
    """
    element: str = Field(..., description="Depolayıcı elemanın Id'si (ör: C1)")
    kind: Literal["C", "L"] = Field(..., description="'C' kondansatör, 'L' bobin")
    tau: float = Field(..., description="Zaman sabitesi τ (saniye)")
    r_th: float = Field(..., description="Elemanın t > 0 devresinde gördüğü direnç (ohm)")
    quantities: List[TransientQuantityResult] = Field(
        default_factory=list, description="Zamana bağlı büyüklükler (V sonra I)")


class PowerCompensation(BaseModel):
    """
    Güç katsayısı düzeltmesi (kompanzasyon) sonucu.
    """
    target_pf: float = Field(..., description="Hedef güç katsayısı cos φ₂ (0 < cos φ₂ ≤ 1)")
    q_c: Optional[float] = Field(default=None, description="Gerekli kapasitif reaktif güç Q_C (VAR)")
    c: Optional[float] = Field(default=None, description="Kaynağa paralel eklenecek kondansatör sığası C (F)")
    i_before: Optional[float] = Field(default=None, description="Kompanzasyondan önceki kaynak akımı büyüklüğü (A)")
    i_after: Optional[float] = Field(default=None, description="Kompanzasyondan sonraki kaynak akımı büyüklüğü (A)")
    applied: bool = Field(..., description="Kompanzasyon hesabı uygulanıp doğrulandı mı")
    reason: Optional[str] = Field(default=None, description="Uygulanamadıysa Türkçe açıklaması")


class PowerSummary(BaseModel):
    """
    Güç ve Güç Katsayısı (POWER) yöntemi özeti.
    """
    p: float = Field(..., description="Kaynakların verdiği toplam aktif güç P (W)")
    q: float = Field(..., description="Kaynakların verdiği toplam reaktif güç Q (VAR)")
    s: float = Field(..., description="Kaynakların verdiği toplam görünür güç S (VA)")
    pf: float = Field(..., description="Güç katsayısı cos φ = P/S")
    pf_type: Literal["lagging", "leading", "unity"] = Field(
        ..., description="Güç katsayısı tipi: lagging (geri/endüktif), leading (ileri/kapasitif), unity (birim)")
    phi_deg: float = Field(..., description="Empedans/güç açısı φ (derece)")
    compensation: Optional[PowerCompensation] = Field(
        default=None, description="Hedef cos φ verildiyse kompanzasyon hesabı, verilmediyse null")


class ResonanceCurve(BaseModel):
    """Rezonans eğrisi: seride |I|(f), paralelde |Z|(f) (analitik, 400 nokta)."""
    quantity: Literal["I", "Z"] = Field(..., description="Eğrinin büyüklüğü: seride I, paralelde Z")
    unit: Literal["A", "Ω"] = Field(..., description="y ekseninin birimi")
    f: List[float] = Field(..., description="Frekanslar (Hz), artan sırada; f₀ tam bir noktadır")
    y: List[float] = Field(..., description="Her frekanstaki |I| (A) ya da |Z| (Ω), seçili gösterimde")


class ResonanceSummary(BaseModel):
    """
    Rezonans (RESONANCE) yöntemi özeti — seri ya da paralel RLC.
    Kaynağın frekansı kullanılmaz; f₀ devrenin L ve C'sinden bulunur.
    """
    kind: Literal["series", "parallel"] = Field(..., description="Devre biçimi: seri ya da paralel RLC")
    f0: float = Field(..., description="Rezonans frekansı f₀ = 1/(2π√(LC)) (Hz)")
    w0: float = Field(..., description="Açısal rezonans frekansı ω₀ = 1/√(LC) (rad/s)")
    x: float = Field(..., description="Rezonanstaki reaktans X = ω₀L = 1/(ω₀C) (Ω)")
    q: float = Field(..., description="Kalite faktörü Q (seri: X/R, paralel: R/X)")
    bw: float = Field(..., description="Bant genişliği BW = f₀/Q (Hz)")
    f1: float = Field(..., description="Alt kesim frekansı, kitap biçimi f₀ − BW/2 (Hz, yaklaşık)")
    f2: float = Field(..., description="Üst kesim frekansı, kitap biçimi f₀ + BW/2 (Hz, yaklaşık)")
    f1_exact: float = Field(..., description="Tam alt yarım güç frekansı (Hz)")
    f2_exact: float = Field(..., description="Tam üst yarım güç frekansı (Hz); f2_exact − f1_exact = BW")
    z0: float = Field(..., description="Rezonanstaki empedans Z₀ = R (Ω)")
    i0: float = Field(..., description="Rezonansta kaynak akımı (A), seçili gösterimde")
    v0: float = Field(..., description="Rezonansta L ve C üzerindeki gerilim (V), seçili gösterimde")
    curve: ResonanceCurve = Field(..., description="Rezonans eğrisi")
    via_source_transform: bool = Field(
        default=False,
        description=("True: seri R + paralel LC ('tank') devresi kaynak dönüşümüyle paralel RLC'ye "
                     "denk alındı (kind = 'parallel'; z0 = R, i0 = kaynağın gerçek akımı = 0, "
                     "v0 = V_x); eğri dönüştürülmüş devrenin |Z|(f) değeridir"))


class TransformerSummary(BaseModel):
    """
    Transformatör (TRANSFORMER) yöntemi özeti — ideal ya da kuplajlı.

    Kitap gösterimi: V₁ = V(p+) − V(p−), V₂ = V(s+) − V(s−); I₁ p+ ucundan GİRER.
    İdeal:    V₂ = a·V₁, I₂ s+ ucundan ÇIKAR, I₁ = a·I₂.
    Kuplajlı: I₁ p+'dan, I₂ s+'dan GİRER; V₁ = jωL₁I₁ + jωM·I₂, V₂ = jωM·I₁ + jωL₂I₂.
    Değerler seçili gösterimde (tepe ya da etkin).
    """
    kind: Literal["ideal", "coupled"] = Field(..., description="Transformatör türü")
    id: str = Field(..., description="Transformatörün kimliği (ör: T1)")
    a: Optional[float] = Field(default=None, description="İdeal: dönüştürme oranı a = N₂/N₁; kuplajlıda null")
    k: Optional[float] = Field(default=None, description="Kuplajlı: kuplaj katsayısı k; idealde null")
    m: Optional[float] = Field(default=None, description="Kuplajlı: ortak endüktans M = k·√(L₁L₂) (H); idealde null")
    v1: ComplexNumber = Field(..., description="Primer gerilimi V₁ = V(p+) − V(p−)")
    v2: ComplexNumber = Field(..., description="Sekonder gerilimi V₂ = V(s+) − V(s−)")
    i1: ComplexNumber = Field(..., description="Primer akımı I₁ (p+ ucundan girer)")
    i2: ComplexNumber = Field(
        ..., description="Sekonder akımı I₂ (idealde s+ ucundan ÇIKAR, kuplajlıda s+ ucundan GİRER)")
    floating_secondary: bool = Field(
        default=False,
        description=("True: sekonder (ya da primer) toprağa bağlı değil; gerilimler kendi alt uçlarına göre "
                     "verilir (çözüm netlistinde alt uç yalnızca hesap için 0'a bağlanır)"))


class ThreePhaseCompensation(BaseModel):
    """Üç fazlı kompanzasyon (hedef cos φ verildiyse). Uygulanamadıysa applied=false ve reason dolu."""
    target_pf: float = Field(..., description="Hedef güç katsayısı cos φ₂")
    q_c: Optional[float] = Field(default=None, description="Toplam gerekli kapasitif reaktif güç Q_C (VAR)")
    c_y: Optional[float] = Field(default=None, description="Yıldız bağlı kondansatörün her kolu için C_Y (F)")
    c_delta: Optional[float] = Field(default=None, description="Üçgen bağlı kondansatörün her kolu için C_Δ = C_Y/3 (F)")
    applied: bool = Field(..., description="Hesap uygulandı ve çözücüyle doğrulandı mı")
    reason: Optional[str] = Field(default=None, description="Uygulanamadıysa Türkçe sebebi")


class ThreePhaseAron(BaseModel):
    """İki wattmetre (Aron) yöntemi okumaları: P_A = Re(V_RS·I_R*), P_B = Re(V_TS·I_T*) (etkin tabanda)."""
    p_a: float = Field(..., description="Birinci wattmetre okuması (W)")
    p_b: float = Field(..., description="İkinci wattmetre okuması (W)")


class ThreePhaseSummary(BaseModel):
    """
    Üç faz (THREE_PHASE) yöntemi özeti. Değerler seçili gösterimde (tepe ya da etkin);
    güçler (P, Q, S) her iki tabanda da gerçek güçtür.
    """
    source: Literal["Y", "D"] = Field(..., description="Kaynak bağlantısı")
    load: Optional[Literal["Y", "D"]] = Field(default=None, description="Yük bağlantısı; üç fazlı yük yoksa null")
    wires: int = Field(..., description="İletken sayısı: 3 ya da 4 (nötr iletkeni var mı)")
    balanced: bool = Field(..., description="Dengeli mi: üç empedans eşit ve kaynak simetrik")
    u_line: float = Field(..., description="Hat gerilimi U_h")
    u_phase: float = Field(..., description="Faz gerilimi U_f = U_h/√3 (hat–nötr)")
    line_currents: Dict[str, ComplexNumber] = Field(..., description="Hat akımları I_R, I_S, I_T (anahtarlar R, S, T)")
    neutral_current: Optional[ComplexNumber] = Field(
        default=None, description="Nötr akımı I_N = I_R + I_S + I_T; 4 iletkenli değilse null")
    load_phase_currents: Optional[Dict[str, ComplexNumber]] = Field(
        default=None, description="Üçgen yükün faz akımları (RS, ST, TR); yıldız ya da yüksüzde null")
    p: float = Field(..., description="Toplam aktif güç P (W)")
    q: float = Field(..., description="Toplam reaktif güç Q (VAR)")
    s: float = Field(..., description="Toplam görünür güç S (VA)")
    pf: float = Field(..., description="Güç katsayısı cos φ = P/S")
    pf_type: Literal["lagging", "leading", "unity"] = Field(..., description="Geri / ileri / birim")
    aron: Optional[ThreePhaseAron] = Field(default=None, description="3 iletkenli devrede Aron okumaları, değilse null")
    compensation: Optional[ThreePhaseCompensation] = Field(
        default=None, description="Hedef cos φ verildiyse kompanzasyon, verilmediyse null")
    phase_voltages: Optional[Dict[str, ComplexNumber]] = Field(
        default=None, description="Yıldız kaynağın faz gerilimleri V_RN, V_SN, V_TN (anahtarlar R, S, T); üçgen kaynakta null")
    line_voltages: Optional[Dict[str, ComplexNumber]] = Field(
        default=None, description="Kaynak uçlarındaki hat gerilimleri V_RS, V_ST, V_TR (anahtarlar RS, ST, TR)")
    load_voltages: Optional[Dict[str, ComplexNumber]] = Field(
        default=None, description=("Yükün kol gerilimleri: yıldız yükte V_RN′, V_SN′, V_TN′ (anahtarlar R, S, T), "
                                   "üçgen yükte V_RS, V_ST, V_TR (anahtarlar RS, ST, TR); tek üç fazlı yük yoksa null"))
    load_neutral_voltage: Optional[ComplexNumber] = Field(
        default=None, description="Yıldız yükün yıldız noktası ile kaynak nötrü arası V_N′N (Y kaynak + Y yük), değilse null")


class WattmeterReading(BaseModel):
    """Wattmetre okuması P = Re(V·I*) (etkin tabanda; tepe tabanda ½·Re(V·I*))."""
    id: str = Field(..., description="Wattmetre kimliği (ör: W1)")
    p: float = Field(..., description="Okunan aktif güç (W)")


TunnelRegion = Literal["REVERSE", "TUNNEL", "PEAK", "NEGATIVE", "VALLEY", "DIFFUSION"]


class DiodeResult(BaseModel):
    """
    Diyot veya zener diyotun çözümdeki durumu (Faz 4a / 4b, DC).
    Doğru iletimde (ON) yerine + ucu anotta V_T kaynağı, ters iletimde (ZENER) yerine
    + ucu katotta V_Z kaynağı, yalıtımda (OFF) açık devre konur.
    Tünel diyotta (TUNNEL) çalışma noktası yük doğrusuyla eğri üzerinde bulunur.
    """
    id: str = Field(..., description="Diyot kimliği (ör: D1)")
    model: Literal["IDEAL", "SI", "GE", "ZENER", "LED", "IRLED", "SCHOTTKY", "CUSTOM", "PHOTO", "TUNNEL"] = Field(
        ..., description="Diyot modeli")
    v_t: float = Field(
        ..., description="Doğru polarma eşik gerilimi V_T / V_F (V): ideal 0, Si/Zener/foto 0,7, Ge/Schottky 0,3, LED renge göre; tünel diyotta 0")
    vz: Optional[float] = Field(
        default=None, description="Zener kırılma gerilimi V_Z (V); zener dışı diyotlarda null")
    izm: Optional[float] = Field(
        default=None, description="En büyük zener akımı I_ZM (A); belirtilmediyse veya zener dışı diyotlarda null")
    color: Optional[str] = Field(
        default=None, description="LED rengi (RED, YELLOW, ORANGE, GREEN, BLUE); LED dışı diyotlarda null")
    i_fm: Optional[float] = Field(
        default=None, description="En büyük ileri akım I_FM (A); LED, IR LED veya özel diyot için belirtildiyse dolu, yoksa null")
    light: Optional[bool] = Field(
        default=None, description="Foto diyot ışık durumu (True: aydınlık, False: karanlık); diğer diyotlarda null")
    state: Literal["ON", "ZENER", "OFF", "TUNNEL"] = Field(
        ..., description=("ON: doğru iletimde, ZENER: ters iletimde (zener bölgesi / aydınlık foto diyot), "
                          "OFF: yalıtımda, TUNNEL: çalışma noktası eğri üzerinde (bölge region alanında)"))
    region: Optional[TunnelRegion] = Field(
        default=None, description="Tünel diyot çalışma bölgesi (REVERSE/TUNNEL/PEAK/NEGATIVE/VALLEY/DIFFUSION); diğer modellerde null")
    ip: Optional[float] = Field(
        default=None, description="Tünel diyot tepe akımı I_P (A); diğer modellerde null")
    vp: Optional[float] = Field(
        default=None, description="Tünel diyot tepe gerilimi V_P (V); diğer modellerde null")
    iv: Optional[float] = Field(
        default=None, description="Tünel diyot çukur akımı I_V (A); diğer modellerde null")
    vv: Optional[float] = Field(
        default=None, description="Tünel diyot çukur gerilimi V_V (V); diğer modellerde null")
    vf: Optional[float] = Field(
        default=None, description="Tünel diyot klasik diyot bölgesinde I_P'ye ulaşılan gerilim V_F (V); diğer modellerde null")
    v_ak: Optional[float] = Field(
        default=None,
        description="Anot–katot gerilimi V_AK = V_A − V_K (V; zener bölgesinde ≈ −V_Z, tünel diyotta V_Q); bir ucu boştaysa null")
    i: float = Field(
        ...,
        description=("Diyot akımı (A): ON durumunda anot → katot (I_AK ≥ 0), ZENER durumunda "
                     "katot → anot yönünde POZİTİF ters iletim akımı (I_KA ≥ 0), TUNNEL durumunda "
                     "işaretli I_Q (anot → katot), OFF durumunda 0"))


class LoadLineXY(BaseModel):
    """Yük doğrusu grafiğinde bir (V, I) noktası."""
    v: float = Field(..., description="Diyot gerilimi V_D (V)")
    i: float = Field(..., description="Diyot akımı I_D (A)")


class LoadLinePoint(BaseModel):
    """Yük doğrusu ile tünel diyot eğrisinin bir kesişim (çalışma) noktası."""
    name: str = Field(..., description="Nokta adı (Q1, Q2, Q3)")
    v: float = Field(..., description="Çalışma noktası gerilimi V_Q (V)")
    i: float = Field(..., description="Çalışma noktası akımı I_Q (A)")
    region: TunnelRegion = Field(..., description="Çalışma bölgesi")
    stable: Optional[bool] = Field(
        default=None,
        description="True: kararlı, False: kararsız (3 noktada orta nokta), null: sınırda veya L/C'ye bağlı")


class LoadLineSummary(BaseModel):
    """Tünel diyot yük doğrusu özeti (Faz 4a-3)."""
    device_id: str = Field(..., description="Tünel diyot kimliği (ör: D1)")
    v_th: Optional[float] = Field(
        default=None, description="Thevenin gerilimi V_th (V); R_th sonsuzsa (akım kaynağıyla sürülüyorsa) null")
    r_th: Optional[float] = Field(
        default=None, description="Thevenin direnci R_th (Ω); akım kaynağıyla sürülüyorsa null")
    i_sc: float = Field(..., description="V_D = 0'daki yük doğrusu akımı (A)")
    curve: List[LoadLineXY] = Field(
        default_factory=list, description="Parçalı doğrusal eğrinin eksen aralığındaki köşe noktaları (artan V)")
    v_min: float = Field(..., description="Grafik yatay eksen alt sınırı (V)")
    v_max: float = Field(..., description="Grafik yatay eksen üst sınırı (V)")
    i_min: float = Field(..., description="Grafik düşey eksen alt sınırı (A)")
    i_max: float = Field(..., description="Grafik düşey eksen üst sınırı (A)")
    peak: LoadLineXY = Field(..., description="Tepe noktası (V_P, I_P)")
    valley: LoadLineXY = Field(..., description="Çukur noktası (V_V, I_V)")
    points: List[LoadLinePoint] = Field(
        default_factory=list, description="Artan V sırasıyla tüm kesişim noktaları (Q1..Q3)")
    chosen: int = Field(..., description="Seçilen çalışma noktasının points içindeki indeksi")


class ZenerRangeStep(BaseModel):
    """Zener Aralığı hesabının tek bir ara büyüklük adımı."""
    symbol: str = Field(..., description="Büyüklük sembolü (ör: V_X, I_X, R_Y,min)")
    value: Optional[float] = Field(default=None, description="SI değeri; üst sınır sonsuzsa null")
    unit: str = Field(..., description="SI birimi (V, A, Ω)")
    text: str = Field(..., description="Türkçe formül ve sayısal sonuç satırı")


class ZenerRangeCheck(BaseModel):
    """Sağlama (3 değer kontrolü): değiştirilen değerde devrenin tam zener çözümü."""
    x: float = Field(..., description="Denenen değer (Ω veya V)")
    state: Literal["ON", "ZENER", "OFF"] = Field(..., description="Zenerin çözümdeki durumu")
    v_y: float = Field(..., description="Çıkış gerilimi V_Y (V)")
    i_z: float = Field(..., description="Zener akımı I_Z (A, ters iletimde pozitif)")
    verdict: Literal["BELOW", "OK", "ABOVE"] = Field(..., description="Aralığa göre sonuç: BELOW / OK / ABOVE")
    text: str = Field(..., description="Türkçe sağlama satırı")


class ZenerRangeCurve(BaseModel):
    """V_Y ve I_Z değişim eğrisi (~200 nokta)."""
    x: List[float] = Field(..., description="Değişen büyüklük değerleri (R_Y [Ω] veya V_İ [V])")
    v_y: List[float] = Field(..., description="Her noktadaki çıkış gerilimi V_Y (V)")
    i_z: List[float] = Field(..., description="Her noktadaki zener akımı I_Z (A, 0'da kırpılmış)")


class ZenerRangeGiven(BaseModel):
    """Ters problemde (INVERSE) hedef eleman için verilen çalışma aralığı."""
    symbol: str = Field(..., description="Verilen büyüklük sembolü ('V_İ' veya 'R_Y')")
    unit: str = Field(..., description="SI birimi ('V' veya 'Ω')")
    min: float = Field(..., description="Verilen alt sınır")
    max: float = Field(..., description="Verilen üst sınır")


class ZenerRangeSummary(BaseModel):
    """Zener Aralığı (ZENER_RANGE) yöntemi özeti — ileri (RANGE) ve ters (INVERSE) problemler."""
    mode: Literal["RANGE", "INVERSE"] = Field(
        default="RANGE", description="RANGE: aralık bulma (ileri); INVERSE: verilen aralıktan değer bulma (ters)")
    target_id: str = Field(..., description="Hedef elemanın kimliği (RANGE: aranan; INVERSE: aralığı verilen)")
    answer_id: str = Field(..., description="Değeri/aralığı bulunan elemanın kimliği (RANGE'de target_id ile aynı)")
    kind: Literal["LOAD", "INPUT", "LOAD_FROM_INPUT", "INPUT_FROM_LOAD"] = Field(
        ..., description="LOAD/INPUT (ileri) veya LOAD_FROM_INPUT/INPUT_FROM_LOAD (ters)")
    symbol: str = Field(..., description="Cevabın kitap sembolü ('R_Y' veya 'V_İ')")
    unit: str = Field(..., description="Cevabın SI birimi ('Ω' veya 'V')")
    min: float = Field(..., description="Cevabın alt sınırı (Ω veya V)")
    max: Optional[float] = Field(default=None, description="Cevabın üst sınırı (Ω veya V); sonsuzsa null")
    unique: bool = Field(default=False, description="Ters problemde iki koşul aynı tek değeri veriyorsa True")
    feasible: bool = Field(default=True, description="İki koşulu aynı anda sağlayan değer/aralık varsa True")
    given: Optional[ZenerRangeGiven] = Field(
        default=None, description="Ters problemde verilen aralık; ileri modda null")
    plot_min: float = Field(..., description="Grafikte taranacak bandın alt sınırı (RANGE: min; INVERSE: given.min)")
    plot_max: Optional[float] = Field(
        default=None, description="Grafikte taranacak bandın üst sınırı (RANGE: max; INVERSE: given.max)")
    current_value: float = Field(..., description="Cevap elemanının çizilen devredeki mevcut değeri")
    current_inside: bool = Field(..., description="Mevcut değer bulunan aralık/değere uygun mu")
    steps: List[ZenerRangeStep] = Field(default_factory=list, description="Ara hesap adımları")
    checks: List[ZenerRangeCheck] = Field(default_factory=list, description="Sağlama kontrolleri (alt, iç, üst)")
    curve: ZenerRangeCurve = Field(..., description="V_Y ve I_Z değişim eğrisi")
    x_label: str = Field(..., description="Yatay eksen etiketi (ör: 'R_Y (Ω)' veya 'V_İ (V)')")
    y_label: str = Field(..., description="Düşey eksen etiketi ('V_Y (V)')")


class WaveformDiodeInterval(BaseModel):
    """Dalga Şekli analizinde bir diyotun sabit durumda kaldığı zaman aralığı."""
    t_start: float = Field(..., description="Aralık başlangıç zamanı (s)")
    t_end: float = Field(..., description="Aralık bitiş zamanı (s)")
    state: Literal["ON", "ZENER", "OFF"] = Field(..., description="Bu aralıktaki diyot durumu")


class WaveformDiodeTrace(BaseModel):
    """Bir diyotun iki periyot boyunca iletim/yalıtım aralıkları."""
    id: str = Field(..., description="Diyot kimliği (ör: D1)")
    intervals: List[WaveformDiodeInterval] = Field(
        default_factory=list, description="Ardışık sabit durum aralıkları")


class WaveformBookFormula(BaseModel):
    """Ders kitabı doğrultucu V_DC formülü (yalnızca tanınan sinüs doğrultucu topolojilerinde)."""
    name: Literal[
        "Yarım dalga doğrultucu",
        "Tam dalga (köprü) doğrultucu",
        "Tam dalga (orta uçlu) doğrultucu",
    ] = Field(
        ..., description="Tanınan doğrultucu türü")
    text: str = Field(..., description="Türkçe kitap formülü ve sayısal sonucu")
    value: float = Field(..., description="Kitap formülünden hesaplanan V_DC değeri (V)")


class WaveformSquareLevel(BaseModel):
    """Kare dalga girişinin iki sabit seviyesinden biri için giriş/çıkış ve diyot durumları."""
    v_in: float = Field(..., description="Giriş gerilimi seviyesi (V)")
    v_out: float = Field(..., description="Bu seviyedeki çıkış gerilimi V_O (V)")
    states: Dict[str, Literal["ON", "ZENER", "OFF"]] = Field(
        default_factory=dict, description="Bu seviyedeki diyot durumları ({id: durum})")


class WaveformClamperCheck(BaseModel):
    """Kenetleme (clamper) devresi için kitabın 3 kontrolünden biri."""
    name: str = Field(..., description="Kontrol adı (ör: 'Salınım eşitliği')")
    ok: Optional[bool] = Field(
        default=None, description="True: sağlandı, False: sağlanmadı, null: uygulanmaz")
    text: str = Field(..., description="Türkçe kontrol açıklaması")


class WaveformClamperInfo(BaseModel):
    """Kenetleme (clamper) devresi özeti; kenetleme dışındaki Dalga Şekli çözümlerinde null."""
    v_c: float = Field(..., description="Kondansatör gerilimi V_C = V(giriş) − V(çıkış) (V, işaretli)")
    v_c_plus_side: Literal["INPUT", "OUTPUT"] = Field(
        ..., description="Kondansatörün (+) ucunun tarafı: 'INPUT' (V_C > 0) veya 'OUTPUT' (V_C < 0)")
    v_k: float = Field(..., description="Diyot kolunun kenetleme gerilimi V_K (V)")
    pinned: Literal["TOP", "BOTTOM"] = Field(
        ..., description="Sabitlenen uç: 'TOP' (üst kenetleme) veya 'BOTTOM' (alt kenetleme)")
    shift: Literal["DOWN", "UP"] = Field(
        ..., description="Çıkışın kayma yönü: 'DOWN' (aşağı) veya 'UP' (yukarı)")
    input_swing: float = Field(..., description="Giriş salınımı v_i,max − v_i,min (V)")
    output_swing: float = Field(..., description="Çıkış salınımı V_O,max − V_O,min (V)")
    checks: List[WaveformClamperCheck] = Field(
        default_factory=list, description="Kitabın 3 kontrolü (salınım eşitliği, kayma yönü, 0 V seviyesi)")
    tau: float = Field(..., description="Zaman sabitesi τ = R·C (s)")
    period: float = Field(..., description="Periyot T = 1/f (s)")
    rc_note: Optional[str] = Field(
        default=None, description="τ < 5·T ise kitap varsayımı uyarısı; aksi hâlde null")


class WaveformFilterBook(BaseModel):
    """Kondansatör filtreli doğrultucuda ders notları (s. 275) yaklaşık formül değerleri."""
    v_r: float = Field(..., description="Kitap tepeden tepeye dalgalılık gerilimi V_r = |V_O,tepe|/(f_r·R_L·C) (V)")
    v_dc: float = Field(..., description="Kitap ortalama (DC) çıkış gerilimi V_DC = (1 − 1/(2·f_r·R_L·C))·V_O,tepe (V)")
    rf: float = Field(..., description="Kitap dalgalılık (ripıl) faktörü Rf = V_r/|V_DC|")
    ratio: float = Field(..., description="Kitap V_r / |V_O,tepe| oranı (ör. 0,10 = %10)")
    within_10pct: bool = Field(..., description="True: V_r ≤ %10·|V_O,tepe| (kitap yaklaşık koşulu sağlanır)")


class WaveformFilterInfo(BaseModel):
    """Kondansatör filtreli doğrultucu özeti; filtresiz Dalga Şekli çözümlerinde null."""
    capacitor_id: str = Field(..., description="Filtre kondansatörünün kimliği (ör: C1)")
    load_id: str = Field(..., description="Yük direncinin kimliği (ör: R1)")
    c: float = Field(..., description="Filtre sığası C (F)")
    r_l: float = Field(..., description="Yük direnci R_L (Ω)")
    tau: float = Field(..., description="Boşalma zaman sabitesi τ = R_L·C (s)")
    ripple_frequency: float = Field(..., description="Dalgalılık frekansı f_r (yarım dalga: f, tam dalga: 2f) (Hz)")
    drop: float = Field(..., description="İletim yolundaki toplam diyot gerilim düşümü n·V_T (V)")
    v_peak: float = Field(..., description="Kondansatörsüz doğrultulmuş tepe gerilim V_O,tepe (V, işaretli)")
    v_max: float = Field(..., description="Kararlı hâl en büyük çıkış gerilimi V_O,max (V)")
    v_min: float = Field(..., description="Kararlı hâl en küçük çıkış gerilimi V_O,min (V)")
    v_r: float = Field(..., description="Sayısal tepeden tepeye dalgalılık gerilimi V_r = V_max − V_min (V)")
    v_dc: float = Field(..., description="Kararlı hâl sayısal ortalama (DC) çıkış gerilimi (V)")
    rf: float = Field(..., description="Sayısal dalgalılık (ripıl) faktörü Rf = V_r/|V_DC|")
    conduction_ratio: float = Field(..., description="Diyotların iletimde kaldığı süre oranı (0..1)")
    book: Optional[WaveformFilterBook] = Field(
        default=None, description="Sinüs ve tek V_T'li devrede kitap formülleri (V_r < |V_O,tepe| ise); aksi hâlde null")


class WaveformSummary(BaseModel):
    """Dalga Şekli (WAVEFORM) yöntemi özeti: iki periyotluk tarama, iletim aralıkları ve V_DC."""
    source_id: str = Field(..., description="Zamanla değişen gerilim kaynağının kimliği")
    shape: Literal["SINE", "SQUARE", "TRIANGLE"] = Field(..., description="Giriş dalga biçimi")
    frequency: float = Field(..., description="Kaynak frekansı f (Hz)")
    period: float = Field(..., description="Periyot T = 1/f (s)")
    output_id: str = Field(..., description="Çıkış gerilimi V_O'nun alındığı elemanın kimliği")
    output_label: str = Field(..., description="Çıkış etiketi (ör: 'V_O (R1)')")
    t: List[float] = Field(..., description="Örnekleme zamanları (s, 2 periyot)")
    v_in: List[float] = Field(..., description="Her örnekteki giriş gerilimi v_in(t) (V)")
    v_out: List[float] = Field(..., description="Her örnekteki çıkış gerilimi V_O(t) (V)")
    diodes: List[WaveformDiodeTrace] = Field(
        default_factory=list, description="Her diyotun iletim/yalıtım aralıkları")
    v_out_max: float = Field(..., description="Çıkış geriliminin en büyük değeri (V)")
    v_out_min: float = Field(..., description="Çıkış geriliminin en küçük değeri (V)")
    v_dc_numeric: float = Field(..., description="Bir periyot üzerinden sayısal ortalama (DC) çıkış gerilimi (V)")
    book_formula: Optional[WaveformBookFormula] = Field(
        default=None, description="Tanınan sinüs doğrultucu için kitap V_DC formülü; değilse null")
    conduction_angle_deg: Optional[float] = Field(
        default=None, description="İletime geçiş açısı θ (derece); kare dalgada null")
    levels: Optional[List[WaveformSquareLevel]] = Field(
        default=None, description="Yalnızca kare dalgada iki seviyenin giriş/çıkış özeti; aksi hâlde null")
    clamper: Optional[WaveformClamperInfo] = Field(
        default=None, description="Yalnızca kenetleme (clamper) devresinde dolu; aksi hâlde null")
    filter: Optional[WaveformFilterInfo] = Field(
        default=None, description="Yalnızca kondansatör filtreli doğrultucuda dolu; aksi hâlde null")


class AnalysisResults(BaseModel):
    """Tüm analiz sonuçlarını birleştiren konteyner."""
    node_voltages: Dict[str, NodeVoltage] = Field(
        default_factory=dict,
        description="Düğüm gerilimleri: {'0': ..., '1': ..., '2': ...}")
    element_currents: Dict[str, ElementCurrent] = Field(
        default_factory=dict,
        description="Eleman akımları: {'R1': ..., 'L1': ...}")
    probe_results: List[ProbeResult] = Field(
        default_factory=list,
        description="Ölçüm probu sonuçları")
    thevenin: Optional[TheveninResult] = Field(
        default=None,
        description="Thevenin eşdeğeri (sadece THEVENIN modunda)")
    norton: Optional[NortonResult] = Field(
        default=None,
        description="Norton eşdeğeri (sadece NORTON modunda)")
    superposition: List[SourceContribution] = Field(
        default_factory=list,
        description="Süperpozisyon katkıları (sadece SUPERPOSITION yönteminde)")
    meshes: List[MeshInfo] = Field(
        default_factory=list,
        description="Çevre akımları (sadece MESH yönteminde ve yöntem uygulanabildiyse)")
    explanation: List[ExplanationSection] = Field(
        default_factory=list,
        description=(
            "Öğrenci için adım adım Türkçe anlatım — kalıp tabanlı, tüm sayılar "
            "çözücüden gelir; her türetme çözücü sonucuyla doğrulanır"))
    reductions: List[SeriesParallelReduction] = Field(
        default_factory=list,
        description="Seri/paralel indirgeme adımları (pedagojik topoloji analizi)")
    power: Optional[PowerAnalysis] = Field(
        default=None,
        description="Güç analizi (P, Q, S, cos φ) — eleman ve kaynak bazında")
    practice: List[PracticeQuestion] = Field(
        default_factory=list,
        description="Alıştırma modu soruları — öğrenci önce kendisi çözer, cevaplar /practice/check ile kontrol edilir")
    transient: Optional[TransientResult] = Field(
        default=None, exclude=True,
        description="İç kullanım: çözücü sonucu buraya yazar; API yanıtına AnalysisResponse.transient olarak taşınır")
    power_summary: Optional[PowerSummary] = Field(
        default=None, exclude=True,
        description="İç kullanım: POWER yöntemi sonucu; API yanıtına AnalysisResponse.power_summary olarak taşınır")
    resonance: Optional[ResonanceSummary] = Field(
        default=None, exclude=True,
        description="İç kullanım: RESONANCE yöntemi sonucu; API yanıtına AnalysisResponse.resonance olarak taşınır")
    transformer: SkipJsonSchema[Optional[TransformerSummary]] = Field(
        default=None,
        description="Transformatör (TRANSFORMER) yöntemi sonucu; yalnızca transformatörlü çözümde dolu, aksi hâlde null")
    three_phase: SkipJsonSchema[Optional[ThreePhaseSummary]] = Field(
        default=None,
        description="Üç faz (THREE_PHASE) yöntemi sonucu; yalnızca üç fazlı çözümde dolu, aksi hâlde null")
    wattmeters: SkipJsonSchema[List[WattmeterReading]] = Field(
        default_factory=list, exclude=True,
        description="İç kullanım: wattmetre okumaları; API yanıtına AnalysisResponse.wattmeters olarak taşınır")
    diodes: SkipJsonSchema[List[DiodeResult]] = Field(
        default_factory=list, exclude=True,
        description="İç kullanım: diyot durumları; API yanıtına AnalysisResponse.diodes olarak taşınır")
    zener_range: SkipJsonSchema[Optional[ZenerRangeSummary]] = Field(
        default=None, exclude=True,
        description="İç kullanım: Zener Aralığı özeti; API yanıtına AnalysisResponse.zener_range olarak taşınır")
    waveform: SkipJsonSchema[Optional[WaveformSummary]] = Field(
        default=None, exclude=True,
        description="İç kullanım: Dalga Şekli özeti; API yanıtına AnalysisResponse.waveform olarak taşınır")
    load_line: SkipJsonSchema[Optional[LoadLineSummary]] = Field(
        default=None, exclude=True,
        description="İç kullanım: tünel diyot yük doğrusu özeti; API yanıtına AnalysisResponse.load_line olarak taşınır")


# ═══════════════════════════════════════════════════════
#  ANA YANIT MODELİ
# ═══════════════════════════════════════════════════════

class AnalysisResponse(BaseModel):
    """
    Devre analizi yanıtı — Python Backend → C# Frontend.

    Üç katmanlı yapı:
    1. results     → Sayısal sonuçlar (düğüm gerilimleri, akımlar)
    2. solution_steps → Adım adım çözüm (LLM için yapılandırılmış veri)
    3. errors      → Hata/uyarı mesajları

    Tam JSON örneği response.py modül docstring'inde verilmiştir.
    """
    status: str = Field(
        default="success",
        description="İşlem durumu: 'success' veya 'error'")
    mode: str = Field(
        ..., description="Kullanılan analiz modu")
    analysis_type: str = Field(
        ..., description="Kullanılan çözüm yöntemi")
    value_display: SkipJsonSchema[str] = Field(
        default="PEAK",
        description="AC büyüklüklerin gösterim tabanı ('PEAK' veya 'RMS')")
    results: AnalysisResults = Field(
        default_factory=AnalysisResults,
        description="Analiz sonuçları")
    solution_steps: List[SolutionStep] = Field(
        default_factory=list,
        description="Adım adım çözüm açıklaması (LLM halüsinasyon kalkanı)")
    errors: List[str] = Field(
        default_factory=list,
        description="Hata ve uyarı mesajları")
    transient: Optional[TransientResult] = Field(
        default=None,
        description=(
            "Geçici durum (TRANSIENT) sonucu: zaman sabitesi ve zamana bağlı büyüklükler. "
            "Yalnızca TRANSIENT başarılıysa dolu, aksi hâlde null"))
    power_summary: SkipJsonSchema[Optional[PowerSummary]] = Field(
        default=None,
        description=(
            "Güç ve Güç Katsayısı (POWER) yöntemi özeti ve kompanzasyon sonucu. "
            "Yalnızca POWER başarılıysa dolu, aksi hâlde null"))
    resonance: SkipJsonSchema[Optional[ResonanceSummary]] = Field(
        default=None,
        description=(
            "Rezonans (RESONANCE) yöntemi özeti: f₀, Q, bant genişliği ve rezonans eğrisi. "
            "Yalnızca RESONANCE başarılıysa dolu, aksi hâlde null"))
    transformer: SkipJsonSchema[Optional[TransformerSummary]] = Field(
        default=None,
        description=(
            "Transformatör (TRANSFORMER) yöntemi özeti: V₁, V₂, I₁, I₂ (seçili gösterimde), "
            "a ya da k ve M. Yalnızca transformatörlü devre çözüldüyse dolu, aksi hâlde null"))
    three_phase: SkipJsonSchema[Optional[ThreePhaseSummary]] = Field(
        default=None,
        description=(
            "Üç faz (THREE_PHASE) yöntemi özeti: hat/faz akımları, nötr akımı, P, Q, S, cos φ, Aron ve "
            "kompanzasyon. Yalnızca üç fazlı devre çözüldüyse dolu, aksi hâlde null"))
    wattmeters: SkipJsonSchema[List[WattmeterReading]] = Field(
        default_factory=list,
        description="Devredeki wattmetrelerin okumaları (yalnızca AC çözümde ve wattmetre varsa dolu)")
    diodes: SkipJsonSchema[List[DiodeResult]] = Field(
        default_factory=list,
        description=("Diyotların durumu (iletimde/yalıtımda), V_AK ve akımı; yalnızca diyotlu devre "
                     "çözüldüyse dolu, aksi hâlde boş liste"))
    zener_range: SkipJsonSchema[Optional[ZenerRangeSummary]] = Field(
        default=None,
        description=("Zener Aralığı (ZENER_RANGE) yöntemi özeti: min/max aralığı, adımlar, "
                     "3 değerli sağlama ve V_Y/I_Z eğrisi; yalnızca uygulanabildiyse dolu, aksi hâlde null"))
    waveform: SkipJsonSchema[Optional[WaveformSummary]] = Field(
        default=None,
        description=("Dalga Şekli (WAVEFORM) yöntemi özeti: iki periyotluk v_in/v_out taraması, "
                     "diyot iletim aralıkları ve V_DC; yalnızca uygulanabildiyse dolu, aksi hâlde null"))
    load_line: SkipJsonSchema[Optional[LoadLineSummary]] = Field(
        default=None,
        description=("Tünel diyot yük doğrusu özeti (Thevenin eşdeğeri, parçalı eğri, kesişim "
                     "noktaları ve seçilen çalışma noktası); yalnızca tünel diyotlu çözümde dolu, aksi hâlde null"))
    warnings: List[str] = Field(
        default_factory=list,
        description=(
            "Pedagojik analiz uyarıları — ör: farklı frekanslı kaynaklar "
            "(süperpozisyon gerekli), kaynak/analiz frekansı uyuşmazlığı, "
            "AC analizde sıfırlanan DC bileşenler. '⚠' ile başlayanlar "
            "sonuçların geçersiz/eksik olabileceğini belirtir (status = "
            "'warning'); 'ℹ' ile başlayanlar bilgilendirmedir."
        ))
