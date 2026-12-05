using GameBooster.Helpers;
using GameBooster.Services.Tweaks;

namespace GameBooster.Views;

/// <summary>Yavaşlatılan uygulamalar listesinin bir satırı (aynı addaki işlemler tek satırda).</summary>
public sealed record ThrottledAppItem(string Name, int Count)
{
    public string Detail => Count == 1 ? "" : $"{Count} işlem";
}

/// <summary>Oyun Modu sayfasındaki "Oyun Modu açılınca" listesinin bir satırı.</summary>
public sealed class TweakItem : ObservableObject
{
    public TweakItem(ITweak tweak) => Tweak = tweak;

    public ITweak Tweak { get; }
    public string Title => Tweak.Title;
    public string Description => Tweak.Description;

    /// <summary>Segoe Fluent Icons simgesi (başlığa göre).</summary>
    public string Icon =>
        Title.Contains("Güç", StringComparison.OrdinalIgnoreCase) ? "\uE945" :          // şimşek
        Title.Contains("Game Bar", StringComparison.OrdinalIgnoreCase) ? "\uE714" :     // kamera
        Title.Contains("yavaşlat", StringComparison.OrdinalIgnoreCase) ? "\uEC0A" :     // yaprak (verimlilik)
        Title.Contains("Oyun Modu", StringComparison.OrdinalIgnoreCase) ? "\uE7FC" :    // oyun kumandası
        "\uE713";                                                                        // ayar

    private bool _isApplied;
    public bool IsApplied { get => _isApplied; set => Set(ref _isApplied, value); }
}
