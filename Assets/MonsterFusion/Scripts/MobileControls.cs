using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace MonsterFusion
{
    /// <summary>
    /// Mobile mode: on-screen joystick (left), drag anywhere else to turn the camera, buttons on the right
    /// (jump, interact in the lab, one button per attack in battle). Turns on by itself on phones / tablets or at the
    /// first touch; F2 toggles it on a PC. Gameplay scripts read the static values below.
    /// </summary>
    public class MobileControls : MonoBehaviour
    {
        // ───────────── what gameplay reads ─────────────
        public static bool Active { get; private set; }
        public static Vector2 Move { get; private set; }
        public static bool Run => Move.magnitude > .9f;
        public static bool JumpHeld { get; private set; }
        static Vector2 look; static bool jumpDown, interactDown; static int attackDown = -1;
        public static Vector2 TakeLook() { var l = look; look = Vector2.zero; return l; }
        public static bool TakeJump() { bool j = jumpDown; jumpDown = false; return j; }
        public static bool TakeInteract() { bool j = interactDown; interactDown = false; return j; }
        /// <summary>Index into MonsterPilot.Slots of an attack button pressed since the last call, or -1.</summary>
        public static int TakeAttack() { int a = attackDown; attackDown = -1; return a; }

        const string PrefKey = "mf_mobile";       // -1 auto, 0 off, 1 on
        static MobileControls I;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (I) return;
            var go = new GameObject("MobileControls");
            DontDestroyOnLoad(go);
            I = go.AddComponent<MobileControls>();
            int pref = PlayerPrefs.GetInt(PrefKey, -1);
            Active = pref == 1 || (pref == -1 && (Application.isMobilePlatform || (Touchscreen.current != null && Mouse.current == null)));
            SceneManager.sceneLoaded += (s, m) => I.Rebuild();
            I.Rebuild();
        }

        public static void SetActive(bool on)
        {
            Active = on;
            PlayerPrefs.SetInt(PrefKey, on ? 1 : 0); PlayerPrefs.Save();
            if (on) ThirdPersonCamera.LockCursor(false);
            if (I) I.Rebuild();
        }

        // ───────────── UI ─────────────
        Canvas lookCanvas, padCanvas;
        RectTransform stickBase, stickKnob;
        GameObject interactBtn;
        readonly List<(Ability a, Image cd, Text t)> attackBtns = new List<(Ability, Image, Text)>();
        MonsterPilot builtFor;
        Font font;

        void Rebuild()
        {
            if (lookCanvas) Destroy(lookCanvas.gameObject);
            if (padCanvas) Destroy(padCanvas.gameObject);
            attackBtns.Clear(); builtFor = null; interactBtn = null;
            Move = Vector2.zero; JumpHeld = false; look = Vector2.zero; jumpDown = interactDown = false; attackDown = -1;
            if (!Active) return;
            EnsureEventSystem();
            if (!font) font = Resources.Load<Font>("NotoSansKR");

            // camera drag area: full screen, behind every other canvas
            lookCanvas = MakeCanvas("MobileLook", -100);
            var area = Img(lookCanvas.transform, new Color(0, 0, 0, 0));
            Stretch(area.rectTransform);
            var drag = area.gameObject.AddComponent<TouchArea>();
            drag.onDrag = d => look += d;

            padCanvas = MakeCanvas("MobilePad", 90);
            // joystick
            var b = Img(padCanvas.transform, new Color(1, 1, 1, .12f), true);
            stickBase = b.rectTransform; Place(stickBase, new Vector2(0, 0), new Vector2(250, 250), new Vector2(300, 300));
            b.gameObject.AddComponent<Outline>().effectColor = new Color(.5f, 1f, .9f, .35f);
            var k = Img(stickBase, new Color(.6f, 1f, .92f, .45f), true);
            stickKnob = k.rectTransform; Place(stickKnob, new Vector2(.5f, .5f), Vector2.zero, new Vector2(130, 130));
            k.raycastTarget = false;
            var st = b.gameObject.AddComponent<TouchArea>();
            st.onDown = p => StickAt(p); st.onDragPos = p => StickAt(p); st.onUp = () => { Move = Vector2.zero; stickKnob.anchoredPosition = Vector2.zero; };

            // jump
            var jb = Button(padCanvas.transform, "점프", new Vector2(-190, 190), 170, new Color(.2f, .5f, .45f, .55f));
            var jt = jb.gameObject.AddComponent<TouchArea>();
            jt.onDown = p => { jumpDown = true; JumpHeld = true; }; jt.onUp = () => JumpHeld = false;

            // lab: talk to the station in front
            if (SceneManager.GetActiveScene().name != "Outside")
            {
                var ib = Button(padCanvas.transform, "조사", new Vector2(-190, 420), 150, new Color(.55f, .4f, .12f, .6f));
                ib.gameObject.AddComponent<TouchArea>().onDown = p => interactDown = true;
                interactBtn = ib.gameObject;
            }
            var off = Button(padCanvas.transform, "PC 조작", new Vector2(-110, -170), 0, new Color(0, 0, 0, .45f), new Vector2(150, 54), new Vector2(1, 1), 18);
            off.gameObject.AddComponent<TouchArea>().onDown = p => SetActive(false);
        }

        void BuildAttacks(MonsterPilot p)
        {
            builtFor = p;
            var slots = p.Slots;
            // arc around the jump button
            var pos = new[] { new Vector2(-420, 150), new Vector2(-400, 340), new Vector2(-250, 470), new Vector2(-580, 260), new Vector2(-560, 450) };
            for (int i = 0; i < slots.Count && i < pos.Length; i++)
            {
                var a = slots[i];
                var btn = Button(padCanvas.transform, a != null ? a.name : "-", pos[i], i == 0 ? 175 : 150,
                                 i == 0 ? new Color(.55f, .18f, .1f, .65f) : new Color(.12f, .25f, .3f, .65f), fontSize: 20);
                var cd = Img(btn.transform, new Color(0, 0, 0, .6f), true); Stretch(cd.rectTransform);
                cd.type = Image.Type.Filled; cd.fillMethod = Image.FillMethod.Vertical; cd.fillOrigin = 0; cd.fillAmount = 0; cd.raycastTarget = false;
                var ct = Txt(btn.transform, "", 34); Stretch(ct.rectTransform);
                int idx = i;
                btn.gameObject.AddComponent<TouchArea>().onDown = q => attackDown = idx;
                attackBtns.Add((a, cd, ct));
            }
        }

        void StickAt(Vector2 screen)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(stickBase, screen, null, out var lp);
            float r = stickBase.rect.width * .5f;
            var v = Vector2.ClampMagnitude(lp, r);
            stickKnob.anchoredPosition = v;
            Move = v / r;
        }

        void Update()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.f2Key.wasPressedThisFrame) SetActive(!Active);
            // first touch on a device that wasn't detected as mobile
            if (!Active && PlayerPrefs.GetInt(PrefKey, -1) == -1 && Touchscreen.current != null && Touchscreen.current.primaryTouch.press.wasPressedThisFrame)
                SetActive(true);
            if (!Active || !padCanvas) return;

            bool blocked = (GameManager.I && GameManager.I.UIBlocking) || (BattleManager.I && BattleManager.I.Over);
            padCanvas.enabled = lookCanvas.enabled = !blocked;
            if (blocked) { Move = Vector2.zero; JumpHeld = false; return; }

            if (interactBtn)
            {
                var pi = FindPlayer();
                interactBtn.SetActive(pi && pi.Current);
            }
            var bm = BattleManager.I;
            if (bm && bm.Pilot != null && bm.Pilot.Slots != null && builtFor != bm.Pilot) BuildAttacks(bm.Pilot);
            if (builtFor != null)
                foreach (var (a, cd, t) in attackBtns)
                {
                    if (a == null) continue;
                    float c = builtFor.cool.TryGetValue(a, out var v) ? v : 0;
                    cd.fillAmount = a.cooldown > 0 ? c / a.cooldown : 0;
                    t.text = c > .05f ? c.ToString(c < 1 ? "0.0" : "0") : "";
                }
        }

        PlayerInteractor player;
        PlayerInteractor FindPlayer() => player ? player : (player = FindFirstObjectByType<PlayerInteractor>());

        // ───────────── helpers ─────────────
        static void EnsureEventSystem()
        {
            if (EventSystem.current || FindFirstObjectByType<EventSystem>()) return;
            new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
        }

        Canvas MakeCanvas(string name, int order)
        {
            var go = new GameObject(name, typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            go.transform.SetParent(transform, false);
            var c = go.GetComponent<Canvas>(); c.renderMode = RenderMode.ScreenSpaceOverlay; c.sortingOrder = order;
            var s = go.GetComponent<CanvasScaler>(); s.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            s.referenceResolution = new Vector2(1920, 1080); s.matchWidthOrHeight = .6f;
            return c;
        }

        static Sprite circle;
        static Sprite Circle()
        {
            if (circle) return circle;
            const int n = 128; var tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + .5f, y + .5f), new Vector2(n * .5f, n * .5f)) / (n * .5f);
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01((1 - d) * 40f) * 255));
                }
            tex.SetPixels32(px); tex.Apply();
            return circle = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(.5f, .5f));
        }

        static Image Img(Transform parent, Color c, bool round = false)
        {
            var go = new GameObject("img", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var i = go.GetComponent<Image>(); i.color = c;
            if (round) i.sprite = Circle();
            return i;
        }

        Text Txt(Transform parent, string s, int size)
        {
            var go = new GameObject("txt", typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var t = go.GetComponent<Text>(); t.font = font; t.fontSize = size; t.text = s; t.color = Color.white;
            t.alignment = TextAnchor.MiddleCenter; t.raycastTarget = false; t.fontStyle = FontStyle.Bold;
            t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Overflow;
            t.gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, .8f);
            return t;
        }

        Image Button(Transform parent, string label, Vector2 pos, float d, Color c, Vector2? size = null, Vector2? anchor = null, int fontSize = 24)
        {
            var i = Img(parent, c, size == null);
            Place(i.rectTransform, anchor ?? new Vector2(1, 0), pos, size ?? new Vector2(d, d));
            if (size == null) i.gameObject.AddComponent<Outline>().effectColor = new Color(1, 1, 1, .3f);
            var t = Txt(i.transform, label, fontSize); Stretch(t.rectTransform, 12);
            return i;
        }

        static void Place(RectTransform r, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            r.anchorMin = r.anchorMax = anchor; r.pivot = new Vector2(.5f, .5f); r.anchoredPosition = pos; r.sizeDelta = size;
        }

        static void Stretch(RectTransform r, float pad = 0)
        {
            r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = new Vector2(pad, pad); r.offsetMax = new Vector2(-pad, -pad);
        }
    }

    /// <summary>Pointer events of one on-screen control (each finger is tracked separately by the EventSystem).</summary>
    public class TouchArea : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IDragHandler
    {
        public System.Action<Vector2> onDown, onDragPos, onDrag;
        public System.Action onUp;
        public void OnPointerDown(PointerEventData e) => onDown?.Invoke(e.position);
        public void OnPointerUp(PointerEventData e) => onUp?.Invoke();
        public void OnDrag(PointerEventData e) { onDragPos?.Invoke(e.position); onDrag?.Invoke(e.delta); }
    }
}
