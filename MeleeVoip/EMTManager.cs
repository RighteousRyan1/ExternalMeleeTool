using System.Numerics;
using ExternalMeleeTool;
using ExternalMeleeTool.GameComponents;
using ExternalMeleeTool.Melee.Collision;
using ExternalMeleeTool.Melee.Fighter;

namespace MeleeVoip;

public class VoipState {
    public bool Ingame;
    // position of listeners/emitters, by port
    public Vector2[] Positions = new Vector2[4];
    // by port
    public bool[] Alive = new bool[4];
    // by port
    public string[] Codes = [string.Empty, string.Empty, string.Empty, string.Empty];
    public int LocalPort = -1;
    public List<(Vector2 Start, Vector2 End, MapLine Line)> Lines = [];

    public string LocalCode => LocalPort >= 0 ? Codes[LocalPort] : string.Empty;

    public int FindPort(string code) => code == string.Empty ? -1 : Array.IndexOf(Codes, code);
    public static string CleanCode(string? code) => (code ?? string.Empty).Trim().ToUpper().Replace('＃', '#');
}

// reads the match from Dolphin on its own thread using EMT
public class EMTManager : IDisposable {
    readonly Thread _thread;
    bool _stop, _working, _ingame;
    long _rosterAt, _stageAt;
    string[] _codes = [string.Empty, string.Empty, string.Empty, string.Empty];
    int _localPort = -1;
    List<(Vector2 Start, Vector2 End, MapLine Line)> _lines = [];

    public volatile VoipState Current = new();
    public volatile StageRefresh Refresh;
    public bool Connected => _working;

    public EMTManager(StageRefresh refresh) {
        Refresh = refresh;
        _thread = new Thread(Run) { IsBackground = true };
    }

    public void Start() {
        Log.Info("Looking for Dolphin...");
        _thread.Start();
    }

    void Run() {
        while (!_stop) {
            try {
                if (!Dolphinterop.IsConnected) {
                    SetEMTHookStatus(false);
                    Current = new();
                    if (!Dolphinterop.Connect("GALE01")) {
                        Thread.Sleep(2000);
                        continue;
                    }
                }
                SetEMTHookStatus(true);

                if (!SceneData.GetSceneData().IsIngame) {
                    _ingame = false;
                    Current = new();
                    Thread.Sleep(100);
                    continue;
                }

                ReadMatch();
                Thread.Sleep(16);
            } catch (Exception e) {
                Log.Debug($"EMT read failed: {e.Message}");
                Thread.Sleep(2000);
            }
        }
    }

    void ReadMatch() {
        long now = Environment.TickCount64;

        bool started = !_ingame;
        if (started) {
            _ingame = true;
            _lines = [];
            _stageAt = 0;
            _rosterAt = 0;
        }

        // the codes only change between matches so once a second is plenty
        if (now - _rosterAt >= 1000) {
            _rosterAt = now;
            ReadRoster();
        }

        bool readStage = Refresh switch {
            StageRefresh.EveryFrame => true,
            // keeps trying until the stage loads....
            StageRefresh.Once => _lines.Count == 0 && now - _stageAt >= 250,
            _ => now - _stageAt >= 250,
        };
        if (readStage) {
            _stageAt = now;
            var lines = StageData.GetStageData().GetActiveStageLines();
            if (lines.Count > 0) _lines = lines;
        }

        var match = MatchData.GetMatchData(false);
        var frame = new VoipState { Ingame = true, Codes = _codes, LocalPort = _localPort, Lines = _lines };
        for (int i = 0; i < 4; i++) {
            var fighter = match.Fighters[i];
            if (fighter.SlotKind == SlotKind.None) continue;

            // currently, center of ecb. could be worth just using the character's head position but
            // that might make the doppler effect really goofy lol
            var pos = fighter.Position;
            frame.Positions[i] = new Vector2(pos.X, pos.Y) + fighter.CollData.ecb.Center;
            frame.Alive[i] = fighter.Stocks > 0 && fighter.AnimState > FtAnimState.Sleep;
        }
        Current = frame;

        if (started) {
            var roster = string.Join(", ", _codes.Select((c, i) => c == string.Empty ? null : $"P{i + 1} {c}").Where(c => c != null));
            if (roster != string.Empty) Log.Info($"Game started: {roster}");
        }
    }

    void ReadRoster() {
        _codes = [string.Empty, string.Empty, string.Empty, string.Empty];
        _localPort = -1;

        var scene = SceneData.GetSceneData();
        if (!SlippiOnlineData.IsSlippiOnline(scene)) return;

        var online = SlippiOnlineData.GetOnlineData(scene);
        if (!online.InOnlineMatch) return;

        for (int i = 0; i < 4; i++) _codes[i] = VoipState.CleanCode(online.PlayerData[i].ConnectCode);
        if (online.ClientPort < 4) _localPort = online.ClientPort;
    }

    void SetEMTHookStatus(bool hooked) {
        if (_working == hooked) return;
        _working = hooked;
        if (hooked) Log.Ok("Found Dolphin!");
        else Log.Warn("Lost Dolphin.");
    }

    public void Dispose() {
        _stop = true;
        _thread.Join(1000);
        GC.SuppressFinalize(this);
    }
}
