using System.IO;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using Windows.Media.SpeechSynthesis;

namespace GameBooster.Services;

/// <summary>
/// Yazılan metni Windows'un konuşma sesleriyle (ör. Microsoft Tolga - Türkçe) seslendirir.
/// Ses, ses değiştiricinin çıkışına (VB-Cable "CABLE Input") gider; istenirse kulaklıktan da duyulur.
/// </summary>
public static class TtsService
{
    private static readonly List<WasapiOut> Playing = new();
    private static readonly object Gate = new();

    public static bool Speaking { get { lock (Gate) return Playing.Count > 0; } }

    public static event Action? StateChanged;

    private static Task<(List<string> Voices, string? Default)>? _voices;

    /// <summary>Kurulu konuşma sesleri (Türkçe olanlar başta) ve varsayılan ses. Bir kez, arka planda okunur.</summary>
    public static Task<(List<string> Voices, string? Default)> VoicesAsync() =>
        _voices ??= Task.Run(() =>
        {
            try
            {
                var all = SpeechSynthesizer.AllVoices;
                var list = all.OrderByDescending(v => v.Language.StartsWith("tr", StringComparison.OrdinalIgnoreCase))
                              .ThenBy(v => v.DisplayName)
                              .Select(v => v.DisplayName).ToList();
                var def = (all.FirstOrDefault(v => v.Language.StartsWith("tr", StringComparison.OrdinalIgnoreCase))
                           ?? SpeechSynthesizer.DefaultVoice)?.DisplayName;
                return (list, def);
            }
            catch { return (new List<string>(), (string?)null); }
        });

    /// <summary>Metni seslendirir. Önceki seslendirme sürüyorsa durdurulur.</summary>
    public static async Task SpeakAsync(string text, string? voice, int rate, bool hear, string? fx = null)
    {
        Stop();
        if (string.IsNullOrWhiteSpace(text)) return;

        byte[] wav;
        using (var synth = new SpeechSynthesizer())
        {
            var v = SpeechSynthesizer.AllVoices.FirstOrDefault(x => x.DisplayName == voice);
            if (v != null) synth.Voice = v;
            synth.Options.SpeakingRate = Math.Clamp(1.0 + rate / 14.0, 0.5, 3.0); // -10..10 → 0.5..1.7
            using var stream = await synth.SynthesizeTextToStreamAsync(text);
            using var ms = new MemoryStream();
            await stream.AsStreamForRead().CopyToAsync(ms);
            wav = ms.ToArray();
        }
        if (!string.IsNullOrEmpty(fx) && fx != "normal")
            wav = await Task.Run(() => TtsEffects.Apply(wav, fx)); // komik ses efekti

        var targets = new List<string?>();
        var outId = VoiceService.OutputIdOrCable;
        if (outId != null) targets.Add(outId);
        if (hear || outId == null) targets.Add(null); // null = varsayılan hoparlör/kulaklık

        foreach (var id in targets.Distinct())
        {
            MMDevice? dev = null;
            using (var en = new MMDeviceEnumerator())
            {
                try { dev = id == null ? en.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia) : en.GetDevice(id); }
                catch { }
            }
            if (dev == null) continue;

            var reader = new WaveFileReader(new MemoryStream(wav));
            var player = new WasapiOut(dev, AudioClientShareMode.Shared, true, 60);
            player.Init(reader);
            player.PlaybackStopped += (_, _) =>
            {
                lock (Gate) Playing.Remove(player);
                player.Dispose();
                reader.Dispose();
                System.Windows.Application.Current?.Dispatcher.BeginInvoke(() => StateChanged?.Invoke());
            };
            lock (Gate) Playing.Add(player);
            player.Play();
        }
        StateChanged?.Invoke();
    }

    /// <summary>Örnek: efektli sesi sadece kendi kulaklığından çalar (oyuna/Discord'a gitmez).</summary>
    public static async Task PreviewAsync(string text, string? voice, int rate, string fx)
    {
        Stop();
        byte[] wav;
        using (var synth = new SpeechSynthesizer())
        {
            var v = SpeechSynthesizer.AllVoices.FirstOrDefault(x => x.DisplayName == voice);
            if (v != null) synth.Voice = v;
            synth.Options.SpeakingRate = Math.Clamp(1.0 + rate / 14.0, 0.5, 3.0);
            using var stream = await synth.SynthesizeTextToStreamAsync(text);
            using var ms = new MemoryStream();
            await stream.AsStreamForRead().CopyToAsync(ms);
            wav = ms.ToArray();
        }
        wav = await Task.Run(() => TtsEffects.Apply(wav, fx));
        using var en = new MMDeviceEnumerator();
        var dev = en.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
        var reader = new WaveFileReader(new MemoryStream(wav));
        var player = new WasapiOut(dev, AudioClientShareMode.Shared, true, 60);
        player.Init(reader);
        player.PlaybackStopped += (_, _) =>
        {
            lock (Gate) Playing.Remove(player);
            player.Dispose();
            reader.Dispose();
            System.Windows.Application.Current?.Dispatcher.BeginInvoke(() => StateChanged?.Invoke());
        };
        lock (Gate) Playing.Add(player);
        player.Play();
        StateChanged?.Invoke();
    }

    public static void Stop()
    {
        List<WasapiOut> list;
        lock (Gate) list = Playing.ToList();
        foreach (var p in list)
            try { p.Stop(); } catch { }
    }
}
