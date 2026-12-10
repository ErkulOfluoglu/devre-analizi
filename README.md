<p align="center">
  <img src="assets/logo-256.png" width="112" alt="Devre Analizi logosu">
</p>

<h1 align="center">Devre Analizi</h1>

<p align="center">
  Elektronik öğrencileri için <b>ücretsiz</b>, <b>açık kaynak</b> ve <b>internetsiz çalışan</b> devre analizi programı.<br>
  Devreyi çizin; program kesin olarak çözer ve her adımı <b>ders kitabındaki sırayla, Türkçe</b> anlatır.
</p>

<p align="center">
  <a href="../../releases/latest"><img src="https://img.shields.io/github/v/release/ErkulOfluoglu/devre-analizi?label=s%C3%BCr%C3%BCm&color=0b6bcb" alt="Son sürüm"></a>
  <a href="../../releases"><img src="https://img.shields.io/github/downloads/ErkulOfluoglu/devre-analizi/total?label=indirme&color=2ea44f" alt="İndirme sayısı"></a>
  <img src="https://img.shields.io/badge/Windows-10%20%7C%2011-555" alt="Windows 10 ve 11">
  <a href="LICENSE"><img src="https://img.shields.io/badge/lisans-MIT-555" alt="MIT lisansı"></a>
</p>

<p align="center">
  <a href="../../releases/latest"><b>⬇ Son sürümü indir</b></a> ·
  <a href="../../wiki">📖 Kullanım rehberi (Wiki)</a> ·
  <a href="../../wiki/S%C4%B1k%C3%A7a-Sorulan-Sorular">❓ Sıkça sorulanlar</a> ·
  <a href="../../issues">💬 Hata bildir / öneri</a>
</p>

https://github.com/user-attachments/assets/6a0aa370-13cc-41c2-84c5-b9b9a4e97656

<p align="center">
  <img src="docs/ekran/06-gecici-durum.png" width="900" alt="Anahtarlı RC devresi: geçici durum anlatımı ve zaman grafiği">
</p>

<table>
  <tr>
    <td width="25%" align="center"><b>Ücretsiz ve açık kaynak</b><br><sub>Reklam yok, hesap yok, ücret yok. Kaynak kodun tamamı burada.</sub></td>
    <td width="25%" align="center"><b>İnternetsiz çalışır</b><br><sub>Kurduktan sonra internete hiç ihtiyaç duymaz; okul laboratuvarında da çalışır.</sub></td>
    <td width="25%" align="center"><b>Adım adım Türkçe</b><br><sub>Denklemleri kurar, sayıları yerine koyar, sonucu kendi içinde sağlar.</sub></td>
    <td width="25%" align="center"><b>Kesin sonuç</b><br><sub>Sembolik matematik motoruyla çözer; yaklaşık değil, kesin değerler.</sub></td>
  </tr>
</table>

## Hangi yöntemlerle çözer?

| Yöntem | Ne bulursunuz? | Rehber |
|---|---|---|
| **Düğüm gerilimleri** | Bütün düğüm gerilimleri ve eleman akımları (bağımlı kaynaklar ve Cramer kuralıyla) | [Wiki](../../wiki/Düğüm-Gerilimleri) |
| **Çevre akımları** | Göz (çevre) akımları ve eleman akımları | [Wiki](../../wiki/Çevre-Akımları) |
| **Thevenin / Norton** | İki uç arasındaki eşdeğer devre ve maksimum güç aktarımı | [Wiki](../../wiki/Thevenin-ve-Norton) |
| **Süperpozisyon** | Her kaynağın ayrı katkısı ve toplamı (farklı frekanslı AC kaynaklar dahil) | [Wiki](../../wiki/Süperpozisyon) |
| **Millman** | Paralel kollu devrelerde iki düğüm arası gerilim, tek formülle | [Wiki](../../wiki/Millman) |
| **Karşıtlık** | Tek kaynaklı devrede kaynak ile ölçülen kol yer değiştirince akımın (ya da gerilimin) değişmediğini iki çözümle gösterir; aktarım direnci/empedansı | [Wiki](../../wiki/Karşıtlık) |
| **Kaynak dönüşümü** | Gerilim ⇄ akım kaynağı dönüşümleriyle sadeleştirme, gerekirse Δ–Y | [Wiki](../../wiki/Kaynak-Dönüşümü) |
| **Geçici durum (anahtar)** | Kondansatör/bobin şarj–deşarjı: τ, x(t) formülü, τ tablosu, enerji ve zaman grafiği | [Wiki](../../wiki/Geçici-Durum) |
| **Güç ve güç katsayısı** | P, Q, S, cos φ, güç üçgeni ve kompanzasyon kondansatörü | [Wiki](../../wiki/Güç-ve-Güç-Katsayısı) |
| **Rezonans** | f₀, Q, bant genişliği, kesim frekansları ve frekans eğrisi (seri, paralel, seri R + paralel LC) | [Wiki](../../wiki/Rezonans) |
| **Transformatör** | İdeal trafo ve kuplajlı bobinler: yansıyan empedans, sekonder değerleri, güç | [Wiki](../../wiki/Transformatör) |
| **Üç faz** | Yıldız/üçgen, dengeli/dengesiz yük, nötr akımı, P, Q, S, Aron ve kompanzasyon | [Wiki](../../wiki/Üç-Faz) |

**Elektronik 1 (yarıiletkenler):**

| Konu | Ne bulursunuz? |
|---|---|
| **Diyotlu DC devreler** | İdeal, Si (0,7 V) ve Ge (0,3 V) diyot; her diyotun iletimde mi yalıtımda mı olduğu gerekçesiyle, elektriksel eşdeğer devre ve çıkış gerilimi |
| **Zener diyot** | Üç durum (iletim, yalıtım, kırılma), regülatör devresi, I_ZM aşım uyarısı |
| **Zener aralığı** | Regülasyonun sürdüğü yük direnci ya da giriş gerilimi aralığı, grafikle; ters soru: verilen aralık için R_Y ya da V_İ |
| **Diyot çeşitleri** | LED (renge göre eşik gerilimi, akım sınırı, uygun ön direnç aralığı), IR LED, Schottky, eşiği sizin girdiğiniz diyot, foto diyot (ışık var/yok) ve varikap |
| **Tünel diyot** | Yük doğrusu grafiği, bütün çalışma noktaları ve hangisinin kararlı olduğu |
| **Dalga şekli** | Yarım dalga, köprü ve orta uçlu doğrultucu, kırpıcı ve kenetleyici; sinüs, kare ve üçgen giriş için giriş/çıkış grafiği, iletim aralıkları, ortalama (DC) değer ve giriş sinyalinin büyüklükleri (V_m, V_PP, V_etkin, f, T, ω) |
| **Kondansatörlü filtre** | Doğrultucu çıkışındaki kondansatörün dolması ve boşalması, dalgalılık (V_r), ortalama değer ve ripıl faktörü; ders notu formülüyle karşılaştırma |

DC ve AC (fazör) devrelerin hepsinde çalışır; AC değerleri [etkin ya da tepe](../../wiki/Etkin-ve-Tepe-Değer) olarak girip gösterebilirsiniz. Köprü gibi seri/paralele indirgenemeyen devrelerde **Δ–Y (üçgen–yıldız) dönüşümü** kendiliğinden devreye girer.

## Öne çıkanlar

<table>
  <tr>
    <td colspan="2"><img src="docs/ekran/12-akim-isigi.png" alt="Akım ışığı: seçilen direncin kolu parlıyor, yanında değerlerini gösteren cam kart"><br><sub><b>Akım ışığı</b> — çözümden sonra tellerde akımın gerçek yönünde ışık akar; bir elemana tıklayınca kolu parlar ve yanında akımını, gerilimini, gücünü ve düğümdeki akım dengesini gösteren bir kart açılır. AC devrelerde ışık yavaşlatılmış olarak gidip gelir, fazı görünür.</sub></td>
  </tr>
  <tr>
    <td width="50%"><img src="docs/ekran/02-alistirma.png" alt="Alıştırma modu: cevaplar kontrol ediliyor"><br><sub><b>Alıştırma modu</b> — önce siz çözün. Yanlışsa <i>neden</i> yanlış olduğunu söyler: işaret hatası, birim öneki, tepe/etkin değer karışıklığı…</sub></td>
    <td width="50%"><img src="docs/ekran/07-delta-y.png" alt="Wheatstone köprüsü: Thevenin eşdeğeri ve Δ–Y dönüşümü"><br><sub><b>Δ–Y dönüşümü</b> — Wheatstone köprüsünün Thevenin eşdeğeri, adım adım.</sub></td>
  </tr>
  <tr>
    <td width="50%"><img src="docs/ekran/10-guc.png" alt="Güç üçgeni ve kompanzasyon"><br><sub><b>Güç üçgeni ve kompanzasyon</b> — hedef cos φ için gereken kondansatör, devre yeniden çözülerek doğrulanır.</sub></td>
    <td width="50%"><img src="docs/ekran/11-rezonans.png" alt="Koyu temada rezonans eğrisi"><br><sub><b>Rezonans ve koyu tema</b> — f₀, Q, bant genişliği ve frekans eğrisi.</sub></td>
  </tr>
  <tr>
    <td width="50%"><img src="docs/ekran/04-yapay-zeka.png" alt="İsteğe bağlı yapay zekâ kurulumu"><br><sub><b>İsteğe bağlı yapay zekâ</b> — "Bu akım neden negatif?" diye sorun; sizin bilgisayarınızda çalışır.</sub></td>
    <td width="50%"><img src="docs/ekran/05-alistirma-yapragi.png" alt="Yazdırılabilir alıştırma yaprağı"><br><sub><b>Alıştırma yaprağı</b> — soruları cevapsız yazdırın ya da PDF olarak kaydedin.</sub></td>
  </tr>
</table>

**Ayrıca:** listeden seçip tıklayarak kolay çizim · bağımlı kaynaklar (GKGK, GKAK, AKGK, AKAK) · anahtarlar (t = 0) · ölçüm probu ve wattmetre · hazır örnek devreler · 4 haneli **soru kodları** (öğretmen kodu paylaşır, bütün sınıf aynı soruyu açar) · kaydet/aç (`.devre`; program açıksa dosya açık pencerede açılır) · geri al/yinele · yazdır/PDF (zaman grafiği, rezonans eğrisi ve güç üçgeni de baskıya girer) · ondalık virgül (`4,7k` de `4.7k` de yazılabilir) · fare tekerleğiyle yakınlaştırma · adım adım açılan çözüm zinciri · çözülemeyen devrede sorunlu elemanları adıyla ve "Ne yapabilirsiniz" önerileriyle söyleme (kısa devre kaynak, paralel kaynaklar, GND'ye yolu olmayan bölüm) · pencerenin boyutunu ve yerini hatırlama · Windows 11 görünümü, açık ve koyu tema.

## Kurulum

1. [Releases](../../releases/latest) sayfasından `DevreAnalizi-Kurulum-x.y.z.exe` dosyasını indirin.
2. Çift tıklayın. Kurulum **yönetici izni istemez** ve "yalnızca ben mi, tüm kullanıcılar mı" diye sormaz; yalnızca sizin kullanıcı hesabınıza kurulur (okul bilgisayarlarında da çalışır).
3. Kullanım koşullarını okuyup kabul edin, **Kur**'a basın. Python ya da başka bir program kurmanız gerekmez.

> **"Windows kişisel bilgisayarınızı korudu" uyarısı çıkarsa:** Program ücretsiz olduğu için pahalı bir dijital imza sertifikasıyla imzalanmamıştır; Windows bu yüzden uyarır. **Ek bilgi → Yine de çalıştır**'a basabilirsiniz. Her sürümün notlarında dosyanın SHA-256 doğrulama kodu da yazar.

**Sistem gereksinimleri:** Windows 10 veya 11 (64 bit), yaklaşık 290 MB boş disk alanı (indirme yaklaşık 80 MB). İnternet gerekmez.

## Hızlı başlangıç

1. Soldaki şeritten bir kategori seçin (**Pasif**, **Kaynak** …), açılan listeden elemana tıklayın ve çizim alanında yerine tıklayın. Bağlamak için bir elemanın **ucuna**, sonra bağlanacak uca tıklayın.
2. Bir **toprak (GND)** eklemeyi unutmayın (**Kaynak** listesinde); gerilimler ona göre ölçülür.
3. Sağ panelden yöntemi seçin ve **▶ Çöz**'e (F5) basın.
4. **Anlatım** sekmesinde çözümü adım adım okuyun; değerler devrenin üzerinde de görünür.

İlk kez kullanıyorsanız üst çubuktaki **Örnekler** düğmesiyle başlayın. Ayrıntılar, ipuçları ve klavye kısayolları için: **[Kullanım rehberi (Wiki)](../../wiki)**.

## Yapay zekâ yardımcısı (isteğe bağlı)

Çözümle ilgili sorularınızı Türkçe sorabileceğiniz bir yardımcı vardır. **Tamamen isteğe bağlıdır**; program onsuz da eksiksiz çalışır.

- Yardımcı **sizin bilgisayarınızda** çalışır (Ollama + Gemma 4). Sorularınız hiçbir yere gönderilmez.
- Kurulum program içinden, terminal açmadan yapılır; program belleğinize uygun modeli kendisi seçer (8 GB RAM ve üstü önerilir; model diskte yaklaşık 7 GB ya da 5 GB yer kaplar). Ollama kurulu ama kapalıysa **Başlat** düğmesi onu açar.
- **Çalıştığı yer** listesinden ekran kartını, işlemciyi ya da NPU'yu seçebilirsiniz; **Otomatik** en hızlısını seçer. İşlemcinin içindeki (tümleşik) ekran kartı için program Ollama'yı sizin onayınızla yeniden başlatır; program kapanınca Ollama eski hâline döner.
- AMD Ryzen AI bilgisayarlarda yardımcı isterseniz **NPU**'da da çalışabilir. Bunun için ücretsiz [FastFlowLM](https://github.com/ROCm/FastFlowLM) programını ayrıca kurmanız gerekir; FastFlowLM, Devre Analizi ile birlikte gelmez.
- Yanıtlardaki sayılar programın kesin çözümüyle karşılaştırılır; tutmayanlar için uyarır, alıştırma modunda cevabı veren sayıları gizler. **Yardımcıyı bir öğretmen yerine değil, ipucu veren bir arkadaş gibi kullanın.**

Ayrıntılar: [Yapay zekâ yardımcısı](../../wiki/Yapay-Zekâ-Yardımcısı). Ollama (MIT), Gemma 4 (Apache 2.0) ve FastFlowLM (MIT; NPU parçaları için ayrı bir ikili lisans, ücretsiz kullanılabilir, ticari kullanım koşulları lisans metninde) programla birlikte dağıtılmaz; kurarsanız kendi lisans koşulları geçerlidir.

## Gizlilik

Program internete bağlanmaz ve hiçbir kişisel veri toplamaz. Reklam, hesap, takip yoktur. İnternet yalnızca siz isterseniz, Ollama'yı ve yapay zekâ modelini indirirken kullanılır.

## Sorumluluk reddi

Bu program bilgi paylaşımı ve eğitim amacıyla hazırlanmıştır. Olduğu gibi sunulur; doğruluğu, eksiksizliği veya belirli bir amaca uygunluğu konusunda hiçbir garanti verilmez. Sonuçları kendiniz kontrol edin. Programın kullanımından doğabilecek her türlü sonuçtan kullanıcı sorumludur; geliştirici sorumlu tutulamaz. Bu koşulları kabul etmiyorsanız programı kullanmayın.

## Lisans

Devre Analizi [MIT Lisansı](LICENSE) ile dağıtılır: ücretsiz kullanabilir, kopyalayabilir, değiştirebilir ve paylaşabilirsiniz; yalnızca telif ve lisans notunu korumanız yeterlidir.

Program, açık kaynak bileşenler kullanır (.NET, Python, lcapy, SymPy, NumPy, FastAPI, ScottPlot ve diğerleri). Tam liste ve lisansları: [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md). lcapy, [LGPL 2.1](licenses/LGPL-2.1.txt) ile lisanslıdır ve değiştirilmeden kullanılır.

---

<details>
<summary><b>Geliştiriciler için</b> (kaynaktan çalıştırma, testler, kurulum paketi)</summary>

<br>

Program iki parçadan oluşur:

| Klasör | Ne yapar? | Teknoloji |
|---|---|---|
| `CircuitAnalyzer.WPF` | Çizim arayüzü, paneller, alıştırma modu, zaman grafiği | C# · .NET 10 · WPF · ScottPlot |
| `CircuitAnalyzer.API` | Çözücü, Türkçe anlatım, cevap denetimi, yapay zekâ bağlantısı | Python · FastAPI · lcapy |
| `CircuitAnalyzer.Tests` | Arayüz ve uçtan uca testler | xUnit |
| `installer` | Kurulum paketi (PyInstaller + Inno Setup) | PowerShell |

Arayüz, çözücüyü arka planda kendisi başlatır (geliştirme sırasında `python -m uvicorn main:app`, kurulu sürümde `backend\CircuitAnalyzerAPI.exe`).

**Kaynaktan çalıştırma:** .NET 10 SDK ve Python gerekir (3.14 önerilir, en az 3.10).

```bash
pip install -r CircuitAnalyzer.API/requirements-dev.txt
dotnet run --project CircuitAnalyzer.WPF
```

**Testler:**

```bash
cd CircuitAnalyzer.API && python -m pytest -q
dotnet test CircuitAnalyzer.Tests
```

**Kurulum paketi üretme** (ek olarak `pip install pyinstaller` ve [Inno Setup 6](https://jrsoftware.org/isinfo.php) gerekir). Sürüm numarası `CircuitAnalyzer.WPF/CircuitAnalyzer.WPF.csproj` içindeki `<Version>` satırından okunur:

```bash
powershell -ExecutionPolicy Bypass -File installer/build.ps1
```

Çıktı: `build/installer/DevreAnalizi-Kurulum-<sürüm>.exe`.

</details>
