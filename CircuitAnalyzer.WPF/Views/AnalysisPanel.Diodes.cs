// AnalysisPanel — Diyot ve Zener durum/gerilim biçimlendirme yardımcıları.

using System;
using CircuitAnalyzer.WPF.Models;
using CircuitAnalyzer.WPF.Services;

namespace CircuitAnalyzer.WPF.Views;

public partial class AnalysisPanel
{
    internal static string FormatDiodeModel(string? model) => (model ?? "").Trim().ToUpperInvariant() switch
    {
        "SI"       => "Si",
        "GE"       => "Ge",
        "IDEAL"    => "İdeal",
        "ZENER"    => "Zener",
        "LED"      => "LED",
        "IRLED"    => "IR LED",
        "SCHOTTKY" => "Schottky",
        "CUSTOM"   => "özel",
        "PHOTO"    => "foto diyot",
        var m when !string.IsNullOrEmpty(m) => model!.Trim(),
        _ => "Si",
    };

    /// <summary>
    /// Diyot sonucunun model açıklaması: renkli LED, IR LED, Schottky, özel, foto diyot (aydınlık/karanlık)
    /// ve varsa I_FM sınırını tek hücrede gösterir.
    /// </summary>
    internal static string FormatDiodeModel(DiodeResultDto diode)
    {
        string code = (diode.Model ?? "").Trim().ToUpperInvariant();
        string baseName = code switch
        {
            "LED" => Diode.TryParseLedColor(diode.Color, out var color)
                ? $"{Diode.LedPreset(color).TurkishName} LED"
                : "LED",
            "PHOTO" => diode.Light.HasValue
                ? (diode.Light.Value ? "foto diyot (aydınlık)" : "foto diyot (karanlık)")
                : "foto diyot",
            _ => FormatDiodeModel(diode.Model),
        };

        if (code is "LED" or "IRLED" or "SCHOTTKY" or "CUSTOM" && diode.IFm is { } ifm && ifm > 0)
            return $"{baseName} (I_FM {EngFormat.Format(ifm, "A")})";

        return baseName;
    }

    internal static string FormatDiodeState(string? state) => (state ?? "").Trim().ToUpperInvariant() switch
    {
        "ON" => "iletimde",
        "ZENER" => "ters iletimde (V_Z)",
        "OFF" => "yalıtımda",
        _ => state?.Trim() ?? "",
    };

    /// <summary>Modele özgü durum yazısı (LED yanıyor/sönük, IR görünmez ışık, foto diyot aydınlık).</summary>
    internal static string FormatDiodeState(string? model, string? state)
    {
        string m = (model ?? "").Trim().ToUpperInvariant();
        string s = (state ?? "").Trim().ToUpperInvariant();
        return (m, s) switch
        {
            ("LED", "ON")      => "yanıyor",
            ("LED", "OFF")     => "sönük (yalıtımda)",
            ("IRLED", "ON")    => "iletimde (görünmez ışık)",
            ("PHOTO", "ZENER") => "aydınlık: ters iletimde",
            ("PHOTO", "OFF")   => "yalıtımda",
            _                  => FormatDiodeState(state),
        };
    }

    internal static string FormatDiodeLine(DiodeResultDto diode)
    {
        bool isZener = string.Equals(diode.Model?.Trim(), "ZENER", StringComparison.OrdinalIgnoreCase);
        string model = isZener && diode.Vz.HasValue
            ? $"Zener, V_Z = {FormatDiodeVoltage(diode.Vz.Value)}"
            : FormatDiodeModel(diode);
        string state = FormatDiodeState(diode.Model, diode.State);
        string vAk = FormatDiodeVoltage(diode.VAk);
        string current = EngFormat.Format(diode.I, "A");
        string currentSymbol = isZener ? "I_Z" : "I";
        return $"{diode.Id} ({model}): {state} · V_AK = {vAk} · {currentSymbol} = {current}";
    }

    /// <summary>
    /// Diyot gerilimi kitaptaki gibi volt olarak: 0,7 V (700 mV değil), 4,3 V, −8 V.
    /// 1 mV altı ve 1000 V üstü değerler olağan önekli biçimde kalır.
    /// </summary>
    internal static string FormatDiodeVoltage(double v)
    {
        double a = Math.Abs(v);
        if (a < 1e-3 || a >= 1000 || double.IsNaN(v))
            return EngFormat.Format(v, "V");
        string s = a.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture).Replace('.', ',');
        return (v < 0 ? "−" : "") + s + " V";
    }
}
