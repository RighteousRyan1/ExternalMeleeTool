using LiteNetLib;
using LiteNetLib.Utils;

namespace MeleeVoip.Net;

public class VoipHost : VoipSession {
    readonly EventBasedNetListener _listener = new();
    readonly NetManager _net;
    readonly NetDataWriter _writer = new();
    readonly Dictionary<byte, NetPeer> _clients = [];
    readonly Func<string> _localCode;
    readonly Func<VoipState> _getFrame;

    public override bool IsHost => true;
    public int Port => _net.LocalPort;

    public VoipHost(int port, SharedConfig shared, Func<string> localCode, Func<VoipState> getFrame) {
        Shared = shared;
        _localCode = localCode;
        _getFrame = getFrame;

        _net = new NetManager(_listener) { DisconnectTimeout = 10000 };
        _listener.ConnectionRequestEvent += OnConnectionRequest;
        _listener.PeerDisconnectedEvent += OnPeerDisconnected;
        _listener.NetworkReceiveEvent += OnReceive;

        if (!_net.Start(port)) throw new Exception($"Couldn't listen on {port}, ensure it's entirely unused.");
        Log.Ok($"Hosting on {_net.LocalPort}.");
    }

    void OnConnectionRequest(ConnectionRequest request) {
        string code;
        try {
            if (request.Data.GetString() != Handshakes.CONNECT_KEY) {
                request.Reject();
                return;
            }
            code = VoipState.CleanCode(request.Data.GetString());
        } catch {
            request.Reject();
            return;
        }

        if (code == string.Empty) {
            Reject(request, "Your connect code wasn't found. Set ConnectCode in config.json or use 'me'");
            return;
        }
        if (code == _localCode() || Peers.ContainsValue(code)) {
            Reject(request, $"{code} is already part of this session. how did you get here lol");
            return;
        }

        // in an online match, only people in it can join
        var frame = _getFrame();
        if (frame.Ingame && frame.FindPort(_localCode()) >= 0 && frame.FindPort(code) < 0) {
            Reject(request, "you're not in the host's match");
            return;
        }

        byte id = 1;
        while (_clients.ContainsKey(id)) id++;
        if (id == 255) {
            Reject(request, "it's full");
            return;
        }

        var peer = request.Accept();
        peer.Tag = id;

        // their id, the settings and everyone already here
        _writer.Reset();
        _writer.Put((byte)MsgType.Welcome);
        _writer.Put(id);
        Handshakes.WriteShared(_writer, Shared);
        _writer.Put((byte)(Peers.Count + 1));
        _writer.Put(Handshakes.HOST_ID);
        _writer.Put(_localCode());
        foreach (var (otherId, otherCode) in Peers) {
            _writer.Put(otherId);
            _writer.Put(otherCode);
        }
        peer.Send(_writer, DeliveryMethod.ReliableOrdered);

        // tell everyone else
        _writer.Reset();
        _writer.Put((byte)MsgType.PeerJoined);
        _writer.Put(id);
        _writer.Put(code);
        SendToClients(DeliveryMethod.ReliableOrdered, id);

        _clients[id] = peer;
        AddPeer(id, code);
        Log.Ok($"{code} joined.");
    }

    static void Reject(ConnectionRequest request, string reason) {
        Log.Warn($"Someone was rejected for reason '{reason}'");
        var w = new NetDataWriter();
        w.Put(reason);
        request.Reject(w);
    }

    void OnPeerDisconnected(NetPeer peer, DisconnectInfo info) {
        if (peer.Tag is not byte id) return;

        Log.Info($"{Peers[id]} left.");
        _clients.Remove(id);
        RemovePeer(id);

        _writer.Reset();
        _writer.Put((byte)MsgType.PeerLeft);
        _writer.Put(id);
        SendToClients(DeliveryMethod.ReliableOrdered);
    }

    void OnReceive(NetPeer peer, NetPacketReader reader, byte channel, DeliveryMethod method) {
        if (peer.Tag is byte id && reader.AvailableBytes >= 4 && (MsgType)reader.GetByte() == MsgType.Voice) {
            var seq = reader.GetUShort();
            var opus = reader.GetRemainingBytes();

            // pass it on to everyone else
            _writer.Reset();
            _writer.Put((byte)MsgType.Voice);
            _writer.Put(id);
            _writer.Put(seq);
            _writer.Put(opus);
            SendToClients(DeliveryMethod.Unreliable, id);

            OnVoice(id, seq, opus);
        }
        reader.Recycle();
    }

    public override void SendVoice(ushort seq, ReadOnlySpan<byte> opus) {
        _writer.Reset();
        _writer.Put((byte)MsgType.Voice);
        _writer.Put(Handshakes.HOST_ID);
        _writer.Put(seq);
        _writer.Put(opus);
        SendToClients(DeliveryMethod.Unreliable);
    }

    // shares settings with server
    public void SetShared(SharedConfig shared) {
        Shared = shared;
        _writer.Reset();
        _writer.Put((byte)MsgType.Settings);
        Handshakes.WriteShared(_writer, Shared);
        SendToClients(DeliveryMethod.ReliableOrdered);
    }

    void SendToClients(DeliveryMethod method, byte? except = null) {
        foreach (var (id, peer) in _clients) {
            if (id != except) peer.Send(_writer, method);
        }
    }

    public override void Poll() => _net.PollEvents();

    public override void Dispose() {
        _net.Stop(true);
        GC.SuppressFinalize(this);
    }
}
