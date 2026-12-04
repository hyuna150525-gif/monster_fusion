using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace MonsterFusion
{
    /// <summary>What the lab sends out (static: survives the scene change).</summary>
    public class BattleSetup { public static BattleSetup Pending; public int uid; public Genome genome; public string label, bossId; }
    public class BattleResult { public static BattleResult Pending; public bool won; public int uid; public string bossId, label; }

    /// <summary>Runs one fight in the ruined city: spawns the player's monster and the boss, wires camera and HUD,
    /// and returns to the lab with the result.</summary>
    public class BattleManager : MonoBehaviour
    {
        public static BattleManager I { get; private set; }
        public Transform monsterSpawn, bossSpawn;
        public MonsterPilot Pilot { get; private set; }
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
            var m = new MonsterInst { uid = Setup.uid, g = Setup.genome };
            var root = MonsterFactory.Build(m, null);
            root.name = "PlayerMonster";
            root.transform.SetPositionAndRotation(Ground(monsterSpawn.position), monsterSpawn.rotation);
            var body = root.transform.Find("Body");
            if (body) body.localScale *= battleScale;
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 2;      // camera ignores own body
            Pilot = root.AddComponent<MonsterPilot>();
            Pilot.Init(m, battleScale);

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

            var cam = Camera.main ? Camera.main.GetComponent<ThirdPersonCamera>() : null;
            if (cam)
            {
                cam.target = root.transform;
                float h = Pilot.Height;
                // frame the whole silhouette (wings and fins included), not just the skeleton
                var rends = root.GetComponentsInChildren<Renderer>();
                var rb = new Bounds(root.transform.position + Vector3.up * h * .5f, Vector3.one * h);
                foreach (var r in rends) rb.Encapsulate(r.bounds);
                float ext = Mathf.Max(h, rb.size.x * .6f, rb.size.y);
                float top = rb.max.y - root.transform.position.y;
                cam.pivotOffset = new Vector3(0, Mathf.Max(h * .85f, top * .8f), 0);
                cam.distance = Mathf.Clamp(Mathf.Max(h * 3.2f, ext * 1.7f), 5f, 18f); cam.minDistance = 3f; cam.maxDistance = 24f; cam.shoulder = h * .25f;
                cam.collide = ~(1 << 2);
            }
            gameObject.AddComponent<BattleHUD>();
            BattleHUD.Banner($"{def.name}", def.desc, 4f);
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
            if (!like) like = new Material(Shader.Find("Universal Render Pipeline/Lit"));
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
            if (Over) return;
            Over = true;
            BattleResult.Pending = new BattleResult { won = won, uid = Setup.uid, bossId = Setup.bossId, label = Setup.label };
            BattleHUD.Result(won, Boss ? Boss.def : null);
        }

        public void ReturnToLab()
        {
            ThirdPersonCamera.LockCursor(false);
            SceneManager.LoadScene("Lab");
        }
    }
}
