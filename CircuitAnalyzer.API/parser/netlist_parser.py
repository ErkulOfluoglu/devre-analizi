"""
CircuitAnalyzer API — Netlist Ayrıştırıcı (Parser)

C# WPF Frontend'in ürettiği SPICE Netlist metnini satır satır okur,
her satırı regex ile eşleştirir ve ParsedCircuit veri yapısına dönüştürür.

★ İki Format Kategorisi:

    Standart SPICE:
        R1 1 2 1000           → Direnç
        C1 2 0 1e-05          → Kapasitör
        L1 1 2 0.1            → Bobin
        V1 1 0 DC 12          → DC Kaynak
        VAC1 1 0 SINE(...)    → AC Kaynak (zaman alanı)

    Özel Uzantılar (Python backend için):
        VAC1 1 0 AC_PHASOR(10, 30)    → AC Kaynak (fazör alanı)
        Z1 2 3 COMPLEX(50, 30)        → Empedans (dikdörtgensel)
        Z1 2 3 POLAR(58.31, 30.96)    → Empedans (kutupsal)
        S1 1 2 NO / S1 1 2 NC         → Anahtar: t=0'da kapanır / açılır
        S1 3 1 2 SPDT                 → İki konumlu anahtar (ortak 3; t<0: 3–1, t≥0: 3–2)
        E1 3 0 V(R2) 3                → Gerilim kontrollü gerilim kaynağı (GKGK)
        G1 3 0 V(-R2) 1m              → Gerilim kontrollü akım kaynağı    (GKAK)
        H1 3 0 I(R2) 100              → Akım kontrollü gerilim kaynağı    (AKGK)
        F1 3 0 I(V1) 2                → Akım kontrollü akım kaynağı       (AKAK)
        * PROBE VP1 V(2)              → Gerilim probu
        * PROBE IP1 I(R1)             → Akım probu
        * GND1 — Referans toprak      → GND yorumu (Node 0 C#'ta atanır)
"""

import re
import math
import cmath
import dataclasses
from dataclasses import dataclass, field
from typing import Optional, List, Dict, Tuple
from enum import Enum


# ═══════════════════════════════════════════════════════
#  VERİ YAPILARI
# ═══════════════════════════════════════════════════════

class ElementType(str, Enum):
    """Devre elemanı tipleri."""
    RESISTOR = "R"
    CAPACITOR = "C"
    INDUCTOR = "L"
    DC_SOURCE = "V_DC"
    AC_SOURCE_SINE = "V_AC_SINE"
    AC_SOURCE_PHASOR = "V_AC_PHASOR"
    # Kare ve üçgen dalga kaynakları (Faz 4c): yalnızca WAVEFORM (Dalga Şekli) yöntemiyle geçerlidir
    AC_SOURCE_SQUARE = "V_AC_SQUARE"
    AC_SOURCE_TRIANGLE = "V_AC_TRIANGLE"
    IMPEDANCE = "Z"
    # Akım kaynakları — SPICE kuralı: "I1 n+ n- değer" → akım kaynağın
    # İÇİNDEN n+'dan n-'ye akar, yani dış devreye n- ucundan çıkar.
    CURRENT_DC = "I_DC"
    CURRENT_AC_SINE = "I_AC_SINE"
    CURRENT_AC_PHASOR = "I_AC_PHASOR"
    # Bağımlı (kontrollü) kaynaklar — çıkışları başka bir elemanın gerilimi
    # veya akımıyla orantılıdır: çıkış = kazanç · kontrol büyüklüğü.
    #   E: gerilim kontrollü gerilim kaynağı (GKGK)   E1 n+ n- V(ctrl) k
    #   G: gerilim kontrollü akım kaynağı    (GKAK)   G1 n+ n- V(ctrl) k
    #   H: akım kontrollü gerilim kaynağı    (AKGK)   H1 n+ n- I(ctrl) k
    #   F: akım kontrollü akım kaynağı       (AKAK)   F1 n+ n- I(ctrl) k
    # Akım çıkışlı olanlarda (G, F) yön kuralı bağımsız akım kaynaklarıyla
    # aynıdır: akım kaynak İÇİNDEN n+ → n−; dış devreye n− ucundan çıkar.
    VCVS = "E"
    VCCS = "G"
    CCVS = "H"
    CCCS = "F"
    # Anahtar (Faz 2 — geçici durum). Tüm anahtarlar t = 0 anında konum değiştirir:
    #   S1 a b NO          t < 0 açık, t ≥ 0 kapalı
    #   S1 a b NC          t < 0 kapalı, t ≥ 0 açık
    #   S1 c a b SPDT      t < 0 c–a bağlı (konum 1), t ≥ 0 c–b bağlı (konum 2)
    # Kapalı anahtar ideal kısa devre, açık anahtar ideal açık devredir.
    SWITCH = "S"
    # Transformatör (çok uçlu: 4 düğüm). node_positive/node_negative = primer (p+, p−);
    # sekonder uçları params["s_pos"], params["s_neg"] içindedir. Nokta işaretleri p+ ve s+ uçlarında.
    #   T1 p+ p- s+ s- IDEAL a            a = N₂/N₁ > 0   (V₂ = a·V₁, I₁ = a·I₂; I₂ s+ ucundan ÇIKAR)
    #   T1 p+ p- s+ s- COUPLED L1 L2 k    kuplajlı bobinler, M = k·√(L₁L₂); I₁ ve I₂ nokta uçlarından GİRER
    TRANSFORMER = "T"
    # Üç faz (Faz 3 / v1.6). Çok uçlu elemanlar; node_positive/node_negative = R, S uçları,
    # diğer uçlar params içindedir.
    #   U1 R S T N 3PH_SOURCE Y|D LINE|PHASE <değer> <f> <faz°> RST|RTS [RMS]
    #       params: t_node, n_node, connection, value_kind, frequency, phase, sequence,
    #               amplitude (seçili gösterimde HAT ya da FAZ değeri), input_value, input_basis
    #   Y1 R S T N 3PH_LOAD Y|D Z(a,b) Z(a,b) Z(a,b)
    #       params: t_node, n_node, connection, z (3 empedans: Y'de Z_R,Z_S,Z_T; D'de Z_RS,Z_ST,Z_TR)
    #   W1 I+ I- V+ V- WATTMETER   (akım bobini I+ → I−, gerilim bobini V+ / V−)
    #       params: v_pos, v_neg
    THREE_PHASE_SOURCE = "U3"
    THREE_PHASE_LOAD = "Y3"
    WATTMETER = "W"
    # Diyot (Faz 4a — yalnızca DC). node_positive = anot, node_negative = katot.
    #   D1 <anot> <katot> IDEAL|SI|GE      → params: model ("IDEAL"|"SI"|"GE"), v_t (eşik gerilimi, V)
    # Doğrusal değildir: çözücü (solver.diode) her diyotun iletim/yalıtım durumunu bulur ve
    # devreyi eşdeğeriyle (iletimde V_T kaynağı, yalıtımda açık devre) çözer.
    DIODE = "D"


# ── Kaynak grupları (tüm modüller buradan kullanır) ──
WAVEFORM_ONLY_SOURCES = (
    ElementType.AC_SOURCE_SQUARE, ElementType.AC_SOURCE_TRIANGLE,
)
VOLTAGE_SOURCES = (
    ElementType.DC_SOURCE, ElementType.AC_SOURCE_SINE, ElementType.AC_SOURCE_PHASOR,
    ElementType.AC_SOURCE_SQUARE, ElementType.AC_SOURCE_TRIANGLE,
)
CURRENT_SOURCES = (
    ElementType.CURRENT_DC, ElementType.CURRENT_AC_SINE, ElementType.CURRENT_AC_PHASOR,
)
ALL_SOURCES = VOLTAGE_SOURCES + CURRENT_SOURCES
DC_SOURCES = (ElementType.DC_SOURCE, ElementType.CURRENT_DC)
SINE_SOURCES = (ElementType.AC_SOURCE_SINE, ElementType.CURRENT_AC_SINE)
PHASOR_SOURCES = (ElementType.AC_SOURCE_PHASOR, ElementType.CURRENT_AC_PHASOR)
# Bağımlı kaynaklar ALL_SOURCES'a DAHİL DEĞİLDİR: bağımsız kaynak değildirler
# (frekansı/değeri yoktur, süperpozisyonda sıfırlanmazlar, KCL'de sabit terim
# olamazlar). Bunları tanımak için bu grubu kullanın.
DEPENDENT_SOURCES = (
    ElementType.VCVS, ElementType.VCCS, ElementType.CCVS, ElementType.CCCS,
)
# Çıkışı gerilim / akım olanlar ve kontrol büyüklüğü akım olanlar
DEPENDENT_VOLTAGE_OUTPUT = (ElementType.VCVS, ElementType.CCVS)
DEPENDENT_CURRENT_OUTPUT = (ElementType.VCCS, ElementType.CCCS)
DEPENDENT_CURRENT_CONTROLLED = (ElementType.CCVS, ElementType.CCCS)
# Yarıiletken elemanlar (Faz 4a: diyot; zener ve BJT sonra). Doğrusal değildirler.
DIODE_TYPES = (ElementType.DIODE,)
# Diyot modelleri ve kitaptaki eşik gerilimleri V_T (Selek, Elektronik-1: Si 0,7 V, Ge 0,3 V)
DIODE_MODELS = {"IDEAL": 0.0, "SI": 0.7, "GE": 0.3}

# Ders notlarındaki LED tablosu: renk → (eşik gerilimi V_F [V], en büyük ileri akım I_FM [A]).
# Schottky (0,3 V) ve IR LED (1,2 V) için ders kaynakları sabit sayı vermez; tipik değerlerdir.
LED_COLOR_DEFAULTS: Dict[str, Tuple[float, float]] = {
    "RED": (1.8, 15e-3),
    "YELLOW": (2.0, 15e-3),
    "ORANGE": (2.0, 15e-3),
    "GREEN": (2.2, 15e-3),
    "BLUE": (3.0, 30e-3),
}
IRLED_DEFAULT_VF = 1.2
SCHOTTKY_DEFAULT_VF = 0.3
PHOTO_DEFAULT_VF = 0.7

# Ders notları tünel diyot eğrisinin yalnızca şeklini verir, sayısal değer vermez;
# bunlar standart örnek değerlerdir (VF: üçüncü bölgede akımın yeniden I_P'ye ulaştığı gerilim).
TUNNEL_DEFAULTS: Dict[str, float] = {
    "IP": 10e-3,
    "VP": 0.1,
    "IV": 1e-3,
    "VV": 0.4,
    "VF": 0.6,
}

# Bağımlı kaynakların Türkçe adı ve kontrol cümlesi (anlatım / asistan için)
DEPENDENT_NAMES = {
    ElementType.VCVS: "Gerilim kontrollü gerilim kaynağı",
    ElementType.VCCS: "Gerilim kontrollü akım kaynağı",
    ElementType.CCVS: "Akım kontrollü gerilim kaynağı",
    ElementType.CCCS: "Akım kontrollü akım kaynağı",
}


@dataclass
class ParsedElement:
    """
    Ayrıştırılmış devre elemanı.

    Tüm eleman tipleri için ortak veri yapısı.
    Tip-spesifik veriler 'params' sözlüğünde tutulur.

    Örnekler:
        Direnç:     id="R1", type=RESISTOR,      nodes=("1","2"), value=1000
        AC Kaynak:  id="VAC1", type=AC_PHASOR,    nodes=("1","0"), value=10,
                    params={"amplitude": 10, "phase": 30}
        Empedans:   id="Z1", type=IMPEDANCE,       nodes=("2","3"),
                    value=complex(50, 30),
                    params={"impedance": (50+30j)}
    """
    id: str
    element_type: ElementType
    node_positive: str
    node_negative: str
    value: float = 0.0
    params: Dict = field(default_factory=dict)


@dataclass
class ParsedProbe:
    """
    Ayrıştırılmış ölçüm probu.

    Netlist'teki '* PROBE VP1 V(2)' satırından oluşturulur.
    """
    id: str
    probe_type: str  # "V" veya "I"
    target: str      # Düğüm numarası veya eleman ID


@dataclass
class ParsedCircuit:
    """
    Ayrıştırılmış devrenin tamamı.

    Parser'ın çıktısı olan bu yapı, Solver'a girdi olarak verilir.
    """
    elements: List[ParsedElement] = field(default_factory=list)
    probes: List[ParsedProbe] = field(default_factory=list)
    has_ground: bool = False
    node_count: int = 0
    raw_netlist: str = ""
    warnings: List[str] = field(default_factory=list)
    # Devreyi çözülemez kılan Türkçe hatalar (ör: bağımlı kaynağın kontrol
    # elemanı yok). API bunları HTTP 400 olarak döndürür; yanlış sonuç vermez.
    errors: List[str] = field(default_factory=list)
    # İsteğe bağlı çizim konumları (* NODEPOS n x y) — çevre akımlarının
    # ekranda saat yönünde seçilmesi için; hesaplamayı etkilemez
    node_positions: Dict[str, Tuple[float, float]] = field(default_factory=dict)
    # AC büyüklüklerin gösterim tabanı: "PEAK" (tepe) veya "RMS" (etkin)
    value_basis: str = "PEAK"
    # Diyotlu devrenin EŞDEĞER devresinde: diyot durumlarının raporu (solver.diode.DiodeReport).
    # Anlatım bunu okur (yalıtımdaki diyotlar eşdeğer devrede yoktur); sıradan devrede None.
    diode_report: Optional[object] = None


# ═══════════════════════════════════════════════════════
#  SPICE BİRİM ÇARPANLARI
# ═══════════════════════════════════════════════════════

# SPICE standardında birim ekleri:
#   MEG = 10⁶  (mega — DİKKAT: 'M' = milli, 'MEG' = mega!)
#   K/k = 10³  (kilo)
#   m   = 10⁻³ (milli)
#   u/µ = 10⁻⁶ (mikro)
#   n   = 10⁻⁹ (nano)
#   p   = 10⁻¹² (piko)
#   f   = 10⁻¹⁵ (femto)

# Çarpan yerine 10'un üssü tutulur: "100u" → float("100e-6") = 1e-4 tam,
# oysa 100 * 1e-6 = 9.999999999999999e-05 (float yuvarlama hatası).
_SUFFIX_EXPONENTS = {
    "T": 12,
    "G": 9,
    "MEG": 6,
    "K": 3,
    "M": -3,   # SPICE: M = milli (MEG = mega!)
    "U": -6,
    "N": -9,
    "P": -12,
    "F": -15,
}


def parse_spice_value(value_str: str) -> float:
    """
    SPICE birim ekli sayıyı float'a dönüştürür.

    Örnekler:
        "1000"   → 1000.0
        "1k"     → 1000.0
        "10u"    → 1e-05
        "100m"   → 0.1
        "4.7MEG" → 4700000.0
        "2.2e-3" → 0.0022 (bilimsel notasyon)

    Args:
        value_str: SPICE formatında sayı metni

    Returns:
        float: Çıplak sayısal değer
    """
    s = value_str.strip()

    # Direkt sayı dene (bilimsel notasyon dahil: 1e-05, 2.2E+3)
    try:
        return float(s)
    except ValueError:
        pass

    # Birim eki ayıkla: "4.7k" → ("4.7", "K"), "100MEG" → ("100", "MEG")
    # Önce uzun ekleri dene (MEG), sonra tek karakterleri
    upper = s.upper()

    for suffix in sorted(_SUFFIX_EXPONENTS.keys(), key=len, reverse=True):
        if upper.endswith(suffix):
            num_part = s[:len(s) - len(suffix)]
            exponent = _SUFFIX_EXPONENTS[suffix]
            try:
                return float(f"{num_part}e{exponent}")
            except ValueError:
                pass
            try:
                # "1e-3k" gibi zaten üslü sayılar
                return float(num_part) * 10.0 ** exponent
            except ValueError:
                continue

    raise ValueError(f"SPICE değeri ayrıştırılamadı: '{value_str}'")


# ═══════════════════════════════════════════════════════
#  REGEX KALIPLARI
# ═══════════════════════════════════════════════════════

# Her kalıp bir eleman tipini eşleştirir.
# Gruplar: (1)=ID, (2)=node+, (3)=node−, (4+)=parametreler

_PATTERNS = {
    # ── Standart SPICE ──
    "resistor": re.compile(
        r"^(R\w+)\s+(\w+)\s+(\w+)\s+([\w.eE+-]+)\s*$", re.IGNORECASE
    ),
    # İsteğe bağlı VARICAP eki: varikap diyot (ters polarmada kondansatör; uç sırası anot, katot)
    "capacitor": re.compile(
        r"^(C\w+)\s+(\w+)\s+(\w+)\s+([\w.eE+-]+)(?:\s+(VARICAP))?\s*$", re.IGNORECASE
    ),
    "inductor": re.compile(
        r"^(L\w+)\s+(\w+)\s+(\w+)\s+([\w.eE+-]+)\s*$", re.IGNORECASE
    ),
    # Gerilim (V…) ve akım (I…) kaynakları aynı biçimi paylaşır
    "dc_source": re.compile(
        r"^([VI]\w+)\s+(\w+)\s+(\w+)\s+DC\s+([\w.eE+-]+)\s*$", re.IGNORECASE
    ),

    # ── AC Kaynaklar ──
    # SINE(V_offset V_amplitude Frequency T_delay Damping Phase) [RMS]
    "ac_sine": re.compile(
        r"^([VI]\w+)\s+(\w+)\s+(\w+)\s+SINE\(([^)]*)\)(?:\s+(RMS))?\s*$", re.IGNORECASE
    ),
    # AC_PHASOR(Magnitude, Phase_degrees) [RMS]
    "ac_phasor": re.compile(
        r"^([VI]\w+)\s+(\w+)\s+(\w+)\s+AC_PHASOR\(([^)]*)\)(?:\s+(RMS))?\s*$", re.IGNORECASE
    ),
    # SQUARE(V1 V2 f) — ilk yarı periyot V1, ikinci yarı V2 (yalnızca WAVEFORM)
    "ac_square": re.compile(
        r"^(V\w+)\s+(\w+)\s+(\w+)\s+SQUARE\(([^)]*)\)\s*$", re.IGNORECASE
    ),
    # TRIANGLE(Vp f) — simetrik ±Vp, t=0'da 0'dan yükselerek başlar (yalnızca WAVEFORM)
    "ac_triangle": re.compile(
        r"^(V\w+)\s+(\w+)\s+(\w+)\s+TRIANGLE\(([^)]*)\)\s*$", re.IGNORECASE
    ),

    # ── Empedans (Özel uzantı) ──
    # COMPLEX(real, imaginary)
    "impedance_complex": re.compile(
        r"^(Z\w+)\s+(\w+)\s+(\w+)\s+COMPLEX\(([^)]*)\)\s*$", re.IGNORECASE
    ),
    # POLAR(magnitude, angle_degrees)
    "impedance_polar": re.compile(
        r"^(Z\w+)\s+(\w+)\s+(\w+)\s+POLAR\(([^)]*)\)\s*$", re.IGNORECASE
    ),

    # ── Bağımlı kaynaklar ──
    # E1 3 0 V(R2) 3   G1 3 0 V(-R2) 0.5m   H1 3 0 I(R2) 100   F1 3 0 I(V1) 2
    # Gruplar: (1)=ID, (2)=n+, (3)=n−, (4)=V|I, (5)='-' (ters çevirme) veya '',
    #          (6)=kontrol elemanı, (7)=kazanç
    "dependent": re.compile(
        r"^([EFGH]\w*)\s+(\w+)\s+(\w+)\s+([VI])\(\s*(?:(-)\s*)?(\w+)\s*\)\s+([\w.eE+-]+)\s*$",
        re.IGNORECASE
    ),

    # ── Anahtar (Faz 2) ──
    # S1 a b NO   /   S1 a b NC
    "switch_two": re.compile(
        r"^(S\w*)\s+(\w+)\s+(\w+)\s+(NO|NC)\s*$", re.IGNORECASE
    ),
    # S1 c a b SPDT   (c = ortak uç, a = konum 1, b = konum 2)
    "switch_spdt": re.compile(
        r"^(S\w*)\s+(\w+)\s+(\w+)\s+(\w+)\s+SPDT\s*$", re.IGNORECASE
    ),

    # ── Diyot (Faz 4a / 4b) ──
    # D1 <anot> <katot> IDEAL|SI|GE
    # D1 <anot> <katot> ZENER VZ=<değer> [IZM=<değer>]
    "diode": re.compile(
        # Kalan kısım boşluk olmayan bir karakterle başlar (\S): "\s+" ile ".*" aynı boşlukları
        # paylaşınca uzun boşluklu satırlarda geri izleme kareli yavaşlıyordu (CodeQL uyarısı #6).
        # Satırlar önceden strip() edildiği için sondaki boşluk sorun olmaz.
        r"^(D\w*)\s+(\w+)\s+(\w+)\s+(\w+)(?:\s+(\S.*))?$", re.IGNORECASE
    ),

    # ── Orta uçlu transformatör sekonderi (Faz 4c-3) ──
    # T1 a c b CENTERTAP SINE(0 Vm f) [RMS]   (a = üst uç, c = orta uç, b = alt uç)
    "center_tap": re.compile(
        r"^(T\w*)\s+(\w+)\s+(\w+)\s+(\w+)\s+CENTERTAP\s+SINE\(([^)]*)\)(?:\s+(RMS))?\s*$",
        re.IGNORECASE,
    ),

    # ── Transformatör ──
    # T1 p+ p- s+ s- IDEAL a   /   T1 p+ p- s+ s- COUPLED L1 L2 k
    "transformer_ideal": re.compile(
        r"^(T\w*)\s+(\w+)\s+(\w+)\s+(\w+)\s+(\w+)\s+IDEAL\s+([\w.eE+-]+)\s*$", re.IGNORECASE
    ),
    "transformer_coupled": re.compile(
        r"^(T\w*)\s+(\w+)\s+(\w+)\s+(\w+)\s+(\w+)\s+COUPLED\s+([\w.eE+-]+)\s+([\w.eE+-]+)\s+([\w.eE+-]+)\s*$",
        re.IGNORECASE
    ),

    # ── Üç faz (Faz 3 / v1.6) ──
    "three_phase_source": re.compile(
        r"^(U\w*)\s+(\w+)\s+(\w+)\s+(\w+)\s+(\w+)\s+3PH_SOURCE\s+(Y|D)\s+(LINE|PHASE)\s+"
        r"(\S+)\s+(\S+)\s+(\S+)\s+(RST|RTS)(?:\s+(RMS))?\s*$", re.IGNORECASE
    ),
    "three_phase_load": re.compile(
        r"^(Y\w*)\s+(\w+)\s+(\w+)\s+(\w+)\s+(\w+)\s+3PH_LOAD\s+(Y|D)\s+"
        r"Z\(([^)]*)\)\s+Z\(([^)]*)\)\s+Z\(([^)]*)\)\s*$", re.IGNORECASE
    ),
    "wattmeter": re.compile(
        r"^(W\w*)\s+(\w+)\s+(\w+)\s+(\w+)\s+(\w+)\s+WATTMETER\s*$", re.IGNORECASE
    ),

    # ── Ölçüm Probu (Yorum satırı) ──
    "probe": re.compile(
        r"^\*\s*PROBE\s+(\w+)\s+([VI])\(([^)]+)\)\s*$"
    ),

    # ── Düğüm çizim konumu (Yorum satırı): * NODEPOS 2 340 120 ──
    "node_position": re.compile(
        r"^\*\s*NODEPOS\s+(\w+)\s+(-?[\d.]+(?:[eE][-+]?\d+)?)\s+(-?[\d.]+(?:[eE][-+]?\d+)?)\s*$",
        re.IGNORECASE
    ),

    # ── GND referansı (Yorum satırı) ──
    "ground_ref": re.compile(
        r"^\*\s*(GND\w*)\s*[—\-]\s*Referans", re.IGNORECASE
    ),
}


# ═══════════════════════════════════════════════════════
#  ANA PARSER
# ═══════════════════════════════════════════════════════

def parse_netlist(netlist_text: str, value_basis: str = "PEAK") -> ParsedCircuit:
    """
    SPICE Netlist metnini ayrıştırır.

    Args:
        netlist_text: C# Frontend'ten gelen Netlist metni.
            Satırlar '\\n' ile ayrılır.
            '*' ile başlayan satırlar yorum veya ölçüm direktifidir.
            '.end' satırı dosya sonunu belirtir.
        value_basis: AC kaynak genliklerinin dönüştürüleceği gösterim tabanı
            ("PEAK" veya "RMS"; varsayılan "PEAK").

    Returns:
        ParsedCircuit: Ayrıştırılmış devre yapısı.

    Raises:
        ValueError: Hiçbir eleman ayrıştırılamazsa.

    Örnek:
        >>> result = parse_netlist("R1 1 2 1000\\nV1 1 0 DC 12\\n.end")
        >>> len(result.elements)
        2
        >>> result.elements[0].id
        'R1'
    """
    circuit = ParsedCircuit(raw_netlist=netlist_text)
    all_nodes = set()
    lines = netlist_text.strip().split("\n")
    first_line: Dict[str, int] = {}   # eleman adı (büyük harf) → ilk geçtiği satır

    for line_num, raw_line in enumerate(lines, 1):
        line = raw_line.strip()

        # Boş satır, başlık yorumu veya .end — atla
        if not line or line.startswith(".end"):
            continue

        # Yorum satırı — ama PROBE veya GND olabilir
        if line.startswith("*"):
            _parse_comment_line(line, circuit)
            continue

        # Eleman satırı (orta uçlu trafo tek satırdan 2 eşfazlı AC kaynak üretir)
        try:
            parsed_item = _parse_element_line(line, line_num, circuit)
        except ValueError:
            # Bir değer sayı olarak okunamadı (ör: R1 1 2 abc): Python hatası değil, Türkçe satır hatası
            _reject(circuit,
                    f"Satır {line_num}: bir değer sayı olarak okunamadı → '{line}'. Değerlerde ondalık "
                    "için nokta kullanın; çarpan için k, m, u, n, p ya da MEG yazabilirsiniz "
                    "(örnek: 4.7k, 100u, 2m).")
            continue
        items = (
            parsed_item if isinstance(parsed_item, list)
            else ([parsed_item] if parsed_item is not None else [])
        )
        if not items:
            continue
        if any(not math.isfinite(el.value) for el in items):
            _reject(circuit, f"Satır {line_num}: değer sonlu bir sayı olmalı → '{line}'.")
            continue
        dup = False
        for el in items:
            key = el.id.upper()
            if key in first_line:
                # İkinci eleman birincinin yerine geçer ya da yok sayılır: sonuç sessizce yanlış çıkar
                _reject(circuit,
                        f"Satır {line_num}: “{el.id}” adı {first_line[key]}. satırda da kullanılmış. "
                        "Her elemanın adı farklı olmalı.")
                dup = True
                break
        if dup:
            continue
        for el in items:
            first_line[el.id.upper()] = line_num
            circuit.elements.append(el)

    # Orta uçlu trafo lcapy adlarının gerçek eleman kimlikleriyle çakışmasını önle
    used_ids = set(first_line.keys())
    for el in circuit.elements:
        lname = el.params.get("lcapy_name")
        if lname:
            while lname.upper() in used_ids:
                lname += "_"
            used_ids.add(lname.upper())
            el.params["lcapy_name"] = lname

    # Bağımlı kaynakların kontrol elemanları (satır sırasından bağımsız denetlenir)
    _validate_dependents(circuit)

    for element in circuit.elements:
        all_nodes.update(element_nodes(element))
    circuit.node_count = len(all_nodes)
    apply_value_basis(circuit, value_basis)
    return circuit


def apply_value_basis(circuit: ParsedCircuit, value_basis: str = "PEAK") -> ParsedCircuit:
    """
    AC kaynakların genliğini seçilen gösterim tabanına ("PEAK" veya "RMS") çevirir.

    • Giriş etkin (RMS) ve gösterim tepe (PEAK) → değer · √2
    • Giriş tepe (PEAK) ve gösterim etkin (RMS) → değer / √2
    • Aynı tabanda ise → olduğu gibi
    DC kaynaklar ve diğer elemanlar asla ölçeklenmez.
    """
    basis_raw = getattr(value_basis, "value", value_basis) or "PEAK"
    basis = str(basis_raw).strip().upper()
    if basis not in ("PEAK", "RMS"):
        basis = "PEAK"
    circuit.value_basis = basis

    sqrt2 = math.sqrt(2.0)
    for elem in circuit.elements:
        if elem.element_type not in SINE_SOURCES + PHASOR_SOURCES + (ElementType.THREE_PHASE_SOURCE,):
            continue
        in_val = float(elem.params.get("input_value", elem.params.get("amplitude", elem.value)))
        in_basis = str(elem.params.get("input_basis", "PEAK")).upper()
        elem.params["input_value"] = in_val
        elem.params["input_basis"] = in_basis

        if in_basis == basis:
            scaled = in_val
        elif in_basis == "RMS" and basis == "PEAK":
            scaled = in_val * sqrt2
        else:
            scaled = in_val / sqrt2

        elem.value = scaled
        elem.params["amplitude"] = scaled
        if elem.element_type in PHASOR_SOURCES or "phasor_complex" in elem.params:
            phase = float(elem.params.get("phase", 0.0))
            elem.params["phasor_complex"] = complex(
                scaled * math.cos(math.radians(phase)),
                scaled * math.sin(math.radians(phase)),
            )
    return circuit


def _parse_comment_line(line: str, circuit: ParsedCircuit) -> None:
    """Yorum satırındaki PROBE ve GND direktiflerini ayrıştırır."""

    # Ölçüm probu: * PROBE VP1 V(2)
    probe_match = _PATTERNS["probe"].match(line)
    if probe_match:
        circuit.probes.append(ParsedProbe(
            id=probe_match.group(1),
            probe_type=probe_match.group(2),
            target=probe_match.group(3)
        ))
        return

    # Düğüm konumu: * NODEPOS 2 340 120
    pos_match = _PATTERNS["node_position"].match(line)
    if pos_match:
        circuit.node_positions[pos_match.group(1)] = (
            float(pos_match.group(2)), float(pos_match.group(3)))
        return

    # GND referansı: * GND1 — Referans toprak (Node 0)
    gnd_match = _PATTERNS["ground_ref"].match(line)
    if gnd_match:
        circuit.has_ground = True
        return


def _parse_element_line(
    line: str,
    line_num: int,
    circuit: ParsedCircuit
) -> Optional[ParsedElement]:
    """Tek bir eleman satırını ayrıştırır."""

    # ── Direnç: R1 1 2 1000 ──
    m = _PATTERNS["resistor"].match(line)
    if m and m.group(1)[0].upper() == "R":
        value = parse_spice_value(m.group(4))
        if value == 0:
            # R = 0 iletkenliği sonsuz yapar (JSON'a çevrilemez, 1/R sıfıra bölünür)
            _reject(
                circuit,
                f"Satır {line_num}: {m.group(1)} direncinin değeri 0 olamaz; "
                "kısa devre için tel kullanın."
            )
            return None
        return ParsedElement(
            id=m.group(1),
            element_type=ElementType.RESISTOR,
            node_positive=m.group(2),
            node_negative=m.group(3),
            value=value
        )

    # ── Kapasitör: C1 2 0 10u  /  C3 a k 100p VARICAP ──
    m = _PATTERNS["capacitor"].match(line)
    if m and m.group(1)[0].upper() == "C":
        params = {"varicap": True} if m.group(5) else {}
        return ParsedElement(
            id=m.group(1),
            element_type=ElementType.CAPACITOR,
            node_positive=m.group(2),
            node_negative=m.group(3),
            value=parse_spice_value(m.group(4)),
            params=params,
        )

    # ── Bobin: L1 1 2 100m ──
    m = _PATTERNS["inductor"].match(line)
    if m and m.group(1)[0].upper() == "L":
        return ParsedElement(
            id=m.group(1),
            element_type=ElementType.INDUCTOR,
            node_positive=m.group(2),
            node_negative=m.group(3),
            value=parse_spice_value(m.group(4))
        )

    # ── DC Kaynak: V1 1 0 DC 12  /  I1 0 2 DC 5m ──
    m = _PATTERNS["dc_source"].match(line)
    if m:
        is_current = m.group(1)[0].upper() == "I"
        return ParsedElement(
            id=m.group(1),
            element_type=ElementType.CURRENT_DC if is_current else ElementType.DC_SOURCE,
            node_positive=m.group(2),
            node_negative=m.group(3),
            value=parse_spice_value(m.group(4))
        )

    # ── AC Kaynak (SINE): VAC1 1 0 SINE(0 10 50 0 0 30) ──
    m = _PATTERNS["ac_sine"].match(line)
    if m:
        return _parse_ac_sine(m, line_num, circuit)

    # ── AC Kaynak (Fazör): VAC1 1 0 AC_PHASOR(10, 30) ──
    m = _PATTERNS["ac_phasor"].match(line)
    if m:
        return _parse_ac_phasor(m, line_num, circuit)

    # ── Kare / Üçgen Dalga Kaynağı (Faz 4c): V1 1 0 SQUARE(10 -15 1k) / TRIANGLE(10 1k) ──
    m = _PATTERNS["ac_square"].match(line)
    if m:
        return _parse_ac_square(m, line_num, circuit)

    m = _PATTERNS["ac_triangle"].match(line)
    if m:
        return _parse_ac_triangle(m, line_num, circuit)

    # ── Üç faz: U1 … 3PH_SOURCE (RMS eki alabilir), Y1 … 3PH_LOAD, W1 … WATTMETER ──
    if line[0].upper() == "U":
        return _parse_three_phase_source(line, line_num, circuit)
    if line[0].upper() == "Y":
        return _parse_three_phase_load(line, line_num, circuit)
    if line[0].upper() == "W":
        return _parse_wattmeter(line, line_num, circuit)

    # ── Orta uçlu transformatör sekonderi (RMS eki alabilir; genel RMS reddi ve transformatörden önce) ──
    if line[0].upper() == "T" and re.search(r"\bCENTERTAP\b", line, re.IGNORECASE):
        return _parse_center_tap(line, line_num, circuit)

    # Başka tür satırda RMS eki varsa Türkçe hata üret
    tokens = line.split()
    if len(tokens) > 1 and tokens[-1].upper() == "RMS":
        _reject(
            circuit,
            f"Satır {line_num}: 'RMS' (etkin değer) eki yalnızca AC kaynaklarda "
            f"(SINE, AC_PHASOR) kullanılabilir → '{line}'."
        )
        return None

    # ── Empedans (Dikdörtgensel): Z1 2 3 COMPLEX(50, 30) ──
    m = _PATTERNS["impedance_complex"].match(line)
    if m:
        return _parse_impedance_complex(m, line_num, circuit)

    # ── Empedans (Kutupsal): Z1 2 3 POLAR(58.31, 30.96) ──
    m = _PATTERNS["impedance_polar"].match(line)
    if m:
        return _parse_impedance_polar(m, line_num, circuit)

    # ── Bağımlı kaynak: E1 3 0 V(R2) 3 ──
    m = _PATTERNS["dependent"].match(line)
    if m:
        return _parse_dependent(m, line_num, circuit)

    # ── Anahtar: S1 1 2 NO  /  S1 1 2 NC  /  S1 1 2 3 SPDT ──
    if line[0].upper() == "S":
        return _parse_switch(line, line_num, circuit)

    # ── Diyot: D1 1 2 SI ──
    if line[0].upper() == "D":
        return _parse_diode(line, line_num, circuit)

    # ── Transformatör: T1 1 0 2 0 IDEAL 0.5  /  T1 1 0 2 0 COUPLED 0.1 0.1 0.5 ──
    if line[0].upper() == "T":
        return _parse_transformer(line, line_num, circuit)

    # E/F/G/H ile başlayan ama biçimi bozuk satır: sessizce atlanırsa devre
    # kaynaksız çözülür ve yanlış sonuç çıkar → hata olarak bildir.
    if line[0].upper() in "EFGH":
        _reject(circuit,
                f"Satır {line_num}: Bağımlı kaynak satırı anlaşılamadı → '{line}'. "
                "Beklenen biçim: E1 <n+> <n-> V(<kontrol>) <kazanç> "
                "(H ve F için I(<kontrol>)).")
        return None

    # Tanınmayan satır: sessizce atlanırsa devre eksik çözülür ve yanlış sonuç çıkar → hata
    _reject(circuit,
            f"Satır {line_num} anlaşılamadı → '{line}'. Bu satır atlanırsa devre eksik çözülür. "
            "Değerlerde ondalık için nokta kullanın (2.2k), düğüm adlarında yalnızca harf, "
            "rakam ve _ olsun.")
    return None


# ═══════════════════════════════════════════════════════
#  ÖZEL FORMAT PARSER'LARI
# ═══════════════════════════════════════════════════════

def _reject(circuit: ParsedCircuit, message: str) -> None:
    """Çözümü engelleyen Türkçe hata: hem uyarılara hem hatalara yazılır."""
    circuit.warnings.append(message)
    circuit.errors.append(message)


def _parse_switch(
    line: str, line_num: int, circuit: ParsedCircuit
) -> Optional[ParsedElement]:
    """
    Anahtar satırını ayrıştırır (Faz 2 sözleşmesi).

    S1 a b NO       → params: kind="NO"   (t<0 açık,  t≥0 kapalı)
    S1 a b NC       → params: kind="NC"   (t<0 kapalı, t≥0 açık)
    S1 c a b SPDT   → params: kind="SPDT", common=c, pos1=a, pos2=b
                      (t<0 c–a bağlı, t≥0 c–b bağlı)

    node_positive / node_negative: NO/NC'de (a, b); SPDT'de (c, a). SPDT'nin
    ikinci konumu params["pos2"]'dedir. Geçersiz satırlar Türkçe hatayla reddedilir.
    """
    expected = ("Beklenen biçim: S1 <a> <b> NO (t = 0'da kapanır), S1 <a> <b> NC "
                "(t = 0'da açılır) ya da S1 <ortak> <konum 1> <konum 2> SPDT.")
    m = _PATTERNS["switch_two"].match(line)
    if m:
        sid, a, b, kind = m.group(1), m.group(2), m.group(3), m.group(4).upper()
        if a == b:
            _reject(circuit,
                    f"Satır {line_num}: {sid} anahtarının iki ucu da aynı düğüme (Düğüm {a}) "
                    "bağlı; böyle bir anahtar devreyi değiştirmez. Uçlarını farklı düğümlere bağlayın.")
            return None
        return ParsedElement(
            id=sid, element_type=ElementType.SWITCH,
            node_positive=a, node_negative=b, value=0.0,
            params={"kind": kind},
        )
    m = _PATTERNS["switch_spdt"].match(line)
    if m:
        sid, c, a, b = m.group(1), m.group(2), m.group(3), m.group(4)
        if len({c, a, b}) < 3:
            _reject(circuit,
                    f"Satır {line_num}: {sid} iki konumlu anahtarının ortak ucu (Düğüm {c}) ile "
                    f"iki konumu (Düğüm {a} ve Düğüm {b}) birbirinden farklı düğümler olmalı.")
            return None
        return ParsedElement(
            id=sid, element_type=ElementType.SWITCH,
            node_positive=c, node_negative=a, value=0.0,
            params={"kind": "SPDT", "common": c, "pos1": a, "pos2": b},
        )
    _reject(circuit, f"Satır {line_num}: Anahtar satırı anlaşılamadı → '{line}'. {expected}")
    return None


def _parse_diode(
    line: str, line_num: int, circuit: ParsedCircuit
) -> Optional[ParsedElement]:
    """
    Diyot ve zener diyot satırını ayrıştırır (Faz 4a / 4b sözleşmesi).

    D1 <anot> <katot> IDEAL|SI|GE   (büyük/küçük harf fark etmez)
        → node_positive = anot, node_negative = katot, value = V_T,
          params: model ("IDEAL" | "SI" | "GE"), v_t (0 / 0,7 / 0,3 V)
    D1 <anot> <katot> ZENER VZ=<değer> [IZM=<değer>]
        → node_positive = anot, node_negative = katot, value = V_Z,
          params: model = "ZENER", v_t = 0.7, v_f = 0.7, v_z = V_Z, i_zm = I_ZM | None
    Bilinmeyen model, eksik/geçersiz VZ veya IZM ve iki ucu aynı düğümde olan diyot reddedilir.
    """
    m = _PATTERNS["diode"].match(line)
    if not m:
        _reject(circuit,
                f"Satır {line_num}: Diyot satırı anlaşılamadı → '{line}'. Beklenen biçim: "
                "D1 <anot> <katot> IDEAL|SI|GE  ya da  D1 <anot> <katot> ZENER VZ=<değer> [IZM=<değer>].")
        return None
    did, anode, cathode, model = m.group(1), m.group(2), m.group(3), m.group(4).upper()
    rest = (m.group(5) or "").strip()

    if model == "ZENER":
        if anode == cathode:
            _reject(circuit,
                    f"Satır {line_num}: {did} zener diyotunun anot ve katodu aynı düğüme (Düğüm {anode}) "
                    "bağlı; böyle bir eleman devreyi değiştirmez. Uçlarını farklı düğümlere bağlayın.")
            return None
        if not rest:
            _reject(circuit,
                    f"Satır {line_num}: {did} zener diyotu için VZ (zener gerilimi) belirtilmeli. "
                    "Beklenen biçim: D1 <anot> <katot> ZENER VZ=<değer> [IZM=<değer>] (örnek: VZ=20 IZM=30m).")
            return None
        kv: Dict[str, float] = {}
        for tok in rest.split():
            if "=" not in tok:
                _reject(circuit,
                        f"Satır {line_num}: {did} zener diyotunda '{tok}' parametresi anlaşılamadı; "
                        "anahtar=değer biçiminde yazılmalı (örnek: VZ=20 IZM=30m).")
                return None
            k_raw, v_raw = tok.split("=", 1)
            k = k_raw.upper()
            if k not in ("VZ", "IZM"):
                _reject(circuit,
                        f"Satır {line_num}: {did} zener diyotunda '{k_raw}' parametresi tanınmadı; "
                        "yalnızca VZ ve isteğe bağlı IZM kullanılabilir.")
                return None
            if k in kv:
                _reject(circuit,
                        f"Satır {line_num}: {did} zener diyotunda {k} parametresi birden fazla kez yazılmış.")
                return None
            try:
                val = parse_spice_value(v_raw)
            except ValueError:
                val = float("nan")
            if not math.isfinite(val) or val <= 0:
                what = "VZ (zener gerilimi)" if k == "VZ" else "IZM (en büyük zener akımı)"
                ex = "VZ=20" if k == "VZ" else "IZM=30m"
                _reject(circuit,
                        f"Satır {line_num}: {did} zener diyotunun {what} değeri pozitif bir sayı olmalı "
                        f"(örnek: {ex}).")
                return None
            kv[k] = val
        if "VZ" not in kv:
            _reject(circuit,
                    f"Satır {line_num}: {did} zener diyotu için VZ (zener gerilimi) zorunludur "
                    "(örnek: D1 0 2 ZENER VZ=20 IZM=30m).")
            return None
        vz = kv["VZ"]
        izm = kv.get("IZM")
        return ParsedElement(
            id=did, element_type=ElementType.DIODE,
            node_positive=anode, node_negative=cathode, value=vz,
            params={"model": "ZENER", "v_t": 0.7, "v_f": 0.7, "v_z": vz, "i_zm": izm},
        )

    if model in DIODE_MODELS:
        if rest:
            _reject(circuit,
                    f"Satır {line_num}: {did} ({model}) diyotu ek parametre almaz → '{line}'. "
                    "Beklenen biçim: D1 <anot> <katot> IDEAL|SI|GE.")
            return None
        if anode == cathode:
            _reject(circuit,
                    f"Satır {line_num}: {did} diyotunun anot ve katodu aynı düğüme (Düğüm {anode}) "
                    "bağlı; böyle bir diyot devreyi değiştirmez. Uçlarını farklı düğümlere bağlayın.")
            return None
        v_t = DIODE_MODELS[model]
        return ParsedElement(
            id=did, element_type=ElementType.DIODE,
            node_positive=anode, node_negative=cathode, value=v_t,
            params={"model": model, "v_t": v_t},
        )

    if model in ("LED", "IRLED", "SCHOTTKY", "CUSTOM", "PHOTO"):
        if anode == cathode:
            _reject(circuit,
                    f"Satır {line_num}: {did} diyotunun anot ve katodu aynı düğüme (Düğüm {anode}) "
                    "bağlı; böyle bir diyot devreyi değiştirmez. Uçlarını farklı düğümlere bağlayın.")
            return None
        allowed_keys = {
            "LED": ("COLOR", "VF", "IFM"),
            "IRLED": ("VF", "IFM"),
            "SCHOTTKY": ("VF",),
            "CUSTOM": ("VF", "IFM"),
            "PHOTO": ("LIGHT",),
        }[model]
        known_diode_keys = ("COLOR", "VF", "IFM", "LIGHT", "VZ", "IZM", "IP", "VP", "IV", "VV")
        kv_raw: Dict[str, str] = {}
        for tok in rest.split():
            if "=" not in tok:
                _reject(circuit,
                        f"Satır {line_num}: {did} ({model}) diyotunda '{tok}' parametresi anlaşılamadı; "
                        "anahtar=değer biçiminde yazılmalı.")
                return None
            k_raw, v_raw = tok.split("=", 1)
            k = k_raw.upper()
            if k not in allowed_keys:
                if k in known_diode_keys:
                    _reject(circuit,
                            f"Satır {line_num}: {did} ({model}) diyotunda '{k_raw}' parametresi kullanılamaz; "
                            f"yalnızca {', '.join(allowed_keys)} kullanılabilir.")
                else:
                    _reject(circuit,
                            f"Satır {line_num}: {did} ({model}) diyotunda '{k_raw}' parametresi tanınmadı; "
                            f"yalnızca {', '.join(allowed_keys)} kullanılabilir.")
                return None
            if k in kv_raw:
                _reject(circuit,
                        f"Satır {line_num}: {did} ({model}) diyotunda {k} parametresi birden fazla kez yazılmış.")
                return None
            kv_raw[k] = v_raw

        vf: Optional[float] = None
        if "VF" in kv_raw:
            try:
                val = parse_spice_value(kv_raw["VF"])
            except ValueError:
                val = float("nan")
            if not math.isfinite(val) or val <= 0.0 or val > 10.0:
                _reject(circuit,
                        f"Satır {line_num}: {did} ({model}) diyotunun VF (eşik gerilimi) değeri "
                        "0 ile 10 V arasında pozitif bir sayı olmalı (0 < VF ≤ 10 V, örnek: VF=1.8).")
                return None
            vf = val

        ifm: Optional[float] = None
        if "IFM" in kv_raw:
            try:
                val = parse_spice_value(kv_raw["IFM"])
            except ValueError:
                val = float("nan")
            if not math.isfinite(val) or val <= 0.0:
                _reject(circuit,
                        f"Satır {line_num}: {did} ({model}) diyotunun IFM (en büyük ileri akım) değeri "
                        "pozitif bir sayı olmalı (örnek: IFM=15m).")
                return None
            ifm = val

        if model == "LED":
            color = kv_raw.get("COLOR", "RED").upper()
            if color not in LED_COLOR_DEFAULTS:
                _reject(circuit,
                        f"Satır {line_num}: {did} LED diyotunda '{kv_raw['COLOR']}' rengi tanınmadı; "
                        "geçerli renkler: RED, YELLOW, ORANGE, GREEN, BLUE.")
                return None
            def_vf, def_ifm = LED_COLOR_DEFAULTS[color]
            v_t = vf if vf is not None else def_vf
            i_fm = ifm if ifm is not None else def_ifm
            return ParsedElement(
                id=did, element_type=ElementType.DIODE,
                node_positive=anode, node_negative=cathode, value=v_t,
                params={"model": "LED", "v_t": v_t, "color": color, "i_fm": i_fm},
            )

        if model == "IRLED":
            v_t = vf if vf is not None else IRLED_DEFAULT_VF
            return ParsedElement(
                id=did, element_type=ElementType.DIODE,
                node_positive=anode, node_negative=cathode, value=v_t,
                params={"model": "IRLED", "v_t": v_t, "i_fm": ifm},
            )

        if model == "SCHOTTKY":
            v_t = vf if vf is not None else SCHOTTKY_DEFAULT_VF
            return ParsedElement(
                id=did, element_type=ElementType.DIODE,
                node_positive=anode, node_negative=cathode, value=v_t,
                params={"model": "SCHOTTKY", "v_t": v_t},
            )

        if model == "CUSTOM":
            if vf is None:
                _reject(circuit,
                        f"Satır {line_num}: {did} özel (CUSTOM) diyotu için VF (eşik gerilimi) zorunludur "
                        "(örnek: D1 1 2 CUSTOM VF=0.45 [IFM=10m]).")
                return None
            return ParsedElement(
                id=did, element_type=ElementType.DIODE,
                node_positive=anode, node_negative=cathode, value=vf,
                params={"model": "CUSTOM", "v_t": vf, "i_fm": ifm},
            )

        # PHOTO: ters polarmada karanlıkta açık devre, aydınlıkta kısa devre (v_z = 0.0)
        light_str = kv_raw.get("LIGHT", "OFF").upper()
        if light_str not in ("ON", "OFF"):
            _reject(circuit,
                    f"Satır {line_num}: {did} foto diyotunda LIGHT değeri '{kv_raw['LIGHT']}' geçersiz; "
                    "ON (aydınlık) veya OFF (karanlık) olmalı.")
            return None
        light = light_str == "ON"
        params = {"model": "PHOTO", "v_t": PHOTO_DEFAULT_VF, "light": light}
        if light:
            params["v_z"] = 0.0
        return ParsedElement(
            id=did, element_type=ElementType.DIODE,
            node_positive=anode, node_negative=cathode, value=PHOTO_DEFAULT_VF,
            params=params,
        )

    if model == "TUNNEL":
        if anode == cathode:
            _reject(circuit,
                    f"Satır {line_num}: {did} tünel diyotunun anot ve katodu aynı düğüme (Düğüm {anode}) "
                    "bağlı; böyle bir diyot devreyi değiştirmez. Uçlarını farklı düğümlere bağlayın.")
            return None
        allowed_tunnel = ("IP", "VP", "IV", "VV", "VF")
        other_diode_keys = ("COLOR", "IFM", "LIGHT", "VZ", "IZM")
        sym_labels = {
            "IP": ("I_P (tepe akımı)", "10m"),
            "VP": ("V_P (tepe gerilimi)", "0.1"),
            "IV": ("I_V (çukur akımı)", "1m"),
            "VV": ("V_V (çukur gerilimi)", "0.4"),
            "VF": ("V_F", "0.6"),
        }
        kv: Dict[str, float] = {}
        for tok in rest.split():
            if "=" not in tok:
                _reject(circuit,
                        f"Satır {line_num}: {did} tünel diyotunda '{tok}' parametresi anlaşılamadı; "
                        "anahtar=değer biçiminde yazılmalı (örnek: IP=10m VP=0.1 IV=1m VV=0.4 VF=0.6).")
                return None
            k_raw, v_raw = tok.split("=", 1)
            k = k_raw.upper()
            if k not in allowed_tunnel:
                if k in other_diode_keys:
                    _reject(circuit,
                            f"Satır {line_num}: {did} tünel diyotunda '{k_raw}' parametresi kullanılamaz; "
                            "yalnızca IP, VP, IV, VV ve VF kullanılabilir.")
                else:
                    _reject(circuit,
                            f"Satır {line_num}: {did} tünel diyotunda '{k_raw}' parametresi tanınmadı; "
                            "yalnızca IP, VP, IV, VV ve VF kullanılabilir.")
                return None
            if k in kv:
                _reject(circuit,
                        f"Satır {line_num}: {did} tünel diyotunda {k} parametresi birden fazla kez yazılmış.")
                return None
            try:
                val = parse_spice_value(v_raw)
            except ValueError:
                val = float("nan")
            if not math.isfinite(val) or val <= 0.0:
                what, ex = sym_labels[k]
                _reject(circuit,
                        f"Satır {line_num}: {did} tünel diyotunun {what} değeri pozitif bir sayı olmalı "
                        f"(örnek: {k}={ex}).")
                return None
            kv[k] = val

        ip = kv.get("IP", TUNNEL_DEFAULTS["IP"])
        vp = kv.get("VP", TUNNEL_DEFAULTS["VP"])
        iv = kv.get("IV", TUNNEL_DEFAULTS["IV"])
        vv = kv.get("VV", TUNNEL_DEFAULTS["VV"])
        vf = kv.get("VF", TUNNEL_DEFAULTS["VF"])

        if vf > 10.0:
            _reject(circuit,
                    f"Satır {line_num}: {did} tünel diyotunun V_F değeri 10 V'u aşmamalı "
                    "(V_P < V_V < V_F ≤ 10 V).")
            return None
        if not (vp < vv < vf):
            _reject(circuit,
                    f"Satır {line_num}: {did} tünel diyotunda gerilimler V_P (tepe gerilimi) < "
                    "V_V (çukur gerilimi) < V_F sırasını sağlamalı (V_P < V_V < V_F ≤ 10 V).")
            return None
        if ip > 10.0:
            _reject(circuit,
                    f"Satır {line_num}: {did} tünel diyotunun I_P (tepe akımı) değeri 10 A'i aşmamalı "
                    "(I_V < I_P ≤ 10 A).")
            return None
        if not (iv < ip):
            _reject(circuit,
                    f"Satır {line_num}: {did} tünel diyotunda I_V (çukur akımı) < I_P (tepe akımı) "
                    "olmalı (I_V < I_P ≤ 10 A).")
            return None

        # Tünel diyotun sabit eşik gerilimi (V_T) yoktur; v_t = 0.0 yalnızca alan uyumluluğu içindir
        return ParsedElement(
            id=did, element_type=ElementType.DIODE,
            node_positive=anode, node_negative=cathode, value=0.0,
            params={
                "model": "TUNNEL", "v_t": 0.0,
                "ip": ip, "vp": vp, "iv": iv, "vv": vv, "vf": vf,
            },
        )

    _reject(circuit,
            f"Satır {line_num}: {did} diyotunun modeli '{m.group(4)}' tanınmadı. Model IDEAL "
            "(ideal diyot, V_T = 0 V), SI (silisyum, V_T = 0,7 V), GE (germanyum, "
            "V_T = 0,3 V), ZENER (VZ=<değer> [IZM=<değer>]), LED ([COLOR=…] [VF=…] [IFM=…]), "
            "IRLED ([VF=…] [IFM=…]), SCHOTTKY ([VF=…]), CUSTOM (VF=<değer> [IFM=…]), "
            "PHOTO ([LIGHT=ON|OFF]) ya da TUNNEL ([IP=…] [VP=…] [IV=…] [VV=…] [VF=…]) olmalı.")
    return None


def has_diodes(circuit: ParsedCircuit) -> bool:
    """Devrede en az bir diyot var mı?"""
    return any(e.element_type in DIODE_TYPES for e in circuit.elements)


def has_tunnel_diodes(circuit: ParsedCircuit) -> bool:
    """Devrede en az bir tünel diyot var mı?"""
    return any(
        e.element_type in DIODE_TYPES and e.params.get("model") == "TUNNEL"
        for e in circuit.elements
    )


def has_waveform_sources(circuit: ParsedCircuit) -> bool:
    """Devrede yalnızca WAVEFORM yöntemiyle çözülebilen kare/üçgen dalga kaynağı var mı?"""
    return any(e.element_type in WAVEFORM_ONLY_SOURCES for e in circuit.elements)


def _parse_center_tap(
    line: str, line_num: int, circuit: ParsedCircuit
) -> Optional[List[ParsedElement]]:
    """
    Orta uçlu transformatör sekonderi satırını ayrıştırır (Faz 4c-3).

    T1 a c b CENTERTAP SINE(ofset genlik frekans [gecikme sönüm faz]) [RMS]
      a = üst uç, c = orta uç, b = alt uç; SINE değeri TEK yarının gerilimidir.
    Eşfazlı iki sıradan AC_SOURCE_SINE elemanına açılır:
      • üst yarı a → c (id = T1)
      • alt yarı c → b (gizli id = T1__B; öğrenci metinlerinde "T1 (alt yarı)" olarak gösterilir)
    Her iki yarıya da V… ile başlayan lcapy_name verilir (lcapy T önekiyle gerilim kaynağı kabul etmez).
    """
    expected = (
        "Beklenen biçim: T1 <üst> <orta> <alt> CENTERTAP "
        "SINE(<ofset> <genlik> <frekans>) [RMS]."
    )
    m = _PATTERNS["center_tap"].match(line)
    if not m:
        _reject(
            circuit,
            f"Satır {line_num}: Orta uçlu trafo satırı anlaşılamadı → '{line}'. {expected}",
        )
        return None

    tid, a, c, b, sine_body, rms_tok = (
        m.group(1), m.group(2), m.group(3), m.group(4), m.group(5), m.group(6)
    )
    if len({a, c, b}) < 3:
        _reject(
            circuit,
            f"Satır {line_num}: {tid} orta uçlu trafosunun üst (Düğüm {a}), orta (Düğüm {c}) "
            f"ve alt (Düğüm {b}) uçları birbirinden farklı üç düğüm olmalıdır.",
        )
        return None

    fields = _read_fields(
        sine_body, line_num, circuit, tid, "orta uçlu trafo (CENTERTAP SINE)",
        ["ofset", "genlik", "frekans", "gecikme", "sönüm", "faz (derece)"], 3,
    )
    if fields is None:
        return None
    offset, amplitude, frequency, delay, damping, phase = fields
    if amplitude <= 0:
        _reject(
            circuit,
            f"Satır {line_num}: {tid} orta uçlu trafosunun genliği (her yarı için) "
            "sıfırdan büyük olmalıdır.",
        )
        return None
    if frequency <= 0:
        _reject(
            circuit,
            f"Satır {line_num}: {tid} orta uçlu trafosunun frekansı sıfırdan büyük olmalıdır.",
        )
        return None

    input_basis = "RMS" if rms_tok else "PEAK"
    base_params = {
        "offset": offset,
        "amplitude": amplitude,
        "frequency": frequency,
        "phase": phase,
        "delay": delay,
        "damping": damping,
        "input_value": amplitude,
        "input_basis": input_basis,
        "center_tap_of": tid,
    }
    upper = ParsedElement(
        id=tid,
        element_type=ElementType.AC_SOURCE_SINE,
        node_positive=a,
        node_negative=c,
        value=amplitude,
        params={**base_params, "half": "UPPER", "lcapy_name": f"Vct_{tid}_u"},
    )
    lower = ParsedElement(
        id=f"{tid}__B",
        element_type=ElementType.AC_SOURCE_SINE,
        node_positive=c,
        node_negative=b,
        value=amplitude,
        params={**base_params, "half": "LOWER", "lcapy_name": f"Vct_{tid}_l"},
    )
    return [upper, lower]


def _parse_transformer(
    line: str, line_num: int, circuit: ParsedCircuit
) -> Optional[ParsedElement]:
    """
    Transformatör satırını ayrıştırır.

    T1 p+ p- s+ s- IDEAL a           → params: kind="IDEAL", s_pos, s_neg, a (= N₂/N₁ > 0)
    T1 p+ p- s+ s- COUPLED L1 L2 k   → params: kind="COUPLED", s_pos, s_neg, l1, l2, k, m
                                       (M = k·√(L₁L₂), 0 < k ≤ 1, henri)

    node_positive / node_negative = primer uçları (p+, p−); value = a (ideal) ya da k
    (kuplajlı). Nokta işaretleri p+ ve s+ uçlarındadır. Geçersiz satır Türkçe hatayla reddedilir.
    """
    expected = ("Beklenen biçim: T1 <p+> <p-> <s+> <s-> IDEAL <a>  (a = N2/N1 > 0)  ya da  "
                "T1 <p+> <p-> <s+> <s-> COUPLED <L1> <L2> <k>  (0 < k ≤ 1).")
    m = _PATTERNS["transformer_ideal"].match(line)
    mc = None if m else _PATTERNS["transformer_coupled"].match(line)
    if not m and not mc:
        _reject(circuit, f"Satır {line_num}: Transformatör satırı anlaşılamadı → '{line}'. {expected}")
        return None

    mm = m or mc
    tid, pp, pn, sp, sn = (mm.group(i) for i in range(1, 6))
    if pp == pn:
        _reject(circuit,
                f"Satır {line_num}: {tid} transformatörünün primer uçları aynı düğüme (Düğüm {pp}) "
                "bağlı; primer sargının iki ucu farklı düğümlerde olmalı.")
        return None
    if sp == sn:
        _reject(circuit,
                f"Satır {line_num}: {tid} transformatörünün sekonder uçları aynı düğüme (Düğüm {sp}) "
                "bağlı; sekonder sargının iki ucu farklı düğümlerde olmalı.")
        return None

    def number(text: str, what: str) -> Optional[float]:
        try:
            x = parse_spice_value(text)
        except ValueError:
            x = None
        if x is None or not math.isfinite(x):
            _reject(circuit, f"Satır {line_num}: {tid} için {what} sayı olarak okunamadı → '{text}'.")
            return None
        return x

    if m:
        a = number(m.group(6), "dönüştürme oranı a")
        if a is None:
            return None
        if a <= 0:
            _reject(circuit,
                    f"Satır {line_num}: {tid} transformatörünün dönüştürme oranı a = N₂/N₁ sıfırdan "
                    f"büyük olmalı (verilen: {m.group(6)}). Ters bağlantı için sekonder uçlarını "
                    "(s+ ve s−) yer değiştirin.")
            return None
        return ParsedElement(
            id=tid, element_type=ElementType.TRANSFORMER,
            node_positive=pp, node_negative=pn, value=a,
            params={"kind": "IDEAL", "s_pos": sp, "s_neg": sn, "a": a},
        )

    l1 = number(mc.group(6), "birinci sargının endüktansı L1")
    l2 = number(mc.group(7), "ikinci sargının endüktansı L2")
    k = number(mc.group(8), "kuplaj katsayısı k")
    if l1 is None or l2 is None or k is None:
        return None
    if l1 <= 0 or l2 <= 0:
        _reject(circuit,
                f"Satır {line_num}: {tid} transformatörünün sargı endüktansları (L1 ve L2) sıfırdan "
                "büyük olmalı.")
        return None
    if not (0.0 < k <= 1.0):
        _reject(circuit,
                f"Satır {line_num}: {tid} transformatörünün kuplaj katsayısı k, 0 < k ≤ 1 aralığında "
                f"olmalı (verilen: {mc.group(8)}).")
        return None
    return ParsedElement(
        id=tid, element_type=ElementType.TRANSFORMER,
        node_positive=pp, node_negative=pn, value=k,
        params={"kind": "COUPLED", "s_pos": sp, "s_neg": sn,
                "l1": l1, "l2": l2, "k": k, "m": k * math.sqrt(l1 * l2)},
    )


def _parse_three_phase_source(
    line: str, line_num: int, circuit: ParsedCircuit
) -> Optional[ParsedElement]:
    """
    U1 R S T N 3PH_SOURCE Y|D LINE|PHASE <değer> <f> <faz°> RST|RTS [RMS]

    node_positive = R, node_negative = S; T ve N uçları params["t_node"], params["n_node"].
    value = amplitude = girilen hat ya da faz değeri (gösterim tabanına apply_value_basis çevirir).
    """
    m = _PATTERNS["three_phase_source"].match(line)
    if not m:
        _reject(circuit,
                f"Satır {line_num}: Üç fazlı kaynak satırı anlaşılamadı → '{line}'. Beklenen biçim: "
                "U1 <R> <S> <T> <N> 3PH_SOURCE Y|D LINE|PHASE <değer> <frekans> <faz°> RST|RTS [RMS].")
        return None
    uid, r, s, t, n = (m.group(i) for i in range(1, 6))
    try:
        value = parse_spice_value(m.group(8))
        freq = parse_spice_value(m.group(9))
        phase = float(m.group(10))
    except ValueError:
        _reject(circuit, f"Satır {line_num}: {uid} üç fazlı kaynağının değer, frekans ya da faz açısı "
                         f"sayı olarak okunamadı → '{line}'.")
        return None
    if not all(math.isfinite(x) for x in (value, freq, phase)) or value <= 0:
        _reject(circuit, f"Satır {line_num}: {uid} üç fazlı kaynağının gerilim değeri sıfırdan büyük olmalı.")
        return None
    if freq <= 0:
        _reject(circuit, f"Satır {line_num}: {uid} üç fazlı kaynağının frekansı sıfırdan büyük olmalı.")
        return None
    if len({r, s, t}) < 3:
        _reject(circuit, f"Satır {line_num}: {uid} üç fazlı kaynağının R, S ve T uçları üç farklı düğüme "
                         "bağlı olmalı.")
        return None
    conn = m.group(6).upper()
    if conn == "Y" and n in (r, s, t):
        _reject(circuit, f"Satır {line_num}: {uid} yıldız kaynağının nötr ucu (N) bir faz ucuyla aynı "
                         "düğüme bağlı olamaz.")
        return None
    return ParsedElement(
        id=uid, element_type=ElementType.THREE_PHASE_SOURCE,
        node_positive=r, node_negative=s, value=value,
        params={"t_node": t, "n_node": n, "connection": conn, "value_kind": m.group(7).upper(),
                "frequency": freq, "phase": phase, "sequence": m.group(11).upper(),
                "amplitude": value, "input_value": value,
                "input_basis": "RMS" if m.group(12) else "PEAK"},
    )


def _parse_three_phase_load(
    line: str, line_num: int, circuit: ParsedCircuit
) -> Optional[ParsedElement]:
    """
    Y1 R S T N 3PH_LOAD Y|D Z(a,b) Z(a,b) Z(a,b)

    Y yükte Z_R, Z_S, Z_T; D yükte sırasıyla Z_RS, Z_ST, Z_TR. params["z"] = 3 karmaşık sayı.
    """
    m = _PATTERNS["three_phase_load"].match(line)
    if not m:
        _reject(circuit,
                f"Satır {line_num}: Üç fazlı yük satırı anlaşılamadı → '{line}'. Beklenen biçim: "
                "Y1 <R> <S> <T> <N> 3PH_LOAD Y|D Z(a,b) Z(a,b) Z(a,b).")
        return None
    yid, r, s, t, n = (m.group(i) for i in range(1, 6))
    zs = []
    for k in (7, 8, 9):
        parts = [p for p in re.split(r"[,\s]+", m.group(k).strip()) if p]
        try:
            if len(parts) != 2:
                raise ValueError
            z = complex(parse_spice_value(parts[0]), parse_spice_value(parts[1]))
        except ValueError:
            _reject(circuit, f"Satır {line_num}: {yid} yükünün empedansı sayı olarak okunamadı → "
                             f"'Z({m.group(k)})'. Biçim: Z(gerçek, sanal).")
            return None
        if not (math.isfinite(z.real) and math.isfinite(z.imag)):
            _reject(circuit, f"Satır {line_num}: {yid} yükünün empedansı sonlu bir sayı olmalı.")
            return None
        if abs(z) == 0:
            _reject(circuit, f"Satır {line_num}: {yid} yükünün bir empedansı sıfır (kısa devre); "
                             "sıfırdan farklı bir empedans girin.")
            return None
        if z.real < 0:
            _reject(circuit, f"Satır {line_num}: {yid} yükünün empedansının gerçek (direnç) kısmı "
                             "negatif olamaz; pasif bir yükte R ≥ 0'dır.")
            return None
        zs.append(z)
    if len({r, s, t}) < 3:
        _reject(circuit, f"Satır {line_num}: {yid} üç fazlı yükünün R, S ve T uçları üç farklı düğüme "
                         "bağlı olmalı.")
        return None
    conn = m.group(6).upper()
    if conn == "Y" and n in (r, s, t):
        _reject(circuit, f"Satır {line_num}: {yid} yıldız yükünün nötr ucu (N) bir faz ucuyla aynı "
                         "düğüme bağlı olamaz.")
        return None
    return ParsedElement(
        id=yid, element_type=ElementType.THREE_PHASE_LOAD,
        node_positive=r, node_negative=s, value=0.0,
        params={"t_node": t, "n_node": n, "connection": conn, "z": zs},
    )


def _parse_wattmeter(
    line: str, line_num: int, circuit: ParsedCircuit
) -> Optional[ParsedElement]:
    """W1 I+ I- V+ V- WATTMETER: node_positive/negative = akım bobini (I+ → I−), params v_pos/v_neg."""
    m = _PATTERNS["wattmeter"].match(line)
    if not m:
        _reject(circuit, f"Satır {line_num}: Wattmetre satırı anlaşılamadı → '{line}'. "
                         "Beklenen biçim: W1 <I+> <I-> <V+> <V-> WATTMETER.")
        return None
    wid, ip, im, vp, vm = (m.group(i) for i in range(1, 6))
    if ip == im:
        _reject(circuit, f"Satır {line_num}: {wid} wattmetresinin akım bobini uçları aynı düğüme "
                         f"(Düğüm {ip}) bağlı; akım bobini devreye seri ve iki farklı düğüm arasında olmalı.")
        return None
    return ParsedElement(
        id=wid, element_type=ElementType.WATTMETER,
        node_positive=ip, node_negative=im, value=0.0,
        params={"v_pos": vp, "v_neg": vm},
    )


def _parse_dependent(
    m: re.Match, line_num: int, circuit: ParsedCircuit
) -> Optional[ParsedElement]:
    """
    Bağımlı kaynak satırını ayrıştırır.

    E1 3 0 V(R2) 3     → V(3) − V(0) = 3 · V_R2          (V_R2 = V(R2.n+) − V(R2.n−))
    G1 3 0 V(-R2) 1m   → kaynak akımı = 1m · (−V_R2)      (n+ → n−, kaynak içinden)
    H1 3 0 I(R2) 100   → V(3) − V(0) = 100 · I_R2         (I_R2: R2'nin n+ → n− akımı)
    F1 3 0 I(V1) 2     → kaynak akımı = 2 · I_V1          (n+ → n−, kaynak içinden)

    params: control_id, control_kind ("V"|"I"), control_sign (±1), gain.
    Kontrol elemanının varlığı burada denetlenmez (satır sırası serbest);
    bunu parse_netlist sonunda _validate_dependents yapar.
    """
    elem_id = m.group(1)
    kind = ElementType(elem_id[0].upper())
    letter = m.group(4).upper()
    expected = "I" if kind in DEPENDENT_CURRENT_CONTROLLED else "V"
    if letter != expected:
        what = "akım" if expected == "I" else "gerilim"
        _reject(circuit,
                f"Satır {line_num}: {elem_id} bir {DEPENDENT_NAMES[kind].lower()}dır; "
                f"kontrol büyüklüğü {what} olduğundan {expected}(...) yazılmalı, "
                f"{letter}(...) yazılmış.")
        return None
    try:
        gain = parse_spice_value(m.group(7))
    except ValueError:
        _reject(circuit,
                f"Satır {line_num}: {elem_id} kazancı sayı olarak okunamadı → '{m.group(7)}'.")
        return None
    return ParsedElement(
        id=elem_id,
        element_type=kind,
        node_positive=m.group(2),
        node_negative=m.group(3),
        value=gain,
        params={
            "control_id": m.group(6),
            "control_kind": letter,
            "control_sign": -1 if m.group(5) else 1,
            "gain": gain,
        },
    )


def _validate_dependents(circuit: ParsedCircuit) -> None:
    """
    Bağımlı kaynakların kontrol elemanlarını denetler. Geçersiz olanlar
    (bilinmeyen eleman, kendi kendini kontrol, kontrol edilemeyen eleman)
    devreden çıkarılır ve Türkçe hata üretilir; böylece çözücü eksik bir
    devreyi yanlış sonuçla çözmez.
    """
    while True:
        by_id = {e.id.upper(): e for e in circuit.elements}
        bad = None
        for e in circuit.elements:
            if e.element_type not in DEPENDENT_SOURCES:
                continue
            ref = e.params["control_id"]
            ctrl = by_id.get(ref.upper())
            if ctrl is e or ref.upper() == e.id.upper():
                bad = (e, f"{e.id} kendi kendini kontrol edemez (kontrol elemanı olarak "
                          "başka bir elemanı seçin).")
            elif ctrl is None:
                bad = (e, f"{e.id} bağımlı kaynağının kontrol elemanı '{ref}' devrede "
                          "bulunamadı. Kontrol elemanının numarasını (Id) kontrol edin.")
            elif ctrl.element_type == ElementType.TRANSFORMER:
                bad = (e, f"{e.id} bağımlı kaynağı bir transformatörü ({ctrl.id}) kontrol "
                          "edemez; kontrol elemanı olarak iki uçlu bir eleman seçin.")
            elif ctrl.element_type in DIODE_TYPES:
                bad = (e, f"{e.id} bağımlı kaynağının kontrol elemanı bir diyot ({ctrl.id}) "
                          "olamaz: diyot doğrusal olmayan bir elemandır. Kontrol elemanı olarak "
                          "bir direnç ya da kaynak seçin.")
            else:
                e.params["control_id"] = ctrl.id    # büyük/küçük harfi eleman kimliğine uydur
            if bad:
                break
        if bad is None:
            return
        elem, message = bad
        circuit.elements.remove(elem)
        _reject(circuit, message)


def _split_fields(text: str) -> List[str]:
    """
    Alanları virgülle ya da boşlukla ayırır: "0 10, 50" → ["0", "10", "50"].
    İki virgül arası boşsa boş alan kalır ("1,,2" → ["1", "", "2"]); okuyucu onu hata sayar.
    Düzenli ifade kullanılmaz: uzun boşluk dizilerinde bile süre metnin uzunluğuyla doğru orantılıdır.
    """
    if not text.strip():
        return []
    parts: List[str] = []
    for chunk in text.strip().split(","):
        words = chunk.split()
        parts.extend(words if words else [""])
    return parts


def _read_fields(
    text: str, line_num: int, circuit: ParsedCircuit, eid: str, what: str, names: List[str],
    required: int,
) -> Optional[List[float]]:
    """
    Parantez içindeki alanları (boşluk ya da virgülle ayrılmış) SI önekleriyle okur
    ("2m" → 0.002, "1k" → 1000, "1meg" → 10⁶). Eksik isteğe bağlı alanlar 0 olur.
    Okunamayan, eksik zorunlu ya da sonsuz/tanımsız alanda Türkçe satır hatası verir (None döner).
    """
    parts = _split_fields(text)
    while parts and not parts[-1]:      # sondaki boş alanlar ("SINE(0 10 50,)") yok sayılır
        parts.pop()
    if len(parts) < required:
        _reject(circuit,
                f"Satır {line_num}: {eid} {what} için en az {required} değer gerekir "
                f"({', '.join(names[:required])}).")
        return None
    out: List[float] = []
    for i, name in enumerate(names):
        if i >= len(parts):
            out.append(0.0)
            continue
        try:
            x = parse_spice_value(parts[i])
        except ValueError:
            x = None
        if x is None or not math.isfinite(x):
            _reject(circuit,
                    f"Satır {line_num}: {eid} {what} için {name} sayı olarak okunamadı → "
                    f"'{parts[i]}'. Ondalık için nokta, çarpan için k, m, u, n, p ya da MEG "
                    "kullanabilirsiniz (örnek: 2m, 1k).")
            return None
        out.append(x)
    return out


def _parse_ac_sine(m: re.Match, line_num: int, circuit: ParsedCircuit) -> Optional[ParsedElement]:
    """
    SINE formatını ayrıştırır.

    SINE(V_offset V_amplitude Frequency T_delay Damping Phase)
    Örnek: SINE(0 10 50 0 0 30)
      → offset=0, amplitude=10, frequency=50, phase=30°

    Parametreler boşluk veya virgülle ayrılabilir.
    """
    fields = _read_fields(
        m.group(4), line_num, circuit, m.group(1), "sinüs kaynağı (SINE)",
        ["ofset", "genlik", "frekans", "gecikme", "sönüm", "faz (derece)"], 0)
    if fields is None:
        return None
    offset, amplitude, frequency, delay, damping, phase = fields
    input_basis = "RMS" if m.group(5) else "PEAK"

    return ParsedElement(
        id=m.group(1),
        element_type=(ElementType.CURRENT_AC_SINE if m.group(1)[0].upper() == "I"
                      else ElementType.AC_SOURCE_SINE),
        node_positive=m.group(2),
        node_negative=m.group(3),
        value=amplitude,
        params={
            "offset": offset,
            "amplitude": amplitude,
            "frequency": frequency,
            "phase": phase,
            # Çözücü gecikme ve sönümü hesaba katmaz; sıfır değilse API öğrenciyi uyarır
            "delay": delay,
            "damping": damping,
            "input_value": amplitude,
            "input_basis": input_basis,
        }
    )


def _parse_ac_square(m: re.Match, line_num: int, circuit: ParsedCircuit) -> Optional[ParsedElement]:
    """
    SQUARE(V1 V2 f) formatını ayrıştırır (Faz 4c).
    İlk yarı periyot V1, ikinci yarı periyot V2; SI önekleri desteklenir.
    """
    eid = m.group(1)
    fields = _read_fields(
        m.group(4), line_num, circuit, eid, "kare dalga kaynağı (SQUARE)",
        ["birinci yarı seviyesi (V1)", "ikinci yarı seviyesi (V2)", "frekans (f)"], 3)
    if fields is None:
        return None
    v1, v2, freq = fields
    if freq <= 0:
        _reject(circuit, f"Satır {line_num}: {eid} kare dalga kaynağının frekansı sıfırdan büyük olmalıdır.")
        return None
    amp = max(abs(v1), abs(v2))
    return ParsedElement(
        id=eid,
        element_type=ElementType.AC_SOURCE_SQUARE,
        node_positive=m.group(2),
        node_negative=m.group(3),
        value=amp,
        params={"v1": v1, "v2": v2, "frequency": freq, "amplitude": amp},
    )


def _parse_ac_triangle(m: re.Match, line_num: int, circuit: ParsedCircuit) -> Optional[ParsedElement]:
    """
    TRIANGLE(Vp f) formatını ayrıştırır (Faz 4c).
    Simetrik ±Vp, t = 0'da 0'dan yükselerek başlar; SI önekleri desteklenir.
    """
    eid = m.group(1)
    fields = _read_fields(
        m.group(4), line_num, circuit, eid, "üçgen dalga kaynağı (TRIANGLE)",
        ["tepe değeri (Vp)", "frekans (f)"], 2)
    if fields is None:
        return None
    vp, freq = fields
    if vp <= 0:
        _reject(circuit, f"Satır {line_num}: {eid} üçgen dalga kaynağının tepe değeri (Vp) sıfırdan büyük olmalıdır.")
        return None
    if freq <= 0:
        _reject(circuit, f"Satır {line_num}: {eid} üçgen dalga kaynağının frekansı sıfırdan büyük olmalıdır.")
        return None
    return ParsedElement(
        id=eid,
        element_type=ElementType.AC_SOURCE_TRIANGLE,
        node_positive=m.group(2),
        node_negative=m.group(3),
        value=vp,
        params={"amplitude": vp, "frequency": freq},
    )


def _parse_ac_phasor(m: re.Match, line_num: int, circuit: ParsedCircuit) -> Optional[ParsedElement]:
    """
    AC_PHASOR formatını ayrıştırır.

    AC_PHASOR(Magnitude, Phase_degrees) [RMS]
    Örnek: AC_PHASOR(10, 30) → 10∠30° V
    """
    fields = _read_fields(m.group(4), line_num, circuit, m.group(1), "fazör kaynağı (AC_PHASOR)",
                          ["büyüklük", "faz (derece)"], 1)
    if fields is None:
        return None
    magnitude, phase = fields
    input_basis = "RMS" if m.group(5) else "PEAK"

    return ParsedElement(
        id=m.group(1),
        element_type=(ElementType.CURRENT_AC_PHASOR if m.group(1)[0].upper() == "I"
                      else ElementType.AC_SOURCE_PHASOR),
        node_positive=m.group(2),
        node_negative=m.group(3),
        value=magnitude,
        params={
            "amplitude": magnitude,
            "phase": phase,
            "input_value": magnitude,
            "input_basis": input_basis,
            # Kartezyen forma çevir (solver için)
            "phasor_complex": complex(
                magnitude * math.cos(math.radians(phase)),
                magnitude * math.sin(math.radians(phase))
            )
        }
    )


def _parse_impedance_complex(m: re.Match, line_num: int, circuit: ParsedCircuit) -> Optional[ParsedElement]:
    """
    COMPLEX formatını ayrıştırır.

    COMPLEX(real, imaginary)
    Örnek: COMPLEX(50, 30) → Z = 50 + j30 Ω
    """
    fields = _read_fields(m.group(4), line_num, circuit, m.group(1), "empedansı (COMPLEX)",
                          ["gerçek kısım", "sanal kısım"], 1)
    if fields is None:
        return None
    real, imag = fields
    z = complex(real, imag)

    return ParsedElement(
        id=m.group(1),
        element_type=ElementType.IMPEDANCE,
        node_positive=m.group(2),
        node_negative=m.group(3),
        value=abs(z),
        params={
            "impedance": z,
            "resistance": real,
            "reactance": imag,
            "magnitude": abs(z),
            "phase_degrees": math.degrees(cmath.phase(z))
        }
    )


def _parse_impedance_polar(m: re.Match, line_num: int, circuit: ParsedCircuit) -> Optional[ParsedElement]:
    """
    POLAR formatını ayrıştırır.

    POLAR(magnitude, angle_degrees)
    Örnek: POLAR(58.31, 30.96) → Z = 58.31∠30.96° Ω

    Euler formülüyle kartezyen forma dönüşüm:
        a = r·cos(θ)
        b = r·sin(θ)
    """
    fields = _read_fields(m.group(4), line_num, circuit, m.group(1), "empedansı (POLAR)",
                          ["büyüklük", "açı (derece)"], 1)
    if fields is None:
        return None
    magnitude, angle_deg = fields
    angle_rad = math.radians(angle_deg)
    z = complex(
        magnitude * math.cos(angle_rad),
        magnitude * math.sin(angle_rad)
    )

    return ParsedElement(
        id=m.group(1),
        element_type=ElementType.IMPEDANCE,
        node_positive=m.group(2),
        node_negative=m.group(3),
        value=magnitude,
        params={
            "impedance": z,
            "resistance": z.real,
            "reactance": z.imag,
            "magnitude": magnitude,
            "phase_degrees": angle_deg
        }
    )


# ═══════════════════════════════════════════════════════
#  ANAHTARLAR — t < 0 ve t > 0 devreleri (Faz 2)
# ═══════════════════════════════════════════════════════

# Anahtarlı devre başka bir yöntemle çözülürken anlatımın başına eklenen not
SWITCH_NOTE = ("Anahtarlar t > 0 konumunda alındı; anahtarın etkisini görmek için "
               "Geçici Durum yöntemini seçin.")


def has_switches(circuit: ParsedCircuit) -> bool:
    """Devrede en az bir anahtar var mı?"""
    return any(e.element_type == ElementType.SWITCH for e in circuit.elements)


def switch_closed_pair(switch: ParsedElement, when: str) -> Optional[Tuple[str, str]]:
    """
    Anahtarın o anda kısa devre ettiği düğüm çifti; açıksa None.

    when: "before" (t < 0) ya da "after" (t ≥ 0).
        NO:   before açık,  after kapalı (a–b)
        NC:   before kapalı (a–b), after açık
        SPDT: before c–a,   after c–b (her zaman biri kapalıdır)
    """
    if when not in ("before", "after"):
        raise ValueError("when 'before' ya da 'after' olmalı.")
    kind = switch.params.get("kind")
    if kind == "SPDT":
        target = switch.params["pos1"] if when == "before" else switch.params["pos2"]
        return switch.params["common"], target
    closed = (kind == "NC") if when == "before" else (kind == "NO")
    return (switch.node_positive, switch.node_negative) if closed else None


def circuit_at_time(circuit: ParsedCircuit, when: str) -> ParsedCircuit:
    """
    Anahtarlar o zamanki konumuna getirilmiş devre kopyası.

    when="before" → t < 0 konumu, when="after" → t > 0 konumu.
    Kapalı anahtar ideal kısa devredir: iki ucu TEK düğümde birleşir (GND "0" varsa
    o kalır, yoksa küçük numara). Açık anahtar devreden çıkarılır. Anahtarsız
    devre için aynı nesne döner. Çıktıda hiç anahtar kalmaz; çözücü ve anlatım
    bu kopyayı sıradan bir devre gibi kullanır.
    """
    if not has_switches(circuit):
        return circuit

    parent: Dict[str, str] = {}

    def find(n: str) -> str:
        parent.setdefault(n, n)
        while parent[n] != n:
            parent[n] = parent[parent[n]]
            n = parent[n]
        return n

    for sw in circuit.elements:
        if sw.element_type != ElementType.SWITCH:
            continue
        pair = switch_closed_pair(sw, when)
        if pair is None:
            continue
        ra, rb = find(pair[0]), find(pair[1])
        if ra != rb:
            keep, drop = sorted((ra, rb), key=lambda x: (x != "0", len(x), x))
            parent[drop] = keep

    def rename(n: str) -> str:
        return find(n) if n in parent else n

    new = ParsedCircuit(
        probes=[], has_ground=circuit.has_ground, raw_netlist=circuit.raw_netlist,
        warnings=list(circuit.warnings), errors=list(circuit.errors),
        value_basis=circuit.value_basis,
    )
    for e in circuit.elements:
        if e.element_type == ElementType.SWITCH:
            continue
        params = dict(e.params)
        if e.element_type == ElementType.TRANSFORMER:
            params["s_pos"] = rename(params["s_pos"])
            params["s_neg"] = rename(params["s_neg"])
        for key in ("t_node", "n_node", "v_pos", "v_neg"):      # üç faz elemanları
            if key in params:
                params[key] = rename(params[key])
        new.elements.append(dataclasses.replace(
            e, node_positive=rename(e.node_positive), node_negative=rename(e.node_negative),
            params=params))
    for p in circuit.probes:
        new.probes.append(ParsedProbe(
            id=p.id, probe_type=p.probe_type,
            target=rename(p.target) if p.probe_type == "V" else p.target))
    for n, xy in circuit.node_positions.items():
        new.node_positions.setdefault(rename(n), xy)
    new.node_count = len({n for e in new.elements for n in element_nodes(e)})
    return new


# ═══════════════════════════════════════════════════════
#  ÇOK UÇLU ELEMANLAR VE TRANSFORMATÖR
# ═══════════════════════════════════════════════════════

def element_nodes(elem: ParsedElement) -> Tuple[str, ...]:
    """Elemanın bağlı olduğu TÜM düğümler (anahtar: 3, transformatör: 4, diğerleri: 2)."""
    nodes = [elem.node_positive, elem.node_negative]
    if elem.element_type == ElementType.SWITCH and elem.params.get("pos2"):
        nodes.append(elem.params["pos2"])
    elif elem.element_type == ElementType.TRANSFORMER:
        nodes += [elem.params["s_pos"], elem.params["s_neg"]]
    elif elem.element_type in (ElementType.THREE_PHASE_SOURCE, ElementType.THREE_PHASE_LOAD):
        nodes += [elem.params["t_node"], elem.params["n_node"]]
    elif elem.element_type == ElementType.WATTMETER:
        nodes += [elem.params["v_pos"], elem.params["v_neg"]]
    return tuple(nodes)


def transformers(circuit: ParsedCircuit) -> List[ParsedElement]:
    return [e for e in circuit.elements if e.element_type == ElementType.TRANSFORMER]


def has_transformers(circuit: ParsedCircuit) -> bool:
    """Devrede en az bir transformatör var mı?"""
    return any(e.element_type == ElementType.TRANSFORMER for e in circuit.elements)


def without_transformers(circuit: ParsedCircuit) -> ParsedCircuit:
    """Transformatörler çıkarılmış devre kopyası (sargılar açık devre sayılır)."""
    new = dataclasses.replace(
        circuit, elements=[e for e in circuit.elements
                           if e.element_type != ElementType.TRANSFORMER],
        probes=list(circuit.probes), warnings=list(circuit.warnings),
        errors=list(circuit.errors), node_positions=dict(circuit.node_positions))
    new.node_count = len({n for e in new.elements for n in element_nodes(e)})
    return new


def transformer_floating_ties(circuit: ParsedCircuit) -> List[str]:
    """
    Transformatörü "kırık" sayınca GND'ye (düğüm 0) yolu olmayan düğüm kümeleri için, çözüm
    netlistinde 0 ile birleştirilecek düğümler (lcapy ayrık grafı çözemez).

    Her yüzen küme için transformatörün o kümedeki uçlarından alt uç seçilir
    (önce s−, sonra p−, sonra s+, p+). Birleştirme sonuçları etkilemez: yüzen kümenin
    gerilimleri kendi alt ucuna göre verilmiş olur.
    """
    parent: Dict[str, str] = {}

    def find(n: str) -> str:
        parent.setdefault(n, n)
        while parent[n] != n:
            parent[n] = parent[parent[n]]
            n = parent[n]
        return n

    def union(a: str, b: str) -> None:
        parent[find(a)] = find(b)

    find("0")
    for e in circuit.elements:
        if e.element_type == ElementType.TRANSFORMER:
            # Her sargı (primer, sekonder) kendi iki ucunu bağlar; iki taraf birbirine bağlanmaz
            union(e.node_positive, e.node_negative)
            union(e.params["s_pos"], e.params["s_neg"])
            continue
        ns = element_nodes(e)
        for n in ns[1:]:
            union(ns[0], n)

    ties: List[str] = []
    for t in transformers(circuit):
        for node in (t.params["s_neg"], t.node_negative, t.params["s_pos"], t.node_positive):
            if find(node) != find("0"):
                ties.append(node)
                union(node, "0")
    return ties


def lcapy_transformer_map(circuit: ParsedCircuit) -> Dict[str, Dict[str, str]]:
    """
    Transformatör başına lcapy'deki yardımcı adlar. Her uca 0 V'luk bir ölçüm kaynağı
    konur: I(ölçüm) = o uçtan transformatöre GİREN akım (I₁ ve kuplajlı I₂).

        tf          : ideal transformatör satırı adı (TF…)
        l1, l2, k   : kuplajlı bobin ve kuplaj satırı adları
        vp, vs      : primer / sekonder ölçüm kaynağı adları
        hp, hs      : gizli düğümler (transformatörün gerçek p+ ve s+ uçları)
    """
    used_ids = {e.id.upper() for e in circuit.elements}
    used_nodes = {n for e in circuit.elements for n in element_nodes(e)}

    def uniq_id(name: str) -> str:
        while name.upper() in used_ids:
            name += "_"
        used_ids.add(name.upper())
        return name

    def uniq_node(name: str) -> str:
        while name in used_nodes:
            name += "_"
        used_nodes.add(name)
        return name

    out: Dict[str, Dict[str, str]] = {}
    for t in transformers(circuit):
        out[t.id] = {
            "tf": uniq_id(f"TF_{t.id}"),
            "l1": uniq_id(f"L_{t.id}_1"), "l2": uniq_id(f"L_{t.id}_2"), "k": uniq_id(f"K_{t.id}"),
            "vp": uniq_id(f"Vsense_{t.id}_p"), "vs": uniq_id(f"Vsense_{t.id}_s"),
            "hp": uniq_node(f"_tp_{t.id}"), "hs": uniq_node(f"_ts_{t.id}"),
        }
    return out


def _transformer_lcapy_lines(elem: ParsedElement, names: Dict[str, str]) -> List[str]:
    """
    Transformatörün lcapy satırları (ölçüm kaynakları dahil; bkz. lcapy_transformer_map).

    İdeal:   TF s+ s- p+ p- a        V(s+)−V(s−) = a·(V(p+)−V(p−))   (lcapy'de denendi)
    Kuplajlı: iki bobin + K satırı; bobinler (p+ → p−) ve (s+ → s−) yazılır, böylece
             nokta uçları p+ ve s+ olur ve M, her iki akım nokta ucundan girerken pozitiftir.
    """
    p = elem.params
    hp, hs = names["hp"], names["hs"]
    lines = [
        f"{names['vp']} {elem.node_positive} {hp} {{0}}",
        f"{names['vs']} {p['s_pos']} {hs} {{0}}",
    ]
    if p["kind"] == "IDEAL":
        lines.append(f"{names['tf']} {hs} {p['s_neg']} {hp} {elem.node_negative} {{{p['a']}}}")
    else:
        lines += [
            f"{names['l1']} {hp} {elem.node_negative} {{{p['l1']}}}",
            f"{names['l2']} {hs} {p['s_neg']} {{{p['l2']}}}",
            f"{names['k']} {names['l1']} {names['l2']} {{{p['k']}}}",
        ]
    return lines


# ═══════════════════════════════════════════════════════
#  LCAPY DÖNÜŞTÜRÜCÜ
# ═══════════════════════════════════════════════════════

def to_lcapy_netlist(circuit: ParsedCircuit, frequency: float = None) -> str:
    """
    ParsedCircuit yapısını lcapy'nin okuyabileceği Netlist formatına çevirir.

    lcapy formatı SPICE'a benzer ama bazı farklar vardır:
        - DC kaynak: 'V1 1 0 12'  (DC anahtar kelimesi yok)
        - AC kaynak: 'V1 1 0 ac {10*exp(j*pi/6)}'
        - Empedans:  'Z1 1 2 {50+30j}'  (lcapy Z elemanını destekler)

    Bağımlı kaynaklar (ölçüldü, lcapy davranışı):
        E1 n+ n- c+ c- {k}       V(n+)−V(n−) = k·(V(c+)−V(c−))
        G1 n- n+ c+ c- {k}       akım İLK düğümden çıkar → uçlar ters yazılır
        H1 n+ n- Vsrc {k}        V(n+)−V(n−) = k·I(Vsrc)
        F1 n+ n- Vsrc {k}        akım İKİNCİ düğümden çıkar (SPICE düzeni)
      lcapy H/F için kontrol olarak bir GERİLİM KAYNAĞI adı ister. Kontrol
      bağımsız gerilim kaynağı değilse (R, C, L, Z, I, E, F, G, H) elemanın
      n− ucuyla arasına 0 V'luk gizli bir ölçüm kaynağı konur (bkz.
      lcapy_sense_map). G ve F elemanlarının akımını lcapy doğrudan vermediği
      için onlara da konur. Gizli düğüm/kaynak adları sonuçlara ÇIKMAZ.

    Args:
        circuit: Ayrıştırılmış devre yapısı
        frequency: AC analiz frekansı (Hz) — opsiyonel

    Returns:
        str: lcapy-uyumlu Netlist metni
    """
    if has_switches(circuit):
        # lcapy anahtar bilmez: anahtarlar t > 0 konumunda (kapalı = tel) alınır
        circuit = circuit_at_time(circuit, "after")
    lines = []
    sense = lcapy_sense_map(circuit)
    by_id = {e.id: e for e in circuit.elements}
    tmap = lcapy_transformer_map(circuit)

    for orig in circuit.elements:
        elem = orig
        if elem.element_type == ElementType.TRANSFORMER:
            lines.extend(_transformer_lcapy_lines(elem, tmap[elem.id]))
            continue
        if orig.id in sense:
            # n− ucu gizli düğüme taşınır; 0 V'luk ölçüm kaynağı gizli düğümle
            # gerçek n− arasına girer: I(ölçüm) = eleman içinden n+ → n− akım
            elem = dataclasses.replace(orig, node_negative=sense[orig.id][1])

        if elem.element_type in DEPENDENT_SOURCES:
            lines.append(_dependent_lcapy_line(elem, by_id, sense))

        elif elem.element_type == ElementType.RESISTOR:
            lines.append(
                f"{elem.id} {elem.node_positive} {elem.node_negative} {elem.value}"
            )

        elif elem.element_type == ElementType.CAPACITOR:
            lines.append(
                f"{elem.id} {elem.node_positive} {elem.node_negative} {elem.value}"
            )

        elif elem.element_type == ElementType.INDUCTOR:
            lines.append(
                f"{elem.id} {elem.node_positive} {elem.node_negative} {elem.value}"
            )

        elif elem.element_type == ElementType.DC_SOURCE:
            # lcapy DC formatı: sadece değer (DC anahtar kelimesi yok).
            # İletimdeki diyotun eşdeğer kaynağı (kimliği "D1"): lcapy eleman türünü adın ilk
            # harfinden seçer (D = diyot), bu yüzden gizli V… adıyla yazılır (bkz. lcapy_name).
            lines.append(
                f"{lcapy_name(elem)} {elem.node_positive} {elem.node_negative} "
                f"{{{elem.value}}}"
            )

        elif elem.element_type in DIODE_TYPES or elem.element_type in WAVEFORM_ONLY_SOURCES:
            # Diyot ve kare/üçgen kaynak lcapy netlistine doğrudan yazılamaz (/parse-only için atlanır).
            continue

        elif elem.element_type == ElementType.AC_SOURCE_SINE:
            # lcapy AC formatı: ac {Magnitude * exp(j*phase_rad)}.
            # Orta uçlu trafo yarıları lcapy'de gizli V… adıyla yazılır (T öneki kabul edilmez).
            lname = lcapy_name(elem)
            amp = elem.params.get("amplitude", elem.value)
            phase_deg = elem.params.get("phase", 0)
            phase_rad = math.radians(phase_deg)

            if "exact_rect" in elem.params:
                # Üç fazlı kaynak açılımı: fazör dikdörtgensel, açı yuvarlaması olmadan
                z = complex(elem.params["exact_rect"])
                lines.append(
                    f"{lname} {elem.node_positive} {elem.node_negative} "
                    f"ac {{{abs(z)!r}*exp(j*{cmath.phase(z)!r})}}"
                )
            elif abs(phase_deg) < 0.001:
                lines.append(
                    f"{lname} {elem.node_positive} {elem.node_negative} "
                    f"ac {{{amp}}}"
                )
            else:
                lines.append(
                    f"{lname} {elem.node_positive} {elem.node_negative} "
                    f"ac {{{amp}*exp(j*{phase_rad:.6f})}}"
                )

        elif elem.element_type == ElementType.AC_SOURCE_PHASOR:
            amp = elem.params.get("amplitude", elem.value)
            phase_deg = elem.params.get("phase", 0)
            phase_rad = math.radians(phase_deg)

            if abs(phase_deg) < 0.001:
                lines.append(
                    f"{elem.id} {elem.node_positive} {elem.node_negative} "
                    f"ac {{{amp}}}"
                )
            else:
                lines.append(
                    f"{elem.id} {elem.node_positive} {elem.node_negative} "
                    f"ac {{{amp}*exp(j*{phase_rad:.6f})}}"
                )

        elif elem.element_type == ElementType.IMPEDANCE:
            # lcapy empedans: Z1 1 2 {50+30j}
            z = elem.params.get("impedance", complex(elem.value, 0))
            if abs(z.imag) < 1e-10:
                lines.append(
                    f"{elem.id} {elem.node_positive} {elem.node_negative} "
                    f"{{{z.real}}}"
                )
            else:
                sign = "+" if z.imag >= 0 else ""
                lines.append(
                    f"{elem.id} {elem.node_positive} {elem.node_negative} "
                    f"{{{z.real}{sign}{z.imag}j}}"
                )

        elif elem.element_type in CURRENT_SOURCES:
            # ★ YÖN KURALI: SPICE'ta "I1 n+ n- I" akımı n- ucundan dış devreye
            #   verir. lcapy'de ise "I1 a b I" akımı a (İLK) ucundan verir.
            #   Bu yüzden lcapy'ye uçlar ters sırada yazılır. (Doğrulandı:
            #   lcapy "I1 1 0 1m" + 1kΩ → V(1) = +1 V; SPICE'ta −1 V olur.)
            first, second = elem.node_negative, elem.node_positive
            if elem.element_type == ElementType.CURRENT_DC:
                lines.append(f"{elem.id} {first} {second} {{{elem.value}}}")
            else:
                amp = elem.params.get("amplitude", elem.value)
                phase_deg = elem.params.get("phase", 0)
                if abs(phase_deg) < 0.001:
                    lines.append(f"{elem.id} {first} {second} ac {{{amp}}}")
                else:
                    lines.append(
                        f"{elem.id} {first} {second} "
                        f"ac {{{amp}*exp(j*{math.radians(phase_deg):.6f})}}"
                    )

        if orig.id in sense:
            sense_name, hidden = sense[orig.id]
            lines.append(f"{sense_name} {hidden} {orig.node_negative} {{0}}")

    # Sekonder (ya da primer) toprağa bağlı değilse lcapy "devre grafı ayrık" der:
    # yüzen kümenin alt ucu YALNIZCA bu çözüm netlistinde 0 ile birleştirilir
    used_ids = {e.id.upper() for e in circuit.elements}
    for idx, node in enumerate(transformer_floating_ties(circuit), 1):
        name = f"W_tie{idx}"
        while name.upper() in used_ids:
            name += "_"
        used_ids.add(name.upper())
        lines.append(f"{name} {node} 0")

    return "\n".join(lines)


def lcapy_name(elem: ParsedElement) -> str:
    """Elemanın lcapy netlistindeki adı: diyot eşdeğer / orta uçlu kaynakta gizli V… adı, diğerlerinde kimliği."""
    return elem.params.get("lcapy_name") or elem.id


def is_center_tap_lower(elem: ParsedElement) -> bool:
    """Orta uçlu trafonun gizli alt yarı kaynağı mı (öğrenci metinlerinde görünmez)?"""
    return bool(elem.params.get("center_tap_of") and elem.params.get("half") == "LOWER")


def center_tap_scrub_map(circuit: ParsedCircuit) -> Dict[str, str]:
    """
    Orta uçlu trafo açılımının gizli kimliklerini ve lcapy adlarını öğrenci adlarına eşler:
      T1__B / Vct_T1_l → "T1 (alt yarı)",  Vct_T1_u → "T1".
    """
    names: Dict[str, str] = {}
    for e in circuit.elements:
        owner = e.params.get("center_tap_of")
        if not owner:
            continue
        lname = e.params.get("lcapy_name")
        if e.params.get("half") == "LOWER":
            shown = f"{owner} (alt yarı)"
            names[e.id] = shown
            if lname:
                names[lname] = shown
        elif lname:
            names[lname] = owner
    return names


def lcapy_sense_map(circuit: ParsedCircuit) -> Dict[str, Tuple[str, str]]:
    """
    0 V'luk gizli ölçüm kaynağı gereken elemanlar: {eleman: (kaynak adı, gizli düğüm)}.

    Gereken elemanlar:
      • akım kontrollü bir kaynağın (H, F) kontrol elemanı — bağımsız gerilim
        kaynağı DEĞİLSE (lcapy kontrol olarak gerilim kaynağı adı ister;
        bağımsız gerilim kaynağının akımı zaten uygulamanın raporladığı
        element_currents ile aynı işaretlidir, doğrudan kullanılır),
      • akım çıkışlı her bağımlı kaynak (G, F): lcapy bunların akımını
        vermez; gizli kaynağın akımı = eleman içinden n+ → n− akım.

    Adlar elemanlarla/düğümlerle çakışmayacak şekilde seçilir.
    """
    by_id = {e.id: e for e in circuit.elements}
    wanted: List[str] = []
    for e in circuit.elements:
        if e.element_type in DEPENDENT_CURRENT_OUTPUT and e.id not in wanted:
            wanted.append(e.id)
        if e.element_type in DEPENDENT_CURRENT_CONTROLLED:
            ctrl = by_id.get(e.params.get("control_id"))
            if (ctrl is not None and ctrl.element_type not in VOLTAGE_SOURCES
                    and ctrl.id not in wanted):
                wanted.append(ctrl.id)

    used_ids = {e.id.upper() for e in circuit.elements}
    used_nodes = {n for e in circuit.elements for n in element_nodes(e)}
    result: Dict[str, Tuple[str, str]] = {}
    for eid in wanted:
        name, node = f"Vsense_{eid}", f"_s_{eid}"
        while name.upper() in used_ids:
            name += "_"
        while node in used_nodes:
            node += "_"
        used_ids.add(name.upper())
        used_nodes.add(node)
        result[eid] = (name, node)
    return result


def _dependent_lcapy_line(
    elem: ParsedElement,
    by_id: Dict[str, ParsedElement],
    sense: Dict[str, Tuple[str, str]],
) -> str:
    """
    Bağımlı kaynağın lcapy satırı. elem.node_negative, ölçüm kaynağı varsa
    zaten gizli düğümle değiştirilmiş olarak gelir (bkz. to_lcapy_netlist).

    Kontrol işareti kazanca katılır: E1 … V(-R2) 3 → kazanç −3.
    """
    p = elem.params
    gain = p["gain"] * p["control_sign"]
    ctrl = by_id[p["control_id"]]
    t = elem.element_type

    if t in (ElementType.VCVS, ElementType.VCCS):
        # Kontrol gerilimi = V(ctrl.n+) − V(ctrl.n−) (gerçek düğümler; gizli
        # düğüm ölçüm kaynağından dolayı n− ile aynı gerilimdedir)
        c_pos, c_neg = ctrl.node_positive, ctrl.node_negative
        if t == ElementType.VCVS:
            return (f"{elem.id} {elem.node_positive} {elem.node_negative} "
                    f"{c_pos} {c_neg} {{{gain}}}")
        # G: lcapy akımı İLK düğümden çıkarır → sözleşmedeki (n− ucundan çıkar)
        # davranış için uçlar ters yazılır
        return (f"{elem.id} {elem.node_negative} {elem.node_positive} "
                f"{c_pos} {c_neg} {{{gain}}}")

    # H / F: kontrol akımı bir gerilim kaynağından okunur
    ctrl_name = sense[ctrl.id][0] if ctrl.id in sense else lcapy_name(ctrl)
    return (f"{elem.id} {elem.node_positive} {elem.node_negative} "
            f"{ctrl_name} {{{gain}}}")
