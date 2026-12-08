namespace GameBooster.Services;

/// <summary>
/// Pivot penceresinin sağ altında kısa bildirimler. SADECE Pivot'un kendi penceresinde görünür:
/// pencere gizliyken (oyun oynarken) hiçbir şey gösterilmez, oyunun üstüne asla çizim yapılmaz.
/// </summary>
public static class ToastService
{
    public enum Kind { Info, Success, Warning, Error }

    /// <summary>MainWindow dinler ve bildirimi çizer.</summary>
    public static event Action<string, string?, Kind>? Requested;

    public static void Show(string title, string? text = null, Kind kind = Kind.Info) =>
        System.Windows.Application.Current?.Dispatcher.BeginInvoke(() => Requested?.Invoke(title, text, kind));
}
