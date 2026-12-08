using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace MonsterFusion
{
    /// <summary>What the lab sends out (static: survives the scene change).</summary>
    public class BattleSetup
    {
        public static BattleSetup Pending;
        public int uid; public Genome genome; public string label, bossId;
        public int uid2; public Genome genome2; public string label2;      // same-screen co-op: player 2's monster (null = solo)
        public bool training;                                              // possession machine: practice against a dummy, nothing at stake
        public bool online; public List<NetPilotInfo> team; public int mySlot; // online battle: every fighter (mine included) and my slot
    }
    public class BattleResult { public static BattleResult Pending; public bool won, coop; public int uid, uid2; public string bossId, label, label2; }

    /// <summary>Runs one fight in the ruined city: spawns the player's monster and the boss, wires camera and HUD,
    /// and returns to the lab with the result.</summary>
    public class BattleManager : MonoBehaviour
    {
        public static BattleManager I { get; private set; }
        public Transform monsterSpawn, bossSpawn;
        public MonsterPilot Pilot { get; private set; }                       // player 1
        public readonly List<MonsterPilot> Pilots = new List<MonsterPilot>();
        public readonly List<Camera> Cameras = new List<Camera>();
        public bool Coop => Setup != null && Setup.genome2 != null;
        public bool Training => Setup != null && Setup.training;
        /// <summary>Online battle: up to 3 players on their own PCs (Pilot is mine, the others are network proxies).</summary>
        public bool Online => Setup != null && Setup.online && Setup.team != null;
        public BossAI Boss { get; private set; }
        public BattleSetup Setup { get; private set; }
        public bool Over { get; private set; }
        public float battleScale = 1.5f;
        public bool SeaArena { get; private set; }
        public bool SkyArena { get; private set; }
        public const float SeaLevel = 2.4f;

        void Awake() => I = this;

        void Start()
        {
            Setup = BattleSetup.Pending ?? new BattleSetup
            {
                uid = 0, label = "시험 개체", bossId = "boss_ravager",
                genome = MonsterDB.Wild(100f, true, new System.Random())          // editor test without the lab
            };
            var def = Combat.Boss(Setup.bossId) ?? Combat.Bosses[0];
            SeaArena = def.arena == "sea"; SkyArena = def.arena == "sky";
            if (SeaArena) FloodCity();
            if (SkyArena) StormSky();
            if (Online)
            {
                // everyone stands in a row by slot; my monster goes first in Pilots (it gets the camera)
                var team = Setup.team; int n = team.Count;
                float Side(int i) => (i - (n - 1) * .5f) * 3.2f;
                int mine = team.FindIndex(t => t.slot == Setup.mySlot);
                Pilot = SpawnPilot(Setup.uid, Setup.genome, 0, Side(Mathf.Max(0, mine)));
                for (int i = 0; i < n; i++)
                {
                    if (i == mine) continue;
                    var p = SpawnPilot(team[i].uid, team[i].g, 0, Side(i));
                    p.MakeRemote(team[i].slot, team[i].name);
                    p.name = "Remote_" + team[i].name;
                }
            }
            else
            {
                Pilot = SpawnPilot(Setup.uid, Setup.genome, 0, Coop ? -2.2f : 0);
                if (Coop) SpawnPilot(Setup.uid2, Setup.genome2, 1, 2.2f);
            }

            var prefab = Resources.Load<GameObject>("Bosses/" + def.id);
            var bgo = new GameObject(def.name);
            bgo.transform.SetPositionAndRotation(Ground(bossSpawn.position), bossSpawn.rotation);
            if (prefab)
            {
                var inst = Instantiate(prefab, bgo.transform, false);
                inst.name = "Body";
                foreach (var smr in inst.GetComponentsInChildren<SkinnedMeshRenderer>()) smr.updateWhenOffscreen = true;
                var rig = inst.AddComponent<CreatureRig>();
                rig.Setup(def.id == "boss_ravager" ? Body.Hexapod : def.arena == "sea" ? Body.Serpent : Body.Titan, def.height, def.speed);
            }
            Boss = bgo.AddComponent<BossAI>();
            Boss.Init(def, Pilot);
            Boss.training = Training;
            if (Online)
            {
                var net = NetClient.I;
                gameObject.AddComponent<NetBattle>().Init(this, net);
                Boss.puppet = net && net.InRoom && !NetBattle.I.IsHost;
            }

            var main = Camera.main;
            if (main)
            {
                Cameras.Add(main);
                if (Coop)
                {
                    // split screen: player 1 on the left half, player 2 on the right with a copy of the camera rig
                    var c2 = Instantiate(main.gameObject, main.transform.position, main.transform.rotation);
                    c2.name = "Camera P2"; c2.tag = "Untagged";
                    var al = c2.GetComponent<AudioListener>(); if (al) Destroy(al);
                    var cam2 = c2.GetComponent<Camera>();
                    main.rect = new Rect(0, 0, .5f, 1); cam2.rect = new Rect(.5f, 0, .5f, 1);
                    Cameras.Add(cam2);
                }
                for (int i = 0; i < Pilots.Count && i < Cameras.Count; i++) FrameCamera(Cameras[i], Pilots[i]);
            }
            gameObject.AddComponent<BattleHUD>();
            if (Training) BattleHUD.Banner("빙의 훈련장", "몬스터에 빙의했다! 훈련용 침략자에게 기술을 마음껏 시험해 보세요. 여기서는 쓰러지지 않습니다.", 5f);
            else if (Online) BattleHUD.Banner($"{def.name} — 온라인 협동 {Setup.team.Count}인", "각자의 컴퓨터에서 함께 싸웁니다. 모두 쓰러지면 패배합니다.", 5f);
            else if (Coop) BattleHUD.Banner($"{def.name} — 2인 협동", "1P: WASD·마우스   2P: 방향키·숫자패드 (또는 게임패드)", 5f);
            else BattleHUD.Banner($"{def.name}", def.desc, 4f);
        }

        MonsterPilot SpawnPilot(int uid, Genome g, int player, float side)
        {
            var m = new MonsterInst { uid = uid, g = g };
            var root = MonsterFactory.Build(m, null);
            root.name = player == 0 ? "PlayerMonster" : "PlayerMonster2";
            var pos = monsterSpawn.position + monsterSpawn.right * side;
            root.transform.SetPositionAndRotation(Ground(pos), monsterSpawn.rotation);
            var body = root.transform.Find("Body");
            if (body) body.localScale *= battleScale;
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 2;      // camera ignores own body
            var p = root.AddComponent<MonsterPilot>();
            p.Init(m, battleScale, player);
            Pilots.Add(p);
            return p;
        }

        void FrameCamera(Camera c, MonsterPilot p)
        {
            var cam = c.GetComponent<ThirdPersonCamera>();
            p.SetCamera(c.transform);
            if (!cam) return;
            cam.player = p.Player;
            var root = p.gameObject;
            cam.target = root.transform;
            float h = p.Height;
            // frame the whole silhouette (wings and fins included), not just the skeleton
            var rends = root.GetComponentsInChildren<Renderer>();
            var rb = new Bounds(root.transform.position + Vector3.up * h * .5f, Vector3.one * h);
            foreach (var r in rends) rb.Encapsulate(r.bounds);
            float ext = Mathf.Max(h, rb.size.x * .6f, rb.size.y);
            float top = rb.max.y - root.transform.position.y;
            cam.pivotOffset = new Vector3(0, Mathf.Max(h * .85f, top * .8f), 0);
            cam.distance = Mathf.Clamp(Mathf.Max(h * 3.2f, ext * 1.7f) * (Coop ? 1.15f : 1f), 5f, 20f); cam.minDistance = 3f; cam.maxDistance = 24f; cam.shoulder = Coop ? 0 : h * .25f;
            cam.collide = ~(1 << 2);
            if (Coop) c.fieldOfView = Mathf.Min(75f, c.fieldOfView * 1.1f);
        }

        /// <summary>A monster fell: the fight goes on while a teammate is still standing.</summary>
        public void PilotDown(MonsterPilot p)
        {
            foreach (var q in Pilots) if (q && !q.Dead) { BattleHUD.Banner($"{p.Label} 쓰러짐!", "남은 동료가 계속 싸웁니다.", 2.5f); return; }
            End(false);
        }

        /// <summary>Leviathan fight: the sea floods the ruined city; only the towers stand out of the water.</summary>
        void FloodCity()
        {
            Material like = null;
            foreach (var w in FindObjectsByType<Water>(FindObjectsSortMode.None))
            {
                var mr = w.GetComponent<MeshRenderer>(); if (mr && !like) like = mr.sharedMaterial;
                w.gameObject.SetActive(false);                       // the craters are under the sea now
            }
            if (!like) like = new Material(Fx.FindShader("Universal Render Pipeline/Lit"));
            Water.Flood(SeaLevel, 170f, like);
            RenderSettings.fogColor = new Color(.18f, .27f, .3f); RenderSettings.fogDensity = .011f;
            RenderSettings.ambientEquatorColor = new Color(.22f, .3f, .32f);
            foreach (var gf in FindObjectsByType<GrassField>(FindObjectsSortMode.None)) gf.enabled = false;
        }

        /// <summary>Stormwing fight: a darker, stormier sky with distant lightning.</summary>
        void StormSky()
        {
            RenderSettings.fogColor = new Color(.2f, .22f, .27f); RenderSettings.fogDensity = Mathf.Max(RenderSettings.fogDensity, .012f);
            RenderSettings.ambientIntensity *= .7f;
            var sun = RenderSettings.sun; if (sun) { sun.intensity *= .55f; sun.color = new Color(.7f, .76f, .9f); }
            // storm clouds: a darker, cold-tinted copy of the sky
            if (RenderSettings.skybox)
            {
                stormSky = new Material(RenderSettings.skybox);
                if (stormSky.HasProperty("_Exposure")) { skyExp = stormSky.GetFloat("_Exposure") * .35f; stormSky.SetFloat("_Exposure", skyExp); }
                if (stormSky.HasProperty("_Tint")) stormSky.SetColor("_Tint", new Color(.38f, .42f, .52f));
                RenderSettings.skybox = stormSky;
            }
            StartCoroutine(Lightning());
        }

        Material stormSky; float skyExp;
        void OnDestroy() { if (stormSky) Destroy(stormSky); }

        IEnumerator Lightning()
        {
            var go = new GameObject("Lightning", typeof(Light)); var l = go.GetComponent<Light>();
            l.type = LightType.Directional; l.color = new Color(.7f, .8f, 1f); l.intensity = 0; l.shadows = LightShadows.None;
            go.transform.rotation = Quaternion.Euler(60, 30, 0);
            while (true)
            {
                yield return new WaitForSeconds(UnityEngine.Random.Range(3f, 8f));
                for (int k = 0; k < 2; k++)
                {
                    l.intensity = 2.5f; if (stormSky && stormSky.HasProperty("_Exposure")) stormSky.SetFloat("_Exposure", skyExp * 4f);
                    yield return new WaitForSeconds(.06f);
                    l.intensity = 0; if (stormSky && stormSky.HasProperty("_Exposure")) stormSky.SetFloat("_Exposure", skyExp);
                    yield return new WaitForSeconds(.08f);
                }
            }
        }

        public static Vector3 Ground(Vector3 p)
        {
            return Physics.Raycast(p + Vector3.up * 50f, Vector3.down, out var h, 200f, ~(1 << 2), QueryTriggerInteraction.Ignore) ? h.point : p;
        }

        public void End(bool won)
        {
            if (Over || Training) return;
            Over = true;
            BattleResult.Pending = new BattleResult { won = won, uid = Setup.uid, bossId = Setup.bossId, label = Setup.label,
                                                      coop = Coop, uid2 = Setup.uid2, label2 = Setup.label2 };
            BattleHUD.Result(won, Boss ? Boss.def : null);
        }

        public void ReturnToLab()
        {
            ThirdPersonCamera.LockCursor(false);
            SceneManager.LoadScene("Lab");
        }
    }
}
