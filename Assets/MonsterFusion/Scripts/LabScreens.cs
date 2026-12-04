using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterFusion
{
    /// <summary>Live world-space displays on the lab's screen meshes (console, order wall, terminals).</summary>
    public class LabScreens : MonoBehaviour
    {
        public enum Kind { OrderWall, OrderTerminal, Diagnostics, Sequence, FusionStatus, TankA, TankB, Archive, Gate }

        [System.Serializable]
        public class Entry
        {
            public Renderer screen; public Kind kind;
            public Vector3 center, normal, up; public Vector2 size;   // measured in the editor (meshes aren't readable at runtime)
        }

        /// <summary>Editor-time: measure a screen quad's centre, facing and size.</summary>
        public static void Measure(Entry e)
        {
            var mesh = e.screen.GetComponent<MeshFilter>().sharedMesh;
            var b = e.screen.bounds;
            Vector3 n = e.screen.transform.TransformDirection(mesh.normals.Length > 0 ? mesh.normals[0] : Vector3.forward).normalized;
            Vector3 up = Vector3.ProjectOnPlane(Vector3.up, n).normalized;
            if (up.sqrMagnitude < .01f) up = Vector3.forward;
            Vector3 right = Vector3.Cross(up, n);
            float minU = float.MaxValue, maxU = float.MinValue, minR = float.MaxValue, maxR = float.MinValue;
            foreach (var v in mesh.vertices)
            {
                var wv = e.screen.transform.TransformPoint(v);
                float u = Vector3.Dot(wv, up), r = Vector3.Dot(wv, right);
                minU = Mathf.Min(minU, u); maxU = Mathf.Max(maxU, u); minR = Mathf.Min(minR, r); maxR = Mathf.Max(maxR, r);
            }
            e.center = b.center; e.normal = n; e.up = up; e.size = new Vector2(maxR - minR, maxU - minU);
        }
        public List<Entry> screens = new List<Entry>();

        class Live { public Kind kind; public Text title, body; public RectTransform bars; public Image[] bar; public Image fill; }
        readonly List<Live> live = new List<Live>();
        Font font;
        FusionMachine fusion;
        float tick;

        static readonly Color Ink = new Color(.55f, 1f, .9f);
        static readonly Color InkDim = new Color(.35f, .7f, .65f);

        void Start()
        {
            font = Resources.Load<Font>("NotoSansKR");
            fusion = FindAnyObjectByType<FusionMachine>();
            foreach (var e in screens) if (e.screen) live.Add(Make(e));
        }

        Live Make(Entry e)
        {
            Vector3 n = e.normal, up = e.up; float w = e.size.x, h = e.size.y;
            var b = new Bounds(e.center, Vector3.zero);

            var go = new GameObject("Display_" + e.kind, typeof(Canvas));
            go.transform.SetParent(transform, false);
            go.transform.position = b.center + n * .004f;
            go.transform.rotation = Quaternion.LookRotation(-n, up);
            var c = go.GetComponent<Canvas>(); c.renderMode = RenderMode.WorldSpace;
            const float ppm = 600f; // pixels per metre
            var rt = (RectTransform)go.transform; rt.sizeDelta = new Vector2(w * ppm, h * ppm); rt.localScale = Vector3.one / ppm;

            var l = new Live { kind = e.kind };
            float fs = Mathf.Clamp(h * ppm / 9f, 16, 60);
            l.title = Text(go.transform, fs * 1.15f, TextAnchor.UpperLeft, new Vector2(.05f, .78f), new Vector2(.95f, .96f));
            l.title.fontStyle = FontStyle.Bold;
            l.body = Text(go.transform, fs * .8f, TextAnchor.UpperLeft, new Vector2(.05f, .06f), new Vector2(.95f, .78f));
            if (e.kind == Kind.Sequence || e.kind == Kind.Diagnostics)
            {
                var bars = new GameObject("Bars", typeof(RectTransform)).GetComponent<RectTransform>();
                bars.SetParent(go.transform, false); bars.anchorMin = new Vector2(.05f, .08f); bars.anchorMax = new Vector2(.95f, e.kind == Kind.Sequence ? .7f : .38f);
                bars.offsetMin = bars.offsetMax = Vector2.zero;
                int n2 = e.kind == Kind.Sequence ? 48 : 24;
                l.bar = new Image[n2];
                for (int i = 0; i < n2; i++)
                {
                    var im = new GameObject("b", typeof(Image)).GetComponent<Image>(); im.transform.SetParent(bars, false);
                    var r = im.rectTransform; r.anchorMin = new Vector2(i / (float)n2, 0); r.anchorMax = new Vector2((i + .7f) / n2, .5f);
                    r.offsetMin = r.offsetMax = Vector2.zero; im.color = i % 4 == 0 ? new Color(1f, .6f, .3f, .9f) : new Color(Ink.r, Ink.g, Ink.b, .85f);
                    l.bar[i] = im;
                }
                l.bars = bars;
            }
            if (e.kind == Kind.FusionStatus || e.kind == Kind.Gate)
            {
                var bg = new GameObject("Bar", typeof(Image)).GetComponent<Image>(); bg.transform.SetParent(go.transform, false);
                bg.color = new Color(.1f, .2f, .2f, .9f); var br = bg.rectTransform; br.anchorMin = new Vector2(.05f, .1f); br.anchorMax = new Vector2(.95f, .22f); br.offsetMin = br.offsetMax = Vector2.zero;
                l.fill = new GameObject("Fill", typeof(Image)).GetComponent<Image>(); l.fill.transform.SetParent(bg.transform, false);
                var fr = l.fill.rectTransform; fr.anchorMin = Vector2.zero; fr.anchorMax = new Vector2(0, 1); fr.offsetMin = fr.offsetMax = Vector2.zero;
                l.fill.color = Ink;
            }
            return l;
        }

        Text Text(Transform parent, float size, TextAnchor a, Vector2 min, Vector2 max)
        {
            var t = new GameObject("T", typeof(Text)).GetComponent<Text>(); t.transform.SetParent(parent, false);
            t.font = font; t.fontSize = Mathf.RoundToInt(size); t.color = Ink; t.alignment = a; t.supportRichText = true;
            t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Truncate;
            var r = t.rectTransform; r.anchorMin = min; r.anchorMax = max; r.offsetMin = r.offsetMax = Vector2.zero;
            return t;
        }

        void Update()
        {
            var gm = GameManager.I; if (gm == null) return;
            float t = Time.time;
            // bars animate every frame; text refreshes 4×/s
            foreach (var l in live)
            {
                if (l.bar != null)
                {
                    bool active = fusion && fusion.Busy;
                    for (int i = 0; i < l.bar.Length; i++)
                    {
                        float v = l.kind == Kind.Sequence
                            ? .25f + .7f * Mathf.Abs(Mathf.Sin(i * .55f + t * (active ? 6f : 1.2f)) * Mathf.PerlinNoise(i * .3f, t * (active ? 2f : .4f)))
                            : .2f + .6f * Mathf.PerlinNoise(i * .7f, t * .8f);
                        var r = l.bar[i].rectTransform; r.anchorMax = new Vector2(r.anchorMax.x, v);
                    }
                }
                if (l.fill)
                {
                    float f = l.kind == Kind.Gate ? gm.D.earth / 100f : (fusion ? fusion.Progress : 0);
                    var fr = l.fill.rectTransform; fr.anchorMax = new Vector2(Mathf.Clamp01(f), 1);
                    if (l.kind == Kind.Gate) l.fill.color = Color.Lerp(new Color(1f, .35f, .2f), new Color(.4f, 1f, .6f), f);
                }
            }
            tick -= Time.deltaTime; if (tick > 0) return; tick = .25f;

            foreach (var l in live)
            {
                var sb = new StringBuilder();
                switch (l.kind)
                {
                    case Kind.OrderWall:
                        l.title.text = "바이오 공급망  ·  BIO-SUPPLY NETWORK";
                        sb.AppendLine($"야생 표본          <color=#ffd27a>{MonsterDB.WildPrice} 코인</color>");
                        sb.AppendLine($"특급 야생 표본     <color=#ffd27a>{MonsterDB.PremiumPrice} 코인</color>");
                        sb.AppendLine();
                        if (gm.deliveries.Count == 0) sb.Append("<color=#7fbfb4>배송 대기열 비어 있음</color>");
                        foreach (var d in gm.deliveries) sb.AppendLine($"▶ {d.Label} 배송 중 — {Mathf.CeilToInt(d.eta)}초");
                        break;
                    case Kind.OrderTerminal:
                        l.title.text = "주문 단말기";
                        sb.Append($"연구 자금 <b>{gm.Coins:N0}</b> 코인\n거주구 {gm.Occupancy}/{GameManager.Capacity}\n\n<color=#7fbfb4>[E] 접속</color>");
                        break;
                    case Kind.Diagnostics:
                        l.title.text = "시스템 진단";
                        sb.Append($"탱크 압력  {101.3f + Mathf.Sin(Time.time * .7f) * .4f:0.0} kPa\n배양액 온도  {36.4f + Mathf.PerlinNoise(Time.time * .2f, 1) * .6f:0.0} ℃\n전력  {(fusion && fusion.Busy ? "<color=#ffb070>최대 출력</color>" : "정상")}");
                        break;
                    case Kind.Sequence:
                        l.title.text = fusion && fusion.Busy ? "유전자 서열 재조합" : "유전자 서열 모니터";
                        sb.Append(RandomDna(28));
                        break;
                    case Kind.FusionStatus:
                        l.title.text = "합성 상태";
                        sb.Append(fusion ? $"<b>{fusion.Status}</b>\n{(fusion.Busy ? Mathf.RoundToInt(fusion.Progress * 100) + "%" : "[E] 콘솔에서 합성 시작")}" : "-");
                        break;
                    case Kind.TankA:
                    case Kind.TankB:
                        var m = fusion ? (l.kind == Kind.TankA ? fusion.InA : fusion.InB) : null;
                        l.title.text = l.kind == Kind.TankA ? "탱크 A" : "탱크 B";
                        sb.Append(m != null ? $"<b>{m.S.name}</b>\n유전자 추출 중" : "<color=#7fbfb4>비어 있음</color>");
                        break;
                    case Kind.Archive:
                        int found = 0, avail = 0; foreach (var s in MonsterDB.All) if (s.Available) { avail++; if (gm.Discovered(s.id)) found++; }
                        l.title.text = "유전자 도감";
                        sb.Append($"확보한 유전자  <b>{found} / {avail}</b>\n최고 세대  {gm.D.bestGen}세대\n방출한 몬스터  {gm.D.released}\n\n<color=#7fbfb4>[E] 열람</color>");
                        break;
                    case Kind.Gate:
                        l.title.text = "출격 게이트";
                        sb.Append($"지구 탈환율  <b>{gm.D.earth:0}%</b>\n쓰러뜨린 침략자  {gm.D.bossesDown.Count} / {Combat.Bosses.Count}\n다음 표적  {(gm.NextBoss != null ? gm.NextBoss.name : "없음")}");
                        break;
                }
                l.body.text = sb.ToString();
            }
        }

        static string RandomDna(int n)
        {
            const string b = "ATGC";
            var sb = new StringBuilder();
            for (int i = 0; i < n; i++) sb.Append(b[Random.Range(0, 4)]);
            return "<color=#7fbfb4>" + sb + "</color>";
        }
    }
}
