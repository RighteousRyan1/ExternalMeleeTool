using LiteNetLib;
using LiteNetLib.Utils;

namespace MeleeVoip.Net;

// I AM USING LITENETLIB BECAUSE IT IS THE ONLY THING I KNOW

public class VoipClient : VoipSession {
    const int RETRY_MS = 5000;

    readonly EventBasedNetListener _listener = new();
    readonly NetManager _net;
    readonly NetDataWriter _writer = new();
    readonly string _host;
    readonly int _port;
    readonly Func<string> _localCode;
    NetPeer? _server;
    bool _welcomed, _rejected;
    long _retryAt;

    public override bool IsHost => false;
    public bool IsConnected => _welcomed && _server?.ConnectionState == ConnectionState.Connected;

    public VoipClient(string host, int port, Func<string> localCode) {
        _host = host;
        _port = port;
        _localCode = localCode;

        _net = new NetManager(_listener) { DisconnectTimeout = 10000 };
        _listener.PeerDisconnectedEvent += OnDisconnected;
        _listener.NetworkReceiveEvent += OnReceive;

        if (!_net.Start()) throw new Exception("Couldn't open a UDP socket.");
        Connect();
    }

    void Connect() {
        var code = _localCode();

        // if for whatever reason the code isnt detected just reject
        if (code == string.Empty) {
            Log.Warn("No connect code yet, set ConnectCode in config.json or use 'me'.");
            _retryAt = Environment.TickCount64 + RETRY_MS;
            return;
        }

        _server = _net.Connect(_host, _port, Handshakes.WriteHello(code));
        if (_server == null) {
            Log.Error($"Couldn't find '{_host}'.");
            _retryAt = Environment.TickCount64 + RETRY_MS;
        }
    }

    void OnDisconnected(NetPeer peer, DisconnectInfo info) {
        foreach (var id in Peers.Keys.ToList()) RemovePeer(id);
        _welcomed = false;

        // gives reason for rejection :(
        if (info.Reason == DisconnectReason.ConnectionRejected || info.Reason == DisconnectReason.RemoteConnectionClose) {
            var reason = info.AdditionalData.AvailableBytes > 0 ? info.AdditionalData.GetString() : "no reason given";
            Log.Error($"Join disallowed: {reason}. Use 'retry' to try again.");
            _rejected = true;
            return;
        }

        Log.Warn(info.Reason == DisconnectReason.ConnectionFailed ? "Couldn't reach the host. Be sure to forward the port or have a traversal connection." : "Lost the host.");
        _retryAt = Environment.TickCount64 + RETRY_MS;
    }

    void OnReceive(NetPeer peer, NetPacketReader reader, byte channel, DeliveryMethod method) {
        switch ((MsgType)reader.GetByte()) {
            case MsgType.Welcome:
                reader.GetByte(); // current client's id, not needed
                Shared = Handshakes.ReadShared(reader);
                int count = reader.GetByte();
                for (int i = 0; i < count; i++) AddPeer(reader.GetByte(), reader.GetString());
                _welcomed = true;
                Log.Ok("Joined.");
                break;
            case MsgType.PeerJoined:
                var id = reader.GetByte();
                var code = reader.GetString();
                AddPeer(id, code);
                break;
            case MsgType.PeerLeft:
                var leftId = reader.GetByte();
                RemovePeer(leftId);
                break;
            case MsgType.Voice:
                OnVoice(reader.GetByte(), reader.GetUShort(), reader.GetRemainingBytes());
                break;
            case MsgType.Settings:
                Shared = Handshakes.ReadShared(reader);
                break;
        }
        reader.Recycle();
    }

    public override void SendVoice(ushort seq, ReadOnlySpan<byte> opus) {
        if (!IsConnected) return;
        _writer.Reset();
        _writer.Put((byte)MsgType.Voice);
        _writer.Put(seq);
        _writer.Put(opus);
        _server!.Send(_writer, DeliveryMethod.Unreliable);
    }

    public void Retry() {
        _rejected = false;
        _retryAt = Environment.TickCount64;
    }

    public override void Poll() {
        _net.PollEvents();
        if (!_rejected && _retryAt != 0 && Environment.TickCount64 >= _retryAt) {
            _retryAt = 0;
            Connect();
        }
    }

    public override void Dispose() {
        _net.Stop(true);
        GC.SuppressFinalize(this);
    }
}
