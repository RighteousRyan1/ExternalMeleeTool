using static MeleeVoip.Audio.OpenAL.AlNative;

namespace MeleeVoip.Audio;

public sealed unsafe class AudioEngine : IDisposable {
    public const int SAMPLE_RATE = 48000;
    // 20 ms of audio plus the opus frame size
    public const int FRAME_SAMPLES = 960;

    IntPtr _device, _context;
    readonly bool _hrtfAvail;

    public string DeviceName { get; private set; } = string.Empty;

    public AudioEngine(string? outputDevice, SpatializationConfig spatial) {
        EnsureResolver();

        _device = alcOpenDevice(outputDevice);
        if (_device == IntPtr.Zero && outputDevice != null) {
            Log.Warn($"Couldn't open '{outputDevice}', using the default.");
            _device = alcOpenDevice(null);
        }
        if (_device == IntPtr.Zero) throw new InvalidOperationException("Couldn't open an audio output device.");

        DeviceName = GetAlcString(_device, ALC_ALL_DEVICES_SPECIFIER) ?? GetAlcString(_device, ALC_DEVICE_SPECIFIER) ?? "?";
        _hrtfAvail = LoadHrtfExtension(_device);

        var attrs = BuildAttributes(spatial);
        fixed (int* a = attrs) {
            _context = alcCreateContext(_device, a);
        }
        if (_context == IntPtr.Zero) throw new InvalidOperationException("Couldn't create an OpenAL context.");
        alcMakeContextCurrent(_context);

        // we do the volume falloff ourselves, openal just does direction
        alDistanceModel(AL_NONE);
        alListener3f(AL_POSITION, 0, 0, 0);
        // looking into the screen, +Y up
        float* orientation = stackalloc float[] { 0, 0, -1, 0, 1, 0 };
        alListenerfv(AL_ORIENTATION, orientation);

        Log.Ok($"Output: {DeviceName}");
    }
    public static void SetMasterVolume(float volume) => alListenerf(AL_GAIN, Math.Max(0f, volume));

    // swaps between hrtf and regular stereo voices
    public bool ApplySpatialization(SpatializationConfig spatial) {
        if (!_hrtfAvail) {
            if (spatial.Mode == SpatializationMode.Hrtf)
                Log.Warn("HRTF isn't available on this device.");
            return false;
        }
        var attrs = BuildAttributes(spatial);
        bool ok;
        fixed (int* a = attrs) {
            ok = alcResetDeviceSOFT(_device, a);
        }
        return ok;
    }
    // devices that work w hrtf
    public List<string> ListHrtfs() {
        var list = new List<string>();
        if (!_hrtfAvail) return list;
        int count = GetAlcInteger(_device, ALC_NUM_HRTF_SPECIFIERS_SOFT);
        for (int i = 0; i < count; i++) {
            if (alcGetStringiSOFT(_device, ALC_HRTF_SPECIFIER_SOFT, i) is { } s) list.Add(s);
        }
        return list;
    }

    int[] BuildAttributes(SpatializationConfig spatial) {
        var attrs = new List<int>();
        if (_hrtfAvail) {
            attrs.Add(ALC_HRTF_SOFT);
            attrs.Add(spatial.Mode == SpatializationMode.Hrtf ? ALC_TRUE : ALC_FALSE);

            if (spatial.Mode == SpatializationMode.Hrtf && !string.IsNullOrWhiteSpace(spatial.HrtfName)) {
                var hrtfs = ListHrtfs();
                int idx = hrtfs.FindIndex(h => h.Equals(spatial.HrtfName, StringComparison.OrdinalIgnoreCase));
                if (idx >= 0) {
                    attrs.Add(ALC_HRTF_ID_SOFT);
                    attrs.Add(idx);
                } else {
                    Log.Warn($"HRTF '{spatial.HrtfName}' doesn't exist, check 'devices'.");
                }
            }
        }
        attrs.Add(0);
        return [.. attrs];
    }

    public static List<string> ListOutputDevices() {
        EnsureResolver();
        var list = GetAlcStringList(IntPtr.Zero, ALC_ALL_DEVICES_SPECIFIER);
        return list.Count > 0 ? list : GetAlcStringList(IntPtr.Zero, ALC_DEVICE_SPECIFIER);
    }

    public static List<string> ListCaptureDevices() {
        EnsureResolver();
        return GetAlcStringList(IntPtr.Zero, ALC_CAPTURE_DEVICE_SPECIFIER);
    }

    public void Dispose() {
        if (_context != IntPtr.Zero) {
            alcMakeContextCurrent(IntPtr.Zero);
            alcDestroyContext(_context);
            _context = IntPtr.Zero;
        }
        if (_device != IntPtr.Zero) {
            alcCloseDevice(_device);
            _device = IntPtr.Zero;
        }
    }
}
