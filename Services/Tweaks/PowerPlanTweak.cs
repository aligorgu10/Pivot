using System.Diagnostics;
using System.Text.RegularExpressions;
using GameBooster.Models;

namespace GameBooster.Services.Tweaks;

/// <summary>Windows'un kendi powercfg aracıyla güç planını değiştirir.</summary>
public sealed class PowerPlanTweak : ITweak
{
    private const string HighPerformance = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c";
    private static readonly Regex GuidRx =
        new(@"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}");

    public string Id => "powerplan";
    public string Title => "Güç planı: Yüksek Performans";
    public string Description =>
        "İşlemcinin enerji tasarrufu için yavaşlamasını engeller. Dizüstünde pil daha çabuk biter.";

    public TweakResult Apply(PerformanceSettings settings)
    {
        var original = GetActive() ?? throw new InvalidOperationException("Etkin güç planı okunamadı");

        // Bazı bilgisayarlarda Yüksek Performans planı gizlidir; o zaman Windows'un şablonundan bir kopyası oluşturulur.
        var target = FindOrCreate(HighPerformance, ListSchemes(), settings)
                     ?? throw new InvalidOperationException("Yüksek Performans planı bulunamadı veya oluşturulamadı");

        Run($"/setactive {target}");
        if (GetActive() != target)
            throw new InvalidOperationException("Yüksek Performans planı etkinleştirilemedi (bu cihaz desteklemiyor olabilir)");

        return new TweakResult(original, "Güç planı: Yüksek Performans");
    }

    public string Revert(string backup, PerformanceSettings settings)
    {
        if (!GuidRx.IsMatch(backup)) throw new InvalidOperationException("Kayıtlı güç planı geçersiz");
        Run($"/setactive {backup}");
        if (GetActive() != backup.ToLowerInvariant())
            throw new InvalidOperationException("Eski güç planı etkinleştirilemedi");
        return "Güç planı eski haline döndü";
    }

    /// <summary>Plan zaten varsa onu, daha önce bizim kopyaladığımız varsa onu döndürür; yoksa yeni kopya oluşturur.</summary>
    private static string? FindOrCreate(string source, HashSet<string> existing, PerformanceSettings settings)
    {
        if (existing.Contains(source)) return source;
        if (settings.CreatedPowerSchemes.TryGetValue(source, out var created) && existing.Contains(created)) return created;

        var (code, output) = Run($"/duplicatescheme {source}");
        var match = GuidRx.Match(output);
        if (code != 0 || !match.Success) return null;

        var guid = match.Value.ToLowerInvariant();
        settings.CreatedPowerSchemes[source] = guid;
        return guid;
    }

    private static string? GetActive()
    {
        var m = GuidRx.Match(Run("/getactivescheme").Output);
        return m.Success ? m.Value.ToLowerInvariant() : null;
    }

    private static HashSet<string> ListSchemes() =>
        GuidRx.Matches(Run("/list").Output).Select(m => m.Value.ToLowerInvariant()).ToHashSet();

    private static (int Code, string Output) Run(string args)
    {
        var psi = new ProcessStartInfo("powercfg.exe", args)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            CreateNoWindow = true
        };
        using var p = Process.Start(psi)!;
        var output = p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        return (p.ExitCode, output);
    }
}
