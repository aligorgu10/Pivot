using System.Text.Json;
using GameBooster.Models;

namespace GameBooster.Services.Tweaks;

/// <summary>Sadece birkaç kayıt defteri değerini değiştiren ayarlar için ortak temel.</summary>
public abstract class RegistryTweak : ITweak
{
    public abstract string Id { get; }
    public abstract string Title { get; }
    public abstract string Description { get; }
    protected abstract (string Key, string Name, int Value)[] Values { get; }
    protected abstract string AppliedMessage { get; }
    protected abstract string RevertedMessage { get; }

    public TweakResult Apply(PerformanceSettings settings)
    {
        var backups = Values.Select(v => RegistryHelper.Read(v.Key, v.Name)).ToList();
        try
        {
            foreach (var v in Values) RegistryHelper.SetDword(v.Key, v.Name, v.Value);
        }
        catch
        {
            // Yarıda kaldıysa yapılanları geri al
            foreach (var b in backups) try { RegistryHelper.Restore(b); } catch { }
            throw;
        }
        return new TweakResult(JsonSerializer.Serialize(backups), AppliedMessage);
    }

    public string Revert(string backup, PerformanceSettings settings)
    {
        foreach (var b in JsonSerializer.Deserialize<List<RegBackup>>(backup) ?? new())
            RegistryHelper.Restore(b);
        return RevertedMessage;
    }
}

public sealed class GameModeTweak : RegistryTweak
{
    public override string Id => "gamemode";
    public override string Title => "Windows Oyun Modu";
    public override string Description =>
        "Oyun oynarken Windows arka plan işlerini (ör. güncelleme yüklemelerini) erteler ve oyuna öncelik verir.";

    protected override (string, string, int)[] Values =>
    [
        (@"Software\Microsoft\GameBar", "AutoGameModeEnabled", 1),
        (@"Software\Microsoft\GameBar", "AllowAutoGameMode", 1),
    ];

    protected override string AppliedMessage => "Windows Oyun Modu açıldı";
    protected override string RevertedMessage => "Windows Oyun Modu eski ayarına döndü";
}

public sealed class GameDvrTweak : RegistryTweak
{
    public override string Id => "gamedvr";
    public override string Title => "Xbox Game Bar arka plan kaydı";
    public override string Description =>
        "Oyunun son dakikalarını sürekli kaydeden özelliği (Game DVR) kapatır. Bu kayıt arka planda GPU ve disk kullanır.";

    protected override (string, string, int)[] Values =>
    [
        (@"System\GameConfigStore", "GameDVR_Enabled", 0),
        (@"Software\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled", 0),
        (@"Software\Microsoft\Windows\CurrentVersion\GameDVR", "HistoricalCaptureEnabled", 0),
    ];

    protected override string AppliedMessage => "Arka plan kaydı (Game DVR) kapatıldı";
    protected override string RevertedMessage => "Arka plan kaydı eski ayarına döndü";
}
