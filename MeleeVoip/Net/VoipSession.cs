namespace MeleeVoip.Net;

public abstract class VoipSession : IDisposable {
    // everyone in session
    public readonly Dictionary<byte, string> Peers = [];
    // host settings
    public SharedConfig Shared = new();

    public abstract bool IsHost { get; }

    public event Action<byte>? PeerJoined;
    public event Action<byte>? PeerLeft;
    // speaker id, sequence, opus packet
    public event Action<byte, ushort, byte[]>? VoiceReceived;

    public abstract void SendVoice(ushort seq, ReadOnlySpan<byte> opus);
    public abstract void Poll();
    public abstract void Dispose();

    protected void AddPeer(byte id, string code) {
        Peers[id] = code;
        PeerJoined?.Invoke(id);
    }

    protected void RemovePeer(byte id) {
        if (Peers.Remove(id)) PeerLeft?.Invoke(id);
    }

    protected void OnVoice(byte id, ushort seq, byte[] data) => VoiceReceived?.Invoke(id, seq, data);
}
