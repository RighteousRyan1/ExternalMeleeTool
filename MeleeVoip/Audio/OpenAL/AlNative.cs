using System.Reflection;
using System.Runtime.InteropServices;

namespace MeleeVoip.Audio.OpenAL;

#pragma warning disable IDE1006, SYSLIB1054 // keep the C names

// ts was ai generated cuz no shot i was finding allat.
public static unsafe class AlNative {
    const string LIB = "openal";

    // alc
    public const int ALC_FALSE = 0;
    public const int ALC_TRUE = 1;
    public const int ALC_DEFAULT_DEVICE_SPECIFIER = 0x1004;
    public const int ALC_DEVICE_SPECIFIER = 0x1005;
    public const int ALC_DEFAULT_ALL_DEVICES_SPECIFIER = 0x1012;
    public const int ALC_ALL_DEVICES_SPECIFIER = 0x1013;
    public const int ALC_CAPTURE_DEVICE_SPECIFIER = 0x310;
    public const int ALC_CAPTURE_DEFAULT_DEVICE_SPECIFIER = 0x311;
    public const int ALC_CAPTURE_SAMPLES = 0x312;

    // ALC_SOFT_HRTF
    public const int ALC_HRTF_SOFT = 0x1992;
    public const int ALC_HRTF_STATUS_SOFT = 0x1993;
    public const int ALC_NUM_HRTF_SPECIFIERS_SOFT = 0x1994;
    public const int ALC_HRTF_SPECIFIER_SOFT = 0x1995;
    public const int ALC_HRTF_ID_SOFT = 0x1996;

    // al
    public const int AL_NONE = 0;
    public const int AL_SOURCE_RELATIVE = 0x202;
    public const int AL_POSITION = 0x1004;
    public const int AL_PITCH = 0x1003;
    public const int AL_GAIN = 0x100A;
    public const int AL_ORIENTATION = 0x100F;
    public const int AL_SOURCE_STATE = 0x1010;
    public const int AL_PLAYING = 0x1012;
    public const int AL_BUFFERS_QUEUED = 0x1015;
    public const int AL_BUFFERS_PROCESSED = 0x1016;
    public const int AL_FORMAT_MONO16 = 0x1101;

    static AlNative() {
        NativeLibrary.SetDllImportResolver(typeof(AlNative).Assembly, Resolve);
    }

    /// <summary>Call this before anything else so the library resolver is set up.</summary>
    public static void EnsureResolver() { }

    static IntPtr Resolve(string name, Assembly assembly, DllImportSearchPath? path) {
        if (name != LIB) return IntPtr.Zero;

        string[] candidates =
            OperatingSystem.IsWindows() ? ["soft_oal", "soft_oal.dll", "OpenAL32.dll"] :
            OperatingSystem.IsMacOS() ? ["libopenal.dylib", "libopenal.1.dylib", "/opt/homebrew/opt/openal-soft/lib/libopenal.dylib", "/usr/local/opt/openal-soft/lib/libopenal.dylib"] :
            ["libopenal.so", "libopenal.so.1"];

        foreach (var c in candidates) {
            if (NativeLibrary.TryLoad(c, assembly, path, out var handle)) return handle;
        }
        // last try is next to the exe in runtimes/<rid>/native
        var rid = RuntimeInformation.RuntimeIdentifier;
        var local = Path.Combine(AppContext.BaseDirectory, "runtimes", rid, "native", candidates[0]);
        return NativeLibrary.TryLoad(local, out var h) ? h : IntPtr.Zero;
    }

    [DllImport(LIB)] public static extern IntPtr alcOpenDevice([MarshalAs(UnmanagedType.LPUTF8Str)] string? deviceName);
    [DllImport(LIB)] public static extern byte alcCloseDevice(IntPtr device);
    [DllImport(LIB)] public static extern IntPtr alcCreateContext(IntPtr device, int* attrList);
    [DllImport(LIB)] public static extern void alcDestroyContext(IntPtr context);
    [DllImport(LIB)] public static extern byte alcMakeContextCurrent(IntPtr context);
    [DllImport(LIB)] public static extern IntPtr alcGetString(IntPtr device, int param);
    [DllImport(LIB)] public static extern void alcGetIntegerv(IntPtr device, int param, int size, int* values);
    [DllImport(LIB)] public static extern byte alcIsExtensionPresent(IntPtr device, [MarshalAs(UnmanagedType.LPUTF8Str)] string extName);
    [DllImport(LIB)] public static extern IntPtr alcGetProcAddress(IntPtr device, [MarshalAs(UnmanagedType.LPUTF8Str)] string funcName);
    [DllImport(LIB)] public static extern int alcGetError(IntPtr device);

    [DllImport(LIB)] public static extern IntPtr alcCaptureOpenDevice([MarshalAs(UnmanagedType.LPUTF8Str)] string? deviceName, uint frequency, int format, int bufferSize);
    [DllImport(LIB)] public static extern byte alcCaptureCloseDevice(IntPtr device);
    [DllImport(LIB)] public static extern void alcCaptureStart(IntPtr device);
    [DllImport(LIB)] public static extern void alcCaptureStop(IntPtr device);
    [DllImport(LIB)] public static extern void alcCaptureSamples(IntPtr device, void* buffer, int samples);

    [DllImport(LIB)] public static extern void alGenSources(int n, uint* sources);
    [DllImport(LIB)] public static extern void alDeleteSources(int n, uint* sources);
    [DllImport(LIB)] public static extern void alSourcef(uint source, int param, float value);
    [DllImport(LIB)] public static extern void alSource3f(uint source, int param, float v1, float v2, float v3);
    [DllImport(LIB)] public static extern void alSourcei(uint source, int param, int value);
    [DllImport(LIB)] public static extern void alGetSourcei(uint source, int param, int* value);
    [DllImport(LIB)] public static extern void alSourcePlay(uint source);
    [DllImport(LIB)] public static extern void alSourceStop(uint source);
    [DllImport(LIB)] public static extern void alSourceQueueBuffers(uint source, int n, uint* buffers);
    [DllImport(LIB)] public static extern void alSourceUnqueueBuffers(uint source, int n, uint* buffers);
    [DllImport(LIB)] public static extern void alGenBuffers(int n, uint* buffers);
    [DllImport(LIB)] public static extern void alDeleteBuffers(int n, uint* buffers);
    [DllImport(LIB)] public static extern void alBufferData(uint buffer, int format, void* data, int size, int freq);
    [DllImport(LIB)] public static extern void alListenerf(int param, float value);
    [DllImport(LIB)] public static extern void alListener3f(int param, float v1, float v2, float v3);
    [DllImport(LIB)] public static extern void alListenerfv(int param, float* values);
    [DllImport(LIB)] public static extern void alDistanceModel(int model);
    [DllImport(LIB)] public static extern int alGetError();

    static delegate* unmanaged[Cdecl]<IntPtr, int, int, IntPtr> _alcGetStringiSOFT;
    static delegate* unmanaged[Cdecl]<IntPtr, int*, byte> _alcResetDeviceSOFT;

    /// <summary>Loads the HRTF functions for <paramref name="device"/>.</summary>
    public static bool LoadHrtfExtension(IntPtr device) {
        if (alcIsExtensionPresent(device, "ALC_SOFT_HRTF") == 0) return false;
        _alcGetStringiSOFT = (delegate* unmanaged[Cdecl]<IntPtr, int, int, IntPtr>)alcGetProcAddress(device, "alcGetStringiSOFT");
        _alcResetDeviceSOFT = (delegate* unmanaged[Cdecl]<IntPtr, int*, byte>)alcGetProcAddress(device, "alcResetDeviceSOFT");
        return _alcGetStringiSOFT != null && _alcResetDeviceSOFT != null;
    }

    public static string? alcGetStringiSOFT(IntPtr device, int param, int index) =>
        _alcGetStringiSOFT == null ? null : Marshal.PtrToStringUTF8(_alcGetStringiSOFT(device, param, index));

    public static bool alcResetDeviceSOFT(IntPtr device, int* attribs) =>
        _alcResetDeviceSOFT != null && _alcResetDeviceSOFT(device, attribs) != 0;

    /// <summary>One string from alcGetString.</summary>
    public static string? GetAlcString(IntPtr device, int param) => Marshal.PtrToStringUTF8(alcGetString(device, param));

    /// <summary>A list of strings from alcGetString (device names).</summary>
    public static List<string> GetAlcStringList(IntPtr device, int param) {
        var result = new List<string>();
        var ptr = (byte*)alcGetString(device, param);
        if (ptr == null) return result;
        while (*ptr != 0) {
            var s = Marshal.PtrToStringUTF8((IntPtr)ptr)!;
            result.Add(s);
            ptr += System.Text.Encoding.UTF8.GetByteCount(s) + 1;
        }
        return result;
    }

    public static int GetAlcInteger(IntPtr device, int param) {
        int value = 0;
        alcGetIntegerv(device, param, 1, &value);
        return value;
    }
}
