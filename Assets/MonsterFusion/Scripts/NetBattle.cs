using System.Collections.Generic;
using UnityEngine;

namespace MonsterFusion
{
    /// <summary>Online boss battle sync (added by BattleManager when the battle is online).
    /// Every player streams their own monster; the host (lowest slot) runs the boss and streams it, and tells the
    /// others which move it starts against whom. Each PC replays the boss's moves and applies damage only to its own
    /// monster; hits on the boss are reported to the host, who owns its health. If the host leaves, the next player
    /// takes the boss over.</summary>
    public class NetBattle : MonoBehaviour
    {
        public static NetBattle I { get; private set; }
        const float SendRate = 12f;           // state updates per second
        const float LostAfter = 12f;          // seconds without updates before a player drops out
        const float JoinGrace = 25f;          // scene loading takes longer on some PCs

        BattleManager bm;
        NetClient net;
        float sendT, startT;
        readonly Dictionary<int, MonsterPilot> remotes = new Dictionary<int, MonsterPilot>();
        readonly Dictionary<int, float> heard = new Dictionary<int, float>();

        /// <summary>A fighter's PC is still in this battle (connected and sending updates).</summary>
        bool InScene(int slot)
        {
            if (!net || !net.Names.ContainsKey(slot)) return false;
            float last = heard.TryGetValue(slot, out var h) ? h : startT + JoinGrace - LostAfter;
            return Time.time - last <= LostAfter;
        }

        /// <summary>The lowest slot still in this battle runs the boss (players who join the room later don't count).</summary>
        public int BattleHost
        {
            get
            {
                if (!net || !net.InRoom) return -1;
                int h = net.MySlot;
                foreach (var s in remotes.Keys) if (s < h && InScene(s)) h = s;
                return h;
            }
        }
        public bool IsHost => !net || !net.InRoom || BattleHost == net.MySlot;
        public IEnumerable<MonsterPilot> Remotes => remotes.Values;

        void Awake() => I = this;

        public void Init(BattleManager b, NetClient n)
        {
            bm = b; net = n;
            foreach (var p in bm.Pilots) if (p.Remote) remotes[p.NetSlot] = p;
            startT = Time.time;
            if (net) net.Received += OnMsg;
        }

        void OnDestroy()
        {
            if (net) net.Received -= OnMsg;
            if (I == this) I = null;
        }

        // ───────────── outgoing (static hooks called from MonsterPilot / BossAI) ─────────────
        static bool Live => I && I.net && I.net.InRoom;

        public static void PilotUsed(MonsterPilot p, Ability a)
        {
            if (!Live || p.Remote || p.Slots == null) return;
            I.net.Send(new NetMsg { t = "pa", n = p.Slots.IndexOf(a) });
        }

        public static void BossAttack(string id, MonsterPilot target)
        {
            if (!Live || !I.IsHost) return;
            int slot = target == null ? -1 : target.Remote ? target.NetSlot : I.net.MySlot;
            I.net.Send(new NetMsg { t = "ba", id = id, n = slot });
        }

        public static void BossHit(float dmg, Ability a, MonsterPilot from)
        {
            if (!Live) return;
            int idx = a != null && from != null && from.Slots != null ? from.Slots.IndexOf(a) : -1;
            I.net.Send(new NetMsg { t = "bh", amt = dmg, n = idx, to = I.BattleHost });
        }

        public static void BossEffect(string kind, float amt, float dur)
        {
            if (!Live) return;
            I.net.Send(new NetMsg { t = kind, amt = amt, dur = dur, to = I.BattleHost });
        }

        // ───────────── per frame ─────────────
        void Update()
        {
            if (!bm || !bm.Boss) return;
            var boss = bm.Boss;
            // whoever is host runs the boss; with no connection at all the fight goes on alone
            bool host = IsHost;
            if (boss.puppet == host) boss.puppet = !host;

            if (net && net.InRoom)
            {
                sendT -= Time.deltaTime;
                if (sendT <= 0)
                {
                    sendT = 1f / SendRate;
                    var me = bm.Pilot;
                    if (me) net.Send(new NetMsg { t = "ps", p = V(me.transform.position), r = me.transform.eulerAngles.y, v = me.NetSpeed, f = me.NetFlags, hp = me.Hp });
                    if (host) net.Send(new NetMsg { t = "bs", p = V(boss.transform.position), r = boss.transform.eulerAngles.y, hp = boss.Hp, v = BossSpeed(boss) });
                }
            }
            // players who left the room or went silent drop out
            foreach (var kv in remotes)
            {
                var p = kv.Value;
                if (!p || p.Dead) continue;
                if (!InScene(kv.Key))
                {
                    p.NetLost();
                    BattleHUD.Banner($"{p.Owner} 이탈", "연결이 끊어진 플레이어의 몬스터가 전투에서 빠졌습니다.", 2.5f);
                }
            }
        }

        static float BossSpeed(BossAI b) { var rig = b.GetComponentInChildren<CreatureRig>(); return rig ? rig.speed : 0; }
        static float[] V(Vector3 v) => new[] { v.x, v.y, v.z };
        static Vector3 V(float[] a) => a != null && a.Length >= 3 ? new Vector3(a[0], a[1], a[2]) : Vector3.zero;

        MonsterPilot PilotOf(int slot)
        {
            if (net && slot == net.MySlot) return bm.Pilot;
            return remotes.TryGetValue(slot, out var p) && p && p.gameObject.activeSelf ? p : null;
        }

        // ───────────── incoming ─────────────
        void OnMsg(NetMsg m)
        {
            if (!bm || !bm.Boss || m.s < 0) return;
            var boss = bm.Boss;
            switch (m.t)
            {
                case "ps":
                    if (remotes.TryGetValue(m.s, out var rp))
                    {
                        heard[m.s] = Time.time;
                        if (rp && rp.gameObject.activeSelf) rp.NetState(V(m.p), m.r, m.v, m.f, m.hp);
                    }
                    break;
                case "pa":
                    if (remotes.TryGetValue(m.s, out var ap) && ap) ap.PlayRemote(m.n);
                    break;
                case "bs":
                    if (boss.puppet && m.s == BattleHost) boss.NetState(V(m.p), m.r, m.hp, m.v);
                    break;
                case "ba":
                    if (boss.puppet) boss.RemoteAttack(m.id, PilotOf(m.n));
                    break;
                case "bh":
                    if (!boss.puppet && remotes.TryGetValue(m.s, out var hp))
                    {
                        Ability a = hp && hp.Slots != null && m.n >= 0 && m.n < hp.Slots.Count ? hp.Slots[m.n] : null;
                        boss.Hit(m.amt, a, hp);
                    }
                    break;
                case "bp":
                    if (!boss.puppet) boss.Poison(m.amt, m.dur);
                    break;
                case "bw":
                    if (!boss.puppet) boss.Weaken(m.amt, m.dur);
                    break;
            }
        }
    }
}
