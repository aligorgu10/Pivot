using GameBooster.Helpers;
using GameBooster.Models;

namespace GameBooster.Views;

/// <summary>Hazır crosshair'ler (program içinde sabit, dosyaya yazılmaz).</summary>
public static class CrosshairPresets
{
    public static IReadOnlyList<CrosshairSpec> All { get; } = new List<CrosshairSpec>
    {
        new() { Name = "Klasik Artı",    Shape = CrosshairShape.Cross,  Color = "#00FF00", Size = 6, Thickness = 2, Gap = 3 },
        new() { Name = "Küçük Nokta",    Shape = CrosshairShape.Dot,    Color = "#00FFFF", Size = 4 },
        new() { Name = "Daire",          Shape = CrosshairShape.Circle, Color = "#FFFFFF", Size = 10, Thickness = 2, CenterDot = true },
        new() { Name = "T Şeklinde",     Shape = CrosshairShape.T,      Color = "#00FFFF", Size = 7, Thickness = 2, Gap = 3 },
        new() { Name = "Kalın Artı",     Shape = CrosshairShape.Cross,  Color = "#FFFF00", Size = 8, Thickness = 4, Gap = 4 },
        new() { Name = "Artı + Nokta",   Shape = CrosshairShape.Cross,  Color = "#FF00FF", Size = 5, Thickness = 2, Gap = 4, CenterDot = true },
        new() { Name = "İnce Artı",      Shape = CrosshairShape.Cross,  Color = "#FFFFFF", Size = 4, Thickness = 1, Gap = 2, Outline = false },
        new() { Name = "Boşluksuz Artı", Shape = CrosshairShape.Cross,  Color = "#ADFF2F", Size = 7, Thickness = 2, Gap = 0 },
        new() { Name = "Büyük Nokta",    Shape = CrosshairShape.Dot,    Color = "#FF3B3B", Size = 7 },
        new() { Name = "Uzun Artı",      Shape = CrosshairShape.Cross,  Color = "#00FF00", Size = 12, Thickness = 2, Gap = 6, Opacity = 80 },
    };

    /// <summary>Renk seçenekleri (ad, renk).</summary>
    public static IReadOnlyList<(string Name, string Hex)> Colors { get; } = new[]
    {
        ("Beyaz", "#FFFFFF"), ("Yeşil", "#00FF00"), ("Sarı-yeşil", "#ADFF2F"), ("Sarı", "#FFFF00"),
        ("Camgöbeği", "#00FFFF"), ("Pembe", "#FF00FF"), ("Kırmızı", "#FF3B3B"), ("Turuncu", "#FF9900"),
    };
}

/// <summary>Hazır veya kaydedilmiş crosshair kartı.</summary>
public sealed class CrosshairItem : ObservableObject
{
    public CrosshairItem(CrosshairSpec spec, bool canDelete)
    {
        Spec = spec;
        CanDelete = canDelete;
    }

    public CrosshairSpec Spec { get; }
    public string Name => Spec.Name;
    public bool CanDelete { get; }

    private bool _isActive;
    public bool IsActive { get => _isActive; set => Set(ref _isActive, value); }
}
