namespace GameBooster.Models;

/// <summary>
/// Uygulamanın tüm ayarları. %AppData%\Pivot\settings.json dosyasına kaydedilir.
/// Yeni sekmeler eklendikçe buraya yeni bölümler eklenecek.
/// </summary>
public class AppSettings
{
    public GeneralSettings General { get; set; } = new();
    public HotkeySettings Hotkeys { get; set; } = new();
    public PerformanceSettings Performance { get; set; } = new();
    public ResolutionSettings Resolution { get; set; } = new();
    public ColorSettings Color { get; set; } = new();
    public EyeSettings Eye { get; set; } = new();
    public CrosshairSettings Crosshair { get; set; } = new();
    public VoiceSettings Voice { get; set; } = new();
    public ProfileSettings Profiles { get; set; } = new();
    public GameRulesSettings Games { get; set; } = new();
    public InputSettings Input { get; set; } = new();
    public NetworkSettings Network { get; set; } = new();
}

// ===================== Oyunlar (otomatik profil) =====================

public class GameRulesSettings
{
    /// <summary>Oyun açılınca profili kendiliğinden yükle.</summary>
    public bool Enabled { get; set; } = true;
    /// <summary>Oyun kapanınca önceki ayarlara dön.</summary>
    public bool RevertOnExit { get; set; } = true;
    public List<GameRule> Rules { get; set; } = new();
}

/// <summary>Bir oyun → profil eşlemesi. Oyun SADECE işlem adıyla tanınır (oyuna hiç bağlanılmaz).</summary>
public class GameRule
{
    public string Name { get; set; } = "";
    /// <summary>İşlem adları (.exe olmadan). Biri çalışıyorsa oyun açık sayılır.</summary>
    public List<string> Processes { get; set; } = new();
    /// <summary>Yüklenecek profilin adı (Profiller sayfasından).</summary>
    public string? Profile { get; set; }
    public bool Enabled { get; set; } = true;
}

// ===================== Fare ve klavye =====================

public class InputSettings
{
    /// <summary>Pivot ilk değişikliği yapmadan önceki Windows ayarları ("Eski haline döndür" için).</summary>
    public InputSnapshot? Original { get; set; }
}

public class InputSnapshot
{
    public int[] Mouse { get; set; } = { 6, 10, 1 };
    public int MouseSpeed { get; set; } = 10;
    public uint StickyFlags { get; set; }
    public uint FilterFlags { get; set; }
    public uint ToggleFlags { get; set; }
    public int KeyDelay { get; set; } = 1;
    public int KeySpeed { get; set; } = 31;
    /// <summary>null: kayıt defterinde değer yoktu (Windows varsayılanı).</summary>
    public int? Ducking { get; set; }
}

// ===================== Ağ testi =====================

public class NetworkSettings
{
    /// <summary>Kullanıcının eklediği ek hedef (ör. bir oyun sunucusu adresi).</summary>
    public string? CustomHost { get; set; }
}

// ===================== Profiller =====================

public class ProfileSettings
{
    public List<SetupProfile> Items { get; set; } = new();
    /// <summary>En son yüklenen veya kaydedilen profilin adı.</summary>
    public string? Active { get; set; }
}

/// <summary>
/// Tüm kurulumun bir anlık görüntüsü (Vizor'daki profil gibi, ama sadece görüntü değil):
/// her bölüm isteğe bağlıdır; Include… false ise yüklerken o bölüme dokunulmaz.
/// </summary>
public class SetupProfile
{
    public string Name { get; set; } = "";
    public DateTime Saved { get; set; } = DateTime.Now;

    public bool IncludeColor { get; set; } = true;
    public bool FilterOn { get; set; } = true;
    /// <summary>null: program renklere hiç dokunmamıştı (NVIDIA ayarları).</summary>
    public ColorProfile? Color { get; set; }
    public string? ColorName { get; set; }

    public bool IncludeEye { get; set; } = true;
    public bool EyeOn { get; set; }
    public int EyeStrength { get; set; } = 40;

    public bool IncludeCrosshair { get; set; } = true;
    public bool CrosshairOn { get; set; }
    public CrosshairSpec? Crosshair { get; set; }

    public bool IncludeVoice { get; set; } = true;
    public bool VoiceOn { get; set; }
    public int Crackle { get; set; }
    public int Bass { get; set; }

    public bool IncludeBoost { get; set; } = true;
    public bool BoostOn { get; set; }

    public bool IncludeResolution { get; set; }
    public ResolutionProfile? Resolution { get; set; }
}

// ===================== Genel / Görünüm =====================

public class GeneralSettings
{
    /// <summary>İlk açılıştaki "Bilgisayarın tanındı" penceresi gösterildi mi?</summary>
    public bool WelcomeShown { get; set; }

    /// <summary>Tema anahtarı (ThemeService.Themes).</summary>
    public string Theme { get; set; } = "purple";
    /// <summary>Pivot penceresinde kar yağışı (sadece kendi penceremizde).</summary>
    public bool Snow { get; set; }
    /// <summary>Kar yoğunluğu: 1 az, 2 orta, 3 çok.</summary>
    public int SnowAmount { get; set; } = 2;
    /// <summary>Windows açılınca başla (HKCU Run kaydı).</summary>
    public bool Autostart { get; set; }
    /// <summary>Pencere kapatılınca programı kapatma, saatin yanına (tepsiye) küçült.</summary>
    public bool CloseToTray { get; set; } = true;
    /// <summary>Windows ile başlarken pencereyi gösterme, sadece tepsi simgesi.</summary>
    public bool StartHidden { get; set; } = true;
    /// <summary>Pencere her zaman diğer pencerelerin üstünde.</summary>
    public bool Topmost { get; set; }
    /// <summary>Uygulama sesleri (tıklama, açma, kapama).</summary>
    public bool UiSounds { get; set; } = true;
    /// <summary>0-100</summary>
    public int UiSoundVolume { get; set; } = 50;
    /// <summary>Açılışta GitHub'da yeni sürüm var mı diye bak.</summary>
    public bool CheckUpdates { get; set; } = true;
    /// <summary>Son açık sayfa.</summary>
    public string LastPage { get; set; } = "GameMode";
}

/// <summary>Kısayol tuşları. Crosshair'in kısayolu eski sürümle uyum için CrosshairSettings.Hotkey'de durur.</summary>
public class HotkeySettings
{
    public string Filter { get; set; } = "F9";
    public string Eye { get; set; } = "F10";
    public string Voice { get; set; } = "F6";
}

// ===================== Göz koruma =====================

public class EyeSettings
{
    public bool Enabled { get; set; }
    /// <summary>0-100. 0 = etkisiz (6500 K), 100 = çok sıcak (2700 K).</summary>
    public int Strength { get; set; } = 40;
    /// <summary>Belirli saatlerde kendiliğinden aç/kapat.</summary>
    public bool Schedule { get; set; }
    /// <summary>"HH:mm"</summary>
    public string From { get; set; } = "21:00";
    public string To { get; set; } = "07:00";
}

// ===================== Ses =====================

public class VoiceSettings
{
    /// <summary>Windows ses aygıtı kimlikleri (boşsa varsayılan / CABLE Input otomatik seçilir).</summary>
    public string? InputId { get; set; }
    public string? OutputId { get; set; }
    /// <summary>0-100</summary>
    public int Crackle { get; set; } = 35;
    /// <summary>0-100</summary>
    public int Bass { get; set; } = 30;
    /// <summary>Kendi sesini kulaklıktan duy.</summary>
    public bool Monitor { get; set; }
    /// <summary>Ses değiştirici açık mı? (Program açılınca tekrar açılır.)</summary>
    public bool Enabled { get; set; }

    public string? TtsVoice { get; set; }
    /// <summary>-10..10</summary>
    public int TtsRate { get; set; }
    /// <summary>Seslendirmeyi kulaklıktan da duy.</summary>
    public bool TtsHear { get; set; } = true;
    public List<string> TtsHistory { get; set; } = new();
    /// <summary>Seslendirme efekti (normal, sincap, dev, robot, uzayli, magara, telsiz, titrek).</summary>
    public string TtsFx { get; set; } = "normal";
}

// ===================== Görüntü =====================

public class ColorSettings
{
    /// <summary>Filtre açık mı? Kapalıyken fabrika ayarları uygulanır (F9 ile açılır/kapanır).</summary>
    public bool FilterOn { get; set; } = true;

    /// <summary>İlk açılışta hazır ayarlar (Oyun, Varsayılan, Göz Yormayan) bir kez oluşturuldu mu?</summary>
    public bool DefaultsCreated { get; set; }
    public List<ColorProfile> Profiles { get; set; } = new();

    /// <summary>En son uygulanan ayar. Program açılınca tekrar uygulanır.</summary>
    public ColorProfile? Applied { get; set; }
    public string? AppliedName { get; set; }
}

/// <summary>
/// Bir renk ayarı. Değerler NVIDIA Denetim Masası'ndaki gibidir:
/// canlılık/parlaklık/kontrast 0-100 (%50 varsayılan), gamma 0.30-2.80 (1.00 varsayılan).
/// </summary>
public class ColorProfile
{
    public string Name { get; set; } = "";
    public bool BuiltIn { get; set; }
    public int Vibrance { get; set; } = 50;
    public int Hue { get; set; }
    public int Brightness { get; set; } = 50;
    public int Contrast { get; set; } = 50;
    public double Gamma { get; set; } = 1.0;
    /// <summary>Renk sıcaklığı (Kelvin). 6500 = normal, daha düşük = daha sıcak (sarımsı).</summary>
    public int Temperature { get; set; } = 6500;

    public ColorProfile Clone(string? name = null)
    {
        var c = (ColorProfile)MemberwiseClone();
        if (name != null) c.Name = name;
        return c;
    }

    public bool SameValues(ColorProfile o) =>
        Vibrance == o.Vibrance && Hue == o.Hue && Brightness == o.Brightness && Contrast == o.Contrast &&
        Math.Abs(Gamma - o.Gamma) < 0.005 && Temperature == o.Temperature;
}

// ===================== Crosshair =====================

public enum CrosshairShape { Cross, Dot, Circle, T }

public class CrosshairSettings
{
    /// <summary>Crosshair ekranda gösterilsin mi? (Valorant açıkken yine de gizlenir.)</summary>
    public bool Enabled { get; set; }

    /// <summary>Aç/kapa kısayolu, ör. "F8" veya "Ctrl+Shift+X".</summary>
    public string Hotkey { get; set; } = "F8";

    public CrosshairSpec Current { get; set; } = CrosshairSpec.Default();
    public List<CrosshairSpec> Saved { get; set; } = new();
}

/// <summary>Bir crosshair'in bütün ayarları. Boyutlar ekran pikseli cinsindendir.</summary>
public class CrosshairSpec
{
    public string Name { get; set; } = "";
    public CrosshairShape Shape { get; set; } = CrosshairShape.Cross;
    public string Color { get; set; } = "#00FF00";
    /// <summary>Kol uzunluğu (artı/T), çap (nokta) veya yarıçap (daire).</summary>
    public int Size { get; set; } = 6;
    public int Thickness { get; set; } = 2;
    public int Gap { get; set; } = 3;
    /// <summary>0-100</summary>
    public int Opacity { get; set; } = 100;
    public bool Outline { get; set; } = true;
    public int OutlineThickness { get; set; } = 1;
    public bool CenterDot { get; set; }

    public static CrosshairSpec Default() => new() { Name = "Klasik Artı" };

    public CrosshairSpec Clone(string? name = null)
    {
        var c = (CrosshairSpec)MemberwiseClone();
        if (name != null) c.Name = name;
        return c;
    }

    public bool SameValues(CrosshairSpec o) =>
        Shape == o.Shape && string.Equals(Color, o.Color, StringComparison.OrdinalIgnoreCase) && Size == o.Size &&
        Thickness == o.Thickness && Gap == o.Gap && Opacity == o.Opacity && Outline == o.Outline &&
        OutlineThickness == o.OutlineThickness && CenterDot == o.CenterDot;
}

public class ResolutionSettings
{
    /// <summary>İlk açılışta "Varsayılan" ve "4:3" profilleri bir kez eklendi mi?</summary>
    public bool DefaultsCreated { get; set; }
    public List<ResolutionProfile> Profiles { get; set; } = new();

    /// <summary>Normal (doğal oranlı) çözünürlükteyken kullanılan ölçekleme. Normale dönünce bu geri yüklenir.</summary>
    public uint? NativeScaling { get; set; }

    /// <summary>
    /// Monitörün doğal çözünürlüğündeki sinyal ayarları (Hz → Windows'un 6 sayılık mod bilgisi).
    /// GPU ile gerdirirken monitöre bu sinyal gönderilir.
    /// </summary>
    public Dictionary<int, ulong[]> NativeTargetModes { get; set; } = new();

    /// <summary>NativeScaling / NativeTargetModes hangi monitöre ait (monitör değişince sıfırlanır).</summary>
    public string? NativeDevice { get; set; }

    /// <summary>Çözünürlüğün uygulanacağı monitör (\\.\DISPLAYn). Boşsa ana monitör.</summary>
    public string? MonitorDevice { get; set; }
}

public class ResolutionProfile
{
    public string Name { get; set; } = "";
    public int Width { get; set; }
    public int Height { get; set; }
    public int Hz { get; set; }

    /// <summary>true: görüntü bütün ekrana gerilir. false: oran korunur, yanlarda siyah boşluk kalır.
    /// Sadece monitörün oranından farklı çözünürlüklerde işe yarar.</summary>
    public bool Stretch { get; set; } = true;
}

public class PerformanceSettings
{
    /// <summary>Bizim oluşturduğumuz güç planları: kaynak plan GUID → oluşturulan plan GUID.
    /// Her seferinde yeni kopya oluşturmamak için saklanır.</summary>
    public Dictionary<string, string> CreatedPowerSchemes { get; set; } = new();

    /// <summary>Oyun Modunda yavaşlatılmayacak uygulamalar (işlem adı, .exe olmadan).</summary>
    public List<string> FullSpeedApps { get; set; } = new() { "Discord", "Spotify" };

    public BoostState State { get; set; } = new();
}

/// <summary>
/// Oyun Modunun şu anki durumu ve değiştirilen ayarların ESKİ değerleri.
/// Dosyada saklandığı için program çökse veya kapansa bile ayarlar sonradan geri alınabilir.
/// </summary>
public class BoostState
{
    public bool IsActive { get; set; }

    /// <summary>Ayar kimliği → o ayarın eski değerleri (JSON). Burada kaydı olan ayar "uygulanmış" demektir.</summary>
    public Dictionary<string, string> Backups { get; set; } = new();
}
