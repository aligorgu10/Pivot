using GameBooster.Helpers;
using GameBooster.Models;
using GameBooster.Services;

namespace GameBooster.Views;

/// <summary>"Hızlı ekle" bölümündeki hazır çözünürlük kutucuğu.</summary>
public sealed class PresetItem
{
    public PresetItem(int width, int height, string label, bool inList, bool added, string? customProblem = null)
    {
        CustomProblem = customProblem;
        Width = width;
        Height = height;
        Label = label;
        InList = inList;
        Added = added;
    }

    public int Width { get; }
    public int Height { get; }
    public string Label { get; }
    /// <summary>Monitörün kendi listesinde var mı? Yoksa NVIDIA ile oluşturulur.</summary>
    public bool InList { get; }
    /// <summary>Bu boyutta bir profil zaten var mı?</summary>
    public bool Added { get; }

    /// <summary>Listede olmayanlar için: NVIDIA özel çözünürlük kullanılamıyorsa sebebi.</summary>
    public string? CustomProblem { get; }
    private bool Blocked => !InList && CustomProblem != null;

    public bool CanAdd => !Added && !Blocked;
    public string SizeText => $"{Width} × {Height}";
    public string Badge => Added ? "✓ PROFİLLERİNDE" : InList ? "LİSTEDE VAR" : Blocked ? "SADECE NVIDIA" : "NVIDIA İLE";
    public System.Windows.Media.Brush? BadgeBrush => (System.Windows.Media.Brush?)System.Windows.Application.Current.TryFindResource(
        Added ? "SuccessBrush" : InList || Blocked ? "TextMutedBrush" : "AccentBrush");
    public string ToolTip => Added ? "Bu çözünürlük zaten profillerinde var"
        : InList ? "Tıkla: profillerine ekle"
        : Blocked ? $"Monitörün listesinde yok. {CustomProblem}."
        : "Monitörün listesinde yok. Tıkla: profillerine ekle; ilk kullandığında NVIDIA ile oluşturulur.";
}

/// <summary>Profil listesindeki bir kart.</summary>
public sealed class ProfileItem : ObservableObject
{
    public ProfileItem(ResolutionProfile profile, bool needsScaling)
    {
        Profile = profile;
        NeedsScaling = needsScaling;
    }

    public ResolutionProfile Profile { get; }
    public DisplayMode Mode => new(Profile.Width, Profile.Height, Profile.Hz);
    public string Name => Profile.Name;
    public string ModeText => Mode.ToString();

    /// <summary>Monitörün oranından farklı mı? (Sadece o zaman Gerdir/Siyah boşluk seçeneği gösterilir.)</summary>
    public bool NeedsScaling { get; }
    public bool IsNativeAspect => !NeedsScaling;

    /// <summary>true: bütün ekrana gerdir, false: siyah boşluk bırak.</summary>
    public bool Stretch
    {
        get => Profile.Stretch;
        set
        {
            if (Profile.Stretch == value) return;
            Profile.Stretch = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ScalingText));
        }
    }

    public string ScalingText => Stretch ? "Gerdir (tam ekran)" : "Siyah boşluk";

    private bool _isActive;
    /// <summary>Ekran şu an bu profilin çözünürlüğünde mi?</summary>
    public bool IsActive { get => _isActive; set => Set(ref _isActive, value); }
}
