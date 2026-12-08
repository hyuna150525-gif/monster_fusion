using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace MonsterFusion
{
    /// <summary>Battle UI: boss bar, monster bar, the four part-based moves with cooldowns, floating numbers, banners, result.</summary>
    public class BattleHUD : MonoBehaviour
    {
        static BattleHUD I;
        Font font;
        RectTransform root;
        Image bossFill, bossTrail;
        Text bossName, bossHpText, bannerTitle, bannerBody;
        CanvasGroup banner; float bannerT;

        /// <summary>One player's panel: name, HP bar, move boxes with cooldowns (two of these side by side in co-op).</summary>
        class PilotHud
        {
            public MonsterPilot p;
            public Image hpFill; public Text hpText, howText, hintText; public string howPc;
            public readonly List<(Ability a, Image cd, Text t)> slots = new List<(Ability, Image, Text)>();
            public readonly List<(RectTransform box, Outline ol, Image bg)> boxes = new List<(RectTransform, Outline, Image)>();
            public readonly List<(Text t, Ability a)> heads = new List<(Text, Ability)>();
        }
        readonly List<PilotHud> huds = new List<PilotHud>();
        bool mobShown;

        /// <summary>Highlights the move chosen with the mouse wheel (or d-pad).</summary>
        public static void Selected(MonsterPilot p, int i)
        {
            if (I == null) return;
            var h = I.huds.Find(x => x.p == p); if (h == null) return;
            for (int k = 0; k < h.boxes.Count; k++)
            {
                bool on = k == i;
                h.boxes[k].box.localScale = Vector3.one * (on ? 1.08f : 1f);
                h.boxes[k].ol.effectColor = on ? new Color(1f, .85f, .35f, 1f) : new Color(.3f, .8f, .7f, .5f);
                h.boxes[k].ol.effectDistance = on ? new Vector2(3, -3) : new Vector2(1, -1);
                h.boxes[k].bg.color = on ? new Color(.12f, .2f, .18f, .92f) : new Color(.05f, .09f, .1f, .85f);
            }
            bool mob = MobileControls.Active && p.Player == 0;
            for (int k = 0; k < h.heads.Count; k++)
            {
                var (t, a) = h.heads[k];
                if (a == null) continue;
                string key = mob ? "" : p.KeyOf(a);
                if (k == i && !mob && p.Player == 0 && key != "좌클릭") key += " · <color=#ffd860>좌클릭</color>";
                t.text = key.Length > 0 ? $"<b>{key}</b>  {a.source}" : a.source;
            }
        }
        readonly List<(Text t, Vector3 w, float age)> floats = new List<(Text, Vector3, float)>();
        GameObject result;

        void Awake()
        {
            I = this;
            font = Resources.Load<Font>("NotoSansKR");
            if (!font) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        void Start()
        {
            if (!FindAnyObjectByType<EventSystem>()) new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            var cgo = new GameObject("BattleCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = cgo.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 20;
            var sc = cgo.GetComponent<CanvasScaler>(); sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; sc.referenceResolution = new Vector2(1920, 1080); sc.matchWidthOrHeight = .5f;
            root = (RectTransform)cgo.transform;
            var bm = BattleManager.I;

            // boss bar (top)
            bossName = T(root, bm.Boss.def.name, 30, Color.white, TextAnchor.MiddleCenter); P(bossName.rectTransform, new Vector2(.5f, 1), new Vector2(0, -34), new Vector2(900, 40));
            bossName.fontStyle = FontStyle.Bold;
            var bb = I_(root, new Color(0, 0, 0, .65f)); P(bb.rectTransform, new Vector2(.5f, 1), new Vector2(0, -74), new Vector2(980, 22));
            bossTrail = I_(bb.transform, new Color(1f, .9f, .6f, .6f)); Fill(bossTrail);
            bossFill = I_(bb.transform, new Color(.85f, .16f, .1f)); Fill(bossFill);
            bossHpText = T(bb.transform, "", 15, Color.white, TextAnchor.MiddleCenter); Stretch(bossHpText.rectTransform);

            if (bm.Coop)
            {
                for (int i = 0; i < bm.Pilots.Count; i++) BuildPilot(bm.Pilots[i], i * 960f, 960f, true);
                var div = I_(root, new Color(0, 0, 0, .9f)); div.rectTransform.anchorMin = new Vector2(.5f, 0); div.rectTransform.anchorMax = new Vector2(.5f, 1);
                div.rectTransform.sizeDelta = new Vector2(6, 0); div.rectTransform.anchoredPosition = Vector2.zero;
            }
            else BuildPilot(bm.Pilot, 0, 1920f, false);
            if (bm.Online)
            {
                // teammates on other PCs: name, monster and health (top-left)
                int k = 0;
                foreach (var p in bm.Pilots)
                {
                    if (!p.Remote) continue;
                    var t = T(root, "", 19, Color.white); P(t.rectTransform, new Vector2(0, 1), new Vector2(30, -40 - k * 30), new Vector2(560, 28), new Vector2(0, 1));
                    t.gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, .85f);
                    team.Add((t, p)); k++;
                }
            }
            mobShown = !MobileControls.Active;        // forces the first Update to apply the current mode
            if (bm.Training)
            {
                var ex = I_(root, new Color(.12f, .32f, .3f, .95f)); P(ex.rectTransform, new Vector2(1, 1), new Vector2(-30, -30), new Vector2(300, 64), new Vector2(1, 1));
                ex.gameObject.AddComponent<Button>().onClick.AddListener(() => BattleManager.I.ReturnToLab());
                var et = T(ex.transform, "빙의 해제 (연구소로)", 24, Color.white, TextAnchor.MiddleCenter); Stretch(et.rectTransform); et.fontStyle = FontStyle.Bold;
                var eh = T(root, "Esc로 커서를 풀고 누르거나 Backspace", 14, new Color(.7f, .8f, .78f), TextAnchor.UpperRight);
                P(eh.rectTransform, new Vector2(1, 1), new Vector2(-30, -98), new Vector2(400, 22), new Vector2(1, 1));
            }

            // banner
            var bg = new GameObject("Banner", typeof(RectTransform), typeof(CanvasGroup)); bg.transform.SetParent(root, false);
            banner = bg.GetComponent<CanvasGroup>(); P((RectTransform)bg.transform, new Vector2(.5f, .5f), new Vector2(0, 200), new Vector2(1400, 160));
            bannerTitle = T(bg.transform, "", 64, new Color(1f, .55f, .35f), TextAnchor.MiddleCenter); P(bannerTitle.rectTransform, new Vector2(.5f, 1), new Vector2(0, -40), new Vector2(1400, 80));
            bannerTitle.fontStyle = FontStyle.Bold; bannerTitle.gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, .8f);
            bannerBody = T(bg.transform, "", 24, Color.white, TextAnchor.MiddleCenter); P(bannerBody.rectTransform, new Vector2(.5f, 1), new Vector2(0, -112), new Vector2(1400, 40));
            bannerBody.gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, .8f);
            banner.alpha = 0;
            if (pendingBanner != null) { Banner(pendingBanner.Value.a, pendingBanner.Value.b, pendingBanner.Value.t); pendingBanner = null; }
        }

        void BuildPilot(MonsterPilot p, float x0, float w, bool coop)
        {
            var h = new PilotHud { p = p }; huds.Add(h);
            string tag = coop ? (p.Player == 0 ? "<color=#7fd0ff>1P</color>  " : "<color=#ffb070>2P</color>  ") : "";
            float lx = coop ? 30 : 40;
            var la = new Vector2(coop ? p.Player * .5f : 0, 0);           // left edge of this player's half
            var ca = new Vector2(coop ? .25f + p.Player * .5f : .5f, 0);  // centre of this player's half
            var name = T(root, tag + p.Label, 24, Color.white); P(name.rectTransform, la, new Vector2(lx, coop ? 196 : 150), new Vector2(600, 34), Vector2.zero);
            name.fontStyle = FontStyle.Bold;
            var hb = I_(root, new Color(0, 0, 0, .65f)); P(hb.rectTransform, la, new Vector2(lx, coop ? 168 : 120), new Vector2(coop ? 420 : 520, 24), Vector2.zero);
            h.hpFill = I_(hb.transform, new Color(.3f, .9f, .55f)); Fill(h.hpFill);
            h.hpText = T(hb.transform, "", 15, Color.white, TextAnchor.MiddleCenter); Stretch(h.hpText.rectTransform);
            var stats = T(root, $"{Combat.AtkName} {p.S.atk:0}   {Combat.DefName} {p.S.def:0}   속도 {p.S.speed:0.0}", 16, new Color(.75f, .85f, .82f));
            P(stats.rectTransform, la, coop ? new Vector2(lx + 440, 168) : new Vector2(40, 88), new Vector2(coop ? 460 : 600, 26), Vector2.zero);

            // moves (bottom-centre of the player's half)
            var abil = p.Slots;
            int count = abil.Count;
            float bw = coop ? 172 : 205, step = coop ? 180 : 220, bh = coop ? 90 : 96;
            for (int i = 0; i < count; i++)
            {
                var a = abil[i];
                var box = I_(root, new Color(.05f, .09f, .1f, .85f));
                P(box.rectTransform, ca, new Vector2((i - (count - 1) * .5f) * step, coop ? 30 : 40), new Vector2(bw, bh), new Vector2(.5f, 0));
                var ol = box.gameObject.AddComponent<Outline>(); ol.effectColor = new Color(.3f, .8f, .7f, .5f);
                h.boxes.Add((box.rectTransform, ol, box));
                var k = T(box.transform, "", coop ? 14 : 15, new Color(.5f, .95f, .85f)); h.heads.Add((k, a)); P(k.rectTransform, new Vector2(0, 1), new Vector2(10, -6), new Vector2(bw - 15, 22), new Vector2(0, 1));
                var n = T(box.transform, a != null ? $"<b>{a.name}</b>\n<size={(coop ? 12 : 13)}><color=#9fb5b0>{a.source} · {a.desc}</color></size>" : "<color=#555>장식 부위 없음</color>", coop ? 16 : 18, Color.white);
                P(n.rectTransform, new Vector2(0, 1), new Vector2(10, -28), new Vector2(bw - 15, 66), new Vector2(0, 1));
                var cd = I_(box.transform, new Color(0, 0, 0, .6f)); Fill(cd); cd.type = Image.Type.Filled; cd.fillMethod = Image.FillMethod.Vertical; cd.fillOrigin = 0; cd.fillAmount = 0;
                var ct = T(box.transform, "", 30, Color.white, TextAnchor.MiddleCenter); Stretch(ct.rectTransform); ct.fontStyle = FontStyle.Bold;
                h.slots.Add((a, cd, ct));
            }
            Selected(p, p.Sel);
            string extra = (p.S.fly ? " · 공중에서 Space 날갯짓 (누르고 있으면 활공)" : "") + (p.S.swim ? " · 물속에서 빨라짐" : "");
            if (p.Player == 1)
            {
                h.howPc = "방향키 이동 · 오른쪽 Shift 달리기 · 오른쪽 Ctrl/Enter 점프 · Num7/9 시점\nNum1 머리 · Num2 꼬리 · Num3 다리 · Num4 특수" + (p.S.tongue != null ? " · Num5 혀" : "") + "   (게임패드도 가능)";
                h.howText = T(root, h.howPc, 15, new Color(1f, .88f, .55f), TextAnchor.LowerCenter);
                P(h.howText.rectTransform, ca, new Vector2(0, 232), new Vector2(w - 40, 46), new Vector2(.5f, 0));
                return;
            }
            h.howPc = "좌클릭: 선택한 공격 (마우스 휠로 바꾸기)   ·   우클릭: 꼬리   ·   Q: 다리   ·   E: 특수" + (p.S.tongue != null ? "   ·   R: 혀" : "");
            if (coop) h.howPc = "WASD 이동 · Shift 달리기 · Space 점프 · 마우스 시점\n좌클릭 선택 공격(휠) · 우클릭 꼬리 · Q 다리 · E 특수" + (p.S.tongue != null ? " · R 혀" : "");
            h.howText = T(root, MobileControls.Active ? "오른쪽 버튼을 눌러 공격" : h.howPc, coop ? 15 : 17, new Color(1f, .88f, .55f), coop ? TextAnchor.LowerCenter : TextAnchor.MiddleCenter);
            P(h.howText.rectTransform, ca, coop ? new Vector2(0, 232) : new Vector2(0, 148), new Vector2(coop ? w - 40 : 900, coop ? 46 : 26), new Vector2(.5f, 0));
            if (coop) return;
            var hint = T(root, "WASD 이동 · Shift 달리기 · Space 점프 · 마우스 시점" + extra, 15, new Color(.6f, .7f, .68f), TextAnchor.LowerRight);
            P(hint.rectTransform, new Vector2(1, 0), new Vector2(-30, 16), new Vector2(1100, 24), new Vector2(1, 0));
            h.hintText = hint;
        }

        static (string a, string b, float t)? pendingBanner;
        public static void Banner(string title, string body, float t)
        {
            if (I == null || I.banner == null) { pendingBanner = (title, body, t); return; }
            I.bannerTitle.text = title; I.bannerBody.text = body; I.bannerT = t;
        }

        public static void Float(Vector3 world, string s, Color c)
        {
            if (I == null || I.root == null) return;
            var t = I.T(I.root, s, 30, c, TextAnchor.MiddleCenter); t.fontStyle = FontStyle.Bold;
            t.gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, .85f);
            t.rectTransform.sizeDelta = new Vector2(300, 50);
            I.floats.Add((t, world, 0));
        }

        public static void Result(bool won, BossDef boss)
        {
            if (I == null) return;
            I.Invoke(won ? nameof(ShowWin) : nameof(ShowLose), won ? 3f : 2f);
        }

        void ShowWin() => Panel("승리", $"<b>{BattleManager.I.Boss.def.name}</b>을(를) 쓰러뜨렸다!\n연구소로 돌아가 보상을 받으세요.", new Color(.5f, 1f, .7f));
        void ShowLose() => Panel("패배", (BattleManager.I.Coop ? "두 몬스터가 모두 쓰러져 소멸했다…" : "몬스터가 쓰러져 소멸했다…") + "\n더 강한 부위를 모아 합성한 뒤 다시 도전하세요.", new Color(1f, .45f, .35f));

        void Panel(string title, string body, Color c)
        {
            ThirdPersonCamera.LockCursor(false);
            result = I_(root, new Color(0, 0, 0, .75f)).gameObject; Stretch((RectTransform)result.transform);
            var t = T(result.transform, title, 90, c, TextAnchor.MiddleCenter); P(t.rectTransform, new Vector2(.5f, .5f), new Vector2(0, 140), new Vector2(1200, 120)); t.fontStyle = FontStyle.Bold;
            var b = T(result.transform, body, 28, Color.white, TextAnchor.MiddleCenter); P(b.rectTransform, new Vector2(.5f, .5f), new Vector2(0, 10), new Vector2(1200, 120));
            var btn = I_(result.transform, new Color(.12f, .32f, .3f)); P(btn.rectTransform, new Vector2(.5f, .5f), new Vector2(0, -130), new Vector2(380, 76));
            btn.gameObject.AddComponent<Button>().onClick.AddListener(() => BattleManager.I.ReturnToLab());
            var bt = T(btn.transform, "연구소로 귀환", 28, Color.white, TextAnchor.MiddleCenter); Stretch(bt.rectTransform); bt.fontStyle = FontStyle.Bold;
        }

        readonly List<(Text t, MonsterPilot p)> team = new List<(Text, MonsterPilot)>();

        void Update()
        {
            var bm = BattleManager.I;
            if (!bm || bm.Pilot == null || !bm.Boss) return;
            foreach (var (t, p) in team)
            {
                if (!p || !p.gameObject.activeSelf) { t.text = "<color=#8a9a96>(연결 끊김)</color>"; continue; }
                string hp = p.Dead ? "<color=#ff7060>쓰러짐</color>" : $"<color=#7fe0a0>{Mathf.CeilToInt(p.Hp)}</color> / {Mathf.CeilToInt(p.S.maxHp)}";
                t.text = $"<color=#7fd8ff>{p.Owner}</color>  {p.Label}  {hp}";
            }
            float bk = bm.Boss.Hp / bm.Boss.def.hp;
            bossFill.rectTransform.anchorMax = new Vector2(bk, 1);
            bossTrail.rectTransform.anchorMax = new Vector2(Mathf.Lerp(bossTrail.rectTransform.anchorMax.x, bk, Time.deltaTime * 2f), 1);
            bossHpText.text = $"{Mathf.CeilToInt(bm.Boss.Hp)} / {bm.Boss.def.hp:0}";
            bool mob = MobileControls.Active;
            bool mobChanged = mob != mobShown; mobShown = mob;
            foreach (var h in huds)
            {
                var p = h.p; if (!p) continue;
                float hk = p.Hp / p.S.maxHp;
                h.hpFill.rectTransform.anchorMax = new Vector2(hk, 1);
                h.hpFill.color = hk < .3f ? new Color(.95f, .3f, .2f) : new Color(.3f, .9f, .55f);
                h.hpText.text = p.Dead ? "쓰러짐" : $"{Mathf.CeilToInt(p.Hp)} / {Mathf.CeilToInt(p.S.maxHp)}";
                // mobile mode (can be switched on mid-fight): the touch buttons carry player 1's moves and cooldowns
                if (mobChanged && p.Player == 0 && !bm.Coop)
                {
                    foreach (var b in h.boxes) b.box.gameObject.SetActive(!mob);
                    if (h.howText) h.howText.text = mob ? "왼쪽 조이스틱 이동 · 화면 드래그 시점 · 오른쪽 버튼 공격" : h.howPc;
                    if (h.hintText) h.hintText.gameObject.SetActive(!mob);
                }
                foreach (var (a, cd, t) in h.slots)
                {
                    if (a == null) continue;
                    float c = p.cool.TryGetValue(a, out var v) ? v : 0;
                    cd.fillAmount = a.cooldown > 0 ? c / a.cooldown : 0;
                    t.text = c > .05f ? c.ToString(c < 1 ? "0.0" : "0") : "";
                }
            }
            if (bm.Training && UnityEngine.InputSystem.Keyboard.current != null && UnityEngine.InputSystem.Keyboard.current.backspaceKey.wasPressedThisFrame) { bm.ReturnToLab(); return; }
            if (bannerT > 0) { bannerT -= Time.deltaTime; banner.alpha = Mathf.Clamp01(bannerT); }
            for (int i = floats.Count - 1; i >= 0; i--)
            {
                var (t, w, age) = floats[i];
                age += Time.deltaTime;
                var cam = NearestCam(bm, w);
                if (age > 1.1f || !cam) { Destroy(t.gameObject); floats.RemoveAt(i); continue; }
                var sp = cam.WorldToScreenPoint(w + Vector3.up * age * 1.5f);
                t.enabled = sp.z > 0;
                RectTransformUtility.ScreenPointToLocalPointInRectangle(root, sp, null, out var lp);
                t.rectTransform.anchorMin = t.rectTransform.anchorMax = new Vector2(.5f, .5f);
                t.rectTransform.anchoredPosition = lp;
                var col = t.color; col.a = Mathf.Clamp01((1.1f - age) * 3); t.color = col;
                floats[i] = (t, w, age);
            }
        }

        /// <summary>Split screen: a floating number is drawn in the view of the player nearest to it.</summary>
        static Camera NearestCam(BattleManager bm, Vector3 w)
        {
            if (bm.Cameras.Count < 2) return Camera.main;
            Camera best = null; float bd = float.MaxValue;
            for (int i = 0; i < bm.Cameras.Count && i < bm.Pilots.Count; i++)
            {
                if (!bm.Cameras[i]) continue;
                float d = (bm.Pilots[i].transform.position - w).sqrMagnitude;
                if (d < bd) { bd = d; best = bm.Cameras[i]; }
            }
            return best ? best : Camera.main;
        }

        // ── ui helpers ──
        Text T(Transform p, string s, int size, Color c, TextAnchor a = TextAnchor.UpperLeft)
        {
            var go = new GameObject("T", typeof(RectTransform)); go.transform.SetParent(p, false);
            var t = go.AddComponent<Text>(); t.font = font; t.text = s; t.fontSize = size; t.color = c; t.alignment = a; t.supportRichText = true;
            t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Overflow; t.raycastTarget = false;
            return t;
        }
        static Image I_(Transform p, Color c) { var go = new GameObject("I", typeof(RectTransform)); go.transform.SetParent(p, false); var i = go.AddComponent<Image>(); i.color = c; return i; }
        static void P(RectTransform r, Vector2 anchor, Vector2 pos, Vector2 size, Vector2? pivot = null) { r.anchorMin = r.anchorMax = anchor; r.pivot = pivot ?? anchor; r.anchoredPosition = pos; r.sizeDelta = size; }
        static void Stretch(RectTransform r) { r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero; }
        static void Fill(Image i) { var r = i.rectTransform; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero; r.pivot = new Vector2(0, .5f); }
    }
}
