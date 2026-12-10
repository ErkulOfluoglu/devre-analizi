using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CircuitAnalyzer.WPF.Services
{
    // ═══════════════════════════════════════════════════════
    //  İSTEK (C# → Python)  —  models/request.py ile birebir
    // ═══════════════════════════════════════════════════════

    public static class AnalysisModes
    {
        public const string Dc = "DC";
        public const string AcPhasor = "AC_PHASOR";
    }

    public static class AnalysisTypes
    {
        public const string Nodal = "NODAL";
        public const string Thevenin = "THEVENIN";
        public const string Norton = "NORTON";
        public const string Mesh = "MESH";
        public const string Superposition = "SUPERPOSITION";
        public const string Millman = "MILLMAN";
        public const string Reciprocity = "RECIPROCITY";
        public const string SourceTransform = "SOURCE_TRANSFORM";
        public const string Transient = "TRANSIENT";
        public const string Power = "POWER";
        public const string Resonance = "RESONANCE";
        public const string Transformer = "TRANSFORMER";
        public const string ThreePhase = "THREE_PHASE";
        public const string ZenerRange = "ZENER_RANGE";
        public const string Waveform = "WAVEFORM";
    }

    public sealed class TerminalsDto
    {
        [JsonPropertyName("node_positive")] public string NodePositive { get; set; } = "";
        [JsonPropertyName("node_negative")] public string NodeNegative { get; set; } = "0";
    }

    public sealed class AnalysisRequestDto
    {
        [JsonPropertyName("netlist")] public string Netlist { get; set; } = "";
        [JsonPropertyName("mode")] public string Mode { get; set; } = AnalysisModes.Dc;
        [JsonPropertyName("frequency")] public double? Frequency { get; set; }
        [JsonPropertyName("analysis_type")] public string AnalysisType { get; set; } = AnalysisTypes.Nodal;
        [JsonPropertyName("thevenin_terminals")] public TerminalsDto? TheveninTerminals { get; set; }
        [JsonPropertyName("value_display")] public string ValueDisplay { get; set; } = "PEAK";
        [JsonPropertyName("power_factor_target")] public double? PowerFactorTarget { get; set; }
        [JsonPropertyName("reciprocity_target")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? ReciprocityTarget { get; set; }
        [JsonPropertyName("zener_range_target")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? ZenerRangeTarget { get; set; }
        [JsonPropertyName("zener_range_given_min")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public double? ZenerRangeGivenMin { get; set; }
        [JsonPropertyName("zener_range_given_max")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public double? ZenerRangeGivenMax { get; set; }
        [JsonPropertyName("waveform_output")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? WaveformOutput { get; set; }
    }

    // ═══════════════════════════════════════════════════════
    //  YANIT (Python → C#)  —  models/response.py ile birebir
    // ═══════════════════════════════════════════════════════

    public sealed class ComplexNumberDto
    {
        [JsonPropertyName("real")] public double Real { get; set; }
        [JsonPropertyName("imaginary")] public double Imaginary { get; set; }
        [JsonPropertyName("magnitude")] public double Magnitude { get; set; }
        [JsonPropertyName("phase_degrees")] public double PhaseDegrees { get; set; }
        [JsonPropertyName("rectangular_str")] public string RectangularStr { get; set; } = "";
        [JsonPropertyName("polar_str")] public string PolarStr { get; set; } = "";
    }

    /// <summary>
    /// Python'daki Union[float, ComplexNumber] alanı.
    /// DC sonuçları düz sayı, AC sonuçları karmaşık sayı nesnesi olarak gelir.
    /// </summary>
    [JsonConverter(typeof(ResultValueConverter))]
    public sealed class ResultValue
    {
        public double Real { get; init; }
        public double Imaginary { get; init; }
        public bool IsComplex { get; init; }

        /// <summary>Python'un ürettiği gösterimler (yalnızca AC'de dolu).</summary>
        public string? RectangularStr { get; init; }
        public string? PolarStr { get; init; }

        public double Magnitude => Math.Sqrt(Real * Real + Imaginary * Imaginary);

        public double PhaseDegrees =>
            Magnitude < 1e-15 ? 0 : Math.Atan2(Imaginary, Real) * 180.0 / Math.PI;

        public static ResultValue FromReal(double value) => new() { Real = value };

        public static ResultValue FromComplex(ComplexNumberDto c) => new()
        {
            Real = c.Real,
            Imaginary = c.Imaginary,
            IsComplex = true,
            RectangularStr = c.RectangularStr,
            PolarStr = c.PolarStr,
        };
    }

    public sealed class ResultValueConverter : JsonConverter<ResultValue>
    {
        public override ResultValue Read(
            ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            switch (reader.TokenType)
            {
                case JsonTokenType.Number:
                    return ResultValue.FromReal(reader.GetDouble());
                case JsonTokenType.StartObject:
                    var c = JsonSerializer.Deserialize<ComplexNumberDto>(ref reader, options)
                            ?? throw new JsonException("Boş karmaşık sayı nesnesi");
                    return ResultValue.FromComplex(c);
                default:
                    throw new JsonException(
                        $"Beklenmeyen değer tipi: {reader.TokenType} (sayı veya karmaşık sayı bekleniyordu)");
            }
        }

        public override void Write(
            Utf8JsonWriter writer, ResultValue value, JsonSerializerOptions options)
        {
            if (!value.IsComplex)
            {
                writer.WriteNumberValue(value.Real);
                return;
            }
            writer.WriteStartObject();
            writer.WriteNumber("real", value.Real);
            writer.WriteNumber("imaginary", value.Imaginary);
            writer.WriteEndObject();
        }
    }

    public sealed class NodeVoltageDto
    {
        [JsonPropertyName("value")] public ResultValue Value { get; set; } = ResultValue.FromReal(0);
        [JsonPropertyName("unit")] public string Unit { get; set; } = "V";
        [JsonPropertyName("label")] public string? Label { get; set; }
    }

    public sealed class ElementCurrentDto
    {
        [JsonPropertyName("value")] public ResultValue Value { get; set; } = ResultValue.FromReal(0);
        [JsonPropertyName("unit")] public string Unit { get; set; } = "A";
        /// <summary>Akım yönü, ör: "1→2" (eleman içinden, + pinden − pine).</summary>
        [JsonPropertyName("direction")] public string Direction { get; set; } = "";
    }

    public sealed class ProbeResultDto
    {
        [JsonPropertyName("probe_id")] public string ProbeId { get; set; } = "";
        [JsonPropertyName("type")] public string Type { get; set; } = "";
        [JsonPropertyName("value")] public ResultValue Value { get; set; } = ResultValue.FromReal(0);
        [JsonPropertyName("unit")] public string Unit { get; set; } = "";
    }

    public sealed class TheveninDto
    {
        [JsonPropertyName("vth")] public ComplexNumberDto Vth { get; set; } = new();
        [JsonPropertyName("zth")] public ComplexNumberDto Zth { get; set; } = new();
        [JsonPropertyName("node_positive")] public string NodePositive { get; set; } = "";
        [JsonPropertyName("node_negative")] public string NodeNegative { get; set; } = "";
    }

    public sealed class NortonDto
    {
        [JsonPropertyName("i_n")] public ComplexNumberDto In { get; set; } = new();
        /// <summary>null → Zn sonsuz (ideal akım kaynağı).</summary>
        [JsonPropertyName("z_n")] public ComplexNumberDto? Zn { get; set; }
        [JsonPropertyName("y_n")] public ComplexNumberDto Yn { get; set; } = new();
        [JsonPropertyName("node_positive")] public string NodePositive { get; set; } = "";
        [JsonPropertyName("node_negative")] public string NodeNegative { get; set; } = "";
    }

    public sealed class ReductionDto
    {
        /// <summary>"series" veya "parallel".</summary>
        [JsonPropertyName("type")] public string Type { get; set; } = "";
        [JsonPropertyName("elements")] public List<string> Elements { get; set; } = new();
        [JsonPropertyName("result_name")] public string ResultName { get; set; } = "";
        [JsonPropertyName("nodes")] public List<string> Nodes { get; set; } = new();
        [JsonPropertyName("formula")] public string Formula { get; set; } = "";
        [JsonPropertyName("latex")] public string Latex { get; set; } = "";
        [JsonPropertyName("impedance")] public ComplexNumberDto? Impedance { get; set; }
        [JsonPropertyName("original_elements")] public List<string> OriginalElements { get; set; } = new();
    }

    public sealed class ElementPowerDto
    {
        [JsonPropertyName("element_id")] public string ElementId { get; set; } = "";
        /// <summary>"source" veya "load".</summary>
        [JsonPropertyName("role")] public string Role { get; set; } = "";
        [JsonPropertyName("complex_power")] public ComplexNumberDto ComplexPower { get; set; } = new();
        [JsonPropertyName("active_power")] public double ActivePower { get; set; }
        [JsonPropertyName("reactive_power")] public double ReactivePower { get; set; }
        [JsonPropertyName("apparent_power")] public double ApparentPower { get; set; }
        [JsonPropertyName("power_factor")] public double? PowerFactor { get; set; }
        /// <summary>"geri", "ileri", "birim" veya null.</summary>
        [JsonPropertyName("power_factor_type")] public string? PowerFactorType { get; set; }
    }

    public sealed class PowerAnalysisDto
    {
        [JsonPropertyName("convention")] public string Convention { get; set; } = "";
        [JsonPropertyName("elements")] public Dictionary<string, ElementPowerDto> Elements { get; set; } = new();
        [JsonPropertyName("total_supplied")] public ComplexNumberDto TotalSupplied { get; set; } = new();
        [JsonPropertyName("total_absorbed")] public ComplexNumberDto TotalAbsorbed { get; set; } = new();
        [JsonPropertyName("power_factor")] public double? PowerFactor { get; set; }
        [JsonPropertyName("power_factor_type")] public string? PowerFactorType { get; set; }
        [JsonPropertyName("balance_error")] public double BalanceError { get; set; }
    }

    public sealed class SolutionStepDto
    {
        [JsonPropertyName("step_number")] public int StepNumber { get; set; }
        [JsonPropertyName("title")] public string Title { get; set; } = "";
        [JsonPropertyName("description")] public string Description { get; set; } = "";
        [JsonPropertyName("equations")] public List<string> Equations { get; set; } = new();
        [JsonPropertyName("latex_formula")] public string? LatexFormula { get; set; }
        [JsonPropertyName("result_snapshot")] public JsonElement? ResultSnapshot { get; set; }
    }

    public sealed class ExplanationBlockDto
    {
        [JsonPropertyName("kind")] public string Kind { get; set; } = "";
        [JsonPropertyName("text")] public string Text { get; set; } = "";
    }

    public sealed class ExplanationSectionDto
    {
        [JsonPropertyName("title")] public string Title { get; set; } = "";
        [JsonPropertyName("blocks")] public List<ExplanationBlockDto> Blocks { get; set; } = new();
    }

    public sealed class AnalysisResultsDto
    {
        [JsonPropertyName("node_voltages")] public Dictionary<string, NodeVoltageDto> NodeVoltages { get; set; } = new();
        [JsonPropertyName("element_currents")] public Dictionary<string, ElementCurrentDto> ElementCurrents { get; set; } = new();
        [JsonPropertyName("probe_results")] public List<ProbeResultDto> ProbeResults { get; set; } = new();
        [JsonPropertyName("thevenin")] public TheveninDto? Thevenin { get; set; }
        [JsonPropertyName("norton")] public NortonDto? Norton { get; set; }
        [JsonPropertyName("reductions")] public List<ReductionDto> Reductions { get; set; } = new();
        [JsonPropertyName("power")] public PowerAnalysisDto? Power { get; set; }
        [JsonPropertyName("explanation")] public List<ExplanationSectionDto> Explanation { get; set; } = new();
        /// <summary>Alıştırma modu soruları (öğrenci önce kendisi çözer).</summary>
        [JsonPropertyName("practice")] public List<PracticeQuestionDto> Practice { get; set; } = new();
        [JsonPropertyName("transient")] public TransientAnalysisDto? Transient { get; set; }
        [JsonPropertyName("power_summary")] public PowerSummaryDto? PowerSummary { get; set; }
        [JsonPropertyName("resonance")] public ResonanceDto? Resonance { get; set; }
        [JsonPropertyName("transformer")] public TransformerResultDto? Transformer { get; set; }
        [JsonPropertyName("three_phase")] public ThreePhaseResultDto? ThreePhase { get; set; }
        [JsonPropertyName("wattmeters")] public List<WattmeterResultDto>? Wattmeters { get; set; }
        [JsonPropertyName("diodes")] public List<DiodeResultDto>? Diodes { get; set; }
        [JsonPropertyName("zener_range")] public ZenerRangeDto? ZenerRange { get; set; }
        [JsonPropertyName("waveform")] public WaveformResultDto? Waveform { get; set; }
        [JsonPropertyName("load_line")] public LoadLineDto? LoadLine { get; set; }
    }

    // ═══════════════════════════════════════════════════════
    //  ALIŞTIRMA MODU
    // ═══════════════════════════════════════════════════════

    public sealed class PracticeAlternativeDto
    {
        [JsonPropertyName("value")] public ComplexNumberDto Value { get; set; } = new();
        [JsonPropertyName("message")] public string Message { get; set; } = "";
        [JsonPropertyName("accepted")] public bool Accepted { get; set; }
    }

    /// <summary>
    /// Öğrenciye sorulan tek büyüklük. Kontrol için /practice/check'e AYNEN
    /// geri gönderilir (sunucu durum tutmaz) — bu yüzden tüm alanlar burada.
    /// Expected, öğrenci "Çözümü Göster" diyene kadar ekranda gösterilmez.
    /// </summary>
    public sealed class PracticeQuestionDto
    {
        [JsonPropertyName("id")] public string Id { get; set; } = "";
        /// <summary>Sembol: "V₂", "I_R1", "I₁", "Vth".</summary>
        [JsonPropertyName("label")] public string Label { get; set; } = "";
        [JsonPropertyName("description")] public string Description { get; set; } = "";
        /// <summary>"V", "A", "Ω", "W" veya "s".</summary>
        [JsonPropertyName("unit")] public string Unit { get; set; } = "";
        /// <summary>"main" (yöntemin asıl bilinmeyenleri) veya "extra" (ek sorular).</summary>
        [JsonPropertyName("group")] public string Group { get; set; } = "main";
        /// <summary>True → cevap fazör (büyüklük∠açı) olmalı.</summary>
        [JsonPropertyName("is_ac")] public bool IsAc { get; set; }
        [JsonPropertyName("frequency")] public double? Frequency { get; set; }
        [JsonPropertyName("expected")] public ComplexNumberDto Expected { get; set; } = new();
        [JsonPropertyName("scale")] public double Scale { get; set; }
        [JsonPropertyName("hint")] public string Hint { get; set; } = "";
        [JsonPropertyName("sign_hint")] public string SignHint { get; set; } = "";
        [JsonPropertyName("alternatives")] public List<PracticeAlternativeDto> Alternatives { get; set; } = new();
    }

    public sealed class AnswerCheckItemDto
    {
        [JsonPropertyName("question")] public PracticeQuestionDto Question { get; set; } = new();
        [JsonPropertyName("answer")] public string Answer { get; set; } = "";
    }

    public sealed class AnswerCheckRequestDto
    {
        [JsonPropertyName("items")] public List<AnswerCheckItemDto> Items { get; set; } = new();
    }

    public static class AnswerStatuses
    {
        public const string Correct = "correct";   // ±%1
        public const string Close = "close";       // ±%5 (yuvarlama)
        public const string Partial = "partial";   // ör. büyüklük doğru açı yok, birim yanlış
        public const string Wrong = "wrong";
        public const string Invalid = "invalid";   // okunamadı
        public const string Empty = "empty";
    }

    public sealed class AnswerVerdictDto
    {
        [JsonPropertyName("question_id")] public string QuestionId { get; set; } = "";
        /// <summary>AnswerStatuses sabitlerinden biri.</summary>
        [JsonPropertyName("status")] public string Status { get; set; } = "";
        /// <summary>Öğrenciye gösterilecek Türkçe geri bildirim (doğru cevabı söylemez).</summary>
        [JsonPropertyName("message")] public string Message { get; set; } = "";
        /// <summary>Cevabın nasıl okunduğu, ör. "4 mA".</summary>
        [JsonPropertyName("understood_as")] public string? UnderstoodAs { get; set; }
    }

    public sealed class AnswerCheckResponseDto
    {
        [JsonPropertyName("verdicts")] public List<AnswerVerdictDto> Verdicts { get; set; } = new();
        [JsonPropertyName("correct_count")] public int CorrectCount { get; set; }
        [JsonPropertyName("total")] public int Total { get; set; }
    }

    // ═══════════════════════════════════════════════════════
    //  YEREL YAPAY ZEKÂ (OLLAMA) — isteğe bağlı
    // ═══════════════════════════════════════════════════════

    public sealed class LlmStatusDto
    {
        [JsonPropertyName("available")] public bool Available { get; set; }
        [JsonPropertyName("version")] public string? Version { get; set; }
        [JsonPropertyName("models")] public List<string> Models { get; set; } = new();
        [JsonPropertyName("recommended_model")] public string RecommendedModel { get; set; } = "";
        /// <summary>Model seçilmezse kullanılacak model (kurulu model yoksa null).</summary>
        [JsonPropertyName("selected_model")] public string? SelectedModel { get; set; }
        /// <summary>Öğrenciye gösterilecek Türkçe durum / kurulum bilgisi.</summary>
        [JsonPropertyName("message")] public string Message { get; set; } = "";
        /// <summary>Ollama programı kurulu mu (çalışmıyor olsa bile) — "Başlat" düğmesi için.</summary>
        [JsonPropertyName("ollama_installed")] public bool OllamaInstalled { get; set; }
        [JsonPropertyName("ram_gb")] public double? RamGb { get; set; }
        [JsonPropertyName("free_disk_gb")] public double? FreeDiskGb { get; set; }
        /// <summary>Belleğe göre uygunluk: LlmFits sabitleri.</summary>
        [JsonPropertyName("fit")] public string Fit { get; set; } = LlmFits.Unknown;
        /// <summary>Önerilen modelin yaklaşık indirme boyutu (GB).</summary>
        [JsonPropertyName("approx_size_gb")] public double ApproxSizeGb { get; set; }
        /// <summary>Belleğe göre Türkçe tavsiye cümlesi.</summary>
        [JsonPropertyName("advice_message")] public string AdviceMessage { get; set; } = "";
        /// <summary>"Çalıştığı yer" seçenekleri (Otomatik, Ekran kartı, İşlemci, NPU).</summary>
        [JsonPropertyName("device_options")] public List<LlmDeviceOptionDto> DeviceOptions { get; set; } = new();
        /// <summary>Otomatik seçilince kullanılacak yer: AiDeviceIds.Npu / Gpu / Cpu.</summary>
        [JsonPropertyName("auto_device")] public string AutoDevice { get; set; } = AiDeviceIds.Cpu;
        /// <summary>Modelin şu an çalıştığı yer ("ekran kartında", "işlemcide"…); bilinmiyorsa null.</summary>
        [JsonPropertyName("placement")] public string? Placement { get; set; }
        /// <summary>Tümleşik ekran kartı var ama Ollama onu kullanacak ayarla açılmadı.</summary>
        [JsonPropertyName("gpu_needs_restart")] public bool GpuNeedsRestart { get; set; }
    }

    public static class AiDeviceIds
    {
        public const string Auto = "auto";
        public const string Gpu = "gpu";
        public const string Cpu = "cpu";
        public const string Npu = "npu";
    }

    public sealed class LlmDeviceOptionDto
    {
        [JsonPropertyName("id")] public string Id { get; set; } = "";
        [JsonPropertyName("label")] public string Label { get; set; } = "";
        [JsonPropertyName("available")] public bool Available { get; set; }
        /// <summary>Seçeneğin altındaki açıklama ya da kullanılamama sebebi.</summary>
        [JsonPropertyName("note")] public string Note { get; set; } = "";
    }

    public static class LlmFits
    {
        public const string Good = "good";       // ≥ 16 GB: büyük model rahat
        public const string Ok = "ok";           // 8–16 GB: küçük model
        public const string Low = "low";         // < 8 GB: önerilmez
        public const string Unknown = "unknown";
    }

    public static class LlmPullStates
    {
        public const string Idle = "idle";
        public const string Running = "running";
        public const string Done = "done";
        public const string Error = "error";
        public const string Cancelled = "cancelled";
    }

    /// <summary>GET/POST /llm/pull — model indirme durumu.</summary>
    public sealed class LlmPullStatusDto
    {
        [JsonPropertyName("model")] public string? Model { get; set; }
        /// <summary>LlmPullStates sabitlerinden biri.</summary>
        [JsonPropertyName("state")] public string State { get; set; } = LlmPullStates.Idle;
        [JsonPropertyName("completed_bytes")] public long CompletedBytes { get; set; }
        [JsonPropertyName("total_bytes")] public long TotalBytes { get; set; }
        [JsonPropertyName("percent")] public double? Percent { get; set; }
        [JsonPropertyName("speed_bps")] public double SpeedBps { get; set; }
        [JsonPropertyName("eta_seconds")] public double? EtaSeconds { get; set; }
        /// <summary>Türkçe durum mesajı ("İndiriliyor…", hata açıklaması…).</summary>
        [JsonPropertyName("message")] public string Message { get; set; } = "";
    }

    public sealed class LlmPullRequestDto
    {
        /// <summary>Boşsa sunucu belleğe göre önerilen modeli indirir.</summary>
        [JsonPropertyName("model")] public string? Model { get; set; }
    }

    public sealed class LlmActionResultDto
    {
        [JsonPropertyName("ok")] public bool Ok { get; set; }
        [JsonPropertyName("message")] public string Message { get; set; } = "";
        /// <summary>Yalnız /llm/gpu/enable: ayar için kapatılan Ollama'yı geri açacak komut (kapalıysa null).</summary>
        [JsonPropertyName("restore_command")] public List<string>? RestoreCommand { get; set; }
    }

    /// <summary>Ekran kartı ayarı sonucu: sunucunun Türkçe mesajı ve geri açma komutu.</summary>
    public sealed record GpuEnableResult(bool Ok, string Message, IReadOnlyList<string>? RestoreCommand)
    {
        public const string DefaultFailure = "Ollama yeniden başlatılamadı. İşlemciyle devam edebilirsiniz.";
    }

    public static class ChatRoles
    {
        public const string User = "user";
        public const string Assistant = "assistant";
    }

    public sealed class ChatTurnDto
    {
        [JsonPropertyName("role")] public string Role { get; set; } = ChatRoles.User;
        [JsonPropertyName("content")] public string Content { get; set; } = "";
    }

    /// <summary>
    /// POST /llm/ask — devre bilgileri /analyze ile aynı; sunucu devreyi yeniden
    /// çözer (istemci sonuç göndermez, model yalnızca doğrulanmış anlatımı görür).
    /// </summary>
    public sealed class LlmAskRequestDto
    {
        [JsonPropertyName("netlist")] public string Netlist { get; set; } = "";
        [JsonPropertyName("mode")] public string Mode { get; set; } = AnalysisModes.Dc;
        [JsonPropertyName("frequency")] public double? Frequency { get; set; }
        [JsonPropertyName("analysis_type")] public string AnalysisType { get; set; } = AnalysisTypes.Nodal;
        [JsonPropertyName("thevenin_terminals")] public TerminalsDto? TheveninTerminals { get; set; }
        [JsonPropertyName("value_display")] public string ValueDisplay { get; set; } = "PEAK";
        [JsonPropertyName("power_factor_target")] public double? PowerFactorTarget { get; set; }
        [JsonPropertyName("reciprocity_target")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? ReciprocityTarget { get; set; }
        [JsonPropertyName("zener_range_target")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? ZenerRangeTarget { get; set; }
        [JsonPropertyName("zener_range_given_min")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public double? ZenerRangeGivenMin { get; set; }
        [JsonPropertyName("zener_range_given_max")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public double? ZenerRangeGivenMax { get; set; }
        [JsonPropertyName("waveform_output")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? WaveformOutput { get; set; }
        [JsonPropertyName("question")] public string Question { get; set; } = "";
        /// <summary>Boşsa sunucu seçer (önerilen ya da ilk kurulu model).</summary>
        [JsonPropertyName("model")] public string? Model { get; set; }
        /// <summary>Çalıştığı yer: AiDeviceIds sabitlerinden biri.</summary>
        [JsonPropertyName("device")] public string Device { get; set; } = AiDeviceIds.Auto;
        /// <summary>Önceki soru-cevaplar, en eski önce (sunucu son 6'sını kullanır).</summary>
        [JsonPropertyName("history")] public List<ChatTurnDto> History { get; set; } = new();
        /// <summary>Alıştırma sürüyor mu: true → model sonuçları görmez, cevap sayıları gizlenir.</summary>
        [JsonPropertyName("practice")] public bool Practice { get; set; }
        [JsonPropertyName("practice_questions")] public List<PracticeQuestionDto> PracticeQuestions { get; set; } = new();

        /// <summary>Çözüm isteğinin devre bilgilerini kopyalar.</summary>
        public static LlmAskRequestDto From(AnalysisRequestDto analysis, string question) => new()
        {
            Netlist = analysis.Netlist,
            Mode = analysis.Mode,
            Frequency = analysis.Frequency,
            AnalysisType = analysis.AnalysisType,
            TheveninTerminals = analysis.TheveninTerminals,
            ValueDisplay = analysis.ValueDisplay,
            PowerFactorTarget = analysis.PowerFactorTarget,
            ReciprocityTarget = analysis.ReciprocityTarget,
            ZenerRangeTarget = analysis.ZenerRangeTarget,
            ZenerRangeGivenMin = analysis.ZenerRangeGivenMin,
            ZenerRangeGivenMax = analysis.ZenerRangeGivenMax,
            WaveformOutput = analysis.WaveformOutput,
            Question = question,
        };
    }

    public static class LlmNumberStatuses
    {
        public const string Verified = "verified";       // çözümle uyuşuyor
        public const string Unverified = "unverified";   // doğrulanamadı
        public const string Redacted = "redacted";       // alıştırmada gizlendi (■■)
    }

    public sealed class LlmNumberCheckDto
    {
        [JsonPropertyName("text")] public string Text { get; set; } = "";
        [JsonPropertyName("status")] public string Status { get; set; } = "";
    }

    public sealed class LlmAnswerDto
    {
        [JsonPropertyName("answer")] public string Answer { get; set; } = "";
        [JsonPropertyName("model")] public string Model { get; set; } = "";
        [JsonPropertyName("numbers")] public List<LlmNumberCheckDto> Numbers { get; set; } = new();
        /// <summary>Doğrulanamayan / gizlenen sayılar için Türkçe uyarı (yoksa null).</summary>
        [JsonPropertyName("note")] public string? Note { get; set; }
        /// <summary>Cevabın üretildiği yer: npu | gpu | cpu | ollama.</summary>
        [JsonPropertyName("device")] public string Device { get; set; } = "ollama";
        /// <summary>Cevaptan sonra modelin çalıştığı yer ("ekran kartında"…); bilinmiyorsa null.</summary>
        [JsonPropertyName("placement")] public string? Placement { get; set; }
    }

    public sealed class TransientQuantityDto
    {
        [JsonPropertyName("id")] public string Id { get; set; } = "";
        [JsonPropertyName("label")] public string Label { get; set; } = "";
        [JsonPropertyName("unit")] public string Unit { get; set; } = "";
        [JsonPropertyName("before")] public double Before { get; set; }
        [JsonPropertyName("start")] public double Start { get; set; }
        [JsonPropertyName("final")] public double Final { get; set; }

        [JsonIgnore] public string DisplayLabel => SubscriptText.Plain(Label);
    }

    public sealed class TransientAnalysisDto
    {
        [JsonPropertyName("element")] public string Element { get; set; } = "";
        [JsonPropertyName("kind")] public string Kind { get; set; } = "";
        [JsonPropertyName("tau")] public double Tau { get; set; }
        [JsonPropertyName("r_th")] public double Rth { get; set; }
        [JsonPropertyName("quantities")] public List<TransientQuantityDto> Quantities { get; set; } = new();
    }

    public sealed class PowerCompensationDto
    {
        [JsonPropertyName("target_pf")] public double TargetPf { get; set; }
        [JsonPropertyName("q_c")] public double? Qc { get; set; }
        [JsonPropertyName("c")] public double? C { get; set; }
        [JsonPropertyName("i_before")] public double? IBefore { get; set; }
        [JsonPropertyName("i_after")] public double? IAfter { get; set; }
        [JsonPropertyName("applied")] public bool Applied { get; set; }
        [JsonPropertyName("reason")] public string? Reason { get; set; }
    }

    public sealed class PowerSummaryDto
    {
        [JsonPropertyName("p")] public double P { get; set; }
        [JsonPropertyName("q")] public double Q { get; set; }
        [JsonPropertyName("s")] public double S { get; set; }
        [JsonPropertyName("pf")] public double Pf { get; set; }
        [JsonPropertyName("pf_type")] public string PfType { get; set; } = "unity";
        [JsonPropertyName("phi_deg")] public double PhiDeg { get; set; }
        [JsonPropertyName("compensation")] public PowerCompensationDto? Compensation { get; set; }
    }

    public sealed class ResonanceCurveDto
    {
        [JsonPropertyName("quantity")] public string Quantity { get; set; } = "";
        [JsonPropertyName("unit")] public string Unit { get; set; } = "";
        [JsonPropertyName("f")] public List<double> F { get; set; } = new();
        [JsonPropertyName("y")] public List<double> Y { get; set; } = new();
    }

    public sealed class ResonanceDto
    {
        /// <summary>"series" veya "parallel".</summary>
        [JsonPropertyName("kind")] public string Kind { get; set; } = "series";
        [JsonPropertyName("f0")] public double F0 { get; set; }
        [JsonPropertyName("w0")] public double W0 { get; set; }
        [JsonPropertyName("x")] public double X { get; set; }
        [JsonPropertyName("q")] public double Q { get; set; }
        [JsonPropertyName("bw")] public double Bw { get; set; }
        [JsonPropertyName("f1")] public double F1 { get; set; }
        [JsonPropertyName("f2")] public double F2 { get; set; }
        [JsonPropertyName("f1_exact")] public double F1Exact { get; set; }
        [JsonPropertyName("f2_exact")] public double F2Exact { get; set; }
        [JsonPropertyName("z0")] public double Z0 { get; set; }
        [JsonPropertyName("i0")] public double I0 { get; set; }
        [JsonPropertyName("v0")] public double V0 { get; set; }
        [JsonPropertyName("curve")] public ResonanceCurveDto? Curve { get; set; }
    }

    public sealed class TransformerResultDto
    {
        [JsonPropertyName("kind")] public string Kind { get; set; } = "ideal";
        [JsonPropertyName("id")] public string Id { get; set; } = "";
        [JsonPropertyName("a")] public double? A { get; set; }
        [JsonPropertyName("k")] public double? K { get; set; }
        [JsonPropertyName("m")] public double? M { get; set; }
        [JsonPropertyName("v1")] public ComplexNumberDto? V1 { get; set; }
        [JsonPropertyName("v2")] public ComplexNumberDto? V2 { get; set; }
        [JsonPropertyName("i1")] public ComplexNumberDto? I1 { get; set; }
        [JsonPropertyName("i2")] public ComplexNumberDto? I2 { get; set; }
        [JsonPropertyName("floating_secondary")] public bool FloatingSecondary { get; set; }
    }

    public sealed class ThreePhaseAronDto
    {
        [JsonPropertyName("p_a")] public double Pa { get; set; }
        [JsonPropertyName("p_b")] public double Pb { get; set; }
    }

    public sealed class ThreePhaseCompensationDto
    {
        [JsonPropertyName("target_pf")] public double TargetPf { get; set; }
        [JsonPropertyName("q_c")] public double? Qc { get; set; }
        [JsonPropertyName("c_y")] public double? CY { get; set; }
        [JsonPropertyName("c_delta")] public double? CDelta { get; set; }
        [JsonPropertyName("applied")] public bool Applied { get; set; }
        [JsonPropertyName("reason")] public string? Reason { get; set; }
    }

    public sealed class ThreePhaseResultDto
    {
        [JsonPropertyName("source")] public string Source { get; set; } = "Y";
        [JsonPropertyName("load")] public string? Load { get; set; }
        [JsonPropertyName("wires")] public int Wires { get; set; } = 4;
        [JsonPropertyName("balanced")] public bool Balanced { get; set; } = true;
        [JsonPropertyName("u_line")] public double ULine { get; set; }
        [JsonPropertyName("u_phase")] public double UPhase { get; set; }
        [JsonPropertyName("line_currents")] public Dictionary<string, ComplexNumberDto>? LineCurrents { get; set; }
        [JsonPropertyName("neutral_current")] public ComplexNumberDto? NeutralCurrent { get; set; }
        [JsonPropertyName("load_phase_currents")] public Dictionary<string, ComplexNumberDto>? LoadPhaseCurrents { get; set; }
        [JsonPropertyName("p")] public double P { get; set; }
        [JsonPropertyName("q")] public double Q { get; set; }
        [JsonPropertyName("s")] public double S { get; set; }
        [JsonPropertyName("pf")] public double Pf { get; set; }
        [JsonPropertyName("pf_type")] public string PfType { get; set; } = "unity";
        [JsonPropertyName("aron")] public ThreePhaseAronDto? Aron { get; set; }
        [JsonPropertyName("compensation")] public ThreePhaseCompensationDto? Compensation { get; set; }
        /// <summary>Yıldız kaynağın faz gerilimleri V_RN, V_SN, V_TN (R, S, T); üçgen kaynakta null.</summary>
        [JsonPropertyName("phase_voltages")] public Dictionary<string, ComplexNumberDto>? PhaseVoltages { get; set; }
        /// <summary>Hat gerilimleri V_RS, V_ST, V_TR (RS, ST, TR).</summary>
        [JsonPropertyName("line_voltages")] public Dictionary<string, ComplexNumberDto>? LineVoltages { get; set; }
        /// <summary>Yükün kol gerilimleri: yıldızda R, S, T (→ N′), üçgende RS, ST, TR.</summary>
        [JsonPropertyName("load_voltages")] public Dictionary<string, ComplexNumberDto>? LoadVoltages { get; set; }
        /// <summary>3 iletkenli Y–Y'de yük yıldız noktası ile kaynak nötrü arası V_N′N; değilse null.</summary>
        [JsonPropertyName("load_neutral_voltage")] public ComplexNumberDto? LoadNeutralVoltage { get; set; }
    }

    public sealed class WattmeterResultDto
    {
        [JsonPropertyName("id")] public string Id { get; set; } = "";
        [JsonPropertyName("p")] public double P { get; set; }
    }

    public sealed class DiodeResultDto
    {
        [JsonPropertyName("id")] public string Id { get; set; } = "";
        [JsonPropertyName("model")] public string Model { get; set; } = "SI";
        [JsonPropertyName("v_t")] public double VT { get; set; }
        [JsonPropertyName("vz")] public double? Vz { get; set; }
        [JsonPropertyName("izm")] public double? Izm { get; set; }
        [JsonPropertyName("color")] public string? Color { get; set; }
        [JsonPropertyName("i_fm")] public double? IFm { get; set; }
        [JsonPropertyName("light")] public bool? Light { get; set; }
        [JsonPropertyName("region")] public string? Region { get; set; }
        [JsonPropertyName("ip")] public double? Ip { get; set; }
        [JsonPropertyName("vp")] public double? Vp { get; set; }
        [JsonPropertyName("iv")] public double? Iv { get; set; }
        [JsonPropertyName("vv")] public double? Vv { get; set; }
        [JsonPropertyName("vf")] public double? Vf { get; set; }
        [JsonPropertyName("state")] public string State { get; set; } = "";
        [JsonPropertyName("v_ak")] public double VAk { get; set; }
        [JsonPropertyName("i")] public double I { get; set; }
    }

    public sealed class LoadLineCoordDto
    {
        [JsonPropertyName("v")] public double V { get; set; }
        [JsonPropertyName("i")] public double I { get; set; }
    }

    public sealed class LoadLinePointDto
    {
        [JsonPropertyName("name")] public string Name { get; set; } = "";
        [JsonPropertyName("v")] public double V { get; set; }
        [JsonPropertyName("i")] public double I { get; set; }
        [JsonPropertyName("region")] public string Region { get; set; } = "";
        /// <summary>true: kararlı, false: kararsız, null: sınırda / belirsiz.</summary>
        [JsonPropertyName("stable")] public bool? Stable { get; set; }
    }

    public sealed class LoadLineDto
    {
        [JsonPropertyName("device_id")] public string DeviceId { get; set; } = "";
        /// <summary>V_th ve R_th birlikte null ise eleman akım kaynağıyla sürülür (yatay yük doğrusu I = i_sc).</summary>
        [JsonPropertyName("v_th")] public double? VTh { get; set; }
        [JsonPropertyName("r_th")] public double? RTh { get; set; }
        [JsonPropertyName("i_sc")] public double ISc { get; set; }
        [JsonPropertyName("curve")] public List<LoadLineCoordDto> Curve { get; set; } = new();
        [JsonPropertyName("v_min")] public double VMin { get; set; }
        [JsonPropertyName("v_max")] public double VMax { get; set; }
        [JsonPropertyName("i_min")] public double IMin { get; set; }
        [JsonPropertyName("i_max")] public double IMax { get; set; }
        [JsonPropertyName("peak")] public LoadLineCoordDto? Peak { get; set; }
        [JsonPropertyName("valley")] public LoadLineCoordDto? Valley { get; set; }
        [JsonPropertyName("points")] public List<LoadLinePointDto> Points { get; set; } = new();
        [JsonPropertyName("chosen")] public int Chosen { get; set; }
    }

    public sealed class ZenerRangeStepDto
    {
        [JsonPropertyName("symbol")] public string Symbol { get; set; } = "";
        [JsonPropertyName("value")] public double? Value { get; set; }
        [JsonPropertyName("unit")] public string Unit { get; set; } = "";
        [JsonPropertyName("text")] public string Text { get; set; } = "";
    }

    public sealed class ZenerRangeCheckDto
    {
        [JsonPropertyName("x")] public double X { get; set; }
        [JsonPropertyName("state")] public string State { get; set; } = "";
        [JsonPropertyName("v_y")] public double VY { get; set; }
        [JsonPropertyName("i_z")] public double IZ { get; set; }
        /// <summary>"BELOW", "OK" veya "ABOVE".</summary>
        [JsonPropertyName("verdict")] public string Verdict { get; set; } = "";
        [JsonPropertyName("text")] public string Text { get; set; } = "";
    }

    public sealed class ZenerRangeCurveDto
    {
        [JsonPropertyName("x")] public List<double> X { get; set; } = new();
        [JsonPropertyName("v_y")] public List<double> VY { get; set; } = new();
        [JsonPropertyName("i_z")] public List<double> IZ { get; set; } = new();
    }

    public sealed class ZenerRangeGivenDto
    {
        [JsonPropertyName("symbol")] public string Symbol { get; set; } = "";
        [JsonPropertyName("unit")] public string Unit { get; set; } = "";
        [JsonPropertyName("min")] public double Min { get; set; }
        [JsonPropertyName("max")] public double Max { get; set; }
    }

    public sealed class ZenerRangeDto
    {
        [JsonPropertyName("target_id")] public string TargetId { get; set; } = "";
        /// <summary>"LOAD", "INPUT", "LOAD_FROM_INPUT" veya "INPUT_FROM_LOAD".</summary>
        [JsonPropertyName("kind")] public string Kind { get; set; } = "LOAD";
        /// <summary>"RANGE" (ileri) veya "INVERSE" (ters problem).</summary>
        [JsonPropertyName("mode")] public string Mode { get; set; } = "RANGE";
        [JsonPropertyName("unique")] public bool Unique { get; set; }
        [JsonPropertyName("feasible")] public bool Feasible { get; set; } = true;
        [JsonPropertyName("given")] public ZenerRangeGivenDto? Given { get; set; }
        [JsonPropertyName("answer_id")] public string? AnswerId { get; set; }
        [JsonPropertyName("symbol")] public string Symbol { get; set; } = "";
        [JsonPropertyName("unit")] public string Unit { get; set; } = "";
        [JsonPropertyName("min")] public double? Min { get; set; }
        /// <summary>null → üst sınır yok (∞).</summary>
        [JsonPropertyName("max")] public double? Max { get; set; }
        [JsonPropertyName("plot_min")] public double? PlotMin { get; set; }
        [JsonPropertyName("plot_max")] public double? PlotMax { get; set; }
        [JsonPropertyName("current_value")] public double? CurrentValue { get; set; }
        [JsonPropertyName("current_inside")] public bool? CurrentInside { get; set; }
        [JsonPropertyName("steps")] public List<ZenerRangeStepDto> Steps { get; set; } = new();
        [JsonPropertyName("checks")] public List<ZenerRangeCheckDto> Checks { get; set; } = new();
        [JsonPropertyName("curve")] public ZenerRangeCurveDto? Curve { get; set; }
        [JsonPropertyName("x_label")] public string XLabel { get; set; } = "";
        [JsonPropertyName("y_label")] public string YLabel { get; set; } = "";

        [JsonIgnore] public bool IsInverse => string.Equals(Mode, "INVERSE", StringComparison.OrdinalIgnoreCase);
    }

    public sealed class WaveformIntervalDto
    {
        [JsonPropertyName("t_start")] public double TStart { get; set; }
        [JsonPropertyName("t_end")] public double TEnd { get; set; }
        [JsonPropertyName("state")] public string State { get; set; } = "";
    }

    public sealed class WaveformDiodeDto
    {
        [JsonPropertyName("id")] public string Id { get; set; } = "";
        [JsonPropertyName("intervals")] public List<WaveformIntervalDto> Intervals { get; set; } = new();
    }

    public sealed class WaveformBookFormulaDto
    {
        [JsonPropertyName("name")] public string Name { get; set; } = "";
        [JsonPropertyName("text")] public string Text { get; set; } = "";
        [JsonPropertyName("value")] public double Value { get; set; }
    }

    public sealed class WaveformLevelDto
    {
        [JsonPropertyName("v_in")] public double VIn { get; set; }
        [JsonPropertyName("v_out")] public double VOut { get; set; }
        [JsonPropertyName("states")] public Dictionary<string, string> States { get; set; } = new();
    }

    public sealed class WaveformClamperCheckDto
    {
        [JsonPropertyName("name")] public string Name { get; set; } = "";
        /// <summary>true: uygun, false: uymuyor, null: uygulanmaz.</summary>
        [JsonPropertyName("ok")] public bool? Ok { get; set; }
        [JsonPropertyName("text")] public string Text { get; set; } = "";
    }

    public sealed class WaveformClamperDto
    {
        /// <summary>İşaretli kondansatör gerilimi (+ ucu giriş tarafında iken pozitif).</summary>
        [JsonPropertyName("v_c")] public double VC { get; set; }
        /// <summary>"INPUT" veya "OUTPUT".</summary>
        [JsonPropertyName("v_c_plus_side")] public string VCPlusSide { get; set; } = "";
        /// <summary>Diyot iletimdeyken çıkış gerilimi V_O.</summary>
        [JsonPropertyName("v_k")] public double VK { get; set; }
        /// <summary>"TOP" veya "BOTTOM".</summary>
        [JsonPropertyName("pinned")] public string Pinned { get; set; } = "";
        /// <summary>"DOWN" veya "UP".</summary>
        [JsonPropertyName("shift")] public string Shift { get; set; } = "";
        [JsonPropertyName("input_swing")] public double InputSwing { get; set; }
        [JsonPropertyName("output_swing")] public double OutputSwing { get; set; }
        [JsonPropertyName("checks")] public List<WaveformClamperCheckDto> Checks { get; set; } = new();
        [JsonPropertyName("tau")] public double Tau { get; set; }
        [JsonPropertyName("period")] public double Period { get; set; }
        [JsonPropertyName("rc_note")] public string? RcNote { get; set; }
    }

    public sealed class WaveformFilterBookDto
    {
        [JsonPropertyName("v_r")] public double VR { get; set; }
        [JsonPropertyName("v_dc")] public double VDc { get; set; }
        [JsonPropertyName("rf")] public double Rf { get; set; }
        [JsonPropertyName("ratio")] public double Ratio { get; set; }
        [JsonPropertyName("within_10pct")] public bool Within10Pct { get; set; }
    }

    public sealed class WaveformFilterDto
    {
        [JsonPropertyName("capacitor_id")] public string CapacitorId { get; set; } = "";
        [JsonPropertyName("load_id")] public string LoadId { get; set; } = "";
        [JsonPropertyName("c")] public double C { get; set; }
        [JsonPropertyName("r_l")] public double RL { get; set; }
        [JsonPropertyName("tau")] public double Tau { get; set; }
        [JsonPropertyName("ripple_frequency")] public double RippleFrequency { get; set; }
        [JsonPropertyName("drop")] public double Drop { get; set; }
        [JsonPropertyName("v_peak")] public double VPeak { get; set; }
        [JsonPropertyName("v_max")] public double VMax { get; set; }
        [JsonPropertyName("v_min")] public double VMin { get; set; }
        [JsonPropertyName("v_r")] public double VR { get; set; }
        [JsonPropertyName("v_dc")] public double VDc { get; set; }
        [JsonPropertyName("rf")] public double Rf { get; set; }
        /// <summary>Diyotların dalgalılık periyodu içindeki iletim oranı (0…1).</summary>
        [JsonPropertyName("conduction_ratio")] public double ConductionRatio { get; set; }
        [JsonPropertyName("book")] public WaveformFilterBookDto? Book { get; set; }
    }

    public sealed class WaveformResultDto
    {
        [JsonPropertyName("source_id")] public string SourceId { get; set; } = "";
        [JsonPropertyName("shape")] public string Shape { get; set; } = "";
        [JsonPropertyName("frequency")] public double Frequency { get; set; }
        [JsonPropertyName("period")] public double Period { get; set; }
        [JsonPropertyName("output_id")] public string OutputId { get; set; } = "";
        [JsonPropertyName("output_label")] public string OutputLabel { get; set; } = "";
        [JsonPropertyName("t")] public List<double> T { get; set; } = new();
        [JsonPropertyName("v_in")] public List<double> VIn { get; set; } = new();
        [JsonPropertyName("v_out")] public List<double> VOut { get; set; } = new();
        [JsonPropertyName("diodes")] public List<WaveformDiodeDto> Diodes { get; set; } = new();
        [JsonPropertyName("v_out_max")] public double VOutMax { get; set; }
        [JsonPropertyName("v_out_min")] public double VOutMin { get; set; }
        [JsonPropertyName("v_dc_numeric")] public double VDcNumeric { get; set; }
        [JsonPropertyName("book_formula")] public WaveformBookFormulaDto? BookFormula { get; set; }
        [JsonPropertyName("conduction_angle_deg")] public double? ConductionAngleDeg { get; set; }
        [JsonPropertyName("levels")] public List<WaveformLevelDto>? Levels { get; set; }
        [JsonPropertyName("clamper")] public WaveformClamperDto? Clamper { get; set; }
        [JsonPropertyName("filter")] public WaveformFilterDto? Filter { get; set; }
    }

    public sealed class AnalysisResponseDto
    {
        /// <summary>"success" veya "warning".</summary>
        [JsonPropertyName("status")] public string Status { get; set; } = "";
        [JsonPropertyName("mode")] public string Mode { get; set; } = "";
        [JsonPropertyName("analysis_type")] public string AnalysisType { get; set; } = "";
        [JsonPropertyName("results")] public AnalysisResultsDto Results { get; set; } = new();
        [JsonPropertyName("solution_steps")] public List<SolutionStepDto> SolutionSteps { get; set; } = new();
        /// <summary>Hata/uyarı mesajları. '⚠' ile başlayanlar ciddi, 'ℹ' bilgilendirme.</summary>
        [JsonPropertyName("errors")] public List<string> Errors { get; set; } = new();
        [JsonPropertyName("warnings")] public List<string> Warnings { get; set; } = new();
        [JsonPropertyName("transient")] public TransientAnalysisDto? Transient { get; set; }
        [JsonPropertyName("power_summary")] public PowerSummaryDto? PowerSummary { get; set; }
        [JsonPropertyName("resonance")] public ResonanceDto? Resonance { get; set; }
        [JsonPropertyName("transformer")] public TransformerResultDto? Transformer { get; set; }
        [JsonPropertyName("three_phase")] public ThreePhaseResultDto? ThreePhase { get; set; }
        [JsonPropertyName("wattmeters")] public List<WattmeterResultDto>? Wattmeters { get; set; }
        [JsonPropertyName("diodes")] public List<DiodeResultDto>? Diodes { get; set; }
        [JsonPropertyName("zener_range")] public ZenerRangeDto? ZenerRange { get; set; }
        [JsonPropertyName("waveform")] public WaveformResultDto? Waveform { get; set; }
        [JsonPropertyName("load_line")] public LoadLineDto? LoadLine { get; set; }

        [JsonIgnore] public TransformerResultDto? TransformerResult => Transformer ?? Results?.Transformer;
        [JsonIgnore] public ThreePhaseResultDto? ThreePhaseResult => ThreePhase ?? Results?.ThreePhase;
        [JsonIgnore] public List<WattmeterResultDto>? WattmeterResults => Wattmeters ?? Results?.Wattmeters;
        [JsonIgnore] public List<DiodeResultDto>? DiodeResults => Diodes ?? Results?.Diodes;
        [JsonIgnore] public ZenerRangeDto? ZenerRangeResult => ZenerRange ?? Results?.ZenerRange;
        [JsonIgnore] public WaveformResultDto? WaveformResult => Waveform ?? Results?.Waveform;
        [JsonIgnore] public LoadLineDto? LoadLineResult => LoadLine ?? Results?.LoadLine;
    }

    public sealed class HealthDto
    {
        [JsonPropertyName("status")] public string Status { get; set; } = "";
        [JsonPropertyName("service")] public string Service { get; set; } = "";
        [JsonPropertyName("version")] public string Version { get; set; } = "";
    }

    // ═══════════════════════════════════════════════════════
    //  GÖRÜNTÜLEME YARDIMCILARI
    // ═══════════════════════════════════════════════════════

    /// <summary>
    /// Eleman akımını öğrencinin beklediği biçimde gösterir.
    ///
    /// Çözücü tüm elemanlar için pasif işaret kuralını kullanır: akım
    /// (+) pinden (−) pine doğru pozitiftir. Bu yüzden güç veren bir kaynak
    /// "−4 mA (1→0)" çıkar — doğru ama kafa karıştırıcı.
    ///   DC: değer negatifse yön ters çevrilir → "4 mA (0→1)" (gerçek akış yönü)
    ///   AC: kaynaklarda kaynağın VERDİĞİ akım gösterilir (fazör −1 ile çarpılır,
    ///       yön ters çevrilir); pasif elemanlarda referans yön korunur.
    /// </summary>
    public static class CurrentDisplay
    {
        public static (string Value, string Direction) Format(string elementId, ElementCurrentDto current)
        {
            var (value, direction) = Normalize(elementId, current);
            return (EngFormat.Format(value, current.Unit), direction);
        }

        /// <summary>Akımı, yönü gerçekte aktığı tarafa çevrilmiş olarak verir.</summary>
        public static (ResultValue Value, string Direction) Normalize(string elementId, ElementCurrentDto current)
        {
            var value = current.Value;
            string direction = current.Direction ?? "";
            string[] ends = direction.Split('→');
            bool canReverse = ends.Length == 2;
            // Gerilim kaynakları ("V", "VAC") ve orta uçlu trafo ("T") AC'de pasif işaret kuralıyla
            // döndüğünden verilen akımı göstermek için yön ve fazör ters çevrilir; akım kaynakları
            // ("I", "IAC") zaten verilen yönde +değerle gelir.
            bool isSource = elementId.StartsWith("V", StringComparison.OrdinalIgnoreCase)
                         || elementId.StartsWith("T", StringComparison.OrdinalIgnoreCase);

            bool reverse = canReverse && (value.IsComplex ? isSource : value.Real < 0);
            if (reverse)
            {
                direction = $"{ends[1]}→{ends[0]}";
                value = value.IsComplex
                    ? new ResultValue { Real = -value.Real, Imaginary = -value.Imaginary, IsComplex = true }
                    : ResultValue.FromReal(-value.Real);
            }
            return (value, direction);
        }
    }

    /// <summary>
    /// Sayıları mühendislik notasyonunda gösterir: 0.004 A → "4 mA", −0.004 A → "−4 mA" (Unicode eksi).
    /// Yalnız gösterim içindir; çıktısı hiçbir yerde sayıya geri ayrıştırılmaz.
    /// </summary>
    public static class EngFormat
    {
        private static readonly (double Scale, string Prefix)[] Prefixes =
        {
            (1e9, "G"), (1e6, "M"), (1e3, "k"), (1, ""),
            (1e-3, "m"), (1e-6, "µ"), (1e-9, "n"), (1e-12, "p"),
        };

        public static string Format(double value, string unit, int significant = 4)
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
                return $"— {unit}";
            if (Math.Abs(value) < 1e-15)
                return $"0 {unit}";
            var (scale, prefix) = PrefixFor(Math.Abs(value));
            return $"{Number(value / scale, significant)} {prefix}{unit}";
        }

        /// <summary>
        /// Aynı satırda yan yana duran değerleri TEK önekle yazar (kitaplardaki gibi):
        /// (1979 W, 194,6 VAR, 1988 VA) → "1,979 kW", "0,1946 kVAR", "1,988 kVA".
        /// Önek en büyük değere göre seçilir; sıfır ve geçersiz değerler tek başına yazılır.
        /// </summary>
        public static string[] FormatGroup(IReadOnlyList<double> values, IReadOnlyList<string> units, int significant = 4)
        {
            double max = 0;
            foreach (var v in values)
            {
                if (!double.IsNaN(v) && !double.IsInfinity(v))
                    max = Math.Max(max, Math.Abs(v));
            }
            var result = new string[values.Count];
            if (max < 1e-15)
            {
                for (int i = 0; i < values.Count; i++)
                    result[i] = Format(values[i], units[i], significant);
                return result;
            }
            var (scale, prefix) = PrefixFor(max);
            for (int i = 0; i < values.Count; i++)
            {
                double v = values[i];
                result[i] = double.IsNaN(v) || double.IsInfinity(v) || Math.Abs(v) < 1e-15
                    ? Format(v, units[i], significant)
                    : $"{Number(v / scale, significant)} {prefix}{units[i]}";
            }
            return result;
        }

        /// <summary>DC: "8 V"; AC: "95.3∠7.984° mA" (kutupsal — öğrenci genlik/faz okur).</summary>
        public static string Format(ResultValue v, string unit)
        {
            if (!v.IsComplex)
                return Format(v.Real, unit);
            double mag = v.Magnitude;
            if (mag < 1e-15)
                return $"0 {unit}";
            var (scale, prefix) = PrefixFor(mag);
            return $"{Number(mag / scale, 4)}∠{Number(v.PhaseDegrees, 4)}° {prefix}{unit}";
        }

        private static (double Scale, string Prefix) PrefixFor(double abs)
        {
            foreach (var (scale, prefix) in Prefixes)
            {
                // 0.9995: 999.96 mA gibi değerlerin "1000 mA" yerine "1 A" olması için
                if (abs >= scale * 0.9995)
                    return (scale, prefix);
            }
            return (1e-12, "p");
        }

        /// <summary>Öğrencinin gördüğü sayı: ondalık virgülü, eksi işareti Unicode "−" (ekranda ve kâğıtta aynı).</summary>
        private static string Number(double x, int significant)
        {
            string s = x.ToString("G" + significant, TurkishNumber.Culture);
            if (s.Contains('E'))
                s = x.ToString("0.###", TurkishNumber.Culture);
            return TurkishNumber.DisplayMinus(s);
        }
    }

    /// <summary>
    /// Geçici durum analitik eğri hesaplayıcısı.
    ///   t &lt; 0: before (sabit)
    ///   t ≥ 0: final + (start − final) · e^(−t/τ)
    /// </summary>
    public static class TransientCurveCalculator
    {
        public static double Evaluate(double before, double start, double finalVal, double tau, double t)
        {
            if (t < 0) return before;
            if (tau <= 0) return finalVal;
            return finalVal + (start - finalVal) * Math.Exp(-t / tau);
        }
    }
}
