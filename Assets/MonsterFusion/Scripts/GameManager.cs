using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace MonsterFusion
{
    [Serializable]
    public class MonsterInst
    {
        public int uid;
        public Genome g;
        [NonSerialized] Traits traits;
        public Traits S => traits ??= MonsterDB.Evaluate(g);
        public float Eco => S.Eco;
        public string Label => S.name + " #" + uid;
    }

    [Serializable]
    public class SaveData
    {
        public int version = 4;
        public float coins = 350;
        public float earth = 0f;           // 지구 탈환율 (%): each invader boss defeated frees part of the planet
        public int nextUid = 1;
        public List<MonsterInst> owned = new List<MonsterInst>();
        public List<string> discovered = new List<string>();
        public int released;
        public int sold;
        public int fusions;
        public int bestGen;
        public bool introSeen;
        public bool saved;                 // the Invader Queen is dead → ending reached
        public bool dlc;                   // expansion "육지의 한계를 넘어서" bought
        public List<string> bossesDown = new List<string>();
        public int battles, wins;
        public float playTime;
    }

    /// <summary>Orders in transit — runtime only; finished instantly on load.</summary>
    public class Delivery { public Genome g; public bool premium; public float eta; public float total; public string Label => premium ? "특급 야생 표본" : "야생 표본"; }

    public class GameManager : MonoBehaviour
    {
        public static GameManager I { get; private set; }

        public const int Capacity = 8;              // biodome capacity
        public const float DeliveryTime = 8f;       // seconds
        public const float EarthFloor = 3f;
        public const float EarthCapWithoutGaia = 65f;

        public SaveData D { get; private set; }
        public readonly List<Delivery> deliveries = new List<Delivery>();

        /// <summary>Monsters still inside a tank (fusion result not yet transferred to the biodome).</summary>
        public readonly HashSet<int> held = new HashSet<int>();

        public event Action Changed;
        public event Action<string> Message;
        public event Action<MonsterInst> Added;      // appears in the world (biodome)
        public event Action<MonsterInst> Removed;    // leaves the world
        public event Action<MonsterInst> Delivered;  // order arrived (delivery chute)
        public event Action<MonsterInst, MonsterInst, MonsterInst> Fused; // a, b, result
        public event Action<MonsterInst> Released;
        public event Action Ending;

        public bool UIBlocking { get; set; }        // a panel is open → no player control
        float saveTimer;

        static string SavePath => Path.Combine(Application.persistentDataPath, "monster_fusion_save.json");

        void Awake()
        {
            if (I != null && I != this) { Destroy(gameObject); return; }
            I = this;
            Load();
        }

        void Start()
        {
            foreach (var m in D.owned) Added?.Invoke(m);
            Changed?.Invoke();
            ApplyBattleResult();
        }

        // ───────────── DLC ─────────────
        public static bool DlcCached;          // read by part filters in scenes without a GameManager

        public bool BuyDlc(out string why)
        {
            why = null;
            if (D.dlc) { why = "이미 구매했습니다."; return false; }
            if (Coins < MonsterDB.DlcPrice) { why = $"{MonsterDB.DlcPrice} 코인이 필요합니다."; return false; }
            D.coins -= MonsterDB.DlcPrice;
            D.dlc = DlcCached = true;
            Say($"<b>추가 콘텐츠 「{MonsterDB.DlcName}」</b> 해금! 날개·아가미·등지느러미·여러 개의 꼬리 유전자가 공급망에 풀렸습니다.");
            Save();
            return true;
        }

        // ───────────── Battles outside ─────────────
        public BossDef NextBoss => Combat.Bosses.Find(b => !D.bossesDown.Contains(b.id));
        public bool BossUnlocked(BossDef b) => b.dlc ? D.dlc : Combat.Bosses.IndexOf(b) <= MainBossesDown;
        public int MainBossesDown => D.bossesDown.FindAll(id => Combat.Bosses.Exists(b => b.id == id)).Count;

        /// <summary>Sends a monster out of the lab to fight a boss in the ruined city (the player controls it).</summary>
        public bool Sortie(MonsterInst m, BossDef boss, out string why, MonsterInst m2 = null)
        {
            why = null;
            if (m == null || held.Contains(m.uid) || !D.owned.Contains(m)) { why = "출격할 수 없는 몬스터입니다."; return false; }
            if (m2 != null && (m2 == m || held.Contains(m2.uid) || !D.owned.Contains(m2))) { why = "2P 몬스터를 출격시킬 수 없습니다."; return false; }
            if (m2 != null && boss != null && !Combat.CanFight(m2.g, boss, out why)) { why = "2P: " + why; return false; }
            if (boss == null || !BossUnlocked(boss)) { why = boss != null && boss.dlc ? $"추가 콘텐츠 「{MonsterDB.DlcName}」가 필요합니다." : "아직 위치가 밝혀지지 않은 침략자입니다."; return false; }
            if (!Combat.CanFight(m.g, boss, out why)) return false;
            BattleSetup.Pending = new BattleSetup { uid = m.uid, genome = m.g.Clone(), label = m.Label, bossId = boss.id };
            if (m2 != null) { BattleSetup.Pending.uid2 = m2.uid; BattleSetup.Pending.genome2 = m2.g.Clone(); BattleSetup.Pending.label2 = m2.Label; }
            DlcCached = D.dlc;
            D.battles++;
            Save();
            UnityEngine.SceneManagement.SceneManager.LoadScene("Outside");
            return true;
        }

        /// <summary>Online boss battle: every player in the room fights together, each from their own PC with their
        /// shared monster. Same stakes as a sortie (lost on defeat, reward on victory). The host picked the boss.</summary>
        public bool SortieOnline(MonsterInst m, BossDef boss, List<NetPilotInfo> team, int mySlot, out string why)
        {
            why = null;
            if (m == null || held.Contains(m.uid) || !D.owned.Contains(m)) { why = "공유한 몬스터로 출격할 수 없습니다."; return false; }
            if (boss == null) { why = "알 수 없는 침략자입니다."; return false; }
            if (!Combat.CanFight(m.g, boss, out why)) return false;
            BattleSetup.Pending = new BattleSetup { uid = m.uid, genome = m.g.Clone(), label = m.Label, bossId = boss.id, online = true, team = team, mySlot = mySlot };
            DlcCached = D.dlc;
            D.battles++;
            Save();
            UnityEngine.SceneManagement.SceneManager.LoadScene("Outside");
            return true;
        }

        /// <summary>Possession machine: take control of a monster in the training ground (no risk, no reward).</summary>
        public bool Possess(MonsterInst m, out string why)
        {
            why = null;
            if (m == null || !D.owned.Contains(m)) { why = "빙의할 수 없는 몬스터입니다."; return false; }
            BattleSetup.Pending = new BattleSetup { uid = m.uid, genome = m.g.Clone(), label = m.Label, bossId = "boss_ravager", training = true };
            BattleResult.Pending = null;
            DlcCached = D.dlc;
            Save();
            UnityEngine.SceneManagement.SceneManager.LoadScene("Outside");
            return true;
        }

        void ApplyBattleResult()
        {
            var r = BattleResult.Pending;
            BattleResult.Pending = null;
            if (r == null) return;
            var boss = Combat.Boss(r.bossId);
            if (!r.won)
            {
                // a monster that falls to a boss is lost for good
                var lost = D.owned.Find(x => x.uid == r.uid);
                if (lost != null) { D.owned.Remove(lost); Removed?.Invoke(lost); }
                if (r.coop) { var lost2 = D.owned.Find(x => x.uid == r.uid2); if (lost2 != null) { D.owned.Remove(lost2); Removed?.Invoke(lost2); } }
                Say(r.coop ? $"{r.label}와(과) {r.label2}이(가) {boss?.name ?? "침략자"}에게 쓰러져 소멸했습니다. 더 강한 몬스터를 합성해 다시 도전하세요."
                           : $"{r.label}이(가) {boss?.name ?? "침략자"}에게 쓰러져 소멸했습니다. 더 강한 몬스터를 합성해 다시 도전하세요.");
                Save();
                return;
            }
            D.wins++;
            bool first = !D.bossesDown.Contains(r.bossId);
            int reward = first ? boss.reward : boss.reward / 4;
            D.coins += reward;
            if (first)
            {
                D.bossesDown.Add(r.bossId);
                if (!boss.dlc) D.earth = Mathf.Min(100f, 100f * MainBossesDown / Combat.Bosses.Count);
            }
            Say($"<b>{boss.name} 격파!</b> 보상 +{reward} 코인" + (first && !boss.dlc ? $" · 지구 탈환율 {D.earth:0}%" : ""));
            if (r.bossId == "boss_queen" && first)
            {
                D.saved = true;
                Save();
                Ending?.Invoke();
                return;
            }
            var nb = NextBoss;
            if (first && nb != null && !boss.dlc) Say($"새로운 침략자 포착: <b>{nb.name}</b> — 출격 게이트에서 도전할 수 있습니다.");
            Save();
        }

        /// <summary>Monsters currently living in the biodome (not inside a tank).</summary>
        public IEnumerable<MonsterInst> InBiodome()
        {
            foreach (var m in D.owned) if (!held.Contains(m.uid)) yield return m;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            D.playTime += dt;

            // research grants
            float mul = IncomeMultiplier;
            foreach (var m in D.owned) D.coins += m.S.income * mul * dt / 60f;


            // deliveries
            for (int i = deliveries.Count - 1; i >= 0; i--)
            {
                var d = deliveries[i];
                d.eta -= dt;
                if (d.eta <= 0) { deliveries.RemoveAt(i); Arrive(d.g); }
            }

            saveTimer += dt;
            if (saveTimer > 10f) { saveTimer = 0; Save(); }
            Changed?.Invoke();
        }

        void OnApplicationQuit() => Save();
        void OnApplicationPause(bool p) { if (p) Save(); }

        public float IncomeMultiplier => .5f + D.earth / 100f;
        public int Coins => Mathf.FloorToInt(D.coins);
        public int Occupancy => D.owned.Count + deliveries.Count;
        public bool Discovered(string id) => D.discovered.Contains(id);
        public MonsterInst Find(int uid) => D.owned.Find(m => m.uid == uid);

        void Say(string s) => Message?.Invoke(s);

        void Discover(Genome g)
        {
            foreach (var id in MonsterDB.PartIds(g))
            {
                if (D.discovered.Contains(id)) continue;
                D.discovered.Add(id);
                var s = MonsterDB.Get(id);
                if (s != null) Say($"새로운 유전자 확보: <b>{s.name}</b> ({MonsterDB.GeneName[System.Array.IndexOf(MonsterDB.Kind, s.kind)]}) — 도감에 기록되었습니다.");
            }
        }

        MonsterInst Create(Genome g)
        {
            var m = new MonsterInst { uid = D.nextUid++, g = g };
            D.owned.Add(m);
            Discover(g);
            return m;
        }

        // ───────────── Ordering ─────────────
        /// <summary>Orders a wild specimen: a random monster made of the parts unlocked at the current Earth health.</summary>
        public bool Order(bool premium, out string why)
        {
            why = null;
            int price = premium ? MonsterDB.PremiumPrice : MonsterDB.WildPrice;
            if (Coins < price) { why = "코인이 부족합니다."; return false; }
            if (Occupancy >= Capacity) { why = $"생물 거주구가 가득 찼습니다 ({Capacity}마리)."; return false; }
            var g = MonsterDB.Wild(D.earth, premium, rnd);
            if (!MonsterFactory.CanBuild(g)) { why = "부위 데이터가 아직 없습니다."; return false; }
            D.coins -= price;
            var d = new Delivery { g = g, premium = premium, eta = DeliveryTime, total = DeliveryTime };
            deliveries.Add(d);
            Say($"{d.Label} 주문 완료. 바이오 공급망에서 포획해 배송 중…");
            Save();
            return true;
        }

        void Arrive(Genome g)
        {
            var m = Create(g);
            Say($"<b>{m.S.name}</b> 도착! 배송 파이프를 통해 결과 탱크로 들어옵니다.");
            if (Delivered != null)
            {
                held.Add(m.uid);          // the fusion machine shows it in the tank, then calls Transfer
                Delivered.Invoke(m);
            }
            else Added?.Invoke(m);
            Save();
        }

        // ───────────── Fusion ─────────────
        readonly System.Random rnd = new System.Random();

        /// <summary>The child genome for a given choice, before any mutation (used for the preview).</summary>
        public Genome Preview(MonsterInst a, MonsterInst b, bool[] fromB, int palette)
        {
            return MonsterDB.Child(a.g, b.g, fromB, palette);
        }

        public bool CanFuse(MonsterInst a, MonsterInst b, out string why)
        {
            why = null;
            if (a == null || b == null) { why = "유전자를 제공할 몬스터 두 마리를 고르세요."; return false; }
            if (a.uid == b.uid) { why = "서로 다른 두 마리가 필요합니다."; return false; }
            if (held.Contains(a.uid) || held.Contains(b.uid)) { why = "탱크에서 이송 중인 몬스터입니다."; return false; }
            int fee = MonsterDB.FusionFee(Preview(a, b, new bool[MonsterDB.GeneCount], 0));
            if (Coins < fee) { why = $"합성 비용 {fee} 코인이 부족합니다."; return false; }
            return true;
        }

        public string LastMutation { get; private set; }

        /// <summary>Commits the fusion immediately; the result stays "held" in the tank until <see cref="Transfer"/>.</summary>
        public MonsterInst Fuse(MonsterInst a, MonsterInst b)
        {
            if (!CanFuse(a, b, out var why)) { Say(why); return null; }
            var g = MonsterDB.Combine(a.g, b.g, rnd, out var mutation);
            LastMutation = mutation;
            D.coins -= MonsterDB.FusionFee(g);
            D.owned.Remove(a); D.owned.Remove(b);
            Removed?.Invoke(a); Removed?.Invoke(b);
            var m = new MonsterInst { uid = D.nextUid++, g = g };
            D.owned.Add(m);
            D.fusions++;
            D.bestGen = Mathf.Max(D.bestGen, g.gen);
            held.Add(m.uid);
            Fused?.Invoke(a, b, m);
            Save();
            return m;
        }

        public bool CanFuseOnline(MonsterInst mine, SharedMonster theirs, out string why)
        {
            why = null;
            if (mine == null || theirs == null || theirs.g == null) { why = "내 몬스터와 상대의 몬스터를 하나씩 고르세요."; return false; }
            if (!D.owned.Contains(mine) || held.Contains(mine.uid)) { why = "탱크에서 이송 중인 몬스터입니다."; return false; }
            int fee = MonsterDB.FusionFee(MonsterDB.Child(mine.g, theirs.g, new bool[MonsterDB.GeneCount], 0));
            if (Coins < fee) { why = $"합성 비용 {fee} 코인이 부족합니다."; return false; }
            return true;
        }

        /// <summary>Online fusion: my monster + another player's shared monster (theirs stays with them). My monster
        /// is used up like in any fusion; the child may grow two or three heads. It arrives through the delivery tank.</summary>
        public MonsterInst FuseOnline(MonsterInst mine, SharedMonster theirs)
        {
            if (!CanFuseOnline(mine, theirs, out var why)) { Say(why); return null; }
            var g = MonsterDB.CombineOnline(mine.g, theirs.g, rnd, out var mutation);
            LastMutation = mutation;
            D.coins -= MonsterDB.FusionFee(g);
            D.owned.Remove(mine); Removed?.Invoke(mine);
            var m = Create(g);
            D.fusions++;
            D.bestGen = Mathf.Max(D.bestGen, g.gen);
            Say($"온라인 합성 완료: <b>{m.S.name}</b> — 결과 탱크로 들어옵니다.");
            if (Delivered != null) { held.Add(m.uid); Delivered.Invoke(m); }      // the fusion machine shows it, then calls Transfer
            else { if (!string.IsNullOrEmpty(LastMutation)) { Say($"돌연변이! {LastMutation}"); LastMutation = null; } Added?.Invoke(m); }
            Save();
            return m;
        }

        /// <summary>Called by the fusion machine once the result has emerged.</summary>
        public void Transfer(MonsterInst m)
        {
            if (!held.Remove(m.uid)) return;
            if (!string.IsNullOrEmpty(LastMutation)) { Say($"돌연변이! {LastMutation}"); LastMutation = null; }
            if (m.S.IsGaia) Say("<b>가이아 각성.</b> 정화·냉각·복원이 모두 한계를 넘었습니다. 이 생명이라면 지구를 되살릴 수 있습니다.");
            Added?.Invoke(m);
            Save();
        }

        // ───────────── Release to the dying Earth ─────────────
        public float ReleaseGain(MonsterInst m)
        {
            if (m.S.IsGaia) return 100f - D.earth;
            return Mathf.Max(0, Mathf.Min(EarthCapWithoutGaia, D.earth + MonsterDB.EarthGain(m.S)) - D.earth);
        }

        public void Release(MonsterInst m)
        {
            if (m == null || held.Contains(m.uid) || !D.owned.Contains(m)) return;
            float gain = ReleaseGain(m);
            int reward = MonsterDB.ReleaseReward(m.S);
            string nm = m.S.name;
            bool gaia = m.S.IsGaia;
            D.owned.Remove(m);
            D.earth += gain;
            D.coins += reward;
            D.released++;
            Removed?.Invoke(m);
            Released?.Invoke(m);
            if (gaia)
            {
                D.saved = true; D.earth = 100f;
                Save();
                Ending?.Invoke();
                return;
            }
            Say($"{nm}을(를) 지구로 방출했습니다. 지구 생명 지수 +{gain:0.0}%  ·  연구 보상 +{reward} 코인");
            if (D.earth >= EarthCapWithoutGaia - .01f)
                Say("지구가 더 이상 회복되지 않습니다… 행성 전체를 되살릴 존재가 필요합니다.");
            Save();
        }

        // ───────────── Selling ─────────────
        public void Sell(MonsterInst m)
        {
            if (m == null || held.Contains(m.uid) || !D.owned.Contains(m)) return;
            int price = MonsterDB.SellPrice(m.S);
            string nm = m.S.name;
            D.owned.Remove(m);
            D.coins += price;
            D.sold++;
            Removed?.Invoke(m);
            Say($"{nm}을(를) 다른 연구소에 판매했습니다. +{price} 코인");
            Save();
        }

        // ───────────── Persistence ─────────────
        public void Save()
        {
            try { File.WriteAllText(SavePath, JsonUtility.ToJson(D)); }
            catch (Exception e) { Debug.LogWarning("[MonsterFusion] save failed: " + e.Message); }
        }

        void Load()
        {
            try { D = File.Exists(SavePath) ? JsonUtility.FromJson<SaveData>(File.ReadAllText(SavePath)) : null; }
            catch (Exception e) { Debug.LogWarning("[MonsterFusion] load failed: " + e.Message); D = null; }
            D ??= new SaveData();
            if (D.version < 3) D = new SaveData();          // saves from the species-based versions are not compatible
            if (D.version < 4) { D.version = 4; D.earth = 0; D.saved = false; D.bossesDown ??= new List<string>(); }   // new story
            DlcCached = D.dlc;
            D.owned.RemoveAll(m => m.g == null || MonsterDB.Get(m.g.torso) == null);
        }

        public void ResetSave()
        {
            D = new SaveData { introSeen = true };
            deliveries.Clear(); held.Clear();
            Save();
        }

        // ───────────── Dev helpers ─────────────
        public void DevAddCoins(int n) { D.coins += n; }
        public void DevGive(Genome g) { var m = Create(g); Added?.Invoke(m); }
    }
}
