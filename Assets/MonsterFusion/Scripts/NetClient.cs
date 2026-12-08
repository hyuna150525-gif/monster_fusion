using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace MonsterFusion
{
    /// <summary>One relay message. Every field is optional; the server stamps "s" with the sender's slot.</summary>
    [Serializable]
    public class NetMsg
    {
        public string t;                 // type
        public int s = -1;               // sender slot (set by the server)
        public int to = -1;              // only this slot (-1 = whole room)
        public string room, name, g, label, id;
        public int uid, n = -1, f;
        public float[] p;
        public float r, v, hp, amt, dur;
        public NetPeer[] peers;
    }

    [Serializable] public class NetPeer { public int s; public string name; }

    /// <summary>A monster another player has put up for fusion and battles.</summary>
    public class SharedMonster
    {
        public int uid; public string label; public Genome g;
        MonsterInst inst;
        public MonsterInst Inst => inst ??= new MonsterInst { uid = uid, g = g };
    }

    /// <summary>Online play through the relay server on Render: up to 3 players in a room, each on their own PC.
    /// Keeps the roster and every player's shared monster; battle traffic is handed to <see cref="NetBattle"/>.
    /// Survives scene changes.</summary>
    public class NetClient : MonoBehaviour
    {
        public const string ServerUrl = "wss://monster-fusion.onrender.com";
        public const int MaxPlayers = 3;
        public static NetClient I { get; private set; }

        public enum State { Offline, Connecting, Online }
        public State Status { get; private set; }
        public string StatusText { get; private set; } = "오프라인";
        public int MySlot { get; private set; } = -1;
        public string Room { get; private set; }
        public readonly Dictionary<int, string> Names = new Dictionary<int, string>();
        public readonly Dictionary<int, SharedMonster> Shared = new Dictionary<int, SharedMonster>();
        /// <summary>uid of my own shared monster (0 = none).</summary>
        public int MySharedUid { get; private set; }

        public bool InRoom => Status == State.Online && MySlot >= 0;
        /// <summary>The lowest slot present runs the boss in online battles.</summary>
        public int HostSlot { get { int h = MySlot; foreach (var s in Names.Keys) if (h < 0 || s < h) h = s; return h; } }
        public bool IsHost => InRoom && HostSlot == MySlot;

        public event Action Changed;                 // roster / shares / status
        public event Action<NetMsg> Received;        // every message (battle sync listens here)

        ClientWebSocket ws;
        CancellationTokenSource cts;
        readonly ConcurrentQueue<string> inbox = new ConcurrentQueue<string>();
        readonly ConcurrentQueue<string> outbox = new ConcurrentQueue<string>();
        readonly SemaphoreSlim sendSignal = new SemaphoreSlim(0);

        public static NetClient Ensure()
        {
            if (I) return I;
            var go = new GameObject("MF_NetClient"); DontDestroyOnLoad(go);
            return I = go.AddComponent<NetClient>();
        }

        public static string PlayerName
        {
            get { var n = PlayerPrefs.GetString("mf_net_name", ""); if (n == "") { n = "연구원" + UnityEngine.Random.Range(100, 1000); PlayerName = n; } return n; }
            set { PlayerPrefs.SetString("mf_net_name", value); PlayerPrefs.Save(); }
        }
        public static string LastRoom { get => PlayerPrefs.GetString("mf_net_room", "1234"); set { PlayerPrefs.SetString("mf_net_room", value); PlayerPrefs.Save(); } }

        // ───────────── connection ─────────────
        public async void Connect(string room, string name)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            SetStatus(State.Offline, "웹 버전은 온라인 플레이를 지원하지 않습니다 — 다운로드 버전을 사용하세요.");
            return;
#else
            if (Status != State.Offline) Disconnect();
            Room = room; LastRoom = room; PlayerName = name;
            SetStatus(State.Connecting, "서버에 접속하는 중… (서버가 잠들어 있으면 깨어나는 데 1분 정도 걸립니다)");
            cts = new CancellationTokenSource();
            ws = new ClientWebSocket();
            ws.Options.KeepAliveInterval = TimeSpan.FromSeconds(20);
            var token = cts.Token; var sock = ws;
            try
            {
                using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(token))
                {
                    timeout.CancelAfter(TimeSpan.FromSeconds(90));
                    await sock.ConnectAsync(new Uri(ServerUrl), timeout.Token);
                }
            }
            catch (Exception e)
            {
                if (sock == ws) { SetStatus(State.Offline, "접속 실패: " + e.Message); ws = null; }
                return;
            }
            if (sock != ws) return;
            _ = Task.Run(() => ReceiveLoop(sock, token));
            _ = Task.Run(() => SendLoop(sock, token));
            Send(new NetMsg { t = "join", room = room, name = name });
#endif
        }

        public void Disconnect()
        {
            try { cts?.Cancel(); } catch { }
            try { ws?.Abort(); ws?.Dispose(); } catch { }
            ws = null; cts = null;
            MySlot = -1; Names.Clear(); Shared.Clear(); MySharedUid = 0;
            while (outbox.TryDequeue(out _)) { }
            SetStatus(State.Offline, "오프라인");
        }

        void OnDestroy() { if (I == this) { Disconnect(); I = null; } }
        void OnApplicationQuit() => Disconnect();

        async Task ReceiveLoop(ClientWebSocket sock, CancellationToken token)
        {
            var buf = new byte[64 * 1024];
            var sb = new StringBuilder();
            try
            {
                while (!token.IsCancellationRequested && sock.State == WebSocketState.Open)
                {
                    var res = await sock.ReceiveAsync(new ArraySegment<byte>(buf), token);
                    if (res.MessageType == WebSocketMessageType.Close) break;
                    sb.Append(Encoding.UTF8.GetString(buf, 0, res.Count));
                    if (res.EndOfMessage) { inbox.Enqueue(sb.ToString()); sb.Clear(); }
                }
            }
            catch { }
            if (!token.IsCancellationRequested) inbox.Enqueue("{\"t\":\"_closed\"}");
        }

        async Task SendLoop(ClientWebSocket sock, CancellationToken token)
        {
            try
            {
                while (!token.IsCancellationRequested)
                {
                    await sendSignal.WaitAsync(token);
                    while (outbox.TryDequeue(out var s))
                    {
                        if (sock.State != WebSocketState.Open) return;
                        var bytes = Encoding.UTF8.GetBytes(s);
                        await sock.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, token);
                    }
                }
            }
            catch { }
        }

        public void Send(NetMsg m)
        {
            if (ws == null) return;
            outbox.Enqueue(JsonUtility.ToJson(m));
            sendSignal.Release();
        }

        void SetStatus(State s, string text) { Status = s; StatusText = text; Changed?.Invoke(); }

        // ───────────── incoming ─────────────
        void Update()
        {
            int budget = 200;
            while (budget-- > 0 && inbox.TryDequeue(out var raw))
            {
                NetMsg m;
                try { m = JsonUtility.FromJson<NetMsg>(raw); } catch { continue; }
                if (m == null || m.t == null) continue;
                Handle(m);
            }
        }

        void Handle(NetMsg m)
        {
            switch (m.t)
            {
                case "_closed":
                    Disconnect(); SetStatus(State.Offline, "서버와 연결이 끊어졌습니다.");
                    return;
                case "full":
                    Disconnect(); SetStatus(State.Offline, $"방 「{m.room}」이(가) 가득 찼습니다 (최대 {MaxPlayers}명).");
                    return;
                case "welcome":
                    MySlot = m.s; Room = m.room;
                    SetStatus(State.Online, $"방 「{Room}」에 접속했습니다.");
                    return;
                case "roster":
                {
                    var before = new HashSet<int>(Names.Keys);
                    Names.Clear();
                    if (m.peers != null) foreach (var p in m.peers) Names[p.s] = p.name;
                    foreach (var s in new List<int>(Shared.Keys)) if (!Names.ContainsKey(s)) Shared.Remove(s);
                    // someone new: tell them what I'm sharing
                    bool newcomer = false; foreach (var s in Names.Keys) if (s != MySlot && !before.Contains(s)) newcomer = true;
                    if (newcomer) ResendShare();
                    Changed?.Invoke();
                    break;
                }
                case "share":
                    if (string.IsNullOrEmpty(m.g)) Shared.Remove(m.s);
                    else
                    {
                        var g = JsonUtility.FromJson<Genome>(m.g);
                        if (g != null) Shared[m.s] = new SharedMonster { uid = m.uid, label = m.label, g = g };
                    }
                    Changed?.Invoke();
                    break;
                case "fusedWith":
                    Say($"<color=#7fd8ff>{NameOf(m.s)}</color>님이 내 몬스터 <b>{m.label}</b>의 유전자로 합성했습니다.");
                    break;
                case "battle":
                    StartBattle(m.id, m.s);
                    break;
                case "chat":
                    Say($"<color=#7fd8ff>{NameOf(m.s)}</color>: {m.label}");
                    break;
            }
            Received?.Invoke(m);
        }

        static void Say(string s) { if (GameUI.I) GameUI.I.Log(s); }

        public string NameOf(int slot) => slot == MySlot ? PlayerName : Names.TryGetValue(slot, out var n) ? n : $"플레이어 {slot + 1}";

        // ───────────── sharing ─────────────
        public void Share(MonsterInst m)
        {
            MySharedUid = m != null ? m.uid : 0;
            if (m != null) Shared[MySlot] = new SharedMonster { uid = m.uid, label = m.Label, g = m.g };
            else Shared.Remove(MySlot);
            ResendShare();
            Changed?.Invoke();
        }

        void ResendShare()
        {
            if (!InRoom) return;
            Shared.TryGetValue(MySlot, out var sm);
            Send(new NetMsg { t = "share", uid = sm?.uid ?? 0, label = sm?.label, g = sm != null ? JsonUtility.ToJson(sm.g) : "" });
        }

        /// <summary>My shared monster is gone (fused away, sold, lost in battle): withdraw it.</summary>
        public void Forget(int uid) { if (MySharedUid != 0 && MySharedUid == uid) Share(null); }

        public MonsterInst MyShared => GameManager.I && MySharedUid != 0 ? GameManager.I.Find(MySharedUid) : null;

        // ───────────── battles ─────────────
        /// <summary>Who would fight if a battle started now: every player in the room with a shared monster.</summary>
        public List<int> BattleSlots()
        {
            var l = new List<int>();
            foreach (var s in Names.Keys) if (Shared.ContainsKey(s)) l.Add(s);
            l.Sort();
            return l;
        }

        /// <summary>Host: start a boss battle for everyone in the room.</summary>
        public bool HostBattle(BossDef boss, out string why)
        {
            why = null;
            if (!IsHost) { why = "방장(가장 먼저 들어온 사람)만 시작할 수 있습니다."; return false; }
            if (MyShared == null) { why = "먼저 내 몬스터를 공유하세요."; return false; }
            foreach (var s in Names.Keys) if (!Shared.ContainsKey(s)) { why = $"{NameOf(s)}님이 아직 몬스터를 공유하지 않았습니다."; return false; }
            Send(new NetMsg { t = "battle", id = boss.id });
            StartBattle(boss.id, MySlot);
            return true;
        }

        void StartBattle(string bossId, int from)
        {
            var gm = GameManager.I;
            var mine = MyShared;
            if (gm == null || mine == null) { Say("<color=#ff9a66>보스전 초대가 왔지만 공유한 몬스터가 없어 참가하지 못했습니다.</color>"); return; }
            var boss = Combat.Boss(bossId);
            if (boss == null) return;
            var team = new List<NetPilotInfo>();
            foreach (var s in BattleSlots())
            {
                var sm = Shared[s];
                team.Add(new NetPilotInfo { slot = s, name = NameOf(s), label = sm.label, g = s == MySlot ? mine.g.Clone() : sm.g.Clone(), uid = s == MySlot ? mine.uid : sm.uid });
            }
            if (!gm.SortieOnline(mine, boss, team, MySlot, out var why)) Say($"<color=#ff9a66>{why}</color>");
        }
    }

    /// <summary>A fighter in an online boss battle (mine or a remote player's).</summary>
    public class NetPilotInfo { public int slot, uid; public string name, label; public Genome g; }
}
