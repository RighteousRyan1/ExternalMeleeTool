using System.Collections.Concurrent;
using System.Numerics;
using MeleeVoip.Audio;
using MeleeVoip.Net;

namespace MeleeVoip;
public class VoipProgram(string configPath) : IDisposable {
    readonly string _configPath = configPath;
    readonly ConcurrentQueue<string> _commands = new();
    readonly Dictionary<byte, VoicePlayback> _playbacks = [];
    VoipConfig _config = VoipConfig.LoadOrCreate(configPath);
    string _localCode = string.Empty;
    bool _running = true;

    EMTManager _emt = null!;
    AudioEngine _audio = null!;
    VoiceCapture? _capture;
    VoiceTransmitter _transmitter = null!;
    VoipSession _session = null!;

    public void Enqueue(string command) => _commands.Enqueue(command);
    public void Stop() => _running = false;

    public void Run(string? joinAddress, int? portOverride) {
        _localCode = VoipState.CleanCode(_config.ConnectCode);
        if (_localCode == string.Empty) Log.Warn("No connect code set, using the one from your first match.");

        _emt = new EMTManager(_config.StageRefresh);
        _emt.Start();

        StartAudio();

        int port = portOverride ?? _config.Port;
        if (joinAddress == null) {
            var host = new VoipHost(port, _config.GetShared(), () => _localCode, () => _emt.Current);
            _session = host;
        } else {
            var (address, joinPort) = ParseAddress(joinAddress, port);
            _session = new VoipClient(address, joinPort, () => _localCode);
        }

        _session.PeerJoined += id => _playbacks[id] = new VoicePlayback();
        _session.PeerLeft += id => {
            if (_playbacks.Remove(id, out var playback)) playback.Dispose();
        };
        _session.VoiceReceived += (id, seq, opus) => {
            if (_playbacks.TryGetValue(id, out var playback)) playback.Push(seq, opus);
        };

        while (_running) {
            while (_commands.TryDequeue(out var command)) HandleCommand(command);

            // determines local user code from the match
            if (_localCode == string.Empty) _localCode = _emt.Current.LocalCode;

            _session.Poll();

            while (_capture != null && _capture.TryReadFrame(out var pcm)) {
                if (_transmitter.Process(pcm, out var packet)) _session.SendVoice(_transmitter.Sequence, packet);
            }

            UpdatePlaybacks();
            Thread.Sleep(2);
        }
    }

    void UpdatePlaybacks() {
        var frame = _emt.Current;
        var shared = _session.Shared;

        int me = frame.Ingame ? frame.FindPort(_localCode) : -1;
        bool doppler = shared.Doppler.Enabled && _config.Spatialization.DopplerEnabled;
        bool occlusion = shared.Occlusion.Enabled && _config.Spatialization.OcclusionEnabled;

        foreach (var (id, playback) in _playbacks) {
            var code = _session.Peers[id];
            float volume = _config.GetPlayerVolume(code);
            int port = me >= 0 ? frame.FindPort(code) : -1;

            if (port < 0) {
                // not in a match or no roster, so full volume
                playback.TrackClosingSpeed(null);
                playback.SetSpatial(Vector3.Zero, volume);
            } else if (frame.Alive[me] && frame.Alive[port]) {
                var listener = frame.Positions[me];
                var speaker = frame.Positions[port];
                float distance = Vector2.Distance(listener, speaker);
                float closingSpeed = playback.TrackClosingSpeed(distance);

                float pitch = doppler ? Spatializer.DopplerPitch(shared.Doppler, closingSpeed) : 1f;
                float muffle = occlusion ? Spatializer.Occlusion(shared.Occlusion, listener, speaker, frame.Lines) : 0f;
                float gain = Spatializer.Falloff(shared.Falloff, distance) * volume * (1f - muffle * shared.Occlusion.MaxVolumeLoss);
                var direction = Spatializer.Direction(listener, speaker, _config.Spatialization.Mode);

                playback.SetSpatial(direction, gain, pitch, 1f - muffle);
            } else {
                // dead players can't be heard and can't hear anyone
                playback.TrackClosingSpeed(null);
                playback.SetSpatial(Vector3.Zero, 0f);
            }
            playback.Update();
        }
    }

    void StartAudio() {
        _audio = new AudioEngine(_config.Audio.OutputDevice, _config.Spatialization);
        AudioEngine.SetMasterVolume(_config.Audio.MasterVolume);

        try {
            _capture = new VoiceCapture(_config.Audio.InputDevice);
        } catch (Exception e) {
            Log.Error($"{e.Message} You won't be able to talk.");
        }
        _transmitter = new VoiceTransmitter(_config.Transmit, _config.Audio.MicGain);
    }

    void HandleCommand(string line) {
        var args = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (args.Length == 0) return;
        string Arg(int i) => i < args.Length ? args[i] : string.Empty;

        switch (args[0].ToLower()) {
            case "help": PrintHelp(); break;
            case "quit": _running = false; break;
            case "status": PrintStatus(); break;
            case "mic": Log.Basic($"Mic: {_transmitter.LastLevelDb:0.0} dB, threshold {_config.Transmit.DbThresh} dB"); break;
            case "hrtf":
                _config.Spatialization.Mode = _config.Spatialization.Mode == SpatializationMode.Hrtf ? SpatializationMode.Standard : SpatializationMode.Hrtf;
                _audio.ApplySpatialization(_config.Spatialization);
                Save();
                break;
            case "doppler":
                _config.Spatialization.DopplerEnabled = !_config.Spatialization.DopplerEnabled;
                Log.Info($"Doppler {OnOff(_config.Spatialization.DopplerEnabled)}");
                Save();
                break;
            case "occlusion":
                _config.Spatialization.OcclusionEnabled = !_config.Spatialization.OcclusionEnabled;
                Log.Info($"Occlusion {OnOff(_config.Spatialization.OcclusionEnabled)}");
                Save();
                break;
            case "master" when float.TryParse(Arg(1), out var master):
                _config.Audio.MasterVolume = master / 100f;
                AudioEngine.SetMasterVolume(_config.Audio.MasterVolume);
                Save();
                break;
            case "micgain" when float.TryParse(Arg(1), out var gain):
                _config.Audio.MicGain = gain / 100f;
                _transmitter.Apply(_config.Transmit, _config.Audio.MicGain);
                Save();
                break;
            case "vol" when float.TryParse(Arg(2), out var vol):
                _config.Audio.PlayerVolumes[VoipState.CleanCode(Arg(1))] = vol / 100f;
                Save();
                break;
            case "mute":
                _config.Audio.MutedPlayers.Add(VoipState.CleanCode(Arg(1)));
                Save();
                break;
            case "unmute":
                _config.Audio.MutedPlayers.Remove(VoipState.CleanCode(Arg(1)));
                Save();
                break;
            case "mutemic":
                _transmitter.SelfMuted = !_transmitter.SelfMuted;
                Log.Info(_transmitter.SelfMuted ? "Mic muted" : "Mic live");
                break;
            case "me":
                if (Arg(1) != string.Empty) {
                    _localCode = VoipState.CleanCode(Arg(1));
                    _config.ConnectCode = _localCode;
                    Save();
                }
                Log.Info($"You are {(_localCode == string.Empty ? "unknown" : _localCode)}");
                break;
            case "reload": Reload(); break;
            case "retry": (_session as VoipClient)?.Retry(); break;
            default: Log.Warn($"Unknown command."); break;
        }
    }

    static void PrintHelp() {
        // i'd make this more modular but i truly don't need to. this is a small ahh project
        Log.Basic("""
            status               view players and talking status
            mic                  your mic level compared to the threshold
            hrtf                 switch between HRTF and normal panning
            doppler              toggles doppler scale locally only
            occlusion            toggles voice muffling behind geometry
            master <%>           master volume
            micgain <%>          mic gain
            vol <code> <%>       one player's volume (vol ABCD#123 50)
            un/mute <code>       stop hearing someone
            mutemic              mute or unmute your mic
            me [code]            show or set your connect code
            reload               reload config.json (the host sends the shared settings out again)
            retry                try joining again after the host turned you away
            quit                 leave
            """);
    }

    void PrintStatus() {
        var frame = _emt.Current;
        Log.Basic($"Dolphin: {(!_emt.Connected ? "not found" : frame.Ingame ? "in a match" : "idle")}");
        Log.Basic($"You: {(_localCode == string.Empty ? "unknown" : _localCode)}");

        if (_session.Peers.Count == 0) Log.Basic("By yourself.");

        int me = frame.Ingame ? frame.FindPort(_localCode) : -1;
        foreach (var (id, code) in _session.Peers) {
            int port = frame.Ingame ? frame.FindPort(code) : -1;
            string where = "not in the match";
            if (port >= 0) {
                where = $"P{port + 1}{(frame.Alive[port] ? string.Empty : ", dead")}";
                if (me >= 0) where += $", {Vector2.Distance(frame.Positions[me], frame.Positions[port]):0} units";
            }
            Log.Basic($"  {code,-10} {(_playbacks[id].IsSpeaking ? "TALKING" : "       ")}  vol {_config.GetPlayerVolume(code) * 100:0}%  {where}");
        }
    }

    void Reload() {
        _config = VoipConfig.LoadOrCreate(_configPath);
        AudioEngine.SetMasterVolume(_config.Audio.MasterVolume);
        _audio.ApplySpatialization(_config.Spatialization);
        _transmitter.Apply(_config.Transmit, _config.Audio.MicGain);
        _emt.Refresh = _config.StageRefresh;

        if (_session is VoipHost host) host.SetShared(_config.GetShared());
        Log.Ok("Config reloaded. Any changed devices necessitate a restart.");
    }

    void Save() {
        try {
            _config.Save(_configPath);
        } 
        catch (Exception e) {
            Log.Error($"Couldn't save the config: {e.Message}");
        }
    }

    static string OnOff(bool on) => on ? "on" : "off";

    static (string Host, int Port) ParseAddress(string address, int defaultPort) {
        int colon = address.LastIndexOf(':');
        if (colon > 0 && int.TryParse(address[(colon + 1)..], out var port)) return (address[..colon], port);
        return (address, defaultPort);
    }

    public void Dispose() {
        foreach (var playback in _playbacks.Values) playback.Dispose();
        _session?.Dispose();
        _capture?.Dispose();
        _audio?.Dispose();
        _emt?.Dispose();
        GC.SuppressFinalize(this);
    }
}
