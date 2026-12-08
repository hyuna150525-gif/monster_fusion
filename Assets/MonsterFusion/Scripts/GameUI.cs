using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace MonsterFusion
{
    /// <summary>All game UI, built at runtime with uGUI.</summary>
    public class GameUI : MonoBehaviour
    {
        public static GameUI I { get; private set; }

        // palette — dark lab terminal
        static readonly Color Bg = new Color(.035f, .05f, .055f, .94f);
        static readonly Color Bg2 = new Color(.07f, .095f, .1f, .96f);
        static readonly Color Line = new Color(.25f, .75f, .68f, .55f);
        static readonly Color Accent = new Color(.42f, .92f, .8f);
        static readonly Color Warn = new Color(1f, .58f, .3f);
        static readonly Color TextC = new Color(.86f, .9f, .88f);
        static readonly Color Dim = new Color(.55f, .62f, .6f);
        static readonly Color BtnC = new Color(.12f, .32f, .3f, 1f);
        static readonly Color BtnOff = new Color(.15f, .16f, .17f, 1f);

        Font font;
        RectTransform root;
        GameManager gm;

        Text coinText, incomeText, earthText, capText, promptText, deliveryText;
        Image earthFill;
        RectTransform logBox;
        readonly List<(Text t, float time)> logs = new List<(Text, float)>();
        GameObject promptBox;

        // window
        GameObject window; Text windowTitle; RectTransform windowBody;
        Station? openStation;
        GameObject overlay;            // intro / ending
        PlayerInteractor interactor;

        // fusion selection
        int selA = -1, selB = -1;

        void Awake()
        {
            I = this;
            font = Resources.Load<Font>("NotoSansKR");
            if (!font) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        void Start()
        {
            gm = GameManager.I;
            interactor = FindAnyObjectByType<PlayerInteractor>();
            Build();
            gm.Message += Log;
            gm.Added += _ => RefreshWindow();
            gm.Removed += _ => RefreshWindow();
            gm.Ending += ShowEnding;
            NetClient.Ensure().Changed += OnNetChanged;
            if (!gm.D.introSeen) ShowIntro();
            else if (gm.D.saved) ShowEnding();
        }

        void OnDestroy() { if (NetClient.I) NetClient.I.Changed -= OnNetChanged; }
        void OnNetChanged() { if (openStation == Station.Online) RefreshWindow(); }

        // ═════════════════ building blocks ═════════════════
        static RectTransform Node(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        static void Place(RectTransform r, Vector2 anchor, Vector2 pos, Vector2 size, Vector2? pivot = null)
        {
            r.anchorMin = r.anchorMax = anchor; r.pivot = pivot ?? anchor; r.anchoredPosition = pos; r.sizeDelta = size;
        }

        static void Stretch(RectTransform r, float l = 0, float t = 0, float rr = 0, float b = 0)
        {
            r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.pivot = new Vector2(.5f, .5f);
            r.offsetMin = new Vector2(l, b); r.offsetMax = new Vector2(-rr, -t);
        }

        static Image Img(Transform parent, string name, Color c)
        {
            var r = Node(parent, name); var i = r.gameObject.AddComponent<Image>(); i.color = c; return i;
        }

        Text Txt(Transform parent, string s, int size, Color c, TextAnchor a = TextAnchor.UpperLeft)
        {
            var r = Node(parent, "Text"); var t = r.gameObject.AddComponent<Text>();
            t.font = font; t.text = s; t.fontSize = size; t.color = c; t.alignment = a; t.supportRichText = true;
            t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            return t;
        }

        static void Outline(Graphic g, Color c, float w = 1f)
        {
            var o = g.gameObject.AddComponent<Outline>(); o.effectColor = c; o.effectDistance = new Vector2(w, -w);
        }

        Button Btn(Transform parent, string label, Action onClick, bool enabled = true, int fs = 20)
        {
            var img = Img(parent, "Btn", enabled ? BtnC : BtnOff);
            Outline(img, enabled ? Line : new Color(1, 1, 1, .08f));
            var b = img.gameObject.AddComponent<Button>();
            var cb = b.colors; cb.highlightedColor = new Color(1.25f, 1.25f, 1.25f); cb.pressedColor = new Color(.8f, .8f, .8f); b.colors = cb;
            b.interactable = enabled;
            var t = Txt(img.transform, label, fs, enabled ? Color.white : Dim, TextAnchor.MiddleCenter); Stretch(t.rectTransform, 6, 2, 6, 2);
            t.fontStyle = FontStyle.Bold;
            if (onClick != null) b.onClick.AddListener(() => onClick());
            return b;
        }

        static LayoutElement LE(Component c, float h = -1, float w = -1, float flexW = -1)
        {
            var le = c.gameObject.GetComponent<LayoutElement>();
            if (!le) le = c.gameObject.AddComponent<LayoutElement>();
            if (h >= 0) le.preferredHeight = h; if (w >= 0) le.preferredWidth = w; if (flexW >= 0) le.flexibleWidth = flexW;
            return le;
        }

        static HorizontalLayoutGroup HRow(Transform parent, float h, float spacing = 10, int padL = 0)
        {
            var r = Node(parent, "Row"); var hl = r.gameObject.AddComponent<HorizontalLayoutGroup>();
            hl.spacing = spacing; hl.childControlHeight = hl.childControlWidth = true; hl.childForceExpandWidth = false; hl.childForceExpandHeight = true;
            hl.padding = new RectOffset(padL, 0, 0, 0); hl.childAlignment = TextAnchor.MiddleLeft;
            LE(r, h);
            return hl;
        }

        /// <summary>A vertical scrolling list filling <paramref name="parent"/>; returns the content rect.</summary>
        RectTransform ScrollList(RectTransform parent, float spacing = 8)
        {
            var sr = parent.gameObject.AddComponent<ScrollRect>();
            sr.horizontal = false; sr.movementType = ScrollRect.MovementType.Clamped; sr.scrollSensitivity = 30;
            var vp = Node(parent, "Viewport"); Stretch(vp); vp.gameObject.AddComponent<RectMask2D>();
            var vimg = vp.gameObject.AddComponent<Image>(); vimg.color = new Color(0, 0, 0, 0.001f);
            var content = Node(vp, "Content");
            content.anchorMin = new Vector2(0, 1); content.anchorMax = new Vector2(1, 1); content.pivot = new Vector2(.5f, 1);
            content.offsetMin = content.offsetMax = Vector2.zero;
            var vl = content.gameObject.AddComponent<VerticalLayoutGroup>();
            vl.spacing = spacing; vl.childControlHeight = vl.childControlWidth = true; vl.childForceExpandHeight = false; vl.childForceExpandWidth = true;
            vl.padding = new RectOffset(4, 14, 4, 4);
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            sr.viewport = vp; sr.content = content;
            return content;
        }

        Image Card(Transform parent, float h, Color? accent = null)
        {
            var c = Img(parent, "Card", Bg2); LE(c, h);
            Outline(c, new Color(1, 1, 1, .05f));
            var bar = Img(c.transform, "Accent", accent ?? Line); Place(bar.rectTransform, new Vector2(0, .5f), Vector2.zero, new Vector2(4, h - 10), new Vector2(0, .5f));
            return c;
        }

        // ═════════════════ HUD ═════════════════
        void Build()
        {
            if (!FindAnyObjectByType<EventSystem>())
            {
                var es = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
                es.transform.SetParent(transform);
            }
            var cgo = new GameObject("Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            cgo.transform.SetParent(transform, false);
            var canvas = cgo.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 10;
            var sc = cgo.GetComponent<CanvasScaler>(); sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            sc.referenceResolution = new Vector2(1920, 1080); sc.matchWidthOrHeight = .5f;
            root = (RectTransform)cgo.transform;

            // coins (top-left)
            var cp = Img(root, "Coins", Bg); Place(cp.rectTransform, new Vector2(0, 1), new Vector2(24, -24), new Vector2(330, 96)); Outline(cp, Line);
            Txt(cp.transform, "연구 자금", 16, Dim).rectTransform.Also(r => Place(r, new Vector2(0, 1), new Vector2(18, -10), new Vector2(300, 24)));
            coinText = Txt(cp.transform, "", 34, Color.white); Place(coinText.rectTransform, new Vector2(0, 1), new Vector2(18, -32), new Vector2(300, 44));
            coinText.fontStyle = FontStyle.Bold;
            incomeText = Txt(cp.transform, "", 15, Accent, TextAnchor.UpperRight); Place(incomeText.rectTransform, new Vector2(1, 1), new Vector2(-14, -12), new Vector2(200, 24));
            deliveryText = Txt(root, "", 17, Accent); Place(deliveryText.rectTransform, new Vector2(0, 1), new Vector2(28, -128), new Vector2(420, 200));
            Outline(deliveryText, new Color(0, 0, 0, .8f));

            // earth health (top-centre)
            var ep = Img(root, "Earth", Bg); Place(ep.rectTransform, new Vector2(.5f, 1), new Vector2(0, -24), new Vector2(620, 76)); Outline(ep, Line);
            earthText = Txt(ep.transform, "", 18, TextC, TextAnchor.UpperCenter); Place(earthText.rectTransform, new Vector2(.5f, 1), new Vector2(0, -8), new Vector2(600, 28));
            var eb = Img(ep.transform, "Bar", new Color(.12f, .06f, .05f)); Place(eb.rectTransform, new Vector2(.5f, 0), new Vector2(0, 14), new Vector2(580, 18), new Vector2(.5f, 0));
            earthFill = Img(eb.transform, "Fill", Color.red); var ef = earthFill.rectTransform;
            ef.anchorMin = Vector2.zero; ef.anchorMax = new Vector2(.1f, 1); ef.offsetMin = ef.offsetMax = Vector2.zero;
            var cap = Img(eb.transform, "Cap", new Color(1, 1, 1, .35f));
            var capR = cap.rectTransform; capR.anchorMin = new Vector2(0, 0); capR.anchorMax = new Vector2(0, 1); cap.enabled = false;
            capR.sizeDelta = new Vector2(2, 0); capR.anchoredPosition = Vector2.zero;

            // biodome occupancy (top-right)
            var bp = Img(root, "Cap", Bg); Place(bp.rectTransform, new Vector2(1, 1), new Vector2(-24, -24), new Vector2(250, 96)); Outline(bp, Line);
            Txt(bp.transform, "생물 거주구", 16, Dim).rectTransform.Also(r => Place(r, new Vector2(0, 1), new Vector2(18, -10), new Vector2(220, 24)));
            capText = Txt(bp.transform, "", 34, Color.white); Place(capText.rectTransform, new Vector2(0, 1), new Vector2(18, -32), new Vector2(220, 44));
            capText.fontStyle = FontStyle.Bold;

            // prompt
            var pb = Img(root, "Prompt", Bg); Place(pb.rectTransform, new Vector2(.5f, 0), new Vector2(0, 150), new Vector2(460, 50)); Outline(pb, Line);
            promptText = Txt(pb.transform, "", 22, Color.white, TextAnchor.MiddleCenter); Stretch(promptText.rectTransform);
            promptBox = pb.gameObject; promptBox.SetActive(false);

            // log
            logBox = Node(root, "Log"); Place(logBox, new Vector2(0, 0), new Vector2(28, 28), new Vector2(760, 240));
            var vl = logBox.gameObject.AddComponent<VerticalLayoutGroup>(); vl.childAlignment = TextAnchor.LowerLeft; vl.spacing = 4;
            vl.childControlHeight = vl.childControlWidth = true; vl.childForceExpandHeight = false;

            // online button (under the biodome panel)
            var ob = Btn(root, "온라인 (O)", () => { if (openStation == Station.Online) CloseWindow(); else Open(Station.Online); }, true, 18);
            Place((RectTransform)ob.transform, new Vector2(1, 1), new Vector2(-24, -130), new Vector2(250, 44));
            onlineBtnText = ob.GetComponentInChildren<Text>();

            // controls hint
            var hint = Txt(root, "WASD 이동 · Shift 달리기 · Space 점프 · 마우스 시점 · 휠 줌 · E 상호작용 · O 온라인 · Esc 닫기", 15, Dim, TextAnchor.LowerRight);
            Place(hint.rectTransform, new Vector2(1, 0), new Vector2(-24, 18), new Vector2(900, 24));

            BuildWindow();
        }

        void BuildWindow()
        {
            var w = Img(root, "Window", Bg); Place(w.rectTransform, new Vector2(.5f, .5f), new Vector2(0, -10), new Vector2(1240, 780)); Outline(w, Line, 2);
            window = w.gameObject;
            windowTitle = Txt(w.transform, "", 30, Accent); Place(windowTitle.rectTransform, new Vector2(0, 1), new Vector2(30, -20), new Vector2(1000, 44));
            windowTitle.fontStyle = FontStyle.Bold;
            var x = Btn(w.transform, "닫기 (Esc)", CloseWindow, true, 18); Place((RectTransform)x.transform, new Vector2(1, 1), new Vector2(-20, -20), new Vector2(150, 44));
            var sep = Img(w.transform, "Sep", Line); Place(sep.rectTransform, new Vector2(.5f, 1), new Vector2(0, -78), new Vector2(1180, 1));
            windowBody = Node(w.transform, "Body"); Stretch(windowBody, 30, 94, 30, 26);
            window.SetActive(false);
        }

        // ═════════════════ per-frame ═════════════════
        void Update()
        {
            if (gm == null) return;
            var D = gm.D;
            coinText.text = $"{gm.Coins:N0} <size=20>코인</size>";
            float perMin = 0; foreach (var m in D.owned) perMin += m.S.income;
            incomeText.text = $"+{perMin * gm.IncomeMultiplier:0}/분";
            capText.text = $"{gm.Occupancy} <size=22>/ {GameManager.Capacity}</size>";

            float e = D.earth / 100f;
            earthFill.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(e), 1);
            earthFill.color = e < .5f ? Color.Lerp(new Color(.85f, .2f, .12f), new Color(.95f, .75f, .2f), e * 2) : Color.Lerp(new Color(.95f, .75f, .2f), new Color(.3f, .85f, .45f), (e - .5f) * 2);
            earthText.text = $"지구 탈환율  <b>{D.earth:0}%</b>   <size=15>쓰러뜨린 침략자 {gm.MainBossesDown} / {Combat.Bosses.Count}</size>" + (D.saved ? "  — 지구 탈환 완료" : "");

            var sb = new System.Text.StringBuilder();
            foreach (var d in gm.deliveries) sb.AppendLine($"▶ {d.Label} 배송 중… {Mathf.CeilToInt(d.eta)}초");
            deliveryText.text = sb.ToString();

            var net = NetClient.I;
            if (onlineBtnText) onlineBtnText.text = net && net.InRoom ? $"온라인 · {net.Names.Count}명 (O)" : net && net.Status == NetClient.State.Connecting ? "접속 중… (O)" : "온라인 (O)";
            // my shared monster left the lab (fused, sold, lost): withdraw it
            if (net && net.MySharedUid != 0 && gm.Find(net.MySharedUid) == null) net.Share(null);

            var cur = interactor ? interactor.Current : null;
            promptBox.SetActive(cur != null && !gm.UIBlocking);
            if (cur) promptText.text = cur.Prompt;

            for (int i = logs.Count - 1; i >= 0; i--)
            {
                float age = Time.time - logs[i].time;
                if (age > 9f) { Destroy(logs[i].t.gameObject); logs.RemoveAt(i); continue; }
                var c = logs[i].t.color; c.a = Mathf.Clamp01((9f - age) / 1.5f); logs[i].t.color = c;
            }

            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.escapeKey.wasPressedThisFrame)
                {
                    if (window.activeSelf) CloseWindow();
                    else if (!overlay) ThirdPersonCamera.LockCursor(Cursor.lockState != CursorLockMode.Locked);
                }
                bool typing = EventSystem.current && EventSystem.current.currentSelectedGameObject && EventSystem.current.currentSelectedGameObject.GetComponent<InputField>();
                if (kb.oKey.wasPressedThisFrame && !typing && !overlay)
                {
                    if (openStation == Station.Online) CloseWindow(); else Open(Station.Online);
                }
                if (Application.isEditor && kb.f9Key.wasPressedThisFrame) { gm.DevAddCoins(1000); Log("[개발] +1000 코인"); }
                if (Application.isEditor && kb.f10Key.wasPressedThisFrame)
                {
                    // random monster from every built part
                    var g = MonsterDB.Wild(100f, true, new System.Random());
                    if (MonsterFactory.CanBuild(g)) { gm.DevGive(g); Log("[개발] 무작위 몬스터 생성"); }
                }
            }
        }

        public void Log(string s)
        {
            var t = Txt(logBox, s, 19, TextC); Outline(t, new Color(0, 0, 0, .9f));
            LE(t, 26);
            logs.Add((t, Time.time));
            while (logs.Count > 7) { Destroy(logs[0].t.gameObject); logs.RemoveAt(0); }
        }

        // ═════════════════ window management ═════════════════
        public void Open(Station s)
        {
            openStation = s;
            if (s == Station.Fusion) { selA = selB = -1; }
            window.SetActive(true);
            gm.UIBlocking = true;
            ThirdPersonCamera.LockCursor(false);
            RefreshWindow();
        }

        public void CloseWindow()
        {
            window.SetActive(false);
            openStation = null;
            gm.UIBlocking = overlay != null;
            if (!overlay) ThirdPersonCamera.LockCursor(true);
        }

        void RefreshWindow()
        {
            if (!window || !window.activeSelf || openStation == null) return;
            foreach (Transform c in windowBody) { c.gameObject.SetActive(false); Destroy(c.gameObject); }
            switch (openStation.Value)
            {
                case Station.Order: windowTitle.text = "바이오 공급망 — 몬스터 주문"; BuildOrder(); break;
                case Station.Fusion: windowTitle.text = "유전자 합성 콘솔"; BuildFusion(); break;
                case Station.Release: windowTitle.text = "출격 게이트 — 침략자와 싸우거나 판매하기"; BuildRelease(); break;
                case Station.Archive: windowTitle.text = "유전자 도감"; BuildArchive(); break;
                case Station.Possess: windowTitle.text = "빙의 기계 — 몬스터 조종 테스트"; BuildPossess(); break;
                case Station.Online: windowTitle.text = "온라인 통신기 — 다른 연구소와 합성 · 협동 보스전"; BuildOnline(); break;
            }
        }

        string Stats(PartDef s) =>
            $"<color=#ff9a7f>공격 {s.purify:0.#}</color>  <color=#9fc8e8>방어 {s.cool:0.#}</color>  <color=#9fe8a8>생명 {s.restore:0.#}</color>";
        string Stats(Traits s) =>
            $"<color=#ff9a7f>공격 {s.purify:0.#}</color>   <color=#9fc8e8>방어 {s.cool:0.#}</color>   <color=#9fe8a8>생명 {s.restore:0.#}</color>";

        static string Bar(float v, float max, string color)
        {
            int n = Mathf.Clamp(Mathf.RoundToInt(v / max * 12), 0, 12);
            return $"<color={color}>{new string('█', n)}</color><color=#33403d>{new string('█', 12 - n)}</color>";
        }

        string GaiaProgress(Traits s, int size = 16)
        {
            float g = MonsterDB.GaiaThreshold;
            return $"<size={size - 1}>가이아 각성 조건 (각 {g:0} 이상)</size>\n" +
                   $"<size={size}>정화 {Bar(s.purify, g, "#7fd6ff")} {s.purify:0.0}\n냉각 {Bar(s.cool, g, "#9fe8c0")} {s.cool:0.0}\n복원 {Bar(s.restore, g, "#e8c98f")} {s.restore:0.0}</size>";
        }

        static string PartName(string id) { var p = MonsterDB.Get(id); return p != null ? p.name : "없음"; }
        static string KindName(string kind) => MonsterDB.GeneName[System.Array.IndexOf(MonsterDB.Kind, kind)];
        static readonly string[] KindOrder = { "torso", "head", "leg", "tail", "horn", "tusk", "frill", "back", "fin", "skin" };
        static readonly string[] KindOrderDlc = { "torso", "head", "leg", "tail", "horn", "tusk", "frill", "back", "fin", "skin", "wing", "gill", "xhead", "xtail" };

        /// <summary>Short gene summary: body parts + ornaments.</summary>
        string Genes(Genome g)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var gene in new[] { Gene.Torso, Gene.Head, Gene.XHead, Gene.Front, Gene.Tail, Gene.XTail, Gene.Wing, Gene.Horn, Gene.Tusk, Gene.Frill, Gene.Gill, Gene.Back, Gene.Fin, Gene.Tongue, Gene.Shell, Gene.Antenna, Gene.Skin })
            {
                var p = MonsterDB.Get(g[gene]);
                if (p == null) continue;
                if (sb.Length > 0) sb.Append(" · ");
                sb.Append(p.name);
            }
            return sb.ToString();
        }

        // ── order ──
        void BuildOrder()
        {
            var info = Txt(windowBody, $"바이오 공급망이 오염 지대에서 야생 몬스터를 포획해 {GameManager.DeliveryTime:0}초 뒤 배송합니다. 어떤 부위를 가졌는지는 도착해야 알 수 있습니다.  보유 코인: <b>{gm.Coins:N0}</b>", 18, Dim);
            Place(info.rectTransform, new Vector2(0, 1), Vector2.zero, new Vector2(1180, 30));
            var body = Node(windowBody, "List"); Stretch(body, 0, 40, 0, 0);
            var list = ScrollList(body);
            void Offer(bool premium, string title, string desc, int price)
            {
                var c = Card(list, 120, premium ? new Color(.9f, .7f, .3f) : Line);
                var n = Txt(c.transform, $"<b>{title}</b>", 25, Color.white); Place(n.rectTransform, new Vector2(0, 1), new Vector2(22, -14), new Vector2(800, 34));
                var d = Txt(c.transform, desc, 17, TextC); Place(d.rectTransform, new Vector2(0, 1), new Vector2(22, -52), new Vector2(820, 60));
                bool can = gm.Coins >= price && gm.Occupancy < GameManager.Capacity;
                var b = Btn(c.transform, $"주문  {price} 코인", () =>
                {
                    if (!gm.Order(premium, out var why)) Log($"<color=#ff9a66>{why}</color>");
                    RefreshWindow();
                }, can, 20);
                Place((RectTransform)b.transform, new Vector2(1, .5f), new Vector2(-20, 0), new Vector2(230, 64));
            }
            Offer(false, "야생 표본", "무작위 몸통·머리·다리·꼬리·피부에 장식 부위가 0~1개 붙은 몬스터.", MonsterDB.WildPrice);
            Offer(true, "특급 야생 표본", "장식 부위(뿔·엄니·목 장식·등·지느러미)가 2~3개 붙어 있고, 새로 열린 부위가 나올 확률이 높습니다.", MonsterDB.PremiumPrice);
            {
                var c = Card(list, 130, new Color(.4f, .7f, 1f));
                bool own = gm.D.dlc;
                var n = Txt(c.transform, $"<b>추가 콘텐츠 — 「{MonsterDB.DlcName}」</b>", 25, own ? Accent : Color.white); Place(n.rectTransform, new Vector2(0, 1), new Vector2(22, -14), new Vector2(820, 34));
                var d = Txt(c.transform, own ? "보유 중. 날개·아가미·등지느러미·두 꼬리/세 꼬리 유전자가 야생 표본에서 나옵니다. (쌍두·삼두는 온라인 합성으로만 얻을 수 있습니다)" :
                                               "날개, 아가미, 등지느러미, 여러 개의 꼬리를 가질 수 있는 유전자가 추가됩니다. 하늘과 물까지 — 육지를 넘어선 몬스터를 만드세요.", 17, TextC);
                Place(d.rectTransform, new Vector2(0, 1), new Vector2(22, -52), new Vector2(840, 70));
                var b = Btn(c.transform, own ? "보유 중" : $"구매  {MonsterDB.DlcPrice} 코인", () =>
                {
                    if (!gm.BuyDlc(out var why)) Log($"<color=#ff9a66>{why}</color>");
                    RefreshWindow();
                }, !own && gm.Coins >= MonsterDB.DlcPrice, 20);
                Place((RectTransform)b.transform, new Vector2(1, .5f), new Vector2(-20, 0), new Vector2(230, 64));
            }
            var head = Txt(list, "현재 공급망에서 포획 가능한 부위", 20, Accent); LE(head, 34);
            foreach (var kind in (gm.D.dlc ? KindOrderDlc : KindOrder))
            {
                var sb = new System.Text.StringBuilder();
                foreach (var p in MonsterDB.OfKind(kind))
                {
                    if (!p.Available) continue;
                    bool open = gm.D.earth >= p.unlockEarth;
                    sb.Append(open ? $"{p.name}   " : $"<color=#5a6663>{p.name}(탈환율 {p.unlockEarth:0}%)</color>   ");
                }
                var t = Txt(list, $"<color=#8a9a96>{KindName(kind)}</color>   {sb}", 16, TextC); LE(t, 24);
            }
        }

        // ── fusion ──

        void BuildFusion()
        {
            var owned = gm.D.owned.FindAll(m => !gm.held.Contains(m.uid));
            var A = owned.Find(m => m.uid == selA); var B = owned.Find(m => m.uid == selB);
            if (A == null) selA = -1; if (B == null) selB = -1;

            void Column(string title, float x, bool isA)
            {
                var col = Node(windowBody, title); Place(col, new Vector2(0, 1), new Vector2(x, 0), new Vector2(330, 650), new Vector2(0, 1));
                var t = Txt(col, title, 19, Accent); Place(t.rectTransform, new Vector2(0, 1), Vector2.zero, new Vector2(330, 30));
                var lb = Node(col, "L"); Stretch(lb, 0, 40, 0, 0);
                var list = ScrollList(lb, 6);
                if (owned.Count == 0) { Txt(list, "보유한 몬스터가 없습니다.\n주문 단말기에서 먼저 주문하세요.", 18, Dim).Also(tx => LE(tx, 60)); }
                foreach (var m in owned)
                {
                    bool sel = isA ? m.uid == selA : m.uid == selB;
                    bool other = isA ? m.uid == selB : m.uid == selA;
                    var b = Btn(list, $"{m.Label}\n<size=12><color=#8a9a96>{m.S.gen}세대 · {MonsterDB.SizeLabel(m.g)} · {Genes(m.g)}</color></size>", () =>
                    {
                        if (isA) selA = m.uid; else selB = m.uid;
                        RefreshWindow();
                    }, !other, 16);
                    LE(b, 72);
                    if (sel) b.GetComponent<Image>().color = new Color(.2f, .55f, .48f);
                    b.GetComponentInChildren<Text>().alignment = TextAnchor.MiddleLeft;
                }
            }
            Column("유전자 공여체 A (왼쪽 탱크)", 0, true);
            Column("유전자 공여체 B (오른쪽 탱크)", 850, false);

            // centre: choose which parent gives each gene
            var mid = Node(windowBody, "Mid"); Place(mid, new Vector2(.5f, 1), Vector2.zero, new Vector2(500, 660), new Vector2(.5f, 1));
            if (A == null || B == null)
            {
                var hint = Txt(mid, "양쪽 탱크에 넣을 몬스터를 고르세요.\n\n몸통·머리·다리·꼬리, 뿔·엄니·목 장식·등·지느러미,\n피부와 체색까지 — 유전자마다\nA 또는 B에서 무작위로 물려받아\n새로운 생명체가 태어납니다.\n\n<size=16><color=#8a9a96>두 몬스터는 합성에 사용되어 사라집니다.</color></size>", 20, TextC, TextAnchor.MiddleCenter);
                Place(hint.rectTransform, new Vector2(.5f, 1), new Vector2(0, -60), new Vector2(490, 380));
                return;
            }
            // genes are inherited at random: show what each parent can pass on
            var tb = new System.Text.StringBuilder("<color=#8a9a96>유전자는 부위마다 A 또는 B에서 무작위로 물려받습니다.</color>\n");
            for (int i = 0; i < MonsterDB.GeneCount; i++)
            {
                if (string.IsNullOrEmpty(A.g[(Gene)i]) && string.IsNullOrEmpty(B.g[(Gene)i])) continue;   // neither parent has it
                string na = PartName(A.g[(Gene)i]), nb = PartName(B.g[(Gene)i]);
                string choice = na == nb ? $"<color=#cfe7df>{na}</color> <color=#7fbfb4>(확정)</color>"
                                         : $"<color=#cfe7df>{na}</color>  <color=#5f7a74>또는</color>  <color=#cfe7df>{nb}</color>";
                tb.Append($"<color=#8a9a96>{MonsterDB.GeneName[i]}</color>   {choice}\n");
            }
            tb.Append("<color=#8a9a96>체색</color>   A · B · 혼합 중 하나");
            int cg = Mathf.Max(A.g.gen, B.g.gen) + 1; float cb = Mathf.Max(1f, (A.g.boost + B.g.boost) * .5f);
            if (Mathf.Pow(MonsterDB.GenGrowth, cg) * cb >= MonsterDB.MaxMul)
                tb.Append("\n<color=#ffd860>성장 한도 도달 — 세대가 올라가도 능력치 배율은 더 오르지 않습니다 (최대 ×" + MonsterDB.MaxMul.ToString("0.#") + ")</color>");
            var gt = Txt(mid, tb.ToString(), 15, TextC); Place(gt.rectTransform, new Vector2(0, 1), Vector2.zero, new Vector2(500, 300));
            gt.lineSpacing = 1.05f;
            float y = 312;
            var child = gm.Preview(A, B, new bool[MonsterDB.GeneCount], 2);
            int fee = MonsterDB.FusionFee(child);
            var (lo, hi) = MonsterDB.ChildRange(A.g, B.g);
            float G = MonsterDB.GaiaThreshold;
            bool gaiaPossible = hi.x >= G && hi.y >= G && hi.z >= G, gaiaSure = lo.x >= G && lo.y >= G && lo.z >= G;
            bool can = gm.CanFuse(A, B, out string why);
            var res = Img(mid, "Result", Bg2); Place(res.rectTransform, new Vector2(.5f, 1), new Vector2(0, -y), new Vector2(500, 150)); Outline(res, Line);
            string gaia = "<color=#8a9a96>어떤 기술을 쓸 수 있는지는 물려받은 부위에 달려 있습니다</color>";
            var rt = Txt(res.transform, $"<b>자식 몬스터 예상</b>  <size=13><color=#8a9a96>{child.gen}세대 · 크기 ×{Mathf.Min(A.g.Scale, B.g.Scale) * .93f:0.00}~{Mathf.Max(A.g.Scale, B.g.Scale) * 1.07f:0.00} · 비용 {fee} 코인</color></size>\n" +
                                        $"<color=#ff9a7f>공격 {lo.x:0.0} ~ {hi.x:0.0}</color>\n<color=#9fc8e8>방어 {lo.y:0.0} ~ {hi.y:0.0}</color>\n<color=#9fe8a8>생명 {lo.z:0.0} ~ {hi.z:0.0}</color>\n{gaia}",
                         16, TextC, TextAnchor.UpperCenter);
            Stretch(rt.rectTransform, 10, 8, 10, 4);
            y += 158;
            var go = Btn(mid, "유전자 합성 시작", () =>
            {
                var m = gm.Fuse(A, B);
                if (m != null) { selA = selB = -1; CloseWindow(); }
            }, can, 22);
            Place((RectTransform)go.transform, new Vector2(.5f, 1), new Vector2(0, -y), new Vector2(500, 52));
            if (why != null)
            {
                var wt = Txt(mid, why, 15, Warn, TextAnchor.UpperCenter); Place(wt.rectTransform, new Vector2(.5f, 1), new Vector2(0, -y - 54), new Vector2(500, 30));
            }
        }

        // ── release ──
        int bossPick = -1;
        bool coop; int coopFirst = -1;          // same-screen 2-player sortie: player 1's pick

        void BuildRelease()
        {
            var next = gm.NextBoss;
            var all = new List<BossDef>(Combat.Bosses);
            if (gm.D.dlc) all.AddRange(Combat.DlcBosses);
            if (bossPick < 0 || bossPick >= all.Count || !gm.BossUnlocked(all[bossPick]))
                bossPick = next != null ? all.IndexOf(next) : Combat.Bosses.Count - 1;
            var boss = all[bossPick];
            var info = Txt(windowBody, "출격한 몬스터는 연구소 밖 폐허 도시에서 침략자와 싸웁니다. <b>전투 중에는 몬스터를 직접 조종합니다.</b> " +
                                       "몬스터가 가진 부위에 따라 쓸 수 있는 기술이 달라집니다. 판매하면 다른 연구소에 넘기고 코인을 받습니다.", 17, Dim);
            Place(info.rectTransform, new Vector2(0, 1), Vector2.zero, new Vector2(930, 50));
            var co = Btn(windowBody, coop ? "2인 협동: <b>켜짐</b>" : "2인 협동: 꺼짐", () => { coop = !coop; coopFirst = -1; RefreshWindow(); }, true, 18);
            Place((RectTransform)co.transform, new Vector2(1, 1), new Vector2(0, 0), new Vector2(230, 46), new Vector2(1, 1));
            co.GetComponent<Image>().color = coop ? new Color(.15f, .38f, .5f) : new Color(.18f, .22f, .24f);
            if (coop && gm.D.owned.Find(x => x.uid == coopFirst) == null) coopFirst = -1;
            // boss selection
            var row = Node(windowBody, "Bosses"); Place(row, new Vector2(0, 1), new Vector2(0, -56), new Vector2(1180, 118), new Vector2(0, 1));
            float cw = 1180f / all.Count;
            for (int i = 0; i < all.Count; i++)
            {
                int k = i; var bd = all[i];
                bool open = gm.BossUnlocked(bd), down = gm.D.bossesDown.Contains(bd.id);
                string label = open ? $"<b>{bd.name}</b>\n<size=13>{(down ? "<color=#9fe8c0>격파함 · 재도전</color>" : $"체력 {bd.hp:0} · 보상 {bd.reward}")}</size>" : "<b>???</b>\n<size=13>위치 미확인</size>";
                if (bd.dlc && open) label = $"<b>{bd.name}</b>\n<size=13><color=#7fd8ff>{(bd.need == "fin" ? "지느러미 전용" : "날개 전용")}</color> · {(down ? "<color=#9fe8c0>격파함</color>" : $"보상 {bd.reward}")}</size>";
                var bt = Btn(row, label, () => { bossPick = k; RefreshWindow(); }, open, all.Count > 4 ? 15 : 17);
                Place((RectTransform)bt.transform, new Vector2(0, 1), new Vector2(i * cw, 0), new Vector2(cw - 10, 70), new Vector2(0, 1));
                if (k == bossPick) bt.GetComponent<Image>().color = bd.dlc ? new Color(.1f, .3f, .45f) : new Color(.45f, .16f, .1f);
            }
            var bdesc = Txt(row, $"<color=#ff9a66>표적: {boss.name}</color>  {boss.desc}", 16, TextC); Place(bdesc.rectTransform, new Vector2(0, 1), new Vector2(0, -78), new Vector2(1180, 40), new Vector2(0, 1));
            var body = Node(windowBody, "List"); Stretch(body, 0, 184, 0, 0);
            var list = ScrollList(body);
            var owned = gm.D.owned.FindAll(m => !gm.held.Contains(m.uid));
            if (owned.Count == 0) Txt(list, "출격하거나 판매할 몬스터가 없습니다.", 20, Dim).Also(t => LE(t, 40));
            owned.Sort((x, y) => y.S.Eco.CompareTo(x.S.Eco));
            foreach (var m in owned)
            {
                var s = m.S;
                var fs = Combat.Stats(m.g, s);
                var c = Card(list, 104, s.tint);
                var n = Txt(c.transform, $"<b>{m.Label}</b>  <size=14><color=#8a9a96>{s.gen}세대 · {MonsterDB.SizeLabel(m.g)} · {Genes(m.g)}</color></size>", 21, Color.white);
                Place(n.rectTransform, new Vector2(0, 1), new Vector2(22, -10), new Vector2(760, 30));
                string Cap(float v, float max) => v >= max - .01f ? " <color=#ffd860>(최대)</color>" : "";
                var moves = $"체력 {fs.maxHp:0}{Cap(fs.maxHp, Combat.MaxHp)} · {Combat.AtkName} {fs.atk:0}{Cap(fs.atk, Combat.MaxAtk)} · {Combat.DefName} {fs.def:0}{Cap(fs.def, Combat.MaxDef)}   " +
                            $"<color=#9fd6c8>기술: {fs.basic.name} / {fs.tail.name} / {fs.legs.name}{(fs.special != null ? " / " + fs.special.name : "")}{(fs.tongue != null ? " / " + fs.tongue.name : "")}</color>";
                var gt = Txt(c.transform, moves, 15, TextC); Place(gt.rectTransform, new Vector2(0, 0), new Vector2(22, 12), new Vector2(760, 50), new Vector2(0, 0));
                bool fit = Combat.CanFight(m.g, boss, out _);
                string label = fit ? "출격" : (boss.need == "fin" ? "지느러미 필요" : "날개 필요");
                System.Action go = () => { if (!gm.Sortie(m, boss, out var why)) Log($"<color=#ff9a66>{why}</color>"); };
                if (coop && fit)
                {
                    // co-op: first pick = player 1, then any other card sends both out with that one as player 2
                    var first = gm.D.owned.Find(x => x.uid == coopFirst);
                    if (first == null) { label = "1P로 선택"; go = () => { coopFirst = m.uid; Log($"1P: {m.Label} — 이제 2P 몬스터를 고르세요."); RefreshWindow(); }; }
                    else if (first == m) { label = "1P 선택 취소"; go = () => { coopFirst = -1; RefreshWindow(); }; }
                    else { label = "2P로 출격"; go = () => { if (!gm.Sortie(first, boss, out var why, m)) Log($"<color=#ff9a66>{why}</color>"); }; }
                }
                var b = Btn(c.transform, label, () => go(), fit, fit ? (label.Length > 4 ? 18 : 21) : 17);
                Place((RectTransform)b.transform, new Vector2(1, .5f), new Vector2(-20, 0), new Vector2(170, 62));
                b.GetComponent<Image>().color = coop && m.uid == coopFirst ? new Color(.15f, .38f, .5f) : new Color(.45f, .16f, .1f);
                var sell = Btn(c.transform, $"판매  +{MonsterDB.SellPrice(s)}", () => { gm.Sell(m); RefreshWindow(); }, true, 18);
                Place((RectTransform)sell.transform, new Vector2(1, .5f), new Vector2(-198, 0), new Vector2(170, 62));
                sell.GetComponent<Image>().color = new Color(.32f, .27f, .12f);
            }
        }

        // ── possession machine ──
        void BuildPossess()
        {
            var info = Txt(windowBody, "헬멧을 쓰고 몬스터에게 <b>빙의</b>하면 훈련장에서 직접 조종해 볼 수 있습니다. " +
                                       "훈련용 침략자는 반격하지 않고, 몬스터는 다치거나 소멸하지 않습니다. 보상도 없습니다.", 17, Dim);
            Place(info.rectTransform, new Vector2(0, 1), Vector2.zero, new Vector2(1180, 50));
            var body = Node(windowBody, "List"); Stretch(body, 0, 60, 0, 0);
            var list = ScrollList(body);
            var owned = new List<MonsterInst>(gm.D.owned);
            if (owned.Count == 0) Txt(list, "빙의할 몬스터가 없습니다. 먼저 몬스터를 주문하거나 합성하세요.", 20, Dim).Also(t => LE(t, 40));
            owned.Sort((x, y) => y.S.Eco.CompareTo(x.S.Eco));
            foreach (var m in owned)
            {
                var s = m.S;
                var fs = Combat.Stats(m.g, s);
                var c = Card(list, 96, s.tint);
                var n = Txt(c.transform, $"<b>{m.Label}</b>  <size=14><color=#8a9a96>{s.gen}세대 · {MonsterDB.SizeLabel(m.g)}{(gm.held.Contains(m.uid) ? " · 수조 안" : "")}</color></size>", 21, Color.white);
                Place(n.rectTransform, new Vector2(0, 1), new Vector2(22, -10), new Vector2(900, 30));
                var moves = $"체력 {fs.maxHp:0} · {Combat.AtkName} {fs.atk:0} · {Combat.DefName} {fs.def:0} · 속도 {fs.speed:0.0}   " +
                            $"<color=#9fd6c8>기술: {fs.basic.name} / {fs.tail.name} / {fs.legs.name}{(fs.special != null ? " / " + fs.special.name : "")}{(fs.tongue != null ? " / " + fs.tongue.name : "")}</color>";
                var gt = Txt(c.transform, moves, 15, TextC); Place(gt.rectTransform, new Vector2(0, 0), new Vector2(22, 10), new Vector2(940, 46), new Vector2(0, 0));
                var b = Btn(c.transform, "빙의", () => { if (!gm.Possess(m, out var why)) Log($"<color=#ff9a66>{why}</color>"); }, true, 22);
                Place((RectTransform)b.transform, new Vector2(1, .5f), new Vector2(-20, 0), new Vector2(170, 60));
                b.GetComponent<Image>().color = new Color(.32f, .16f, .45f);
            }
        }

        // ── online ──
        Text onlineBtnText;
        int onlinePartner = -1;                 // slot whose shared monster I'm about to fuse with
        string onlineName, onlineRoom;

        InputField Field(Transform parent, string value, Action<string> changed, int limit)
        {
            var img = Img(parent, "Field", new Color(.02f, .03f, .035f, 1f)); Outline(img, Line);
            var f = img.gameObject.AddComponent<InputField>();
            var t = Txt(img.transform, "", 20, Color.white, TextAnchor.MiddleLeft); Stretch(t.rectTransform, 12, 2, 12, 2);
            t.supportRichText = false; t.raycastTarget = true;
            f.textComponent = t; f.characterLimit = limit; f.text = value;
            f.onValueChanged.AddListener(v => changed(v));
            return f;
        }

        void BuildOnline()
        {
            var net = NetClient.Ensure();
            onlineName ??= NetClient.PlayerName; onlineRoom ??= NetClient.LastRoom;
            if (!net.InRoom)
            {
                onlinePartner = -1;
                var info = Txt(windowBody, "최대 <b>3명</b>이 각자의 컴퓨터에서 같은 방 코드로 접속합니다.\n" +
                    "· 서로 공유한 몬스터끼리 <b>온라인 합성</b>을 하면 일정 확률로 <color=#ffd860>쌍두</color>나 <color=#ffd860>삼두</color> 몬스터가 태어납니다. 머리가 여러 개인 몬스터는 이 방법으로만 얻을 수 있습니다.\n" +
                    "· 방장이 보스를 고르면 모두가 공유한 몬스터로 함께 <b>협동 보스전</b>에 출격합니다.", 18, TextC);
                Place(info.rectTransform, new Vector2(0, 1), Vector2.zero, new Vector2(1180, 110));
                var l1 = Txt(windowBody, "내 이름", 18, Dim); Place(l1.rectTransform, new Vector2(0, 1), new Vector2(0, -136), new Vector2(200, 28));
                var nf = Field(windowBody, onlineName, v => onlineName = v, 20); Place(nf.GetComponent<RectTransform>(), new Vector2(0, 1), new Vector2(0, -166), new Vector2(380, 50));
                var l2 = Txt(windowBody, "방 코드 (친구와 같게)", 18, Dim); Place(l2.rectTransform, new Vector2(0, 1), new Vector2(400, -136), new Vector2(300, 28));
                var rf = Field(windowBody, onlineRoom, v => onlineRoom = v, 16); Place(rf.GetComponent<RectTransform>(), new Vector2(0, 1), new Vector2(400, -166), new Vector2(300, 50));
                bool busy = net.Status == NetClient.State.Connecting;
                var cb = Btn(windowBody, busy ? "접속 중…" : "접속", () =>
                {
                    var name = (onlineName ?? "").Trim(); var room = (onlineRoom ?? "").Trim();
                    if (name == "" || room == "") { Log("<color=#ff9a66>이름과 방 코드를 입력하세요.</color>"); return; }
                    net.Connect(room, name);
                }, !busy, 22);
                Place((RectTransform)cb.transform, new Vector2(0, 1), new Vector2(720, -166), new Vector2(200, 50));
                if (busy) { var x = Btn(windowBody, "취소", () => net.Disconnect(), true, 20); Place((RectTransform)x.transform, new Vector2(0, 1), new Vector2(936, -166), new Vector2(140, 50)); }
                var st = Txt(windowBody, net.StatusText, 18, net.Status == NetClient.State.Offline && net.StatusText != "오프라인" ? Warn : Accent);
                Place(st.rectTransform, new Vector2(0, 1), new Vector2(0, -236), new Vector2(1180, 60));
                return;
            }

            // ── in a room ──
            var head = Txt(windowBody, $"방 <b>「{net.Room}」</b>  ·  {net.Names.Count} / {NetClient.MaxPlayers}명  ·  나: <color=#7fd8ff>{net.NameOf(net.MySlot)}</color>" +
                                       (net.IsHost ? "  <color=#ffd860>(방장)</color>" : ""), 20, TextC);
            Place(head.rectTransform, new Vector2(0, 1), Vector2.zero, new Vector2(900, 30));
            var leave = Btn(windowBody, "나가기", () => { net.Disconnect(); onlinePartner = -1; }, true, 18);
            Place((RectTransform)leave.transform, new Vector2(1, 1), new Vector2(0, 0), new Vector2(150, 40), new Vector2(1, 1));

            // left: players and what they share
            var left = Node(windowBody, "Players"); Place(left, new Vector2(0, 1), new Vector2(0, -50), new Vector2(560, 400), new Vector2(0, 1));
            var lt = Txt(left, "참가자와 공유 몬스터", 19, Accent); Place(lt.rectTransform, new Vector2(0, 1), Vector2.zero, new Vector2(560, 28));
            var lb = Node(left, "List"); Stretch(lb, 0, 34, 0, 0);
            var plist = ScrollList(lb);
            var slots = new List<int>(net.Names.Keys); slots.Sort();
            foreach (var slot in slots)
            {
                net.Shared.TryGetValue(slot, out var sm);
                bool me = slot == net.MySlot;
                var c = Card(plist, 100, me ? Accent : new Color(.5f, .7f, 1f));
                var who = Txt(c.transform, $"<b>{net.NameOf(slot)}</b>{(me ? " (나)" : "")}{(slot == net.HostSlot ? "  <color=#ffd860>방장</color>" : "")}", 20, Color.white);
                Place(who.rectTransform, new Vector2(0, 1), new Vector2(20, -10), new Vector2(520, 28));
                var what = Txt(c.transform, sm != null ? $"{sm.label}  <size=14><color=#8a9a96>{sm.g.gen}세대 · {Genes(sm.g)}</color></size>" : "<color=#8a9a96>아직 공유한 몬스터 없음</color>", 16, TextC);
                Place(what.rectTransform, new Vector2(0, 0), new Vector2(20, 10), new Vector2(me || sm == null ? 520 : 360, 52), new Vector2(0, 0));
                if (!me && sm != null)
                {
                    int k = slot;
                    var fb = Btn(c.transform, onlinePartner == slot ? "선택됨" : "이 몬스터와\n합성", () => { onlinePartner = onlinePartner == k ? -1 : k; RefreshWindow(); }, true, 16);
                    Place((RectTransform)fb.transform, new Vector2(1, .5f), new Vector2(-14, 0), new Vector2(140, 64));
                    if (onlinePartner == slot) fb.GetComponent<Image>().color = new Color(.15f, .38f, .5f);
                }
            }
            if (!net.Names.ContainsKey(onlinePartner) || !net.Shared.ContainsKey(onlinePartner)) onlinePartner = -1;

            // right: share one of mine, or pick mine for the fusion
            var right = Node(windowBody, "Mine"); Place(right, new Vector2(1, 1), new Vector2(0, -50), new Vector2(600, 400), new Vector2(1, 1));
            SharedMonster partner = onlinePartner >= 0 ? net.Shared[onlinePartner] : null;
            var rt = Txt(right, partner != null ? $"합성할 내 몬스터 고르기 — 상대: <color=#7fd8ff>{partner.label}</color>" : "공유할 내 몬스터 (합성과 보스전에 쓰입니다)", 19, Accent);
            Place(rt.rectTransform, new Vector2(0, 1), Vector2.zero, new Vector2(600, 28));
            var rb = Node(right, "List"); Stretch(rb, 0, 34, 0, 0);
            var mlist = ScrollList(rb);
            if (partner != null)
            {
                var odds = Txt(mlist, $"내 몬스터는 합성에 쓰여 사라지고, 상대의 몬스터는 그대로 남습니다.  <color=#ffd860>쌍두 {MonsterDB.TwinHeadChance * 100:0}% · 삼두 {MonsterDB.TripleHeadChance * 100:0}%</color>", 15, Dim);
                LE(odds, 40);
            }
            var mine = gm.D.owned.FindAll(x => !gm.held.Contains(x.uid));
            mine.Sort((x, y) => y.S.Eco.CompareTo(x.S.Eco));
            if (mine.Count == 0) Txt(mlist, "몬스터가 없습니다.", 18, Dim).Also(t => LE(t, 34));
            foreach (var m in mine)
            {
                var c = Card(mlist, 80, m.S.tint);
                var n = Txt(c.transform, $"<b>{m.Label}</b>\n<size=14><color=#8a9a96>{m.S.gen}세대 · {MonsterDB.SizeLabel(m.g)}</color></size>", 18, Color.white);
                Place(n.rectTransform, new Vector2(0, .5f), new Vector2(20, 0), new Vector2(410, 64), new Vector2(0, .5f));
                Button b;
                if (partner != null)
                {
                    int fee = MonsterDB.FusionFee(MonsterDB.Child(m.g, partner.g, new bool[MonsterDB.GeneCount], 0));
                    var sm = partner; int ps = onlinePartner;
                    b = Btn(c.transform, $"합성  {fee}", () =>
                    {
                        var child = gm.FuseOnline(m, sm);
                        if (child == null) return;
                        net.Send(new NetMsg { t = "fusedWith", to = ps, label = sm.label });
                        onlinePartner = -1;
                        CloseWindow();
                    }, gm.CanFuseOnline(m, sm, out _), 18);
                }
                else
                {
                    bool sharing = net.MySharedUid == m.uid;
                    b = Btn(c.transform, sharing ? "공유 중" : "공유", () => { net.Share(sharing ? null : m); }, true, 18);
                    if (sharing) b.GetComponent<Image>().color = new Color(.15f, .38f, .5f);
                }
                Place((RectTransform)b.transform, new Vector2(1, .5f), new Vector2(-14, 0), new Vector2(140, 56));
            }

            // bottom: co-op boss battle
            var bottom = Node(windowBody, "Boss"); Place(bottom, new Vector2(0, 0), Vector2.zero, new Vector2(1180, 150), new Vector2(0, 0));
            var team = net.BattleSlots();
            var bt = Txt(bottom, $"협동 보스전  <size=15><color=#8a9a96>참가: {team.Count}명 (몬스터를 공유한 사람) · 지면 공유한 몬스터를 잃습니다</color></size>", 19, Accent);
            Place(bt.rectTransform, new Vector2(0, 1), Vector2.zero, new Vector2(1180, 28));
            if (!net.IsHost)
            {
                var wait = Txt(bottom, $"방장 <color=#7fd8ff>{net.NameOf(net.HostSlot)}</color>님이 보스를 고르면 공유한 몬스터로 자동 출격합니다." +
                                       (net.MyShared == null ? "  <color=#ff9a66>먼저 몬스터를 공유하세요!</color>" : ""), 18, TextC);
                Place(wait.rectTransform, new Vector2(0, 1), new Vector2(0, -44), new Vector2(1180, 60));
                return;
            }
            var all = new List<BossDef>(Combat.Bosses);
            if (gm.D.dlc) all.AddRange(Combat.DlcBosses);
            all = all.FindAll(gm.BossUnlocked);
            float w = Mathf.Min(290f, 1180f / Mathf.Max(1, all.Count));
            for (int i = 0; i < all.Count; i++)
            {
                var boss = all[i];
                var b = Btn(bottom, $"<b>{boss.name}</b>\n<size=14>협동전 시작</size>", () =>
                {
                    if (!net.HostBattle(boss, out var why)) Log($"<color=#ff9a66>{why}</color>");
                }, true, 17);
                Place((RectTransform)b.transform, new Vector2(0, 1), new Vector2(i * w, -40), new Vector2(w - 10, 70), new Vector2(0, 1));
                b.GetComponent<Image>().color = boss.dlc ? new Color(.1f, .3f, .45f) : new Color(.45f, .16f, .1f);
            }
        }

        // ── archive ──
        void BuildArchive()
        {
            int found = 0, avail = 0;
            foreach (var s in MonsterDB.All) { if (!s.Available) continue; avail++; if (gm.Discovered(s.id)) found++; }
            var info = Txt(windowBody, $"확보한 유전자 {found} / {avail}    ·    합성 {gm.D.fusions}회    ·    최고 {gm.D.bestGen}세대    ·    방출 {gm.D.released}마리", 18, Dim);
            Place(info.rectTransform, new Vector2(0, 1), Vector2.zero, new Vector2(1180, 30));
            var body = Node(windowBody, "List"); Stretch(body, 0, 40, 0, 0);
            var list = ScrollList(body);
            var help = Txt(list, $"<b>목표</b>  침략자 보스 4마리를 모두 쓰러뜨려 지구를 되찾으세요. " +
                                 "부위마다 물려주는 능력이 다르니 서로 다른 몬스터의 좋은 부위를 모아 합성을 거듭하세요. 세대가 오를수록 모든 능력이 강해집니다.", 17, TextC);
            LE(help, 58);
            foreach (var kind in (gm.D.dlc ? KindOrderDlc : KindOrder))
            {
                var head = Txt(list, KindName(kind), 20, Accent);
                LE(head, 32);
                foreach (var s in MonsterDB.OfKind(kind))
                {
                    if (!s.Available) continue;
                    bool known = gm.Discovered(s.id);
                    var c = Card(list, 74, known ? Line : new Color(.3f, .3f, .3f));
                    var n = Txt(c.transform, known ? $"<b>{s.name}</b>" : $"<b>???</b>  <size=14>지구 탈환율 {s.unlockEarth:0}%부터 포획 가능</size>", 20, known ? Color.white : Dim);
                    Place(n.rectTransform, new Vector2(0, 1), new Vector2(22, -8), new Vector2(700, 28));
                    var d = Txt(c.transform, known ? s.desc : "아직 확보하지 못한 유전자.", 15, known ? TextC : Dim);
                    Place(d.rectTransform, new Vector2(0, 1), new Vector2(22, -38), new Vector2(760, 30));
                    var r = Txt(c.transform, known ? Stats(s) + $"\n<color=#8a9a96>연구 지원금 +{s.income:0}/분</color>" : "", 15, TextC, TextAnchor.UpperRight);
                    Place(r.rectTransform, new Vector2(1, 1), new Vector2(-20, -10), new Vector2(340, 60), new Vector2(1, 1));
                }
            }
        }

        // ═════════════════ intro / ending ═════════════════
        GameObject Overlay(string title, string body, string button, Action onClose)
        {
            var o = Img(root, "Overlay", new Color(0, 0, 0, .9f)); Stretch(o.rectTransform);
            var t = Txt(o.transform, title, 54, Accent, TextAnchor.MiddleCenter); Place(t.rectTransform, new Vector2(.5f, .5f), new Vector2(0, 300), new Vector2(1400, 80));
            t.fontStyle = FontStyle.Bold;
            var b = Txt(o.transform, body, 24, TextC, TextAnchor.UpperCenter); Place(b.rectTransform, new Vector2(.5f, .5f), new Vector2(0, 220), new Vector2(1200, 420), new Vector2(.5f, 1));
            b.lineSpacing = 1.25f;
            var btn = Btn(o.transform, button, () => { Destroy(o.gameObject); overlay = null; gm.UIBlocking = window.activeSelf; if (!window.activeSelf) ThirdPersonCamera.LockCursor(true); onClose?.Invoke(); }, true, 26);
            Place((RectTransform)btn.transform, new Vector2(.5f, .5f), new Vector2(0, -300), new Vector2(360, 72));
            overlay = o.gameObject;
            gm.UIBlocking = true;
            ThirdPersonCamera.LockCursor(false);
            return o.gameObject;
        }

        void ShowIntro()
        {
            Overlay("어느 날, 하늘이 찢어졌다",
                "정체불명의 괴물들이 지구에 내려왔다.\n도시는 하룻밤 사이에 폐허가 되었고, 어떤 무기도 그들을 막지 못했다.\n\n" +
                "당신은 지하 유전공학 연구소의 마지막 연구원.\n코인으로 야생 몬스터를 주문하고, 두 몬스터의 유전자를 합쳐 더 강한 몬스터를 만들어라.\n" +
                "그리고 출격 게이트에서 몬스터를 내보내 — <b>직접 조종해</b> 침략자들과 싸워라.\n\n" +
                "<b>그들의 괴물은, 우리만의 괴물로 무찌른다.</b>",
                "연구 시작", () => { gm.D.introSeen = true; gm.Save(); });
        }

        void ShowEnding()
        {
            if (overlay) Destroy(overlay);
            Overlay("지구를 되찾았다",
                "침략자 여왕이 폐허 위에 쓰러졌다.\n남은 괴물들은 하늘의 틈으로 달아났고, 잿빛 구름 사이로 오랜만에 햇빛이 쏟아졌다.\n\n" +
                $"지구 탈환율 100%\n플레이 시간 {Mathf.FloorToInt(gm.D.playTime / 60)}분 · 합성 {gm.D.fusions}회 · 최고 {gm.D.bestGen}세대 · 전투 승리 {gm.D.wins}회\n\n" +
                "당신이 만든 괴물들이, 인류의 마지막 방패가 되었다.",
                "계속 연구하기", null);
        }
    }

    static class UIExt
    {
        public static T Also<T>(this T t, Action<T> a) { a(t); return t; }
    }
}
