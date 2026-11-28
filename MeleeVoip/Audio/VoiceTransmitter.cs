using Concentus;
using Concentus.Enums;

namespace MeleeVoip.Audio;

public class VoiceTransmitter {
    const int MAX_PACKET = 1275; // largest possible single Opus frame

    readonly IOpusEncoder _encoder;
    readonly short[] _scratch = new short[AudioEngine.FRAME_SAMPLES];
    readonly byte[] _packet = new byte[MAX_PACKET];
    TransmitConfig _config;
    float _micGain;
    long _gateOpenUntil;
    bool _wasTransmitting;

    /// <summary>Goes up by one for every frame sent.</summary>
    public ushort Sequence { get; private set; }
    /// <summary>Level of the last frame in dB, for the mic command.</summary>
    public float LastLevelDb { get; private set; } = -96f;
    public bool IsTransmitting { get; private set; }
    /// <summary>Stops sending no matter what.</summary>
    public bool SelfMuted { get; set; }

    public VoiceTransmitter(TransmitConfig config, float micGain) {
        _encoder = OpusCodecFactory.CreateEncoder(AudioEngine.SAMPLE_RATE, 1, OpusApplication.OPUS_APPLICATION_VOIP, null);
        _encoder.UseInbandFEC = true;
        _encoder.PacketLossPercent = 10;
        _encoder.Complexity = 8;
        _config = config;
        _micGain = micGain;
        Apply(config, micGain);
    }

    // applies transmit settings
    public void Apply(TransmitConfig config, float micGain) {
        _config = config;
        _micGain = Math.Max(0f, micGain);
        _encoder.Bitrate = Math.Clamp(config.OpusBitrate, 6000, 128000);
    }

    // handles a mic frame/section
    public bool Process(ReadOnlySpan<short> pcm, out ReadOnlySpan<byte> packet) {
        packet = default;

        // gain and level
        double sumSquares = 0;
        for (int i = 0; i < pcm.Length; i++) {
            var s = Math.Clamp(pcm[i] * _micGain, short.MinValue, short.MaxValue);
            _scratch[i] = (short)s;
            sumSquares += s * s;
        }
        var rms = Math.Sqrt(sumSquares / pcm.Length) / short.MaxValue;
        LastLevelDb = rms > 0 ? (float)(20 * Math.Log10(rms)) : -96f;

        bool open;
        var now = Environment.TickCount64;
        if (LastLevelDb >= _config.DbThresh) _gateOpenUntil = now + _config.HoldMs;
        open = now < _gateOpenUntil;
        open &= !SelfMuted;

        IsTransmitting = open;
        if (!open) {
			// uses a new encoder for the next speaking frame
            if (_wasTransmitting) _encoder.ResetState();
            _wasTransmitting = false;
            return false;
        }
        _wasTransmitting = true;

        int len = _encoder.Encode(_scratch, AudioEngine.FRAME_SAMPLES, _packet, _packet.Length);
        if (len <= 0) return false;

        packet = _packet.AsSpan(0, len);
        Sequence++;
        return true;
    }
}
