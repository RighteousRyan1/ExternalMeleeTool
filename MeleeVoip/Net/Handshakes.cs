using ExternalMeleeTool.Melee.Collision;
using LiteNetLib.Utils;

namespace MeleeVoip.Net;

public enum MsgType : byte {
    Welcome = 1,
    PeerJoined = 2,
    PeerLeft = 3,
    Voice = 4,
    Settings = 5,
}

public static class Handshakes {
    public const string CONNECT_KEY = "MeleeVoip";
    public const byte HOST_ID = 0;

    public static NetDataWriter WriteHello(string connectCode) {
        var w = new NetDataWriter();
        w.Put(CONNECT_KEY);
        w.Put(connectCode);
        return w;
    }

    public static void WriteShared(NetDataWriter w, SharedConfig s) {
        w.Put(s.Falloff.MinDistance);
        w.Put(s.Falloff.MaxDistance);

        w.Put(s.Doppler.Enabled);
        w.Put(s.Doppler.MaxPitchShift);
        w.Put(s.Doppler.FullShiftSpeed);

        w.Put(s.Occlusion.Enabled);
        w.Put(s.Occlusion.MaxVolumeLoss);
        w.Put(s.Occlusion.PlatformAmount);
        w.Put((byte)s.Occlusion.Materials.Count);
        foreach (var (material, amount) in s.Occlusion.Materials) {
            w.Put((byte)material);
            w.Put(amount);
        }
    }

    public static SharedConfig ReadShared(NetDataReader r) {
        var s = new SharedConfig();
        s.Falloff.MinDistance = r.GetFloat();
        s.Falloff.MaxDistance = r.GetFloat();

        s.Doppler.Enabled = r.GetBool();
        s.Doppler.MaxPitchShift = r.GetFloat();
        s.Doppler.FullShiftSpeed = r.GetFloat();

        s.Occlusion.Enabled = r.GetBool();
        s.Occlusion.MaxVolumeLoss = r.GetFloat();
        s.Occlusion.PlatformAmount = r.GetFloat();
        s.Occlusion.Materials.Clear();
        int count = r.GetByte();
        for (int i = 0; i < count; i++) s.Occlusion.Materials[(CollMaterial)r.GetByte()] = r.GetFloat();
        return s;
    }
}
