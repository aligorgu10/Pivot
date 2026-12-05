using System.Diagnostics;
using System.Runtime.InteropServices;

namespace GameBooster.Services;

public record MonitorSample(double Cpu, double RamPercent, double RamUsedGb, double RamTotalGb, double? Gpu);

/// <summary>Saniyede bir CPU, RAM ve GPU kullanımını ölçer (Görev Yöneticisi ile aynı kaynaklardan).</summary>
public sealed class SystemMonitor
{
    public event Action<MonitorSample>? Updated;

    private CancellationTokenSource? _cts;
    private long _lastIdle, _lastKernel, _lastUser;
    private PerformanceCounterCategory? _gpuCategory;
    private Dictionary<string, CounterSample> _prevGpu = new();
    private bool _gpuUnavailable;

    public void Start()
    {
        if (_cts != null) return;
        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        Task.Run(() => LoopAsync(token));
    }

    public void Stop()
    {
        _cts?.Cancel();
        _cts = null;
    }

    private async Task LoopAsync(CancellationToken token)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        try
        {
            Sample(); // ilk ölçüm sadece başlangıç değerlerini alır
            while (await timer.WaitForNextTickAsync(token))
            {
                try { Updated?.Invoke(Sample()); } catch { }
            }
        }
        catch (OperationCanceledException) { }
    }

    private MonitorSample Sample()
    {
        // CPU: son ölçümden bu yana işlemcinin boşta geçirmediği zamanın oranı
        double cpu = 0;
        if (NativeMethods.GetSystemTimes(out var idle, out var kernel, out var user))
        {
            long dIdle = idle - _lastIdle;
            long dTotal = (kernel - _lastKernel) + (user - _lastUser); // kernel süresi boşta süresini de içerir
            if (_lastKernel != 0 && dTotal > 0) cpu = Math.Clamp((1.0 - (double)dIdle / dTotal) * 100, 0, 100);
            (_lastIdle, _lastKernel, _lastUser) = (idle, kernel, user);
        }

        // RAM
        var mem = new NativeMethods.MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<NativeMethods.MEMORYSTATUSEX>() };
        double total = 0, used = 0;
        if (NativeMethods.GlobalMemoryStatusEx(ref mem))
        {
            total = mem.ullTotalPhys / 1073741824.0;
            used = (mem.ullTotalPhys - mem.ullAvailPhys) / 1073741824.0;
        }

        return new MonitorSample(cpu, total > 0 ? used / total * 100 : 0, used, total, ReadGpu());
    }

    /// <summary>
    /// GPU kullanımı: her GPU motorunun (3D, video, kopyalama...) tüm programlardaki kullanımı toplanır,
    /// en yoğun motorun değeri gösterilir. Görev Yöneticisi de böyle hesaplar.
    /// </summary>
    private double? ReadGpu()
    {
        if (_gpuUnavailable) return null;
        try
        {
            _gpuCategory ??= new PerformanceCounterCategory("GPU Engine");
            var data = _gpuCategory.ReadCategory()["Utilization Percentage"];
            if (data == null) { _gpuUnavailable = true; return null; }

            var current = new Dictionary<string, CounterSample>();
            var perEngine = new Dictionary<string, double>();
            foreach (InstanceData inst in data.Values)
            {
                current[inst.InstanceName] = inst.Sample;
                if (!_prevGpu.TryGetValue(inst.InstanceName, out var prev)) continue;

                // "pid_123_luid_..._eng_0_engtype_3d" → "luid_..._eng_0_engtype_3d" (programdan bağımsız motor adı)
                int i = inst.InstanceName.IndexOf("luid_", StringComparison.Ordinal);
                var engine = i >= 0 ? inst.InstanceName[i..] : inst.InstanceName;
                perEngine[engine] = perEngine.GetValueOrDefault(engine) + CounterSample.Calculate(prev, inst.Sample);
            }
            _prevGpu = current;
            return perEngine.Count == 0 ? 0 : Math.Clamp(perEngine.Values.Max(), 0, 100);
        }
        catch (InvalidOperationException)
        {
            _gpuUnavailable = true; // bu sistemde GPU sayaçları yok
            return null;
        }
        catch
        {
            return null; // geçici hata, sonraki saniye tekrar dene
        }
    }
}
