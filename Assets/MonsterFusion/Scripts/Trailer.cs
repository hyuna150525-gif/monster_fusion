using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace MonsterFusion
{
    /// <summary>
    /// Renders the game trailer from real in-engine shots, frame by frame at a fixed 30 fps (deterministic), into
    /// JPG frames (Blender then encodes them with a generated soundtrack). Two passes: the ruined city (Outside) and
    /// the lab (Lab). Started from the editor menu "Monster Fusion/5. Render Trailer"; PlayerPrefs carry the pass across
    /// the scene change.
    /// </summary>
    public class TrailerDirector : MonoBehaviour
    {
        public const int Fps = 30, W = 1920, H = 1080;
        public static string FrameDir => Path.Combine(Application.dataPath, "..", "Trailer", "frames");
        const string PassKey = "MF_TrailerPass";

        // shot table (seconds); pass 1 = Outside, 2 = Lab
        struct Shot { public float t0, t1; public int pass; public string id; }
        static readonly Shot[] Shots =
        {
            new Shot { t0 = 0, t1 = 6, pass = 1, id = "city" },
            new Shot { t0 = 6, t1 = 11, pass = 1, id = "ravager" },
            new Shot { t0 = 11, t1 = 16, pass = 1, id = "colossus" },
            new Shot { t0 = 16, t1 = 18.5f, pass = 1, id = "abyss" },
            new Shot { t0 = 18.5f, t1 = 21, pass = 1, id = "queen" },
            new Shot { t0 = 21, t1 = 27, pass = 2, id = "lab" },
            new Shot { t0 = 27, t1 = 32, pass = 2, id = "fusion" },
            new Shot { t0 = 32, t1 = 45, pass = 1, id = "battle" },
            new Shot { t0 = 45, t1 = 48.5f, pass = 1, id = "dlc" },
            new Shot { t0 = 48.5f, t1 = 52, pass = 1, id = "sea" },
            new Shot { t0 = 52, t1 = 60, pass = 1, id = "title" },
        };
        public const float Length = 60f;

        static readonly (float t0, float t1, string big, string small)[] Titles =
        {
            (1.0f, 5.6f, "어느 날, 하늘이 찢어졌다", "2091년"),
            (7.0f, 10.6f, "정체불명의 괴물들이 지구에 내려왔다", ""),
            (12.0f, 15.6f, "도시는 하룻밤 사이에 폐허가 되었다", ""),
            (17.0f, 20.6f, "어떤 무기도 그들을 막지 못했다", ""),
            (22.0f, 26.4f, "우리에게 남은 단 하나의 희망", "지하 유전공학 연구소"),
            (28.0f, 31.6f, "괴물의 유전자를 합쳐, 우리만의 괴물을 만든다", ""),
            (33.0f, 36.4f, "출격하라", ""),
            (41.0f, 44.6f, "직접 조종해서, 싸워라", "부위가 곧 무기가 된다 — 뿔, 꼬리, 촉수, 날개"),
            (46.0f, 51.6f, "추가 콘텐츠 「육지의 한계를 넘어서」", "날개 · 아가미 · 지느러미 · 여러 개의 머리와 꼬리"),
        };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            SceneManager.sceneLoaded += (s, m) => TryStart(s);
            TryStart(SceneManager.GetActiveScene());
        }

        static void TryStart(Scene s)
        {
            int pass = PlayerPrefs.GetInt(PassKey, 0);
            if (pass == 0 || FindAnyObjectByType<TrailerDirector>()) return;
            if ((pass == 1 && s.name != "Outside") || (pass == 2 && s.name != "Lab")) return;
            new GameObject("TrailerDirector").AddComponent<TrailerDirector>().pass = pass;
        }

        public static void Begin() { PlayerPrefs.SetInt(PassKey, 1); PlayerPrefs.Save(); }

        int pass;
        Camera cam;
        RenderTexture rt;
        Texture2D grab;
        CanvasGroup titleGroup; Text titleBig, titleSmall, cardBig, cardEng, cardTag; CanvasGroup card, fade;
        readonly Dictionary<string, GameObject> actors = new Dictionary<string, GameObject>();

        void Start()
        {
            Time.captureFramerate = Fps;
            Directory.CreateDirectory(FrameDir);
            // silence the game's own systems for the shoot
            var bm = FindAnyObjectByType<BattleManager>(); if (bm) Destroy(bm.gameObject);
            if (Camera.main) Camera.main.enabled = false;
            var player = GameObject.Find("Player"); if (player) player.SetActive(false);
            foreach (var c in FindObjectsByType<Canvas>(FindObjectsSortMode.None)) c.enabled = false;
            if (GameManager.I) GameManager.I.UIBlocking = true;

            cam = new GameObject("TrailerCam").AddComponent<Camera>();
            var ad = cam.gameObject.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            ad.renderPostProcessing = true; ad.antialiasing = UnityEngine.Rendering.Universal.AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            cam.fieldOfView = 40; cam.nearClipPlane = .1f; cam.farClipPlane = 900;
            rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 2 };
            cam.targetTexture = rt;
            grab = new Texture2D(W, H, TextureFormat.RGB24, false);
            BuildOverlay();
            StartCoroutine(Run());
        }

        // ── overlay: letterbox, titles, title card, fades (rendered into the frame through a camera-space canvas) ──
        void BuildOverlay()
        {
            var font = Resources.Load<Font>("NotoSansKR");
            var cgo = new GameObject("TrailerCanvas", typeof(Canvas), typeof(CanvasScaler));
            var canvas = cgo.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = cam; canvas.planeDistance = .5f;
            var sc = cgo.GetComponent<CanvasScaler>(); sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; sc.referenceResolution = new Vector2(W, H);
            var root = cgo.transform;
            Image Box(Transform p, Color c, Vector2 aMin, Vector2 aMax) { var go = new GameObject("B", typeof(RectTransform)); go.transform.SetParent(p, false); var i = go.AddComponent<Image>(); i.color = c; var r = i.rectTransform; r.anchorMin = aMin; r.anchorMax = aMax; r.offsetMin = r.offsetMax = Vector2.zero; return i; }
            Text Txt(Transform p, int size, Color c, Vector2 pos, FontStyle st = FontStyle.Normal)
            {
                var go = new GameObject("T", typeof(RectTransform)); go.transform.SetParent(p, false);
                var t = go.AddComponent<Text>(); t.font = font; t.fontSize = size; t.color = c; t.alignment = TextAnchor.MiddleCenter; t.fontStyle = st;
                t.horizontalOverflow = HorizontalWrapMode.Overflow; t.verticalOverflow = VerticalWrapMode.Overflow;
                var r = t.rectTransform; r.anchorMin = r.anchorMax = new Vector2(.5f, .5f); r.anchoredPosition = pos; r.sizeDelta = new Vector2(1800, 120);
                var sh = go.AddComponent<Shadow>(); sh.effectColor = new Color(0, 0, 0, .85f); sh.effectDistance = new Vector2(2, -3);
                return t;
            }
            Box(root, Color.black, new Vector2(0, 0), new Vector2(1, .11f));               // 2.39:1 letterbox
            Box(root, Color.black, new Vector2(0, .89f), new Vector2(1, 1));
            var tg = new GameObject("Titles", typeof(RectTransform), typeof(CanvasGroup)); tg.transform.SetParent(root, false);
            titleGroup = tg.GetComponent<CanvasGroup>();
            var tr = (RectTransform)tg.transform; tr.anchorMin = Vector2.zero; tr.anchorMax = Vector2.one; tr.offsetMin = tr.offsetMax = Vector2.zero;
            titleSmall = Txt(tg.transform, 30, new Color(.85f, .8f, .72f), new Vector2(0, -250));
            titleBig = Txt(tg.transform, 58, Color.white, new Vector2(0, -320), FontStyle.Bold);
            var cg = new GameObject("Card", typeof(RectTransform), typeof(CanvasGroup)); cg.transform.SetParent(root, false);
            card = cg.GetComponent<CanvasGroup>(); var cr = (RectTransform)cg.transform; cr.anchorMin = Vector2.zero; cr.anchorMax = Vector2.one; cr.offsetMin = cr.offsetMax = Vector2.zero;
            cardBig = Txt(cg.transform, 132, new Color(1f, .93f, .86f), new Vector2(0, 60), FontStyle.Bold); cardBig.text = "몬스터 퓨전";
            cardEng = Txt(cg.transform, 40, new Color(1f, .45f, .3f), new Vector2(0, -50)); cardEng.text = "M O N S T E R   F U S I O N";
            cardTag = Txt(cg.transform, 34, new Color(.9f, .88f, .85f), new Vector2(0, -150)); cardTag.text = "그들의 괴물은, 우리만의 괴물로 무찌른다.";
            card.alpha = 0;
            var fg = new GameObject("Fade", typeof(RectTransform), typeof(CanvasGroup)); fg.transform.SetParent(root, false);
            fade = fg.GetComponent<CanvasGroup>(); var fr = (RectTransform)fg.transform; fr.anchorMin = Vector2.zero; fr.anchorMax = Vector2.one; fr.offsetMin = fr.offsetMax = Vector2.zero;
            Box(fg.transform, Color.black, Vector2.zero, Vector2.one);
        }

        IEnumerator Run()
        {
            yield return null;
            Setup();
            int total = Mathf.RoundToInt(Length * Fps);
            for (int f = 0; f < total; f++)
            {
                float t = f / (float)Fps;
                var shot = ShotAt(t);
                if (shot.pass != pass) continue;
                Pose(shot, t, (t - shot.t0) / (shot.t1 - shot.t0));
                Overlay(t, shot);
                yield return new WaitForEndOfFrame();
                RenderTexture.active = rt;
                grab.ReadPixels(new Rect(0, 0, W, H), 0, 0); grab.Apply(false);
                RenderTexture.active = null;
                File.WriteAllBytes(Path.Combine(FrameDir, $"f{f:0000}.jpg"), grab.EncodeToJPG(93));
            }
            Time.captureFramerate = 0;
            if (pass == 1) { PlayerPrefs.SetInt(PassKey, 2); PlayerPrefs.Save(); SceneManager.LoadScene("Lab"); }
            else
            {
                PlayerPrefs.SetInt(PassKey, 0); PlayerPrefs.Save();
                File.WriteAllText(Path.Combine(FrameDir, "..", "frames_done.txt"), System.DateTime.Now.ToString());
#if UNITY_EDITOR
                UnityEditor.EditorApplication.isPlaying = false;
#endif
            }
        }

        static Shot ShotAt(float t) { foreach (var s in Shots) if (t >= s.t0 && t < s.t1) return s; return Shots[Shots.Length - 1]; }

        void Overlay(float t, Shot s)
        {
            float a = 0; string big = "", small = "";
            foreach (var (t0, t1, b, sm) in Titles)
                if (t >= t0 - .01f && t <= t1) { a = Mathf.Clamp01(Mathf.Min((t - t0) / .5f, (t1 - t) / .5f)); big = b; small = sm; }
            titleGroup.alpha = a; titleBig.text = big; titleSmall.text = small;
            card.alpha = s.id == "title" ? Mathf.Clamp01((t - 53.2f) / 1.4f) * Mathf.Clamp01((59.4f - t) / .6f) : 0;
            // fades: in from black, dips at the scene changes, out at the end
            float f = Mathf.Clamp01(1 - t / 1.2f);
            foreach (var cut in new[] { 21f, 32f, 45f, 52f }) f = Mathf.Max(f, Mathf.Clamp01(1 - Mathf.Abs(t - cut) / .35f));
            f = Mathf.Max(f, Mathf.Clamp01((t - 59.2f) / .8f));
            fade.alpha = f;
        }

        // ── actors ──
        static Genome G(string torso, string head, string legs, string tail, string skin, float[] dorsal, float[] ventral, float[] accent, params (Gene g, string id)[] extra)
        {
            var g = new Genome { torso = torso, head = head, front = legs, hind = legs, tail = tail, skin = skin, dorsal = dorsal, ventral = ventral, accent = accent, gen = 4 };
            foreach (var (gg, id) in extra) g[gg] = id;
            return g;
        }

        GameObject Monster(string key, Genome g, Vector3 p, float yaw, float scale = 1.5f)
        {
            var go = MonsterFactory.Build(new MonsterInst { uid = actors.Count + 1, g = g }, null);
            go.transform.SetPositionAndRotation(BattleManager.Ground(p), Quaternion.Euler(0, yaw, 0));
            var body = go.transform.Find("Body"); if (body) body.localScale *= scale;
            actors[key] = go;
            return go;
        }

        GameObject Boss(string id, Vector3 p, float yaw)
        {
            var go = new GameObject(id);
            go.transform.SetPositionAndRotation(BattleManager.Ground(p), Quaternion.Euler(0, yaw, 0));
            var pre = Resources.Load<GameObject>("Bosses/" + id);
            if (pre)
            {
                var b = Instantiate(pre, go.transform, false); b.name = "Body";
                foreach (var smr in b.GetComponentsInChildren<SkinnedMeshRenderer>()) smr.updateWhenOffscreen = true;
                var def = Combat.Boss(id);
                b.AddComponent<CreatureRig>().Setup(id == "boss_ravager" ? Body.Hexapod : Body.Titan, def.height, def.speed);
            }
            actors[id] = go;
            return go;
        }

        CreatureRig Rig(string key) => actors.TryGetValue(key, out var a) && a ? a.GetComponentInChildren<CreatureRig>() : null;

        static readonly float[] Dk = { .1f, .12f, .08f }, Vt = { .42f, .38f, .28f }, Ac = { .55f, .22f, .06f };
        Genome hero, flyer, swimmer;

        void Setup()
        {
            hero = G("torso_mid", "head_predator", "leg_talon", "tail_spiked", "skin_scales", Dk, Vt, Ac,
                     (Gene.Horn, "acc_horns_curved"), (Gene.Frill, "acc_frill_membrane"), (Gene.Back, "acc_back_spikes"));
            flyer = G("torso_lean", "head_beast", "leg_talon", "tail_whip", "skin_scales", new[] { .06f, .07f, .1f }, new[] { .35f, .38f, .42f }, new[] { .2f, .5f, .9f },
                      (Gene.Wing, "acc_wings_membrane"), (Gene.XHead, "xhead_triple"), (Gene.XTail, "xtail_twin"), (Gene.Gill, "acc_gills"));
            swimmer = G("torso_lean", "head_shark", "leg_flipper", "tail_shark", "skin_denticle", new[] { .08f, .1f, .12f }, new[] { .55f, .58f, .6f }, new[] { .1f, .25f, .35f },
                        (Gene.Fin, "acc_fins_manta"), (Gene.Back, "acc_fin_dorsal"), (Gene.Gill, "acc_gills"));
            if (pass == 1)
            {
                Monster("swimmer", swimmer, new Vector3(-60, 0, -40), 60);
                Boss("boss_ravager", new Vector3(0, 0, 70), 180);
                Boss("boss_colossus", new Vector3(-30, 0, 12), 140);
                Boss("boss_abyss", new Vector3(34, 0, -6), 230);
                Boss("boss_queen", new Vector3(10, 0, 95), 190);
                Monster("hero", hero, new Vector3(0, 0, -20), 0);
                Monster("flyer", flyer, new Vector3(-60, 30, -60), 45);
                SkyRift();
            }
            else
            {
                var fm = FindAnyObjectByType<FusionMachine>();
                if (fm)
                {
                    var a = G("torso_heavy", "head_heavy", "leg_pillar", "tail_club", "skin_scutes", new[] { .15f, .13f, .1f }, Vt, Ac, (Gene.Horn, "acc_horn_nose"));
                    var b = G("torso_hexa", "head_insect", "leg_insect", "tail_whip", "skin_chitin", new[] { .05f, .08f, .1f }, new[] { .15f, .13f, .1f }, new[] { .15f, .3f, .35f });
                    foreach (var (key, g, tank) in new[] { ("A", a, fm.tankA), ("B", b, fm.tankB), ("Out", hero, fm.tankOut) })
                    {
                        var go = MonsterFactory.Build(new MonsterInst { uid = 90, g = g }, tank, 2.9f, 1.3f);
                        go.transform.localPosition = Vector3.zero;
                        var r = go.GetComponentInChildren<CreatureRig>(); if (r) r.inTank = true;
                        go.AddComponent<TankFloat>();
                        actors["tank" + key] = go;
                    }
                    actors["tankOut"].SetActive(false);
                }
            }
        }

        /// <summary>A glowing tear in the sky the invaders came through.</summary>
        void SkyRift()
        {
            var go = new GameObject("SkyRift");
            var lr = go.AddComponent<LineRenderer>();
            var pts = new List<Vector3>();
            var rnd = new System.Random(3);
            for (int i = 0; i < 24; i++)
            {
                float u = i / 23f;
                pts.Add(new Vector3(-180 + 360 * u + (float)rnd.NextDouble() * 18, 230 + Mathf.Sin(u * 7) * 25 + (float)rnd.NextDouble() * 22, 420));
            }
            lr.positionCount = pts.Count; lr.SetPositions(pts.ToArray());
            lr.widthCurve = new AnimationCurve(new Keyframe(0, 0), new Keyframe(.2f, 9), new Keyframe(.5f, 22), new Keyframe(.8f, 10), new Keyframe(1, 0));
            lr.material = Fx.Additive;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(new Color(1f, .3f, .15f), 0), new GradientColorKey(new Color(1f, .7f, .4f), .5f), new GradientColorKey(new Color(1f, .25f, .1f), 1) },
                      new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(1, 1) });
            lr.colorGradient = g;
            lr.startColor = lr.endColor = Color.white * 3f;
            var l = new GameObject("RiftLight").AddComponent<Light>(); l.type = LightType.Directional; l.color = new Color(1f, .35f, .2f); l.intensity = .35f;
            l.transform.rotation = Quaternion.Euler(15, 180, 0);
        }

        // ── camera + action per shot ──
        void Cam(Vector3 p, Vector3 look, float fov = 40) { cam.transform.position = p; cam.transform.LookAt(look); cam.fieldOfView = fov; }
        static float E(float u) => u * u * (3 - 2 * u);
        bool fired(string key) { if (done.Contains(key)) return true; done.Add(key); return false; }
        readonly HashSet<string> done = new HashSet<string>();

        void Move(string key, Vector3 a, Vector3 b, float u, float animSpeed)
        {
            if (!actors.TryGetValue(key, out var go) || !go) return;
            var p = BattleManager.Ground(Vector3.Lerp(a, b, u));
            go.transform.position = p;
            var d = b - a; d.y = 0; if (d.sqrMagnitude > .01f) go.transform.rotation = Quaternion.LookRotation(d);
            var r = go.GetComponentInChildren<CreatureRig>(); if (r) r.speed = animSpeed;
        }

        void Pose(Shot s, float t, float u)
        {
            float e = E(u);
            switch (s.id)
            {
                case "city":
                    Cam(Vector3.Lerp(new Vector3(-70, 42, -120), new Vector3(-25, 20, -60), e), new Vector3(10, 30, 120), 42);
                    break;
                case "ravager":
                    Move("boss_ravager", new Vector3(0, 0, 70), new Vector3(0, 0, 32), u, 1.3f);
                    { var bp = actors["boss_ravager"].transform.position; Cam(bp + new Vector3(4f, 1.2f, -14f + 3 * e), bp + new Vector3(0, 3.5f, 0), 38); }
                    if (u > .55f && !fired("rav_roar")) Rig("boss_ravager")?.Act("roar", 1.5f);
                    break;
                case "colossus":
                    { var bp = actors["boss_colossus"].transform.position; Cam(bp + new Vector3(16 - 4 * e, 3f, -14 + 2 * e), bp + new Vector3(0, 4.5f, 0), 46); }
                    if (u > .25f && !fired("col_stomp_a")) Rig("boss_colossus")?.Act("stomp", 1.2f);
                    if (u > .5f && !fired("col_stomp"))
                    {
                        var bp = actors["boss_colossus"].transform.position;
                        Fx.Burst(bp + Vector3.up * .3f, new Color(.3f, .85f, 1f), 10f, 120); Telegraph.Show(bp, 10, .3f);
                    }
                    break;
                case "abyss":
                    Move("boss_abyss", new Vector3(34, 0, -6), new Vector3(26, 0, -12), u, .8f);
                    { var bp = actors["boss_abyss"].transform.position; Cam(bp + new Vector3(-7 + 2 * e, 2.2f, -6.5f), bp + new Vector3(0, 3f, 0), 34); }
                    if (u > .3f && !fired("aby_roar")) Rig("boss_abyss")?.Act("roar", 1.6f);
                    break;
                case "queen":
                    { var bp = actors["boss_queen"].transform.position; Cam(bp + new Vector3(-8, 1.5f + 2 * e, -22 + 4 * e), bp + new Vector3(0, 7f, 0), 44); }
                    if (!fired("queen_roar")) Rig("boss_queen")?.Act("roar", 2.4f);
                    break;
                case "lab":
                    Cam(Vector3.Lerp(new Vector3(0, 1.8f, -23f), new Vector3(0, 1.9f, -6f), e), new Vector3(0, 1.6f, 4f), 50);
                    break;
                case "fusion":
                {
                    var fm = FindAnyObjectByType<FusionMachine>();
                    if (!fm) break;
                    // camera between the console and the output tank: the two donor tanks, then the new monster
                    var mid = (fm.tankA.position + fm.tankB.position) * .5f;
                    var between = Vector3.Lerp(fm.tankOut.position, new Vector3(mid.x, mid.y, fm.tankOut.position.z + (mid.z - fm.tankOut.position.z) * .4f), 1f);
                    float turn = Mathf.SmoothStep(0, 1, (u - .5f) / .3f);
                    var camPos = between + new Vector3(3f - 5f * e, 2.3f - .3f * turn, -1.2f * turn);
                    Cam(camPos, Vector3.Lerp(mid + Vector3.up * 1.4f, fm.tankOut.position + Vector3.up * 1.3f, turn), 52);
                    if (u > .55f && !fired("fuse_flash"))
                    {
                        actors["tankOut"].SetActive(true);
                        Fx.Burst(fm.tankOut.position + Vector3.up * 1.4f, new Color(.4f, 1f, .9f), 3f, 90);
                        if (fm.lightOut) fm.lightOut.intensity = 40;
                    }
                    break;
                }
                case "battle":
                    Battle(t - s.t0);
                    break;
                case "dlc":
                {
                    var fl = actors["flyer"].transform;
                    var p = Vector3.Lerp(new Vector3(-45, 9, -35), new Vector3(30, 16, 40), u) + Vector3.up * Mathf.Sin(u * 9) * .8f;
                    fl.position = p; fl.rotation = Quaternion.LookRotation(new Vector3(.75f, .08f, .75f));
                    var r = fl.GetComponentInChildren<CreatureRig>(); if (r) r.speed = 2.5f;
                    Cam(p + new Vector3(-9 + 4 * e, -1.5f + 1.5f * e, -6), p + Vector3.up * 1.2f, 46);
                    break;
                }
                case "sea":
                {
                    var sw = actors["swimmer"].transform;
                    var p = Vector3.Lerp(new Vector3(-60, -1.1f, -42), new Vector3(-34, -1.1f, -28), u);
                    p.y += Mathf.Sin(u * 14) * .12f;
                    sw.position = p; sw.rotation = Quaternion.LookRotation(new Vector3(.88f, 0, .48f));
                    var r = sw.GetComponentInChildren<CreatureRig>(); if (r) r.speed = 2.2f;
                    if (Mathf.Repeat(u * 6, 1f) < .06f) Fx.Burst(p + Vector3.up * .9f + sw.forward * 1.5f, new Color(.7f, .85f, .95f), 1.2f, 25);
                    Cam(p + new Vector3(-2.5f + 3 * e, .25f, -5.5f), p + Vector3.up * .5f + sw.forward * 1.5f, 44);
                    if (u > .55f && !fired("sea_bite")) r?.Act("bite", .8f);
                    break;
                }
                case "title":
                {
                    var q = actors["boss_queen"].transform.position;
                    Cam(Vector3.Lerp(new Vector3(-12, 2, 40), new Vector3(-8, 2.4f, 52), e), q + new Vector3(0, 8, 0), 40);
                    break;
                }
            }
        }

        /// <summary>Scripted fight: the hero monster against the Ravager (moves, telegraphs, hits).</summary>
        void Battle(float t)
        {
            var hero = actors["hero"].transform; var rav = actors["boss_ravager"].transform;
            var hr = Rig("hero"); var rr = Rig("boss_ravager");
            if (!fired("bt_setup")) { rav.position = BattleManager.Ground(new Vector3(0, 0, 18)); rav.rotation = Quaternion.Euler(0, 180, 0); hero.position = BattleManager.Ground(new Vector3(0, 0, -16)); }
            if (t < 3)              // charge in
            {
                float u = t / 3;
                hero.position = BattleManager.Ground(Vector3.Lerp(new Vector3(0, 0, -16), new Vector3(1, 0, 6), E(u)));
                hero.rotation = Quaternion.LookRotation(rav.position - hero.position);
                if (hr) hr.speed = 3f;
                Cam(hero.position + new Vector3(-3.5f, 1.4f, -5f), hero.position + Vector3.up * 1.6f + Vector3.forward * 3, 50);
                if (rr) rr.speed = 0;
                rav.rotation = Quaternion.LookRotation(Flat(hero.position - rav.position));
            }
            else if (t < 6)         // boss swipe telegraph, hero leaps over it
            {
                float u = (t - 3) / 3;
                if (hr) hr.speed = 0;
                if (!fired("bt_tele")) { Telegraph.Show(hero.position, 4.5f, .9f); rr?.Act("bite", 1f); }
                if (u > .3f && !fired("bt_leap")) hr?.Act("stomp", .8f);
                if (u > .3f && u < .6f)
                {
                    float k = (u - .3f) / .3f;
                    hero.position = BattleManager.Ground(Vector3.Lerp(new Vector3(1, 0, 6), new Vector3(5, 0, 12), k)) + Vector3.up * 5 * k * (1 - k);
                }
                if (u > .6f && !fired("bt_land")) { Fx.Burst(hero.position + Vector3.up * .2f, new Color(.7f, .6f, .5f), 3f, 60); }
                hero.rotation = Quaternion.LookRotation(Flat(rav.position - hero.position));
                Cam(rav.position + new Vector3(10, 3, -10) + Vector3.left * 3 * u, (hero.position + rav.position) * .5f + Vector3.up * 2.5f, 48);
            }
            else if (t < 9)         // bites and horn charge
            {
                float u = (t - 6) / 3;
                hero.rotation = Quaternion.LookRotation(Flat(rav.position - hero.position));
                foreach (var (k, at) in new[] { ("b1", .1f), ("b2", .35f), ("b3", .6f) })
                    if (u > at && !fired(k))
                    {
                        hr?.Act(k == "b3" ? "tail" : "bite", .5f);
                        Fx.Burst(rav.position + Vector3.up * 2.5f + (hero.position - rav.position).normalized * 1.8f, new Color(1f, .6f, .3f), 1.6f, 30);
                        rr?.Act("roar", .5f);
                    }
                Cam(hero.position + new Vector3(3.5f, 1.2f, -3.5f) * (1 - .2f * u), hero.position + Vector3.up * 1.3f + (rav.position - hero.position) * .3f, 42);
            }
            else                    // boss slam shockwave, hero jumps clear, final roar
            {
                float u = (t - 9) / 4;
                if (!fired("bt_slam_t")) { Telegraph.Show(rav.position, 9, 1f); rr?.Act("stomp", 1.1f); }
                if (u > .25f && !fired("bt_slam")) { Fx.Burst(rav.position + Vector3.up * .3f, new Color(1f, .45f, .15f), 9, 130); }
                if (u > .15f && u < .45f)
                {
                    float k = (u - .15f) / .3f;
                    hero.position = BattleManager.Ground(Vector3.Lerp(new Vector3(5, 0, 12), new Vector3(9, 0, 2), k)) + Vector3.up * 4 * k * (1 - k);
                }
                if (u > .55f && !fired("bt_roar")) hr?.Act("roar", 1.4f);
                hero.rotation = Quaternion.LookRotation(Flat(rav.position - hero.position));
                Cam(hero.position + new Vector3(2.2f, .9f, -4.2f), hero.position + Vector3.up * 1.4f, 38 + 6 * u);
            }
        }

        static Vector3 Flat(Vector3 v) { v.y = 0; return v.sqrMagnitude > 1e-4f ? v : Vector3.forward; }
    }
}
