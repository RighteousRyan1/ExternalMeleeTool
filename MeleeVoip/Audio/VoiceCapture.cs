using static MeleeVoip.Audio.OpenAL.AlNative;

namespace MeleeVoip.Audio;

// mic frames are 20ms a piece
public sealed unsafe class VoiceCapture : IDisposable {
    IntPtr _device;
    readonly short[] _frame = new short[AudioEngine.FRAME_SAMPLES];

    public string DeviceName { get; }

    public VoiceCapture(string? inputDevice) {
        EnsureResolver();
        // a quarter second so a slow loop doesnt overflow it
        const int BUFFER_SAMPLES = AudioEngine.SAMPLE_RATE / 4;

        _device = alcCaptureOpenDevice(inputDevice, AudioEngine.SAMPLE_RATE, AL_FORMAT_MONO16, BUFFER_SAMPLES);
        if (_device == IntPtr.Zero && inputDevice != null) {
            Log.Warn($"Couldn't open '{inputDevice}', using the default.");
            _device = alcCaptureOpenDevice(null, AudioEngine.SAMPLE_RATE, AL_FORMAT_MONO16, BUFFER_SAMPLES);
        }
        if (_device == IntPtr.Zero) throw new InvalidOperationException("Couldn't open a microphone.");

        DeviceName = GetAlcString(_device, ALC_CAPTURE_DEVICE_SPECIFIER) ?? "?";
        alcCaptureStart(_device);

        // prolly hacky xd
        DeviceName = DeviceName.Replace("OpenAL Soft on ", string.Empty);
        Log.Ok($"Microphone: {DeviceName}");
    }

    // reads microphone
    public bool TryReadFrame(out ReadOnlySpan<short> frame) {
        frame = default;
        if (_device == IntPtr.Zero) return false;

        if (GetAlcInteger(_device, ALC_CAPTURE_SAMPLES) < AudioEngine.FRAME_SAMPLES) return false;
        fixed (short* p = _frame) {
            alcCaptureSamples(_device, p, AudioEngine.FRAME_SAMPLES);
        }
        frame = _frame;
        return true;
    }

    public void Dispose() {
        if (_device == IntPtr.Zero) return;
        alcCaptureStop(_device);
        alcCaptureCloseDevice(_device);
        _device = IntPtr.Zero;
    }
}
