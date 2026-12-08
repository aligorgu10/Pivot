using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text.Json;

namespace GameBooster.Services;

/// <summary>
/// GitHub'da yeni Pivot sürümü var mı diye bakar (günde en fazla bir kez, açılıştan biraz sonra).
/// Varsa kurulum programını indirip açar; Pivot kendini düzgünce kapatır (ayarlar geri alınır), kurulumda "Güncelle" denir.
/// </summary>
public static class UpdateService
{
    private const string Api = "https://api.github.com/repos/aligorgu10/Pivot/releases/latest";
    public const string ReleasesPage = "https://github.com/aligorgu10/Pivot/releases/latest";

    public sealed record Release(Version Version, string Tag, string Notes, string? SetupUrl);

    public static Version Current { get; } = typeof(App).Assembly.GetName().Version ?? new Version(1, 0, 0);
    public static string CurrentText => $"{Current.Major}.{Current.Minor}.{Math.Max(0, Current.Build)}";

    /// <summary>Bulunan yeni sürüm (yoksa null).</summary>
    public static Release? Available { get; private set; }
    public static DateTime? LastCheck { get; private set; }
    public static event Action? Changed;

    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("Pivot-Updater");
        c.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return c;
    }

    /// <summary>Açılıştan 20 sn sonra bir kez (ayar açıksa).</summary>
    public static void StartBackgroundCheck()
    {
        if (!SettingsService.Current.General.CheckUpdates) return;
        _ = Task.Run(async () =>
        {
            await Task.Delay(TimeSpan.FromSeconds(20));
            Release? r;
            try { r = await CheckAsync(); } catch { return; } // internet yok vb.: sessizce geç
            if (r != null)
                ToastService.Show($"Yeni sürüm: Pivot {r.Tag}", "Ayarlar → Güncelleme bölümünden tek tıkla güncelleyebilirsin.", ToastService.Kind.Info);
        });
    }

    /// <summary>GitHub'a sorar. Yeni sürüm varsa döner, yoksa null. Bağlantı hatasında exception fırlatır.</summary>
    public static async Task<Release?> CheckAsync()
    {
        try
        {
            var json = await Http.GetStringAsync(Api);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var tag = root.GetProperty("tag_name").GetString() ?? "";
            var notes = root.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "";
            string? setup = null;
            if (root.TryGetProperty("assets", out var assets))
                foreach (var a in assets.EnumerateArray())
                    if (string.Equals(a.GetProperty("name").GetString(), "PivotKurulum.exe", StringComparison.OrdinalIgnoreCase))
                        setup = a.GetProperty("browser_download_url").GetString();

            LastCheck = DateTime.Now;
            Available = Version.TryParse(tag.TrimStart('v', 'V'), out var v) && Normalize(v) > Normalize(Current)
                ? new Release(v, tag, notes.Trim(), setup)
                : null;
        }
        catch
        {
            LastCheck = DateTime.Now;
            Available = null;
            Changed?.Invoke();
            throw;
        }
        Changed?.Invoke();
        return Available;
    }

    private static Version Normalize(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build));

    /// <summary>Kurulumu indirir (ilerleme 0-1), açar ve Pivot'u kapatır.</summary>
    public static async Task DownloadAndRunAsync(Release r, IProgress<double>? progress)
    {
        if (r.SetupUrl == null)
        {
            Process.Start(new ProcessStartInfo(ReleasesPage) { UseShellExecute = true });
            return;
        }
        var dir = Path.Combine(Path.GetTempPath(), "PivotGuncelleme");
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, "PivotKurulum.exe");

        using (var resp = await Http.GetAsync(r.SetupUrl, HttpCompletionOption.ResponseHeadersRead))
        {
            resp.EnsureSuccessStatusCode();
            long total = resp.Content.Headers.ContentLength ?? 0;
            await using var src = await resp.Content.ReadAsStreamAsync();
            await using var dst = File.Create(file);
            var buf = new byte[81920];
            long done = 0;
            int n;
            while ((n = await src.ReadAsync(buf)) > 0)
            {
                await dst.WriteAsync(buf.AsMemory(0, n));
                done += n;
                if (total > 0) progress?.Report((double)done / total);
            }
        }

        // Kurulum Pivot'un kapanmasını bekler; Pivot'u normal yoldan kapat (ayarlar geri alınır)
        Process.Start(new ProcessStartInfo(file) { UseShellExecute = true });
        (System.Windows.Application.Current as App)?.ExitApp();
    }
}
