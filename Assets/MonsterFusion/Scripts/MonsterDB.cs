using System;
using System.Collections.Generic;
using UnityEngine;

namespace MonsterFusion
{
    /// <summary>Body plan — drives the procedural locomotion style.</summary>
    public enum Body { Quadruped, Hexapod, Amphibian, Serpent, Titan }

    /// <summary>Gene slots. Body genes are welded parts; ornament genes are mounted on sockets (empty = none);
    /// the skin gene is a detail texture applied by the shader.</summary>
    public enum Gene { Torso, Head, Front, Hind, Tail, Horn, Tusk, Frill, Back, Fin, Skin, Wing, Gill, XHead, XTail }

    /// <summary>One part gene from the part library (Resources/Parts/{id}.fbx + .json; skins are textures).</summary>
    public class PartDef
    {
        public string id, kind, name, adj, desc;
        public float purify, cool, restore, income, speed = 1f;
        public float unlockEarth;
        public Body body = Body.Quadruped;
        public bool dlc;                                  // part of the "육지의 한계를 넘어서" expansion
        public float Eco => purify + cool + restore;
        public bool Owned => !dlc || (GameManager.I != null && GameManager.I.D.dlc) || GameManager.DlcCached;
        public bool Available => Owned && (kind == "skin" || kind == "xhead" || kind == "xtail" || PartsLibrary.Has(id));
    }

    /// <summary>Every gene of one monster.</summary>
    [Serializable]
    public class Genome
    {
        public string torso, head, front, hind, tail, horn, tusk, frill, back, fin, skin, wing, gill, xhead, xtail;
        public float[] dorsal = new float[3], ventral = new float[3], accent = new float[3];
        public int gen;                         // number of fusions in its lineage
        public float boost = 1f;                // stat multiplier from mutations
        public float glow;                      // 0..1 bioluminescence (mutation)
        public float[] glowColor = new float[3];
        public float size;                      // body-size gene (×), inherited; 0 in old saves = 1
        public float Scale => size > .01f ? size : 1f;

        public string this[Gene s]
        {
            get => s switch
            {
                Gene.Torso => torso, Gene.Head => head, Gene.Front => front, Gene.Hind => hind, Gene.Tail => tail,
                Gene.Horn => horn, Gene.Tusk => tusk, Gene.Frill => frill, Gene.Back => back, Gene.Fin => fin, Gene.Skin => skin,
                Gene.Wing => wing, Gene.Gill => gill, Gene.XHead => xhead, _ => xtail
            };
            set
            {
                switch (s)
                {
                    case Gene.Torso: torso = value; break; case Gene.Head: head = value; break; case Gene.Front: front = value; break;
                    case Gene.Hind: hind = value; break; case Gene.Tail: tail = value; break; case Gene.Horn: horn = value; break;
                    case Gene.Tusk: tusk = value; break; case Gene.Frill: frill = value; break; case Gene.Back: back = value; break;
                    case Gene.Fin: fin = value; break; case Gene.Skin: skin = value; break; case Gene.Wing: wing = value; break;
                    case Gene.Gill: gill = value; break; case Gene.XHead: xhead = value; break; default: xtail = value; break;
                }
            }
        }

        public Genome Clone()
        {
            var g = (Genome)MemberwiseClone();
            g.dorsal = (float[])dorsal.Clone(); g.ventral = (float[])ventral.Clone(); g.accent = (float[])accent.Clone();
            g.glowColor = (float[])glowColor.Clone();
            return g;
        }
    }

    /// <summary>What a genome adds up to — everything the rest of the game reads about a monster.</summary>
    public class Traits
    {
        public string name, eng;
        public float purify, cool, restore, income, size, speed;
        public int gen;
        public Body body;
        public Color tint;
        public bool IsGaia;
        public float Eco => purify + cool + restore;
        public bool IsFinal => IsGaia;
        public int tier => gen;
    }

    public static class MonsterDB
    {
        public const int GeneCount = 15;
        public static readonly string[] GeneName = { "몸통", "머리", "앞다리", "뒷다리", "꼬리", "뿔", "엄니", "목 장식", "등", "지느러미", "피부",
                                                     "날개", "아가미", "추가 머리", "추가 꼬리" };
        public static readonly string[] Kind = { "torso", "head", "leg", "leg", "tail", "horn", "tusk", "frill", "back", "fin", "skin",
                                                 "wing", "gill", "xhead", "xtail" };
        public static bool Optional(Gene g) => (g >= Gene.Horn && g <= Gene.Fin) || g >= Gene.Wing;
        public static string KindName(string kind) => GeneName[Array.IndexOf(Kind, kind)];
        public const int DlcPrice = 500;
        public const string DlcName = "육지의 한계를 넘어서";
        public static readonly float[] Tiers = { 0, 20, 35, 50 };
        public const float GenGrowth = 1.22f;     // stat multiplier per generation
        public const float GaiaThreshold = 25f;   // purify, cool and restore must all reach this

        static PartDef P(string id, string kind, string name, string adj, float pu, float co, float re, float inc, float unlock, string desc,
                         float speed = 1f, Body body = Body.Quadruped)
            => new PartDef { id = id, kind = kind, name = name, adj = adj, purify = pu, cool = co, restore = re, income = inc,
                             unlockEarth = unlock, desc = desc, speed = speed, body = body };

        public static readonly List<PartDef> All = new List<PartDef>
        {
            // ── 몸통 ──
            P("torso_lean", "torso", "날렵한 몸통", "날렵한", 1, 4, 1, 6, 0, "가늘고 긴 몸. 열을 빨리 내보내 폭염 속에서도 지치지 않는다."),
            P("torso_mid", "torso", "균형 잡힌 몸통", "", 2, 2, 2, 7, 0, "무난한 체격. 어떤 부위와도 잘 어울린다."),
            P("torso_hexa", "torso", "갑충 몸통", "여섯다리", 4, 1, 2, 8, 0, "단단한 겉껍질과 여섯 다리. 장 속 미생물이 플라스틱을 분해한다.", 1f, Body.Hexapod),
            P("torso_heavy", "torso", "거대한 몸통", "거대한", 1, 1, 5, 9, 20, "산처럼 큰 몸. 걸음마다 굳은 땅을 갈아엎어 흙을 되살린다.", 1f, Body.Titan),
            // ── 머리 ──
            P("head_predator", "head", "악어 머리", "", 1, 2, 3, 6, 0, "길고 이빨이 촘촘한 턱. 썩은 늪의 생태계를 정리한다."),
            P("head_beast", "head", "사냥수 머리", "", 0, 3, 3, 6, 0, "예민한 귀와 송곳니. 무리를 이끌며 초원을 순찰한다."),
            P("head_amphibian", "head", "두꺼비 머리", "", 5, 1, 1, 5, 0, "넓은 입과 독샘. 피부로 오염된 물을 걸러 마신다."),
            P("head_insect", "head", "갑충 머리", "", 4, 0, 2, 6, 0, "큰 턱과 더듬이. 무엇이든 씹어 분해한다."),
            P("head_heavy", "head", "육중한 머리", "", 1, 1, 5, 7, 20, "두꺼운 두개골. 뿔과 엄니를 받치기 좋다."),
            // ── 다리 ──
            P("leg_clawed", "leg", "갈퀴 다리", "갈퀴발", 1, 2, 1, 2, 0, "다섯 발가락의 갈고리 발톱. 어디든 기어오른다.", 1.1f),
            P("leg_insect", "leg", "마디 다리", "마디다리", 3, 0, 1, 2, 0, "가늘고 단단한 마디. 오염된 모래 위를 가볍게 걷는다.", 1.0f),
            P("leg_talon", "leg", "칼발톱 다리", "칼발톱", 0, 2, 2, 3, 20, "날카로운 세 발가락과 낫 모양 발톱. 가장 빠른 다리.", 1.8f),
            P("leg_pillar", "leg", "기둥 다리", "기둥다리", 0, 1, 4, 3, 20, "기둥처럼 곧은 다리. 무게로 땅을 다져 숲이 자랄 자리를 만든다.", .7f),
            P("leg_tentacle", "leg", "촉수 다리", "촉수", 4, 1, 0, 3, 35, "빨판이 달린 문어 다리. 물속 독소를 빨아들인다.", .8f),
            // ── 꼬리 ──
            P("tail_stub", "tail", "짧은 꼬리", "", 1, 1, 1, 1, 0, "작고 뭉툭한 꼬리."),
            P("tail_whip", "tail", "채찍 꼬리", "채찍꼬리", 0, 3, 1, 2, 0, "가늘고 긴 꼬리로 열을 흩어 보낸다."),
            P("tail_fin", "tail", "물갈퀴 꼬리", "물꼬리", 4, 1, 0, 2, 20, "지느러미가 달린 꼬리. 물길을 휘저어 산소를 불어넣는다."),
            P("tail_spiked", "tail", "가시 꼬리", "가시꼬리", 0, 1, 3, 3, 20, "가시가 돋은 꼬리. 끝의 네 가시로 굳은 땅을 깬다."),
            P("tail_club", "tail", "곤봉 꼬리", "곤봉꼬리", 0, 0, 4, 3, 35, "뼈 뭉치가 달린 꼬리. 바위를 부숴 흙으로 만든다."),
            // ── 뿔 ──
            P("acc_horns_long", "horn", "긴 뿔", "긴뿔", 1, 1, 3, 2, 0, "앞으로 뻗은 한 쌍의 뿔."),
            P("acc_horns_curved", "horn", "굽은 뿔", "굽은뿔", 0, 2, 3, 2, 20, "뒤로 휘어진 마디진 뿔. 쌓인 열을 대기로 흘려보낸다."),
            P("acc_horn_nose", "horn", "코뿔", "외뿔", 0, 0, 4, 2, 35, "콧등의 거대한 뿔. 땅속 깊이 열을 흘려보낸다."),
            // ── 엄니 ──
            P("acc_tusks_sabre", "tusk", "검니", "검니", 0, 2, 2, 2, 20, "칼날처럼 늘어진 송곳니."),
            P("acc_tusks_long", "tusk", "긴 엄니", "엄니", 1, 0, 4, 2, 35, "크게 휘어진 엄니. 단단한 땅을 갈아엎는다."),
            // ── 목 장식 ──
            P("acc_frill_membrane", "frill", "깃 주름", "깃목", 0, 5, 0, 2, 20, "목을 두른 얇은 막. 펼치면 몸의 열을 하늘로 내보낸다."),
            P("acc_frill_bone", "frill", "뼈 방패", "방패목", 0, 2, 3, 2, 35, "목 뒤의 두꺼운 뼈 방패."),
            // ── 등 ──
            P("acc_back_spikes", "back", "등 가시", "가시등", 0, 2, 1, 2, 0, "등줄기를 따라 돋은 가시."),
            P("acc_back_plates", "back", "골판", "골판등", 0, 4, 1, 2, 35, "등의 커다란 뼈 판. 혈관이 지나며 열을 식힌다."),
            P("acc_back_sail", "back", "등 돛", "돛등", 0, 5, 0, 3, 50, "등에 펼쳐진 돛. 햇빛을 반사하고 열을 식힌다."),
            // ── 지느러미 ──
            P("acc_fins_side", "fin", "옆 지느러미", "지느러미", 4, 1, 0, 2, 20, "옆구리의 지느러미. 물속 미세플라스틱을 걸러낸다."),
            // ── 피부 ──
            P("skin_scales", "skin", "비늘", "", 0, 2, 1, 1, 0, "촘촘하게 겹친 비늘. 햇빛과 산성비를 막는다."),
            P("skin_warts", "skin", "돌기 피부", "", 3, 0, 0, 1, 0, "울퉁불퉁한 돌기가 독소를 흡착한다."),
            P("skin_chitin", "skin", "키틴 껍질", "", 2, 0, 1, 1, 0, "광택이 도는 단단한 껍질."),
            P("skin_smooth", "skin", "점액 피부", "", 2, 1, 0, 1, 20, "촉촉하고 매끈한 피부. 점액이 중금속을 붙잡는다."),
            P("skin_scutes", "skin", "갑옷 비늘", "", 0, 0, 3, 1, 20, "두껍고 큰 골편. 어떤 충격도 견딘다."),
            // ── 추가 콘텐츠: 육지의 한계를 넘어서 ──
            X("acc_wings_membrane", "wing", "용의 날개", "날개달린", 2, 1, 2, 3, "뼈대 사이에 막이 펼쳐진 거대한 날개. 하늘로 솟구쳤다가 내리꽂는다."),
            X("acc_wings_insect", "wing", "곤충 날개", "투명날개", 1, 2, 1, 3, "얇고 빠른 두 쌍의 날개. 공중에서 재빠르게 몸을 피한다."),
            X("acc_gills", "gill", "깃털 아가미", "아가미", 1, 1, 3, 2, "물속에서도 숨을 쉬는 아가미. 상처가 빠르게 아문다."),
            X("acc_fin_dorsal", "back", "등지느러미", "등지느러미", 2, 2, 1, 2, "물살을 가르는 높은 지느러미. 돌진하며 베어낸다."),
            X("xhead_twin", "xhead", "쌍두", "쌍두", 3, 0, 2, 3, "머리가 둘. 한 번에 두 번 문다."),
            X("xhead_triple", "xhead", "삼두", "삼두", 5, 0, 3, 4, "머리가 셋. 세 머리가 번갈아 물어뜯는다."),
            X("xtail_twin", "xtail", "두 꼬리", "쌍꼬리", 1, 2, 1, 2, "꼬리가 둘. 꼬리 공격이 훨씬 강해진다."),
            X("xtail_triple", "xtail", "세 꼬리", "삼지꼬리", 2, 3, 1, 3, "꼬리가 셋. 휘두르면 주변을 쓸어버린다."),
            // 하늘
            X("acc_wings_feather", "wing", "깃털 날개", "깃털날개", 2, 1, 1, 3, "긴 날개깃이 펼쳐지는 맹금의 날개. 오래 활공한다."),
            X("acc_wings_ptero", "wing", "익룡 날개", "익룡날개", 3, 0, 1, 3, "기다란 손가락 하나가 막을 받치는 날개. 높은 곳에서 덮친다."),
            X("head_beak", "head", "맹금 머리", "", 3, 1, 1, 6, "갈고리 부리로 껍질째 쪼아 뚫는다."),
            X("tail_feather", "tail", "깃털 부채 꼬리", "부채꼬리", 1, 2, 1, 3, "부채처럼 펼쳐지는 꼬리깃. 돌풍을 일으킨다."),
            X("skin_feather", "skin", "깃털 피부", "", 1, 1, 1, 1, "가볍고 촘촘한 깃털. 몸이 가벼워져 빨라진다."),
            // 바다
            X("head_shark", "head", "상어 머리", "", 5, 0, 1, 6, "몇 겹으로 난 삼각 이빨. 물린 상처에서 피가 멈추지 않는다."),
            X("head_angler", "head", "아귀 머리", "", 3, 0, 2, 6, "어둠 속에서 빛나는 미끼. 빛을 터뜨려 적의 눈을 멀게 한다."),
            X("tail_fluke", "tail", "고래 꼬리", "고래꼬리", 1, 1, 3, 3, "넓적한 가로 꼬리지느러미. 내려치면 물기둥이 솟는다."),
            X("tail_shark", "tail", "상어 꼬리", "상어꼬리", 3, 0, 1, 3, "초승달 모양 꼬리지느러미. 물속에서 가장 빠르다."),
            X("leg_flipper", "leg", "지느러미발", "지느러미발", 1, 2, 2, 3, "바다거북의 노 같은 발. 땅에선 느리지만 물에선 날아다닌다."),
            X("acc_fins_manta", "fin", "만타 지느러미", "만타", 1, 2, 2, 3, "넓게 펼쳐지는 가슴지느러미. 물속을 미끄러지듯 활공한다."),
            X("skin_denticle", "skin", "상어 비늘", "", 1, 2, 1, 1, "작은 이빨 같은 비늘. 물의 저항을 줄이고 스치는 적을 벤다."),
        };

        static PartDef X(string id, string kind, string name, string adj, float atk, float def, float vit, float inc, string desc)
        {
            var p = P(id, kind, name, adj, atk, def, vit, inc, 0, desc); p.dlc = true; return p;
        }

        /// <summary>Detail-map look of each skin gene (tile size in metres, normal strength, smoothness, cavity darkening).</summary>
        public static (float tile, float normal, float smooth, float cavity) SkinLook(string id) => id switch
        {
            "skin_scales" => (.12f, 1.0f, .42f, .55f),
            "skin_scutes" => (.5f, 1.1f, .35f, .65f),
            "skin_warts" => (.3f, 1.0f, .3f, .45f),
            "skin_chitin" => (.7f, .8f, .75f, .7f),
            "skin_smooth" => (.22f, .6f, .7f, .3f),
            "skin_denticle" => (.08f, .8f, .55f, .35f),
            "skin_feather" => (.3f, 1.0f, .3f, .6f),
            _ => (.2f, 0f, .4f, 0f),
        };

        static readonly Dictionary<string, string> Noun = new Dictionary<string, string>
        {
            { "head_predator", "악어룡" }, { "head_beast", "사냥수" }, { "head_amphibian", "늪두꺼비" }, { "head_insect", "갑충" }, { "head_heavy", "거수" },
            { "head_beak", "괴조" }, { "head_shark", "해룡" }, { "head_angler", "심해어" }
        };
        static readonly Dictionary<string, string> Eng = new Dictionary<string, string>
        {
            { "head_predator", "Drake" }, { "head_beast", "Hound" }, { "head_amphibian", "Toad" }, { "head_insect", "Beetle" }, { "head_heavy", "Behemoth" },
            { "head_beak", "Roc" }, { "head_shark", "Leviathan" }, { "head_angler", "Angler" }
        };

        static Dictionary<string, PartDef> map;
        public static PartDef Get(string id)
        {
            if (map == null) { map = new Dictionary<string, PartDef>(); foreach (var s in All) map[s.id] = s; }
            return !string.IsNullOrEmpty(id) && map.TryGetValue(id, out var r) ? r : null;
        }

        public static IEnumerable<PartDef> OfKind(string kind) { foreach (var p in All) if (p.kind == kind) yield return p; }

        static Color C(float[] a) => a != null && a.Length >= 3 ? new Color(a[0], a[1], a[2]) : Color.gray;

        /// <summary>Everything about a monster, derived from its genome.</summary>
        public static Traits Evaluate(Genome g)
        {
            var t = new Traits { gen = g.gen };
            float mul = Mathf.Pow(GenGrowth, g.gen) * g.boost;
            for (int i = 0; i < GeneCount; i++)
            {
                var s = Get(g[(Gene)i]);
                if (s == null) continue;
                t.purify += s.purify; t.cool += s.cool; t.restore += s.restore; t.income += s.income;
            }
            t.purify *= mul; t.cool *= mul; t.restore *= mul;
            t.income *= 1 + .18f * g.gen;
            var torso = Get(g.torso); var legs = Get(g.hind) ?? Get(g.front);
            t.body = torso != null ? torso.body : Body.Quadruped;
            t.speed = legs != null ? legs.speed : 1f;
            var parts = PartsLibrary.Get(g.torso);
            t.size = (parts != null ? parts.length : 1.6f) * (1 + .05f * Mathf.Min(g.gen, 12)) * g.Scale;
            t.tint = Color.Lerp(C(g.dorsal), C(g.accent), .35f) * 1.6f;
            t.IsGaia = t.purify >= GaiaThreshold && t.cool >= GaiaThreshold && t.restore >= GaiaThreshold;
            // name: up to two striking features + the head's creature noun
            var adj = new List<string>();
            foreach (var gene in new[] { Gene.XHead, Gene.Wing, Gene.Back, Gene.Frill, Gene.Horn, Gene.Tusk, Gene.Gill, Gene.XTail, Gene.Fin, Gene.Tail, Gene.Front, Gene.Torso })
            {
                var p = Get(g[gene]);
                if (p != null && !string.IsNullOrEmpty(p.adj) && !adj.Contains(p.adj)) adj.Add(p.adj);
                if (adj.Count == 2) break;
            }
            string noun = g.head != null && Noun.TryGetValue(g.head, out var nn) ? nn : "괴수";
            t.name = (string.Join(" ", adj) + " " + noun).Trim();
            t.eng = (g.head != null && Eng.TryGetValue(g.head, out var en) ? en : "Beast");
            if (g.glow > .01f) t.name = "빛나는 " + t.name;
            if (t.IsGaia) { t.name = "가이아 · " + t.name; t.eng = "Gaia " + t.eng; }
            return t;
        }

        // ───────────────────────────── random wild specimens ─────────────────────────────
        static PartDef Pick(string kind, float earth, System.Random rnd, bool preferNew)
        {
            var list = new List<PartDef>();
            float top = 0;
            foreach (var p in OfKind(kind)) if (p.Available && p.unlockEarth <= earth) { list.Add(p); top = Mathf.Max(top, p.unlockEarth); }
            if (list.Count == 0) return null;
            if (preferNew && rnd.NextDouble() < .6)
            {
                var fresh = list.FindAll(p => p.unlockEarth >= top);
                if (fresh.Count > 0) return fresh[rnd.Next(fresh.Count)];
            }
            return list[rnd.Next(list.Count)];
        }

        /// <summary>A random monster from the parts unlocked at this Earth health. Premium specimens carry more ornaments
        /// and favour the newest parts.</summary>
        public static Genome Wild(float earth, bool premium, System.Random rnd)
        {
            var g = new Genome();
            string Id(string kind) => Pick(kind, earth, rnd, premium)?.id;
            g.torso = Id("torso"); g.head = Id("head"); g.front = Id("leg");
            g.hind = rnd.NextDouble() < .7 ? g.front : Id("leg");
            if (g.torso == "torso_hexa" && rnd.NextDouble() < .6) g.front = g.hind = "leg_insect";
            g.tail = Id("tail"); g.skin = Id("skin");
            var orn = new List<Gene> { Gene.Horn, Gene.Tusk, Gene.Frill, Gene.Back, Gene.Fin };
            if (GameManager.I != null && GameManager.I.D.dlc) orn.AddRange(new[] { Gene.Wing, Gene.Gill, Gene.XHead, Gene.XTail });
            int n = premium ? 2 + rnd.Next(2) : rnd.Next(2);
            for (int i = 0; i < n && orn.Count > 0; i++)
            {
                int k = rnd.Next(orn.Count);
                g[orn[k]] = Id(Kind[(int)orn[k]]);
                orn.RemoveAt(k);
            }
            // natural-looking palette: dark dorsal, paler belly, contrasting accent
            float h = (float)rnd.NextDouble();
            var d = Color.HSVToRGB(h, .25f + .35f * (float)rnd.NextDouble(), .18f + .2f * (float)rnd.NextDouble());
            var v = Color.HSVToRGB(Mathf.Repeat(h + .05f, 1), .2f + .2f * (float)rnd.NextDouble(), .45f + .2f * (float)rnd.NextDouble());
            var a = Color.HSVToRGB(Mathf.Repeat(h + (float)rnd.NextDouble() * .5f - .25f, 1), .5f + .4f * (float)rnd.NextDouble(), .2f + .5f * (float)rnd.NextDouble());
            g.dorsal = new[] { d.r, d.g, d.b }; g.ventral = new[] { v.r, v.g, v.b }; g.accent = new[] { a.r, a.g, a.b };
            g.size = (float)System.Math.Round(.82 + .4 * rnd.NextDouble(), 2);          // 0.82 .. 1.22
            return g;
        }

        public static bool CanFly(Genome g) => !string.IsNullOrEmpty(g.wing);
        public static bool HasFin(Genome g) => !string.IsNullOrEmpty(g.fin) || g.back == "acc_fin_dorsal" || g.front == "leg_flipper" || g.hind == "leg_flipper" ||
            g.tail == "tail_fin" || g.tail == "tail_fluke" || g.tail == "tail_shark";
        public static bool Aquatic(Genome g) => g.gill != null || g.fin != null || g.back == "acc_fin_dorsal" ||
            g.front == "leg_flipper" || g.hind == "leg_flipper" || g.tail == "tail_fluke" || g.tail == "tail_shark" || g.tail == "tail_fin" ||
            g.head == "head_shark" || g.head == "head_angler" || g.skin == "skin_denticle";

        public static IEnumerable<string> PartIds(Genome g) { for (int i = 0; i < GeneCount; i++) if (!string.IsNullOrEmpty(g[(Gene)i])) yield return g[(Gene)i]; }

        /// <summary>Fusion: every gene is inherited from parent A or B at random (50/50), the body colour comes from
        /// A, B or a blend of both, and a mutation may strike.</summary>
        public static Genome Combine(Genome a, Genome b, System.Random rnd, out string mutation)
        {
            var fromB = new bool[GeneCount];
            for (int i = 0; i < GeneCount; i++) fromB[i] = rnd.NextDouble() < .5;
            var g = Child(a, b, fromB, rnd.Next(3));
            // size follows the parent the body came from, drifting a little each generation
            g.size = Mathf.Clamp((float)System.Math.Round(g.size * (.93 + .14 * rnd.NextDouble()), 2), SizeMin, SizeMax);
            mutation = null;
            double roll = rnd.NextDouble();
            if (roll < .06)
            {
                g.boost *= 1.3f; mutation = "유전자 증폭 — 모든 환경 능력 ×1.3";
            }
            else if (roll < .11)
            {
                g.glow = 1f;
                var c = Color.HSVToRGB((float)rnd.NextDouble(), .7f, 1f);
                g.glowColor = new[] { c.r, c.g, c.b };
                mutation = "생체 발광 — 몸에 빛나는 혈관이 생겼습니다";
            }
            else if (roll < .16)
            {
                var c = Color.HSVToRGB((float)rnd.NextDouble(), .45f, .35f);
                g.dorsal = new[] { c.r, c.g, c.b };
                mutation = "색소 변이 — 몸 색이 바뀌었습니다";
            }
            else if (roll < .21)
            {
                bool giant = rnd.NextDouble() < .5;
                g.size = Mathf.Clamp(g.size * (giant ? 1.22f : .8f), SizeMin, SizeMax);
                mutation = giant ? "거대화 — 몸집이 훨씬 커졌습니다" : "소형화 — 몸집이 작고 날렵해졌습니다";
            }
            return g;
        }

        /// <summary>The child genome before any mutation (also used for the fusion preview).</summary>
        public static Genome Child(Genome a, Genome b, bool[] fromB, int palette)
        {
            var g = a.Clone();
            for (int i = 0; i < GeneCount; i++) g[(Gene)i] = fromB[i] ? b[(Gene)i] : a[(Gene)i];
            float[] Mix(float[] x, float[] y) => palette == 0 ? (float[])x.Clone() : palette == 1 ? (float[])y.Clone()
                : new[] { (x[0] + y[0]) * .5f, (x[1] + y[1]) * .5f, (x[2] + y[2]) * .5f };
            g.dorsal = Mix(a.dorsal, b.dorsal); g.ventral = Mix(a.ventral, b.ventral); g.accent = Mix(a.accent, b.accent);
            g.size = fromB[(int)Gene.Torso] ? b.Scale : a.Scale;
            g.gen = Mathf.Max(a.gen, b.gen) + 1;
            g.boost = Mathf.Max(1f, (a.boost + b.boost) * .5f);
            g.glow = Mathf.Max(a.glow, b.glow) * .8f;
            g.glowColor = a.glow >= b.glow ? (float[])a.glowColor.Clone() : (float[])b.glowColor.Clone();
            return g;
        }

        /// <summary>Lowest and highest possible purify / cool / restore of a child of a and b.</summary>
        public static (Vector3 lo, Vector3 hi) ChildRange(Genome a, Genome b)
        {
            Vector3 lo = Vector3.zero, hi = Vector3.zero;
            for (int i = 0; i < GeneCount; i++)
            {
                var pa = Get(a[(Gene)i]); var pb = Get(b[(Gene)i]);
                var va = pa != null ? new Vector3(pa.purify, pa.cool, pa.restore) : Vector3.zero;
                var vb = pb != null ? new Vector3(pb.purify, pb.cool, pb.restore) : Vector3.zero;
                lo += Vector3.Min(va, vb); hi += Vector3.Max(va, vb);
            }
            float mul = Mathf.Pow(GenGrowth, Mathf.Max(a.gen, b.gen) + 1) * Mathf.Max(1f, (a.boost + b.boost) * .5f);
            return (lo * mul, hi * mul);
        }

        public const float SizeMin = .7f, SizeMax = 1.45f;
        public static string SizeLabel(Genome g) => g.Scale >= 1.12f ? $"대형 ×{g.Scale:0.00}" : g.Scale <= .9f ? $"소형 ×{g.Scale:0.00}" : $"크기 ×{g.Scale:0.00}";

        public const int WildPrice = 120, PremiumPrice = 320;
        /// <summary>Coins from selling a monster to other labs (no help for the Earth).</summary>
        public static int SellPrice(Traits t) => Mathf.RoundToInt(60 + t.Eco * 11 + t.gen * 25);
        public static int FusionFee(Genome child) => 40 + 35 * child.gen + 6 * child.gen * child.gen;
        public static int ReleaseReward(Traits t) => Mathf.RoundToInt(30 + t.Eco * 6);
        public static float EarthGain(Traits t) => t.Eco * .5f;
    }
}
