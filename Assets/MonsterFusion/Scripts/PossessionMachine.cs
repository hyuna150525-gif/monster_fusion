using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace MonsterFusion
{
    /// <summary>
    /// 빙의 기계: a procedural pod in the lab (reclined seat, overhead helmet, glowing ring and a side console).
    /// Using it opens a list of owned monsters; possessing one loads the training ground (BattleSetup.training).
    /// Spawned at runtime whenever the Lab scene loads, so the scene file itself is untouched.
    /// </summary>
    public class PossessionMachine : MonoBehaviour
    {
        public static Vector3 Spot = new Vector3(3.3f, 0f, -1.4f);
        public static float Facing = 90f;           // back to the west wall, the seat faces into the room
        Transform helmet, ring; Light glow; MaterialPropertyBlock mpb; Renderer ringR, screenR;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Hook()
        {
            SceneManager.sceneLoaded -= OnLoaded;
            SceneManager.sceneLoaded += OnLoaded;
            OnLoaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);
        }

        static void OnLoaded(Scene s, LoadSceneMode mode)
        {
            if (s.name != "Lab" || FindAnyObjectByType<PossessionMachine>()) return;
            var go = new GameObject("MF_PossessionMachine");
            var p = Spot + Vector3.up * 1.5f;
            var y = Physics.Raycast(p, Vector3.down, out var h, 4f, ~0, QueryTriggerInteraction.Ignore) ? h.point.y : 0f;
            go.transform.SetPositionAndRotation(new Vector3(Spot.x, y, Spot.z), Quaternion.Euler(0, Facing, 0));
            go.AddComponent<PossessionMachine>().Build();
            // the interactor caches stations at Start: make sure it knows about this one even if it already started
            foreach (var pi in FindObjectsByType<PlayerInteractor>(FindObjectsSortMode.None)) pi.Refresh();
        }

        static Material lit, unlit;
        static Material Lit => lit ? lit : lit = new Material(Fx.FindShader("Universal Render Pipeline/Lit"));
        static Material Unlit => unlit ? unlit : unlit = new Material(Fx.FindShader("Universal Render Pipeline/Unlit"));

        Renderer Prim(PrimitiveType t, Vector3 pos, Vector3 scale, Color c, bool glowy = false, Vector3? euler = null, bool keepCollider = false)
        {
            var g = GameObject.CreatePrimitive(t);
            g.transform.SetParent(transform, false);
            g.transform.localPosition = pos; g.transform.localScale = scale; g.transform.localRotation = Quaternion.Euler(euler ?? Vector3.zero);
            if (!keepCollider) Destroy(g.GetComponent<Collider>());
            var r = g.GetComponent<Renderer>(); r.sharedMaterial = glowy ? Unlit : Lit;
            var b = new MaterialPropertyBlock(); b.SetColor("_BaseColor", c); b.SetColor("_Color", c);
            if (!glowy) { b.SetFloat("_Metallic", .7f); b.SetFloat("_Smoothness", .6f); }
            r.SetPropertyBlock(b);
            return r;
        }

        void Build()
        {
            var metal = new Color(.2f, .23f, .26f); var dark = new Color(.08f, .09f, .11f); var pad = new Color(.25f, .12f, .32f);
            var violet = new Color(.75f, .45f, 1f);
            // platform and glowing ring
            Prim(PrimitiveType.Cylinder, new Vector3(0, .08f, 0), new Vector3(1.9f, .08f, 1.9f), metal, false, null, true);
            ringR = Prim(PrimitiveType.Cylinder, new Vector3(0, .17f, 0), new Vector3(2.0f, .012f, 2.0f), violet, true);
            ring = ringR.transform;
            Prim(PrimitiveType.Cylinder, new Vector3(0, .18f, 0), new Vector3(1.75f, .012f, 1.75f), dark);
            // reclined seat
            Prim(PrimitiveType.Cube, new Vector3(0, .42f, 0), new Vector3(.5f, .3f, .5f), metal);
            Prim(PrimitiveType.Cube, new Vector3(0, .62f, .05f), new Vector3(.62f, .12f, .7f), pad);
            Prim(PrimitiveType.Cube, new Vector3(0, 1.0f, -.38f), new Vector3(.62f, .8f, .12f), pad, false, new Vector3(-18, 0, 0));
            Prim(PrimitiveType.Cube, new Vector3(-.36f, .78f, .02f), new Vector3(.08f, .08f, .55f), metal);
            Prim(PrimitiveType.Cube, new Vector3(.36f, .78f, .02f), new Vector3(.08f, .08f, .55f), metal);
            // back column and overhead arm with the helmet
            Prim(PrimitiveType.Cube, new Vector3(0, 1.25f, -.8f), new Vector3(.26f, 2.5f, .26f), metal, false, null, true);
            Prim(PrimitiveType.Cube, new Vector3(0, 2.42f, -.45f), new Vector3(.2f, .16f, .9f), metal);
            for (int i = 0; i < 3; i++) Prim(PrimitiveType.Cube, new Vector3(0, .6f + i * .55f, -.66f), new Vector3(.16f, .06f, .02f), violet, true);
            helmet = new GameObject("Helmet").transform; helmet.SetParent(transform, false); helmet.localPosition = new Vector3(0, 1.9f, -.18f);
            var shell = Prim(PrimitiveType.Sphere, Vector3.zero, new Vector3(.5f, .36f, .5f), metal); shell.transform.SetParent(helmet, false);
            var visor = Prim(PrimitiveType.Sphere, new Vector3(0, -.06f, .12f), new Vector3(.42f, .2f, .32f), violet, true); visor.transform.SetParent(helmet, false);
            var cable = Prim(PrimitiveType.Cylinder, new Vector3(0, .3f, -.05f), new Vector3(.05f, .25f, .05f), dark); cable.transform.SetParent(helmet, false);
            // side console with a screen
            Prim(PrimitiveType.Cube, new Vector3(.95f, .5f, .15f), new Vector3(.4f, 1f, .45f), metal, false, null, true);
            screenR = Prim(PrimitiveType.Cube, new Vector3(.95f, 1.12f, .26f), new Vector3(.36f, .26f, .03f), violet * .8f, true, new Vector3(-25, 0, 0));
            var label = new GameObject("Label", typeof(Canvas)); label.transform.SetParent(transform, false);
            label.transform.localPosition = new Vector3(0, 2.75f, -.45f);
            label.transform.localRotation = Quaternion.Euler(0, 180, 0);       // UI text faces -Z: turn it to face the seat's front
            var cv = label.GetComponent<Canvas>(); cv.renderMode = RenderMode.WorldSpace;
            var rt = (RectTransform)label.transform; rt.sizeDelta = new Vector2(400, 80); rt.localScale = Vector3.one * .004f;
            var tgo = new GameObject("T", typeof(RectTransform)); tgo.transform.SetParent(label.transform, false);
            var tx = tgo.AddComponent<Text>(); tx.font = Resources.Load<Font>("NotoSansKR"); if (!tx.font) tx.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            tx.text = "빙의 기계"; tx.fontSize = 56; tx.alignment = TextAnchor.MiddleCenter; tx.color = new Color(.85f, .7f, 1f); tx.fontStyle = FontStyle.Bold;
            var trt = (RectTransform)tgo.transform; trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one; trt.offsetMin = trt.offsetMax = Vector2.zero;
            label.AddComponent<Billboard>();
            // light
            var lg = new GameObject("Glow", typeof(Light)); lg.transform.SetParent(transform, false); lg.transform.localPosition = new Vector3(0, 1.4f, .3f);
            glow = lg.GetComponent<Light>(); glow.type = LightType.Point; glow.color = violet; glow.range = 3.5f; glow.intensity = 1.4f; glow.shadows = LightShadows.None;
            var it = gameObject.AddComponent<Interactable>(); it.station = Station.Possess; it.radius = 2.4f;
            mpb = new MaterialPropertyBlock();
        }

        void Update()
        {
            if (!helmet) return;
            float t = Time.time;
            helmet.localPosition = new Vector3(0, 1.9f + Mathf.Sin(t * 1.3f) * .03f, -.18f);
            float k = .65f + .35f * Mathf.Sin(t * 2.4f);
            if (ringR) { ringR.GetPropertyBlock(mpb); var c = new Color(.75f, .45f, 1f) * k; mpb.SetColor("_BaseColor", c); mpb.SetColor("_Color", c); ringR.SetPropertyBlock(mpb); }
            if (glow) glow.intensity = 1f + .6f * k;
            if (ring) ring.localRotation = Quaternion.Euler(0, t * 20f, 0);
        }
    }
}
