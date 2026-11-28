using System.Text.Json;
using System.Text.Json.Serialization;
using ExternalMeleeTool.Melee.Collision;

namespace MeleeVoip;

public enum SpatializationMode { Hrtf, Standard }

/// <summary>How often the stage collision gets read again, since it moves on some stages.</summary>
public enum StageRefresh {
    // a few times a second
    Periodic,
    // once per game
    Once,
    EveryFrame,
}

public class AudioConfig {
    public string? InputDevice { get; set; }
    public string? OutputDevice { get; set; }
    public float MasterVolume { get; set; } = 1f;
    public float MicGain { get; set; } = 1f;
    // connect code to volume
    public Dictionary<string, float> PlayerVolumes { get; set; } = [];
    public List<string> MutedPlayers { get; set; } = [];
}

public class SpatializationConfig {
    public SpatializationMode Mode { get; set; } = SpatializationMode.Hrtf;
    public string? HrtfName { get; set; }
    // these two only change what's heard, the host's setting has to be on too
    public bool DopplerEnabled { get; set; } = true;
    public bool OcclusionEnabled { get; set; } = true;
}

public class TransmitConfig {
    public float DbThresh { get; set; } = -30f;
    // prevents voice cutoff
    public int HoldMs { get; set; } = 300;
    public int OpusBitrate { get; set; } = 24000;
}

// everything below is host only, joining players get the host's
public class FalloffConfig {
    public float MinDistance { get; set; } = 20f;
    public float MaxDistance { get; set; } = 200f;
}

public class DopplerConfig {
    public bool Enabled { get; set; } = true;
    public float MaxPitchShift { get; set; } = 0.1f;
    // measured in units
    public float FullShiftSpeed { get; set; } = 300f;
}

public class OcclusionConfig {
    public bool Enabled { get; set; } = true;
    public float MaxVolumeLoss { get; set; } = 0.6f;
    public float PlatformAmount { get; set; } = 0.15f;
    public Dictionary<CollMaterial, float> Materials { get; set; } = new() {
        [CollMaterial.Basic] = 0.45f,
        [CollMaterial.Rock] = 0.6f,
        [CollMaterial.Grass] = 0.35f,
        [CollMaterial.Dirt] = 0.4f,
        [CollMaterial.Wood] = 0.3f,
        [CollMaterial.LightMetal] = 0.35f,
        [CollMaterial.HeavyMetal] = 0.55f,
        [CollMaterial.Cloth] = 0.1f,
        [CollMaterial.AlienGoop] = 0.25f,
        [CollMaterial.Felt] = 0.15f,
        [CollMaterial.Water] = 0.2f,
        [CollMaterial.Glass] = 0.12f,
        [CollMaterial.TurtleShell] = 0.3f,
        [CollMaterial.Snow] = 0.25f,
        [CollMaterial.Ice] = 0.4f,
        [CollMaterial.FlatZone] = 0.3f,
        [CollMaterial.Swamp] = 0.3f,
        [CollMaterial.Cardboard] = 0.2f,
    };
}

// net shared config
public class SharedConfig {
    public FalloffConfig Falloff { get; set; } = new();
    public DopplerConfig Doppler { get; set; } = new();
    public OcclusionConfig Occlusion { get; set; } = new();
}

public class VoipConfig {
    public string? ConnectCode { get; set; }
    public int Port { get; set; } = 51500;
    public StageRefresh StageRefresh { get; set; } = StageRefresh.Periodic;
    public AudioConfig Audio { get; set; } = new();
    public SpatializationConfig Spatialization { get; set; } = new();
    public TransmitConfig Transmit { get; set; } = new();
    public FalloffConfig Falloff { get; set; } = new();
    public DopplerConfig Doppler { get; set; } = new();
    public OcclusionConfig Occlusion { get; set; } = new();

    static readonly JsonSerializerOptions JsonOptions = new() {
        WriteIndented = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static VoipConfig LoadOrCreate(string path) {
        if (!File.Exists(path)) {
            var config = new VoipConfig();
            config.Save(path);
            Log.Info($"Made {path}");
            return config;
        }
        return JsonSerializer.Deserialize<VoipConfig>(File.ReadAllText(path), JsonOptions) ?? new();
    }

    public void Save(string path) => File.WriteAllText(path, JsonSerializer.Serialize(this, JsonOptions));

    public SharedConfig GetShared() => new() { Falloff = Falloff, Doppler = Doppler, Occlusion = Occlusion };

    public float GetPlayerVolume(string code) {
        if (Audio.MutedPlayers.Contains(code)) return 0f;
        return Audio.PlayerVolumes.GetValueOrDefault(code, 1f);
    }
}
