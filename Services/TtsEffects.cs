using System.IO;
using NAudio.Wave;

namespace GameBooster.Services;

/// <summary>
/// Seslendirmeye komik efektler: sincap, dev, robot, uzaylı, mağara, telsiz, titrek, ağır çekim.
/// Windows'un ürettiği WAV'ı alır, işler ve yeni bir WAV (32 bit float) döndürür.
/// </summary>
public static class TtsEffects
{
    public record Fx(string Id, string Name, string Desc, string Glyph);

    public static readonly Fx[] All =
    {
        new("normal", "Normal", "Efekt yok", ""),
        new("sincap", "Sincap", "İncecik ve hızlı", ""),
        new("dev", "Dev", "Kalın ve yavaş", ""),
        new("robot", "Robot", "Metalik ses", ""),
        new("uzayli", "Uzaylı", "Titreşimli, garip", ""),
        new("magara", "Mağara", "Yankılı", ""),
        new("telsiz", "Telsiz", "Cızırtılı, bozuk", ""),
        new("titrek", "Titrek", "Sesi titriyor", ""),
    };

    public static byte[] Apply(byte[] wav, string? id)
    {
        if (string.IsNullOrEmpty(id) || id == "normal") return wav;

        float[] s;
        int rate, ch;
        using (var r = new WaveFileReader(new MemoryStream(wav)))
        {
            var sp = r.ToSampleProvider();
            rate = sp.WaveFormat.SampleRate;
            ch = sp.WaveFormat.Channels;
            var list = new List<float>((int)(r.SampleCount * ch));
            var buf = new float[4096];
            int n;
            while ((n = sp.Read(buf, 0, buf.Length)) > 0)
                for (int i = 0; i < n; i++) list.Add(buf[i]);
            s = list.ToArray();
        }
        if (ch > 1) { s = ToMono(s, ch); ch = 1; }

        int outRate = rate;
        switch (id)
        {
            case "sincap": outRate = (int)(rate * 1.65); break;     // daha hızlı çalınca ses incelir
            case "dev": outRate = (int)(rate * 0.70); break;        // yavaş çalınca ses kalınlaşır
            case "robot": s = Robot(s, rate); break;
            case "uzayli": s = Vibrato(s, rate, 7, 0.0035); outRate = (int)(rate * 1.2); break;
            case "magara": s = Echo(s, rate); break;
            case "telsiz": s = Radio(s, rate); break;
            case "titrek": s = Vibrato(s, rate, 5.5, 0.0022); break;
        }
        Normalize(s);

        using var ms = new MemoryStream();
        using (var w = new WaveFileWriter(new NAudio.Utils.IgnoreDisposeStream(ms),WaveFormat.CreateIeeeFloatWaveFormat(outRate, 1)))
            w.WriteSamples(s, 0, s.Length);
        return ms.ToArray();
    }

    private static float[] ToMono(float[] s, int ch)
    {
        var m = new float[s.Length / ch];
        for (int i = 0; i < m.Length; i++)
        {
            float sum = 0;
            for (int c = 0; c < ch; c++) sum += s[i * ch + c];
            m[i] = sum / ch;
        }
        return m;
    }

    /// <summary>Halka modülasyonu + kısa metalik yankı.</summary>
    private static float[] Robot(float[] s, int rate)
    {
        var o = new float[s.Length];
        int d = (int)(rate * 0.006);
        for (int i = 0; i < s.Length; i++)
        {
            double carrier = Math.Sin(2 * Math.PI * 55 * i / rate);
            float v = (float)(s[i] * (0.35 + 0.65 * carrier));
            if (i >= d) v += o[i - d] * 0.55f;
            o[i] = v;
        }
        return o;
    }

    /// <summary>Gecikmeyi dalgalandırarak sesi titretir (hz = titreme hızı, depth = saniye).</summary>
    private static float[] Vibrato(float[] s, int rate, double hz, double depth)
    {
        var o = new float[s.Length];
        double d = depth * rate;
        for (int i = 0; i < s.Length; i++)
        {
            double pos = i - d * (1 + Math.Sin(2 * Math.PI * hz * i / rate));
            if (pos < 0) { o[i] = 0; continue; }
            int a = (int)pos;
            double f = pos - a;
            float x0 = s[a], x1 = a + 1 < s.Length ? s[a + 1] : x0;
            o[i] = (float)(x0 + (x1 - x0) * f);
        }
        return o;
    }

    /// <summary>Mağara yankısı: tekrar eden, gittikçe azalan gecikmeler. Sona yankı kuyruğu eklenir.</summary>
    private static float[] Echo(float[] s, int rate)
    {
        int d1 = (int)(rate * 0.23), d2 = (int)(rate * 0.37);
        var o = new float[s.Length + rate * 2];
        for (int i = 0; i < o.Length; i++)
        {
            float v = i < s.Length ? s[i] : 0;
            if (i >= d1) v += o[i - d1] * 0.42f;
            if (i >= d2) v += o[i - d2] * 0.25f;
            o[i] = v;
        }
        return o;
    }

    /// <summary>Telsiz: bas ve tizler kesilir, ses sertleşir, hafif hışırtı eklenir.</summary>
    private static float[] Radio(float[] s, int rate)
    {
        var o = new float[s.Length];
        var rnd = new Random(7);
        double hpA = Math.Exp(-2 * Math.PI * 500.0 / rate), lpA = Math.Exp(-2 * Math.PI * 2800.0 / rate);
        double hpPrevIn = 0, hpPrevOut = 0, lp = 0;
        for (int i = 0; i < s.Length; i++)
        {
            double hp = hpA * (hpPrevOut + s[i] - hpPrevIn);
            hpPrevIn = s[i]; hpPrevOut = hp;
            lp = (1 - lpA) * hp + lpA * lp;
            double v = Math.Tanh(lp * 6) * 0.6;
            v += (rnd.NextDouble() - 0.5) * 0.03;
            o[i] = (float)v;
        }
        return o;
    }

    private static void Normalize(float[] s)
    {
        float peak = 0;
        foreach (var v in s) peak = Math.Max(peak, Math.Abs(v));
        if (peak < 1e-4f) return;
        float g = 0.89f / peak;
        for (int i = 0; i < s.Length; i++) s[i] *= g;
    }
}
