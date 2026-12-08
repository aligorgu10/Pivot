using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace GameBooster.Services;

/// <summary>
/// Bağlantı kalitesi testi: modeme ve internetteki genel sunuculara saniyede bir ping atar.
/// Ping, gecikme dalgalanması (jitter) ve kayıp paket yüzdesi hesaplanır. Oyunla hiçbir ilgisi yoktur
/// (oyunun bağlantısına dokunulmaz); sadece Windows'un ping komutunun yaptığını yapar.
/// </summary>
public sealed class PingTarget
{
    public string Name { get; }
    public string Host { get; }
    public string Note { get; }
    /// <summary>Son 60 ölçüm (ms). null = cevap gelmedi.</summary>
    public List<long?> History { get; } = new();

    public PingTarget(string name, string host, string note) => (Name, Host, Note) = (name, host, note);

    public long? Last => History.Count > 0 ? History[^1] : null;
    public double? Average => History.Any(h => h.HasValue) ? History.Where(h => h.HasValue).Average(h => h!.Value) : null;
    public double LossPercent => History.Count == 0 ? 0 : History.Count(h => !h.HasValue) * 100.0 / History.Count;

    /// <summary>Art arda ölçümler arasındaki ortalama fark (ms).</summary>
    public double? Jitter
    {
        get
        {
            var ok = History.Where(h => h.HasValue).Select(h => h!.Value).ToList();
            if (ok.Count < 2) return null;
            double sum = 0;
            for (int i = 1; i < ok.Count; i++) sum += Math.Abs(ok[i] - ok[i - 1]);
            return sum / (ok.Count - 1);
        }
    }
}

public static class PingService
{
    public const int Window = 60;

    /// <summary>Varsayılan ağ geçidi (modem / router) adresi. Yoksa null.</summary>
    public static string? Gateway()
    {
        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                foreach (var g in ni.GetIPProperties().GatewayAddresses)
                    if (g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any))
                        return g.Address.ToString();
            }
        }
        catch { }
        return null;
    }

    /// <summary>Bilgisayar Wi-Fi ile mi bağlı?</summary>
    public static bool OnWifi()
    {
        try
        {
            return NetworkInterface.GetAllNetworkInterfaces().Any(n => n.OperationalStatus == OperationalStatus.Up
                && n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211
                && n.GetIPProperties().GatewayAddresses.Count > 0);
        }
        catch { return false; }
    }

    public static async Task<long?> PingOnce(string host, int timeoutMs = 1000)
    {
        try
        {
            using var p = new Ping();
            var r = await p.SendPingAsync(host, timeoutMs);
            return r.Status == IPStatus.Success ? r.RoundtripTime : null;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Ping değerine göre kısa yorum ve renk anahtarı.</summary>
    public static (string Text, string Brush) Grade(double? ms, double loss)
    {
        if (ms == null) return ("Cevap yok", "DangerBrush");
        if (loss >= 5) return ("Paket kaybı var", "DangerBrush");
        return ms switch
        {
            < 30 => ("Mükemmel", "SuccessBrush"),
            < 60 => ("İyi", "SuccessBrush"),
            < 100 => ("Orta", "WarningBrush"),
            _ => ("Yüksek", "DangerBrush"),
        };
    }
}
