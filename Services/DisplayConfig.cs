using System.Runtime.InteropServices;

namespace GameBooster.Services;

/// <summary>
/// Windows'un "ekran yapılandırması" (CCD) API'si: ölçekleme modunu (Gerdir / En-boy oranı) okur ve ayarlar.
/// NVIDIA Denetim Masası'ndaki "Tam ekran / En-boy oranı" seçeneği de bu ayara karşılık gelir.
/// Sadece ekran ayarıdır; oyunlara dokunmaz.
/// </summary>
internal static class DisplayConfig
{
    public const uint ScalingIdentity = 1, ScalingCentered = 2, ScalingStretched = 3, ScalingAspectRatio = 4;

    public static string ScalingName(uint? s) => s switch
    {
        1 => "yok (birebir)",
        2 => "ortalanmış",
        3 => "gerdir",
        4 => "en-boy oranı (siyah boşluk)",
        5 => "özel",
        128 => "varsayılan",
        null => "okunamadı",
        _ => $"bilinmiyor ({s})"
    };

    // ----- Windows yapıları (boyutlar SDK ile aynı: PATH 72, MODE 64 bayt) -----
    [StructLayout(LayoutKind.Sequential)]
    public struct LUID { public uint Low; public int High; }

    [StructLayout(LayoutKind.Sequential)]
    public struct SourceInfo { public LUID adapterId; public uint id; public uint modeInfoIdx; public uint statusFlags; }

    [StructLayout(LayoutKind.Sequential)]
    public struct TargetInfo
    {
        public LUID adapterId;
        public uint id;
        public uint modeInfoIdx;
        public uint outputTechnology;
        public uint rotation;
        public uint scaling;
        public uint refreshNumerator;
        public uint refreshDenominator;
        public uint scanLineOrdering;
        public int targetAvailable;
        public uint statusFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct PathInfo { public SourceInfo sourceInfo; public TargetInfo targetInfo; public uint flags; }

    /// <summary>
    /// Mod bilgisi. infoType 1 = kaynak (Windows masaüstü boyutu), 2 = hedef (monitöre giden sinyal).
    /// Hedef modunda: c = dikey frekans (pay/payda), d = aktif genişlik/yükseklik.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct ModeInfo
    {
        public uint infoType;
        public uint id;
        public LUID adapterId;
        public ulong a, b, c, d, e, f;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DeviceInfoHeader { public uint type; public uint size; public LUID adapterId; public uint id; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SourceDeviceName
    {
        public DeviceInfoHeader header;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string viewGdiDeviceName;
    }

    private const uint QDC_ONLY_ACTIVE_PATHS = 0x2;
    private const uint SDC_USE_SUPPLIED_DISPLAY_CONFIG = 0x20, SDC_APPLY = 0x80, SDC_SAVE_TO_DATABASE = 0x200,
                       SDC_ALLOW_CHANGES = 0x400;
    private const int ERROR_INSUFFICIENT_BUFFER = 122;

    [DllImport("user32.dll")]
    private static extern int GetDisplayConfigBufferSizes(uint flags, out uint numPaths, out uint numModes);

    [DllImport("user32.dll")]
    private static extern int QueryDisplayConfig(uint flags, ref uint numPaths, [Out] PathInfo[] paths,
        ref uint numModes, [Out] ModeInfo[] modes, IntPtr topologyId);

    [DllImport("user32.dll")]
    private static extern int SetDisplayConfig(uint numPaths, [In] PathInfo[]? paths, uint numModes, [In] ModeInfo[]? modes, uint flags);

    [DllImport("user32.dll")]
    private static extern int DisplayConfigGetDeviceInfo(ref SourceDeviceName request);

    /// <summary>Tüm aktif ekranların yapılandırması ve istenen monitörün yol numarası.</summary>
    public sealed class Snapshot
    {
        public required PathInfo[] Paths { get; init; }
        public required ModeInfo[] Modes { get; init; }
        public required int Index { get; init; }

        public ref PathInfo Path => ref Paths[Index];
        public uint Scaling => Paths[Index].targetInfo.scaling;

        /// <summary>Monitöre giden sinyalin modu (yoksa null).</summary>
        public ModeInfo? TargetMode
        {
            get
            {
                var idx = Paths[Index].targetInfo.modeInfoIdx;
                return idx < Modes.Length && Modes[idx].infoType == 2 ? Modes[idx] : null;
            }
        }

        /// <summary>Monitöre giden sinyalin çözünürlüğü (GPU ölçekliyorsa monitörün doğal çözünürlüğü olur).</summary>
        public (int Width, int Height)? TargetSize => TargetMode is { } m ? SizeOf(m) : null;
    }

    public static (int Width, int Height) SizeOf(ModeInfo targetMode) =>
        ((int)(targetMode.d & 0xFFFFFFFF), (int)(targetMode.d >> 32));

    public static Snapshot? Query(string gdiDeviceName)
    {
        for (int attempt = 0; attempt < 3; attempt++)
        {
            if (GetDisplayConfigBufferSizes(QDC_ONLY_ACTIVE_PATHS, out var np, out var nm) != 0) return null;
            var paths = new PathInfo[np];
            var modes = new ModeInfo[nm];
            int r = QueryDisplayConfig(QDC_ONLY_ACTIVE_PATHS, ref np, paths, ref nm, modes, IntPtr.Zero);
            if (r == ERROR_INSUFFICIENT_BUFFER) continue; // bu arada ekran eklendi/çıkarıldı, tekrar dene
            if (r != 0) return null;

            Array.Resize(ref paths, (int)np);
            Array.Resize(ref modes, (int)nm);
            for (int i = 0; i < paths.Length; i++)
                if (string.Equals(GetSourceName(paths[i]), gdiDeviceName, StringComparison.OrdinalIgnoreCase))
                    return new Snapshot { Paths = paths, Modes = modes, Index = i };
            return null;
        }
        return null;
    }

    /// <summary>
    /// Ölçekleme modunu ayarlar. <paramref name="nativeTarget"/> verilirse monitöre giden sinyal monitörün
    /// doğal moduna çekilir; böylece büyütmeyi monitör değil ekran kartı (GPU) yapar.
    /// </summary>
    /// <returns>Hata mesajı; başarılıysa null.</returns>
    public static string? SetScaling(string gdiDeviceName, uint scaling, ModeInfo? nativeTarget)
    {
        var snap = Query(gdiDeviceName);
        if (snap == null) return "Ekran yapılandırması okunamadı";

        ref var path = ref snap.Path;
        path.targetInfo.scaling = scaling;

        var idx = path.targetInfo.modeInfoIdx;
        if (nativeTarget is { } native && idx < snap.Modes.Length && snap.Modes[idx].infoType == 2)
        {
            var target = native;
            target.id = snap.Modes[idx].id;               // aynı monitör/kart kimliğini koru
            target.adapterId = snap.Modes[idx].adapterId;
            snap.Modes[idx] = target;
            path.targetInfo.refreshNumerator = (uint)(native.c & 0xFFFFFFFF);
            path.targetInfo.refreshDenominator = (uint)(native.c >> 32);
        }

        int r = SetDisplayConfig((uint)snap.Paths.Length, snap.Paths, (uint)snap.Modes.Length, snap.Modes,
            SDC_APPLY | SDC_USE_SUPPLIED_DISPLAY_CONFIG | SDC_ALLOW_CHANGES | SDC_SAVE_TO_DATABASE);
        return r == 0 ? null : $"Ölçekleme ayarlanamadı (kod {r})";
    }

    /// <summary>Daha önce alınmış bir yapılandırmayı olduğu gibi geri yükler.</summary>
    public static string? Restore(Snapshot snapshot)
    {
        int r = SetDisplayConfig((uint)snapshot.Paths.Length, snapshot.Paths, (uint)snapshot.Modes.Length, snapshot.Modes,
            SDC_APPLY | SDC_USE_SUPPLIED_DISPLAY_CONFIG | SDC_ALLOW_CHANGES | SDC_SAVE_TO_DATABASE);
        return r == 0 ? null : $"Eski ekran yapılandırması geri yüklenemedi (kod {r})";
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TargetPreferredMode
    {
        public DeviceInfoHeader header;
        public uint width;
        public uint height;
        public ulong a, b, c, d, e, f; // DISPLAYCONFIG_TARGET_MODE (kullanmıyoruz)
    }

    [DllImport("user32.dll")]
    private static extern int DisplayConfigGetDeviceInfo(ref TargetPreferredMode request);

    /// <summary>Monitörün kendi doğal (önerilen) çözünürlüğü, ör. 1920×1080.</summary>
    public static (int Width, int Height)? GetNativeSize(string gdiDeviceName)
    {
        var snap = Query(gdiDeviceName);
        if (snap == null) return null;
        var request = new TargetPreferredMode
        {
            header = new DeviceInfoHeader
            {
                type = 3, // DISPLAYCONFIG_DEVICE_INFO_GET_TARGET_PREFERRED_MODE
                size = (uint)Marshal.SizeOf<TargetPreferredMode>(),
                adapterId = snap.Path.targetInfo.adapterId,
                id = snap.Path.targetInfo.id
            }
        };
        return DisplayConfigGetDeviceInfo(ref request) == 0 && request.width > 0
            ? ((int)request.width, (int)request.height)
            : null;
    }

    private static string? GetSourceName(PathInfo path)
    {
        var request = new SourceDeviceName
        {
            header = new DeviceInfoHeader
            {
                type = 1, // DISPLAYCONFIG_DEVICE_INFO_GET_SOURCE_NAME
                size = (uint)Marshal.SizeOf<SourceDeviceName>(),
                adapterId = path.sourceInfo.adapterId,
                id = path.sourceInfo.id
            }
        };
        return DisplayConfigGetDeviceInfo(ref request) == 0 ? request.viewGdiDeviceName : null;
    }
}
