using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace GameBooster.Services;

/// <summary>
/// NVIDIA sürücüsünün kendi arayüzü (nvapi64.dll). Sadece EKRAN ayarlarını okur/yazar:
/// renk canlılığı (Digital Vibrance) ve ton (Hue). Hiçbir oyuna dokunmaz; NVIDIA Denetim Masası ile aynı işi yapar.
/// </summary>
public static class NvApi
{
    [DllImport("nvapi64.dll", EntryPoint = "nvapi_QueryInterface", CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr QueryInterface(uint id);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int InitFn();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
    private delegate int GetHandleFn(string displayName, out IntPtr handle);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int DvcFn(IntPtr h, uint output, ref DvcInfoEx info);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int GetHueFn(IntPtr h, uint output, ref HueInfo info);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int SetHueFn(IntPtr h, uint output, uint angle);

    [StructLayout(LayoutKind.Sequential)]
    private struct DvcInfoEx { public uint Version; public int Current, Min, Max, Default; }

    [StructLayout(LayoutKind.Sequential)]
    private struct HueInfo { public uint Version, Current, Default; }

    private static readonly uint DvcVersion = (uint)(Marshal.SizeOf<DvcInfoEx>() | 0x10000);
    private static readonly uint HueVersion = (uint)(Marshal.SizeOf<HueInfo>() | 0x10000);

    private static bool? _ready;

    private static T? Fn<T>(uint id) where T : Delegate
    {
        var p = QueryInterface(id);
        return p == IntPtr.Zero ? null : Marshal.GetDelegateForFunctionPointer<T>(p);
    }

    /// <summary>NVIDIA ekran kartı ve sürücüsü var mı?</summary>
    public static bool IsAvailable
    {
        get
        {
            if (_ready is bool r) return r;
            if (HardwareInfo.TestNoNvidia) return (_ready = false).Value;
            try { _ready = Fn<InitFn>(0x0150E828)?.Invoke() == 0; }
            catch { _ready = false; } // nvapi64.dll yok (NVIDIA kartı değil)
            return _ready.Value;
        }
    }

    private static IntPtr Handle(string displayName)
    {
        if (!IsAvailable) throw new InvalidOperationException("NVIDIA sürücüsü bulunamadı");
        var fn = Fn<GetHandleFn>(0x35C29134) ?? throw new InvalidOperationException("NVIDIA sürücüsü bu özelliği desteklemiyor");
        int code = fn(displayName, out var h);
        if (code != 0) throw new InvalidOperationException($"NVIDIA ekranı bulunamadı (kod {code})");
        return h;
    }

    /// <summary>Renk canlılığı: 0-100 (%50 = kapalı/varsayılan, NVIDIA Denetim Masası'ndaki gibi).</summary>
    public static (int Current, int Default) GetVibrance(string displayName)
    {
        var fn = Fn<DvcFn>(0x0E45002D) ?? throw new InvalidOperationException("Renk canlılığı desteklenmiyor");
        var info = new DvcInfoEx { Version = DvcVersion };
        int code = fn(Handle(displayName), 0, ref info);
        if (code != 0) throw new InvalidOperationException($"Renk canlılığı okunamadı (kod {code})");
        return (info.Current, info.Default);
    }

    public static void SetVibrance(string displayName, int value)
    {
        var fn = Fn<DvcFn>(0x4A82C2B1) ?? throw new InvalidOperationException("Renk canlılığı desteklenmiyor");
        var info = new DvcInfoEx { Version = DvcVersion, Current = Math.Clamp(value, 0, 100) };
        int code = fn(Handle(displayName), 0, ref info);
        if (code != 0) throw new InvalidOperationException($"Renk canlılığı ayarlanamadı (kod {code})");
    }

    /// <summary>Ton açısı 0-359 derece (0 = varsayılan).</summary>
    public static int GetHue(string displayName)
    {
        var fn = Fn<GetHueFn>(0x95B64341) ?? throw new InvalidOperationException("Ton desteklenmiyor");
        var info = new HueInfo { Version = HueVersion };
        int code = fn(Handle(displayName), 0, ref info);
        if (code != 0) throw new InvalidOperationException($"Ton okunamadı (kod {code})");
        return (int)info.Current;
    }

    public static void SetHue(string displayName, int angle)
    {
        var fn = Fn<SetHueFn>(0xF5A0F22C) ?? throw new InvalidOperationException("Ton desteklenmiyor");
        int code = fn(Handle(displayName), 0, (uint)(((angle % 360) + 360) % 360));
        if (code != 0) throw new InvalidOperationException($"Ton ayarlanamadı (kod {code})");
    }

    /// <summary>
    /// NVIDIA Denetim Masası'nda kayıtlı parlaklık / kontrast / gamma (sadece okunur).
    /// "NVIDIA ayarlarını kullan" seçili değilse null döner (o zaman ekran kartı bunları uygulamıyor demektir).
    /// </summary>
    public static (int Brightness, int Contrast, double Gamma)? GetPanelColor(string displayName)
    {
        try
        {
            // NVIDIA monitörü, EDID bilgisinin CRC32 değeriyle tanır.
            var edid = ReadEdid(displayName);
            if (edid == null) return null;
            using var key = Registry.CurrentUser.OpenSubKey(
                $@"Software\NVIDIA Corporation\Global\NVTweak\Devices\{Crc32(edid)}-0\Color");
            if (key?.GetValue("NvCplGammaSet") is not int set || set == 0) return null;

            // Kayıttaki değerler: parlaklık/kontrast = yüzde + 50, gamma = gamma × 100. Kırmızı kanalı okunur.
            int Read(int name, int def) => key.GetValue(name.ToString()) is int v ? v : def;
            int b = Read(3538946, 100), c = Read(3538949, 100), g = Read(3538952, 100);
            return (Math.Clamp(b - 50, 0, 100), Math.Clamp(c - 50, 0, 100), Math.Clamp(g / 100.0, 0.3, 2.8));
        }
        catch { return null; }
    }

    // ================= Özel çözünürlük (NVIDIA Denetim Masası → "Özelleştir" ile aynı iş) =================
    //
    // Monitörün listesinde olmayan bir çözünürlük (ör. 1280×1080) sürücüye eklenir. Masaüstü o boyutta olur ama
    // monitöre giden sinyal monitörün KENDİ doğal sinyalidir (ör. 1920×1080 · 180 Hz); büyütmeyi ekran kartı yapar.
    // Böylece monitör "desteklenmiyor" diyemez. Oyunlara dokunmaz, sadece sürücü ayarıdır.

    [UnmanagedFunctionPointer(CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
    private delegate int GetDisplayIdFn(string displayName, out uint displayId);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int GetTimingFn(uint displayId, ref TimingInput input, ref Timing timing);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int TryCustomFn(uint[] ids, uint count, ref CustomDisplay cd);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int SaveCustomFn(uint[] ids, uint count, uint outputOnly, uint monitorOnly);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int RevertCustomFn(uint[] ids, uint count);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int EnumCustomFn(uint displayId, uint index, ref CustomDisplay cd);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int DeleteCustomFn(uint[] ids, uint count, ref CustomDisplay cd);

    // Boyutlar bu bilgisayarda sürücüyle denenip doğrulandı: TimingInput 32, Timing 96, CustomDisplay 144 bayt.
    [StructLayout(LayoutKind.Sequential)]
    private struct TimingInput
    {
        public uint Version, Width, Height;
        public float RefreshRate;
        public uint Flag, Reserved1, Reserved2;
        public uint Type; // 1 = otomatik, 2 = monitörün EDID bilgisi, 6 = CVT azaltılmış boşluk
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Timing
    {
        public ushort HVisible, HBorder, HFrontPorch, HSyncWidth, HTotal;
        public byte HSyncPol;
        public ushort VVisible, VBorder, VFrontPorch, VSyncWidth, VTotal;
        public byte VSyncPol;
        public ushort Interlaced;
        public uint PixelClock10kHz, Flag;
        public ushort RefreshRate;
        public uint RefreshRateX1000, Aspect;
        public ushort Repetition;
        public uint Status;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 40)] public byte[] Name;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CustomDisplay
    {
        public uint Version, Width, Height, Depth, ColorFormat;
        public float SrcX, SrcY, SrcW, SrcH, XRatio, YRatio;
        public Timing Timing;
        public uint HwModeSetOnly;
    }

    private static readonly uint TimingInputVersion = (uint)(Marshal.SizeOf<TimingInput>() | 0x10000);
    private static readonly uint CustomDisplayVersion = (uint)(Marshal.SizeOf<CustomDisplay>() | 0x10000);

    private static uint DisplayId(string displayName)
    {
        if (!IsAvailable) throw new InvalidOperationException("NVIDIA sürücüsü bulunamadı");
        var fn = Fn<GetDisplayIdFn>(0xAE457190) ?? throw new InvalidOperationException("NVIDIA sürücüsü bu özelliği desteklemiyor");
        int code = fn(displayName, out var id);
        if (code != 0) throw new InvalidOperationException($"NVIDIA ekranı bulunamadı (kod {code})");
        return id;
    }

    private static Timing GetTiming(uint id, int width, int height, int hz, uint type)
    {
        var fn = Fn<GetTimingFn>(0x175167E9) ?? throw new InvalidOperationException("Sürücü sinyal hesaplamayı desteklemiyor");
        var input = new TimingInput { Version = TimingInputVersion, Width = (uint)width, Height = (uint)height, RefreshRate = hz, Type = type };
        var t = new Timing { Name = new byte[40] };
        int code = fn(id, ref input, ref t);
        if (code != 0 || t.HVisible == 0) throw new InvalidOperationException($"{width}×{height} · {hz} Hz sinyali hesaplanamadı (kod {code})");
        return t;
    }

    private static CustomDisplay NewCustom(int width, int height, Timing timing) => new()
    {
        Version = CustomDisplayVersion, Width = (uint)width, Height = (uint)height, Depth = 32,
        SrcX = 0, SrcY = 0, SrcW = 1, SrcH = 1, XRatio = 1, YRatio = 1, Timing = timing
    };

    /// <summary>
    /// Özel çözünürlüğü DENER (ekran hemen değişir ama kalıcı değildir). Ardından <see cref="SaveCustomResolution"/>
    /// ya da <see cref="RevertCustomResolution"/> çağrılmalı.
    /// </summary>
    /// <param name="nativeWidth">Monitörün doğal genişliği (sinyal bu boyutta gönderilir).</param>
    /// <returns>Hata mesajı; başarılıysa null.</returns>
    public static string? TryCustomResolution(string displayName, int width, int height, int hz, int nativeWidth, int nativeHeight)
    {
        try
        {
            var id = DisplayId(displayName);
            var fn = Fn<TryCustomFn>(0x1F7DB630) ?? throw new InvalidOperationException("Sürücü özel çözünürlüğü desteklemiyor");
            var ids = new[] { id };

            // 1. yol: masaüstü istenen boyutta, monitöre doğal sinyal (en güvenlisi)
            int code = -1;
            try
            {
                var native = GetTiming(id, nativeWidth, nativeHeight, hz, 2);
                var cd = NewCustom(width, height, native);
                code = fn(ids, 1, ref cd);
            }
            catch (InvalidOperationException) { }
            if (code == 0) return null;

            // 2. yol: sinyal de istenen boyutta (monitör bunu kabul etmezse 15 sn sonra geri dönülür)
            var own = GetTiming(id, width, height, hz, 6);
            var cd2 = NewCustom(width, height, own);
            code = fn(ids, 1, ref cd2);
            return code == 0 ? null : $"Sürücü {width}×{height} · {hz} Hz çözünürlüğünü oluşturamadı (kod {code})";
        }
        catch (Exception ex) { return ex.Message; }
    }

    /// <summary>
    /// Ekranı DEĞİŞTİRMEDEN sürücünün özel çözünürlük arayüzünü dener: gerekli fonksiyonlar var mı ve
    /// yapı boyutlarımız bu sürücü sürümüyle uyuşuyor mu (uyuşmazsa sürücü -9 "uyumsuz yapı sürümü" döner).
    /// </summary>
    /// <returns>null = kullanılabilir; değilse kullanıcıya gösterilecek sebep.</returns>
    public static string? ProbeCustomResolution(string displayName, int nativeWidth, int nativeHeight, int hz)
    {
        try
        {
            if (!IsAvailable) return "NVIDIA sürücüsü bulunamadı";
            foreach (var id in new uint[] { 0x1F7DB630, 0x49882876, 0xCBBD40F0 })
                if (QueryInterface(id) == IntPtr.Zero) return "NVIDIA sürücüsü özel çözünürlüğü desteklemiyor";
            var display = DisplayId(displayName);
            var t = GetTiming(display, nativeWidth, nativeHeight, hz, 2);
            return t.HVisible == nativeWidth ? null : "NVIDIA sürücüsünden beklenmeyen cevap geldi; özel çözünürlük kapatıldı";
        }
        catch (Exception ex)
        {
            return ex.Message.Contains("kod -9")
                ? "Bu NVIDIA sürücü sürümü desteklenmiyor; özel çözünürlük kapatıldı (sürücüyü güncellemeyi dene)"
                : "Özel çözünürlük kullanılamıyor: " + ex.Message;
        }
    }

    /// <summary>Denenen özel çözünürlüğü sürücüye kalıcı kaydeder (Windows'un çözünürlük listesine eklenir).</summary>
    public static string? SaveCustomResolution(string displayName)
    {
        try
        {
            var fn = Fn<SaveCustomFn>(0x49882876) ?? throw new InvalidOperationException("Sürücü kaydetmeyi desteklemiyor");
            int code = fn(new[] { DisplayId(displayName) }, 1, 1, 1);
            return code == 0 ? null : $"Özel çözünürlük kaydedilemedi (kod {code})";
        }
        catch (Exception ex) { return ex.Message; }
    }

    /// <summary>Denemeyi iptal eder, ekran eski haline döner.</summary>
    public static string? RevertCustomResolution(string displayName)
    {
        try
        {
            var fn = Fn<RevertCustomFn>(0xCBBD40F0) ?? throw new InvalidOperationException("Sürücü geri almayı desteklemiyor");
            int code = fn(new[] { DisplayId(displayName) }, 1);
            return code == 0 ? null : $"Deneme geri alınamadı (kod {code})";
        }
        catch (Exception ex) { return ex.Message; }
    }

    /// <summary>Sürücüde kayıtlı özel çözünürlükler (genişlik, yükseklik, Hz).</summary>
    public static List<DisplayMode> GetCustomResolutions(string displayName)
    {
        var list = new List<DisplayMode>();
        try
        {
            var id = DisplayId(displayName);
            var fn = Fn<EnumCustomFn>(0xA2072D59);
            if (fn == null) return list;
            for (uint i = 0; i < 64; i++)
            {
                var cd = new CustomDisplay { Version = CustomDisplayVersion, Timing = new Timing { Name = new byte[40] } };
                if (fn(id, i, ref cd) != 0) break;
                list.Add(new DisplayMode((int)cd.Width, (int)cd.Height, cd.Timing.RefreshRate));
            }
        }
        catch { }
        return list;
    }

    /// <summary>Sürücüde kayıtlı bir özel çözünürlüğü siler.</summary>
    public static string? DeleteCustomResolution(string displayName, DisplayMode mode)
    {
        try
        {
            var id = DisplayId(displayName);
            var enumFn = Fn<EnumCustomFn>(0xA2072D59);
            var delFn = Fn<DeleteCustomFn>(0x552E5B9B);
            if (enumFn == null || delFn == null) return "Sürücü silmeyi desteklemiyor";
            for (uint i = 0; i < 64; i++)
            {
                var cd = new CustomDisplay { Version = CustomDisplayVersion, Timing = new Timing { Name = new byte[40] } };
                if (enumFn(id, i, ref cd) != 0) break;
                if (cd.Width == mode.Width && cd.Height == mode.Height && cd.Timing.RefreshRate == mode.Hz)
                {
                    int code = delFn(new[] { id }, 1, ref cd);
                    return code == 0 ? null : $"Silinemedi (kod {code})";
                }
            }
            return "Sürücüde bulunamadı";
        }
        catch (Exception ex) { return ex.Message; }
    }

    /// <summary>Monitörün kimlik bilgisi (EDID), Windows'un kayıt defterinden okunur.</summary>
    private static byte[]? ReadEdid(string displayName)
    {
        var dd = new NativeMethods.DISPLAY_DEVICE { cb = Marshal.SizeOf<NativeMethods.DISPLAY_DEVICE>() };
        // 1 = EDD_GET_DEVICE_INTERFACE_NAME → "\\?\DISPLAY#MSI30C9#5&39d0b0e8&0&UID45317#{...}"
        if (!NativeMethods.EnumDisplayDevices(displayName, 0, ref dd, 1)) return null;
        var parts = dd.DeviceID.Split('#');
        if (parts.Length < 3) return null;
        using var key = Registry.LocalMachine.OpenSubKey(
            $@"SYSTEM\CurrentControlSet\Enum\DISPLAY\{parts[1]}\{parts[2]}\Device Parameters");
        return key?.GetValue("EDID") as byte[];
    }

    private static uint Crc32(byte[] data)
    {
        uint c = 0xFFFFFFFF;
        foreach (var b in data)
        {
            c ^= b;
            for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? (c >> 1) ^ 0xEDB88320 : c >> 1;
        }
        return ~c;
    }
}
