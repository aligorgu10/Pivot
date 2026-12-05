using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using GameBooster.Models;
using GameBooster.Views;
using Microsoft.Win32;

namespace GameBooster.Services;

/// <summary>
/// Ekrandaki crosshair'i yönetir: gösterir/gizler, kısayol tuşunu tanımlar,
/// Valorant açıkken crosshair'i otomatik gizler ve bütün kısayolları bırakır.
/// Valorant'ın açık olup olmadığı SADECE Windows'un işlem listesindeki ada bakılarak anlaşılır;
/// oyuna bağlanılmaz, tutamaç açılmaz, belleği okunmaz.
/// </summary>
public static class CrosshairService
{
    /// <summary>Bu adlardan biri çalışıyorsa crosshair gizlenir.</summary>
    private static readonly string[] HideWhenRunning = { "VALORANT-Win64-Shipping", "VALORANT" };

    private static CrosshairOverlay? _overlay;
    private static DispatcherTimer? _timer;
    private static bool _started;
    private const string HotkeyId = "crosshair";

    public static CrosshairSettings Settings => SettingsService.Current.Crosshair;

    /// <summary>Valorant şu an açık mı?</summary>
    public static bool ValorantRunning { get; private set; }

    /// <summary>Kısayol tuşu çalışıyor mu? (Başka bir program aynı tuşu aldıysa false.)</summary>
    public static bool HotkeyActive => HotkeyService.IsActive(HotkeyId);

    /// <summary>Durum değişince (açıldı/kapandı, Valorant açıldı...) sayfayı güncellemek için.</summary>
    public static event Action? StateChanged;

    public static void Start()
    {
        if (_started) return;
        _started = true;

        ValorantRunning = IsValorantRunning();
        HotkeyService.SetSuspended(ValorantRunning);
        HotkeyService.Define(HotkeyId, "Crosshair", () => Settings.Hotkey, v => Settings.Hotkey = v, Toggle);

        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
        _timer.Tick += (_, _) => Tick();
        _timer.Start();

        SystemEvents.DisplaySettingsChanged += (_, _) =>
            Application.Current?.Dispatcher.BeginInvoke(() => _overlay?.PlaceAtCenter());

        Update();
    }

    public static void Stop()
    {
        _timer?.Stop();
        _overlay?.Close();
        _overlay = null;
    }

    public static void SetEnabled(bool on)
    {
        Settings.Enabled = on;
        SettingsService.Save();
        Update();
        SoundService.Toggle(on);
    }

    public static void Toggle() => SetEnabled(!Settings.Enabled);

    /// <summary>Crosshair'in ayarları değişti: ekrandakini yeniden çiz.</summary>
    public static void Redraw()
    {
        if (_overlay == null) return;
        _overlay.Visual.Spec = Settings.Current;
        _overlay.Visual.Refresh();
    }

    /// <summary>Yeni kısayolu kaydeder. Hata varsa açıklamasını döndürür.</summary>
    public static string? SetHotkey(string text)
    {
        var error = HotkeyService.Change(HotkeyId, text);
        StateChanged?.Invoke();
        return error;
    }

    private static void Tick()
    {
        bool running = IsValorantRunning();
        if (running != ValorantRunning)
        {
            ValorantRunning = running;
            Update();
        }
        else if (_overlay is { IsVisible: true })
        {
            _overlay.KeepOnTop();
        }
    }

    private static void Update()
    {
        bool show = Settings.Enabled && !ValorantRunning;
        if (show)
        {
            _overlay ??= new CrosshairOverlay();
            _overlay.Visual.Spec = Settings.Current;
            if (!_overlay.IsVisible) _overlay.Show();
            _overlay.PlaceAtCenter();
        }
        else
        {
            _overlay?.Hide();
        }

        // Valorant açıkken bütün kısayolları bırak: oyunda o tuşlara basınca tuşlar oyuna gitsin
        HotkeyService.SetSuspended(ValorantRunning);

        StateChanged?.Invoke();
    }

    /// <summary>Sadece işlem ADINA bakar. Process nesneleri hemen bırakılır; oyuna hiçbir tutamaç açılmaz.</summary>
    private static bool IsValorantRunning()
    {
        foreach (var name in HideWhenRunning)
        {
            var list = Process.GetProcessesByName(name);
            bool found = list.Length > 0;
            foreach (var p in list) p.Dispose();
            if (found) return true;
        }
        return false;
    }

    /// <summary>Basılan tuşlardan kısayol metni üretir (ör. "Ctrl+F8").</summary>
    public static string? HotkeyText(Key key, ModifierKeys mods) => HotkeyService.TextOf(key, mods);
}
