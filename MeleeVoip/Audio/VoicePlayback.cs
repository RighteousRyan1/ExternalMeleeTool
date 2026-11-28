using System.Numerics;
using Concentus;
using static MeleeVoip.Audio.OpenAL.AlNative;

namespace MeleeVoip.Audio;

// partly ai generated. really just struggled to get this part to fucking WORK
public sealed unsafe class VoicePlayback : IDisposable {
    const int BUFFER_COUNT = 10;
    const int PREBUFFER_PACKETS = 5;       // 100 ms
    const int PREBUFFER_MAX_WAIT_MS = 60;  // or just start after this for short words
    const int TARGET_QUEUED = 5;           // ~100 ms queued
    const int MAX_BUFFERED = 50;           // 1s, after is dropped
    const int MAX_BACKLOG = 8;             // 160 ms
    const int SENDER_ACTIVE_MS = 40;       // a packet this recent means they're still talking

    readonly uint _source;
    readonly uint[] _buffers = new uint[BUFFER_COUNT];
    readonly Stack<uint> _freeBuffers = new();
    readonly IOpusDecoder _decoder;
    readonly SortedDictionary<ushort, byte[]> _jitter = new(new SeqComparer());
    readonly short[] _pcm = new short[AudioEngine.FRAME_SAMPLES];

    // doppler
    const float SPEED_SMOOTHING_SECONDS = 0.08f;
    float _lastDistance = -1f;
    long _lastDistanceAt;
    float _closingSpeed;

    bool _playing;
    ushort _nextSeq;
    long _firstPacketAt;
    float _gain = 1f;
    float _pitch = 1f;
    float _brightness = 1f;

    // muffling is a low-pass on the decoded audio
    const float OPEN_CUTOFF_HZ = 12000f;
    const float CLOSED_CUTOFF_HZ = 600f;
    float _b0 = 1, _b1, _b2, _a1, _a2;   // biquad coefficients
    float _x1, _x2, _y1, _y2;            // biquad state
    bool _filtering;

    // TickCount64 of the last packet
    public long LastPacketAt { get; private set; }
    public bool IsSpeaking => Environment.TickCount64 - LastPacketAt < 250;

    public VoicePlayback() {
        _decoder = OpusCodecFactory.CreateDecoder(AudioEngine.SAMPLE_RATE, 1, null);

        uint src;
        alGenSources(1, &src);
        _source = src;
        fixed (uint* b = _buffers) alGenBuffers(BUFFER_COUNT, b);
        foreach (var b in _buffers) _freeBuffers.Push(b);

        // position is relative to the listener and gets set every frame
        alSourcei(_source, AL_SOURCE_RELATIVE, 1);
        alSource3f(_source, AL_POSITION, 0, 0, 0);
    }

    public void Push(ushort seq, byte[] opus) {
        LastPacketAt = Environment.TickCount64;

        // too late, already filled in
        if (_playing && SeqLess(seq, _nextSeq)) return;
        if (_jitter.Count == 0) _firstPacketAt = LastPacketAt;
        _jitter.TryAdd(seq, opus);

        while (_jitter.Count > MAX_BUFFERED) _jitter.Remove(_jitter.Keys.First());
    }

    public void SetSpatial(Vector3 direction, float gain, float pitch = 1f, float brightness = 1f) {
        alSource3f(_source, AL_POSITION, direction.X, direction.Y, direction.Z);
        if (Math.Abs(gain - _gain) > 0.0001f) {
            _gain = gain;
            alSourcef(_source, AL_GAIN, gain);
        }
        if (Math.Abs(pitch - _pitch) > 0.0005f) {
            _pitch = pitch;
            alSourcef(_source, AL_PITCH, pitch);
        }
        if (Math.Abs(brightness - _brightness) > 0.002f) SetBrightness(brightness);
    }

    void SetBrightness(float brightness) {
        _brightness = Math.Clamp(brightness, 0f, 1f);
        _filtering = _brightness < 0.999f;
        if (!_filtering) return;

        // biquad low-pass, cutoff slides from open to closed
        float cutoff = OPEN_CUTOFF_HZ * MathF.Pow(CLOSED_CUTOFF_HZ / OPEN_CUTOFF_HZ, 1f - _brightness);
        float w = 2f * MathF.PI * cutoff / AudioEngine.SAMPLE_RATE;
        float alpha = MathF.Sin(w) / (2f * 0.7071f);
        float cosw = MathF.Cos(w);
        float a0 = 1f + alpha;
        _b0 = (1f - cosw) / 2f / a0;
        _b1 = (1f - cosw) / a0;
        _b2 = _b0;
        _a1 = -2f * cosw / a0;
        _a2 = (1f - alpha) / a0;
    }

    void ApplyMuffle() {
        if (!_filtering) {
            _x1 = _x2 = _y1 = _y2 = 0f; // so old audio doesn't replay
            return;
        }
        for (int i = 0; i < _pcm.Length; i++) {
            float x = _pcm[i];
            float y = _b0 * x + _b1 * _x1 + _b2 * _x2 - _a1 * _y1 - _a2 * _y2;
            _x2 = _x1; _x1 = x;
            _y2 = _y1; _y1 = y;
            _pcm[i] = (short)Math.Clamp(y, short.MinValue, short.MaxValue);
        }
    }

    public float TrackClosingSpeed(float? distance) {
        long now = System.Diagnostics.Stopwatch.GetTimestamp();
        if (distance == null) {
            _lastDistance = -1f;
            _closingSpeed = 0f;
            return 0f;
        }
        if (_lastDistance >= 0f) {
            float dt = (now - _lastDistanceAt) / (float)System.Diagnostics.Stopwatch.Frequency;
            if (dt > 0.0005f) {
                float instant = (_lastDistance - distance.Value) / dt;
                float alpha = 1f - MathF.Exp(-dt / SPEED_SMOOTHING_SECONDS);
                _closingSpeed += (instant - _closingSpeed) * alpha;
                _lastDistance = distance.Value;
                _lastDistanceAt = now;
            }
        } else {
            _lastDistance = distance.Value;
            _lastDistanceAt = now;
        }
        return _closingSpeed;
    }

    public void Update() {
        // get played buffers back
        int processed;
        alGetSourcei(_source, AL_BUFFERS_PROCESSED, &processed);
        while (processed-- > 0) {
            uint b;
            alSourceUnqueueBuffers(_source, 1, &b);
            _freeBuffers.Push(b);
        }

        int queued;
        alGetSourcei(_source, AL_BUFFERS_QUEUED, &queued);

        if (!_playing) {
            if (_jitter.Count == 0) return;
            bool waitedLongEnough = Environment.TickCount64 - _firstPacketAt >= PREBUFFER_MAX_WAIT_MS;
            if (_jitter.Count < PREBUFFER_PACKETS && !waitedLongEnough) return;

            _playing = true;
            _nextSeq = _jitter.Keys.First();
            _decoder.ResetState();
        }

        // doppler pitch plays audio faster or slower than the sender produces it. slower playback piles packets up
        // skip a frame whenever too many are waiting
        while (_jitter.Count > MAX_BACKLOG) {
            var oldest = _jitter.Keys.First();
            _jitter.Remove(oldest);
            _nextSeq = (ushort)(oldest + 1);
        }

        while (queued < TARGET_QUEUED && _freeBuffers.Count > 0) {
            if (!DecodeNext(queued)) {
                // about to run dry while they're still talking, so fill with a concealment frame instead of cutting out
                if (queued < 2 && _jitter.Count == 0 && Environment.TickCount64 - LastPacketAt < SENDER_ACTIVE_MS) {
                    _decoder.Decode([], _pcm, AudioEngine.FRAME_SAMPLES, false);
                } else {
                    break;
                }
            }
            QueuePcm();
            queued++;
        }

        if (queued == 0 && _jitter.Count == 0) {
            // talk spurt over
            _playing = false;
            return;
        }

        int state;
        alGetSourcei(_source, AL_SOURCE_STATE, &state);
        if (state != AL_PLAYING && queued > 0) alSourcePlay(_source);
    }

    bool DecodeNext(int queued) {
        if (_jitter.Remove(_nextSeq, out var packet)) {
            _decoder.Decode(packet, _pcm, AudioEngine.FRAME_SAMPLES, false);
            _nextSeq++;
            return true;
        }
        if (_jitter.Count == 0) return false; // underrun

        // the packet we want is missing but later ones exist. if there's still audio queued, give it a moment to show up
        if (queued >= 2) return false;

        // big gap, either lots of loss or the sender restarted, so skip ahead
        var first = _jitter.Keys.First();
        if ((short)(first - _nextSeq) > 5) {
            _nextSeq = first;
            _jitter.Remove(_nextSeq, out packet);
            _decoder.Decode(packet, _pcm, AudioEngine.FRAME_SAMPLES, false);
            _nextSeq++;
            return true;
        }

        if (_jitter.TryGetValue((ushort)(_nextSeq + 1), out var next)) {
            // the next packet has a low bitrate copy of this one
            _decoder.Decode(next, _pcm, AudioEngine.FRAME_SAMPLES, true);
        } else {
            _decoder.Decode([], _pcm, AudioEngine.FRAME_SAMPLES, false);
        }
        _nextSeq++;
        return true;
    }

    void QueuePcm() {
        var b = _freeBuffers.Pop();
        ApplyMuffle();
        fixed (short* p = _pcm) {
            alBufferData(b, AL_FORMAT_MONO16, p, _pcm.Length * sizeof(short), AudioEngine.SAMPLE_RATE);
        }
        alSourceQueueBuffers(_source, 1, &b);
    }

    static bool SeqLess(ushort a, ushort b) => (short)(a - b) < 0;

    sealed class SeqComparer : IComparer<ushort> {
        public int Compare(ushort x, ushort y) => (short)(x - y);
    }

    public void Dispose() {
        alSourceStop(_source);
        uint s = _source;
        alDeleteSources(1, &s);
        fixed (uint* b = _buffers) alDeleteBuffers(BUFFER_COUNT, b);
    }
}
