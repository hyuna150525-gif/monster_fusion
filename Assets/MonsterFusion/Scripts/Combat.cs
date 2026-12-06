using System.Collections.Generic;
using UnityEngine;

namespace MonsterFusion
{
    /// <summary>How an ability works.</summary>
    public enum AbilityKind { Melee, Area, Projectile, Leap, Dash, Charge, Buff, Heal, Fly }

    /// <summary>One move the monster can use in battle; which ones it has depends on its parts.</summary>
    public class Ability
    {
        public string name, source, desc;
        public AbilityKind kind;
        public float power = 1f;        // × attack
        public float range = 3f, radius = 2.5f, cooldown = 1f;
        public float stun, knock, poison, armorBreak, slowBoss, shield, reflect, heal, regen, speedBuff, duration;
        public int hits = 1;
        public bool tongue;             // drawn as a tongue shooting out of the mouth
        public string anim = "bite";    // CreatureRig action
        public Color color = new Color(1f, .6f, .3f);
    }

    /// <summary>Combat numbers of a monster.</summary>
    public class FighterStats
    {
        public float maxHp, atk, def, speed, regen, poisonTouch;
        public bool fly, swim;                         // DLC: wings → flight, sea parts → fast and healing in water
        public Ability basic, tail, legs, special, tongue;   // tongue: the 혀 gene's own move (R)
        public IEnumerable<Ability> All { get { yield return basic; yield return tail; yield return legs; if (special != null) yield return special; if (tongue != null) yield return tongue; } }
    }

    /// <summary>The invader bosses, fought in the ruined city outside the lab.</summary>
    public class BossDef
    {
        public string id, name, eng, desc;
        public float hp, atk, def, speed, height;
        public int reward;
        public Color glow;
        public string arena = "ground";          // ground / sea (city flooded, swims at the surface) / sky (flies above the ruins)
        public string need;                      // DLC bosses: "fin" or "wing" — only such monsters can sortie
        public bool dlc;
    }

    public static class Combat
    {
        // stat names after the story change: purify → 공격, cool → 방어, restore → 생명
        public const string AtkName = "공격", DefName = "방어", VitName = "생명";
        // hard ceilings of the battle stats, whatever the genes, size and mutations (the final boss stays a real fight)
        public const float MaxHp = 1200f, MaxAtk = 90f, MaxDef = 45f, MaxSpeed = 9.5f;

        public static readonly List<BossDef> Bosses = new List<BossDef>
        {
            new BossDef { id = "boss_ravager", name = "재앙의 사냥꾼", eng = "The Ravager", hp = 900, atk = 32, def = 4, speed = 5.2f, height = 6.4f, reward = 600,
                          glow = new Color(1f, .4f, .1f), desc = "여섯 개의 다리로 폐허를 뛰어다니는 첫 번째 침략자. 빠르고 날카롭다." },
            new BossDef { id = "boss_colossus", name = "철갑 거신", eng = "The Colossus", hp = 1000, atk = 50, def = 12, speed = 2.6f, height = 8f, reward = 1200,
                          glow = new Color(.2f, .85f, 1f), desc = "등에 수정이 돋은 거대한 침략자. 느리지만 한 걸음마다 땅이 흔들린다." },
            new BossDef { id = "boss_abyss", name = "심연의 촉수왕", eng = "The Abyss King", hp = 1400, atk = 60, def = 10, speed = 3.4f, height = 6f, reward = 2000,
                          glow = new Color(1f, .2f, .8f), desc = "촉수로 기어 다니며 독을 뿜는 침략자. 수많은 눈이 모든 것을 본다." },
            new BossDef { id = "boss_queen", name = "침략자 여왕", eng = "The Invader Queen", hp = 2600, atk = 78, def = 16, speed = 4.2f, height = 9f, reward = 5000,
                          glow = new Color(1f, .15f, .1f), desc = "모든 괴물을 지구로 이끈 세 머리의 여왕. 그녀를 쓰러뜨리면 지구를 되찾는다." },
        };

        /// <summary>DLC 「육지의 한계를 넘어서」 bosses: bonus fights that need sea or sky monsters (no effect on 지구 탈환율).</summary>
        public static readonly List<BossDef> DlcBosses = new List<BossDef>
        {
            new BossDef { id = "boss_leviathan", name = "심해의 군주", eng = "The Leviathan", hp = 2100, atk = 66, def = 14, speed = 6.5f, height = 4.5f, reward = 3500,
                          glow = new Color(.1f, 1f, .8f), arena = "sea", need = "fin", dlc = true,
                          desc = "바다를 끌어올려 도시를 삼킨 심해의 포식자. 물속으로 사라졌다가 발밑에서 솟구친다. <color=#7fd8ff>지느러미가 있는 몬스터만 출격 가능</color>" },
            new BossDef { id = "boss_stormwing", name = "폭풍의 날개", eng = "The Stormwing", hp = 2000, atk = 62, def = 12, speed = 7f, height = 6f, reward = 3500,
                          glow = new Color(.45f, .75f, 1f), arena = "sky", need = "wing", dlc = true,
                          desc = "번개를 부르며 폐허 위 하늘을 지배하는 비룡. 하늘로 날아올라야 닿을 수 있다. <color=#7fd8ff>날개가 있는 몬스터만 출격 가능</color>" },
        };

        public static BossDef Boss(string id) => Bosses.Find(b => b.id == id) ?? DlcBosses.Find(b => b.id == id);

        /// <summary>Whether a monster may fight this boss (DLC bosses need fins or wings).</summary>
        public static bool CanFight(Genome g, BossDef b, out string why)
        {
            why = null;
            if (b.need == "fin" && !MonsterDB.HasFin(g)) { why = "지느러미가 있는 몬스터만 심해의 군주와 싸울 수 있습니다."; return false; }
            if (b.need == "wing" && !MonsterDB.CanFly(g)) { why = "날개가 있는 몬스터만 폭풍의 날개와 싸울 수 있습니다."; return false; }
            return true;
        }

        /// <summary>Battle stats and moves from the genome (and its evaluated traits).</summary>
        public static FighterStats Stats(Genome g, Traits t)
        {
            var s = new FighterStats
            {
                maxHp = 140 + t.restore * 16,
                atk = 10 + t.purify * 1.7f,
                def = t.cool,
                speed = 3.2f + t.speed * 1.8f,
            };
            // size gene: big bodies hit harder and take more, small ones are quick
            float sz = g.Scale;
            s.maxHp *= Mathf.Pow(sz, 1.3f); s.atk *= Mathf.Pow(sz, .6f); s.speed *= Mathf.Pow(sz, -.45f);
            switch (g.skin)
            {
                case "skin_scales": s.def *= 1.1f; break;
                case "skin_scutes": s.def *= 1.25f; break;
                case "skin_chitin": s.def *= 1.15f; break;
                case "skin_warts": s.poisonTouch = 4; break;
                case "skin_smooth": s.regen += 1.5f; break;
                case "skin_denticle": s.def *= 1.12f; s.poisonTouch = 2; break;
                case "skin_feather": s.speed *= 1.12f; break;
                case "skin_bark": s.def *= 1.1f; s.maxHp *= 1.08f; break;
                case "skin_hex": s.def *= 1.2f; break;
            }
            s.fly = MonsterDB.CanFly(g); s.swim = MonsterDB.Aquatic(g);
            if (g.gill == "acc_gills") s.regen += 3f;
            int heads = g.xhead == "xhead_triple" ? 3 : g.xhead == "xhead_twin" ? 2 : 1;
            int tails = g.xtail == "xtail_triple" ? 3 : g.xtail == "xtail_twin" ? 2 : 1;

            s.basic = g.head switch
            {
                "head_predator" => new Ability { name = "물어뜯기", power = 1.45f, range = 3f, cooldown = .9f, anim = "bite", desc = "강력한 턱으로 물어뜯는다" },
                "head_beast" => new Ability { name = "연속 물기", power = .75f, hits = 2, range = 2.6f, cooldown = .6f, anim = "snap", desc = "빠르게 두 번 문다" },
                "head_amphibian" => new Ability { name = "독침 뱉기", kind = AbilityKind.Projectile, power = .8f, range = 22f, cooldown = 1f, poison = 6, anim = "spit",
                                                  color = new Color(.5f, 1f, .2f), desc = "독을 뱉어 멀리서 중독시킨다" },
                "head_insect" => new Ability { name = "집게 턱", power = 1.1f, range = 2.8f, cooldown = .8f, armorBreak = .4f, anim = "pincer", desc = "껍질을 깨서 방어력을 낮춘다" },
                "head_heavy" => new Ability { name = "박치기", power = 1.7f, range = 3f, cooldown = 1.3f, stun = .5f, anim = "headbutt", desc = "무거운 머리로 들이받아 기절시킨다" },
                "head_beak" => new Ability { name = "부리 쪼기", power = .7f, hits = 3, range = 2.8f, cooldown = .9f, armorBreak = .25f, anim = "peck", desc = "갈고리 부리로 연달아 쪼아 껍질을 뚫는다" },
                "head_shark" => new Ability { name = "피의 물기", power = 1.6f, range = 3f, cooldown = 1f, poison = 7, anim = "thrash", color = new Color(1f, .25f, .2f), desc = "물어뜯어 계속 피를 흘리게 한다" },
                "head_angler" => new Ability { name = "미끼 섬광", kind = AbilityKind.Projectile, power = .9f, range = 20f, cooldown = 1.2f, stun = .35f, anim = "flash",
                                               color = new Color(.4f, 1f, .9f), desc = "빛나는 미끼를 터뜨려 눈을 멀게 한다" },
                "head_viper" => new Ability { name = "독니 물기", power = 1f, range = 2.8f, cooldown = .8f, poison = 8, anim = "bite", color = new Color(.6f, 1f, .3f), desc = "독니를 박아 넣어 계속 중독시킨다" },
                "head_boar" => new Ability { name = "저돌 들이받기", power = 1.5f, range = 3f, cooldown = 1.2f, knock = 2.5f, anim = "headbutt", desc = "코를 앞세워 들이받아 밀쳐낸다" },
                "head_mantis" => new Ability { name = "번개 낚아채기", power = .8f, hits = 2, range = 3f, cooldown = .7f, armorBreak = .2f, anim = "snap", desc = "눈 깜짝할 새에 두 번 문다" },
                "head_raptor" => new Ability { name = "기습 물기", power = 1.3f, range = 3f, cooldown = .7f, anim = "snap", desc = "재빠르게 파고들어 물어뜯는다" },
                "head_bat" => new Ability { name = "초음파", kind = AbilityKind.Projectile, power = .8f, range = 20f, cooldown = 1.2f, stun = .3f, anim = "screech",
                                            color = new Color(.75f, .55f, 1f), desc = "초음파를 쏘아 적을 어지럽힌다" },
                "head_ape" => new Ability { name = "울부짖기", kind = AbilityKind.Area, power = 1.1f, radius = 4.5f, cooldown = 2.2f, stun = .4f, anim = "roar", desc = "가슴을 울리는 포효로 주변을 흔든다" },
                "head_chameleon" => new Ability { name = "위장 기습", power = 1.45f, range = 3f, cooldown = 1.1f, armorBreak = .15f, anim = "bite", desc = "몸 색을 바꿔 숨어 있다가 덮친다" },
                "head_dragon" => new Ability { name = "화염 숨결", kind = AbilityKind.Projectile, power = 1.3f, range = 18f, cooldown = 1.4f, poison = 4, anim = "spew",
                                               color = new Color(1f, .45f, .1f), desc = "불길을 뿜어 태운다" },
                _ => new Ability { name = "물기", anim = "bite", power = 1f, range = 2.6f, cooldown = .8f },
            };
            s.basic.source = "머리";
            if (heads > 1) { s.basic.hits *= heads; s.basic.name = (heads == 3 ? "삼두 " : "쌍두 ") + s.basic.name; }

            s.tail = g.tail switch
            {
                "tail_whip" => new Ability { name = "채찍질", power = 1f, range = 4.5f, cooldown = .9f, anim = "whip", desc = "긴 꼬리로 멀리까지 후려친다" },
                "tail_spiked" => new Ability { name = "가시 꼬리 회전", kind = AbilityKind.Area, power = 1.6f, radius = 4f, cooldown = 2.5f, anim = "spin", desc = "주변 전체를 가시로 벤다" },
                "tail_club" => new Ability { name = "곤봉 내려찍기", power = 2.1f, range = 4f, cooldown = 3f, stun = 1.2f, anim = "slam", desc = "뼈 곤봉으로 내려찍어 기절시킨다" },
                "tail_feather" => new Ability { name = "깃털 돌풍", kind = AbilityKind.Projectile, power = 1f, range = 20f, cooldown = 1.6f, knock = 2.5f, anim = "flick",
                                                color = new Color(.95f, .9f, .8f), desc = "꼬리깃을 펼쳐 돌풍을 날린다" },
                "tail_fluke" => new Ability { name = "물기둥 강타", kind = AbilityKind.Area, power = 1.8f, radius = 4.5f, cooldown = 3f, knock = 3f, anim = "breach",
                                              color = new Color(.5f, .8f, 1f), desc = "꼬리로 내려쳐 물기둥을 일으킨다" },
                "tail_shark" => new Ability { name = "꼬리 베기", power = 1.5f, range = 3.5f, cooldown = 1.1f, anim = "slash", desc = "초승달 꼬리로 베어낸다" },
                "tail_fin" => new Ability { name = "물살 가르기", kind = AbilityKind.Projectile, power = 1.1f, range = 18f, cooldown = 2f, knock = 2f, anim = "flick",
                                            color = new Color(.4f, .8f, 1f), desc = "꼬리로 물살을 날려 밀쳐낸다" },
                "tail_rattle" => new Ability { name = "방울 위협", kind = AbilityKind.Buff, slowBoss = .3f, duration = 5f, cooldown = 10f, anim = "bristle", desc = "꼬리 방울을 흔들어 적의 공격력을 낮춘다" },
                "tail_blade" => new Ability { name = "칼날 휘두르기", power = 1.5f, range = 4.2f, cooldown = 1.1f, armorBreak = .2f, anim = "slash", desc = "꼬리 끝 칼날로 크게 벤다" },
                "tail_scorpion" => new Ability { name = "독침 찌르기", power = 1.3f, range = 4f, cooldown = 1.3f, poison = 12, anim = "whip", color = new Color(.7f, 1f, .2f), desc = "독침을 내리꽂아 깊이 중독시킨다" },
                _ => new Ability { name = "몸통 박치기", power = .9f, range = 2.5f, cooldown = 1.2f, anim = "shove", desc = "몸을 부딪친다" },
            };
            s.tail.source = "꼬리";
            if (tails > 1) { s.tail.power *= tails == 3 ? 2f : 1.5f; s.tail.name = (tails == 3 ? "세 꼬리 " : "두 꼬리 ") + s.tail.name; }

            // two-legged bodies walk on the hind-leg gene only
            string legs = MonsterDB.Get(g.torso)?.body == Body.Biped ? g.hind ?? g.front : g.front ?? g.hind;
            s.legs = legs switch
            {
                "leg_clawed" => new Ability { name = "도약 할퀴기", kind = AbilityKind.Leap, power = 1.4f, range = 12f, radius = 3f, cooldown = 5f, anim = "pounce", desc = "적에게 뛰어올라 할퀸다" },
                "leg_talon" => new Ability { name = "질주", kind = AbilityKind.Dash, power = .8f, range = 9f, cooldown = 4f, speedBuff = 1.6f, duration = 3f, anim = "dash", desc = "번개처럼 달려들며 벤다" },
                "leg_pillar" => new Ability { name = "지진 쿵", kind = AbilityKind.Area, power = 1.6f, radius = 6f, cooldown = 7f, stun = 1.5f, anim = "quake", desc = "땅을 내리쳐 주변을 기절시킨다" },
                "leg_insect" => new Ability { name = "높이 뛰기", kind = AbilityKind.Leap, power = 1.1f, range = 10f, radius = 3.5f, cooldown = 4f, anim = "hop", desc = "높이 뛰어 공격을 피하고 내려앉는다" },
                "leg_flipper" => new Ability { name = "물보라 돌진", kind = AbilityKind.Dash, power = 1.1f, range = 10f, cooldown = 4f, speedBuff = 1.4f, duration = 2f, anim = "dash",
                                               desc = "물보라를 일으키며 미끄러지듯 돌진한다" },
                "leg_tentacle" => new Ability { name = "휘감기", power = .9f, range = 6f, cooldown = 8f, stun = 2.2f, heal = .5f, anim = "coil", desc = "촉수로 휘감아 묶고 생명을 빨아들인다" },
                "leg_hoof" => new Ability { name = "질풍 발굽", kind = AbilityKind.Dash, power = 1f, range = 10f, cooldown = 4f, speedBuff = 1.5f, duration = 3f, anim = "dash", desc = "발굽 소리와 함께 질주하며 짓밟는다" },
                "leg_frog" => new Ability { name = "개구리 도약", kind = AbilityKind.Leap, power = 1.6f, range = 16f, radius = 3.5f, cooldown = 5f, anim = "hop", desc = "멀리 뛰어올라 짓누른다" },
                "leg_crab" => new Ability { name = "갑각 찍기", kind = AbilityKind.Area, power = 1.3f, radius = 4f, cooldown = 5f, armorBreak = .3f, anim = "quake", desc = "뾰족한 다리로 주변을 찍어 껍질을 깬다" },
                _ => new Ability { name = "구르기", kind = AbilityKind.Dash, power = 0, range = 6f, cooldown = 3f, anim = "dash" },
            };
            s.legs.source = "다리";

            // the most striking ornament gives the special move
            Ability sp = null;
            if (g.wing == "acc_wings_membrane") sp = new Ability { name = "급강하", kind = AbilityKind.Fly, power = 2.8f, radius = 5f, range = 16f, cooldown = 9f, anim = "dive", desc = "하늘로 솟구쳤다가 내리꽂는다", source = "날개" };
            else if (g.wing == "acc_wings_feather") sp = new Ability { name = "맹금 강하", kind = AbilityKind.Fly, power = 2.4f, radius = 4f, range = 18f, cooldown = 7f, anim = "dive", desc = "높이 솟구쳐 발톱으로 내리꽂는다", source = "날개" };
            else if (g.wing == "acc_wings_ptero") sp = new Ability { name = "활공 습격", kind = AbilityKind.Fly, power = 2.6f, radius = 4.5f, range = 22f, cooldown = 8f, anim = "dive", desc = "먼 거리를 활공해 덮친다", source = "날개" };
            else if (g.wing == "acc_wings_insect") sp = new Ability { name = "공중 회피 베기", kind = AbilityKind.Fly, power = 1.8f, radius = 3.5f, range = 12f, cooldown = 6f, anim = "dive", desc = "날아올라 피했다가 베어낸다", source = "날개" };
            else if (g.horn == "acc_horns_ram") sp = new Ability { name = "나선뿔 박치기", kind = AbilityKind.Charge, power = 2.3f, range = 12f, cooldown = 6f, knock = 3f, stun = .8f, anim = "gore", desc = "말린 뿔로 들이받아 기절시킨다", source = "뿔" };
            else if (g.horn == "acc_horns_antler") sp = new Ability { name = "가지뿔 휩쓸기", kind = AbilityKind.Area, power = 2f, radius = 4.5f, cooldown = 7f, knock = 3f, anim = "gore", desc = "거대한 뿔을 휘둘러 주변을 쓸어버린다", source = "뿔" };
            else if (g.horn != null) sp = new Ability { name = "뿔 돌진", kind = AbilityKind.Charge, power = g.horn == "acc_horn_nose" ? 2.6f : 2.2f, range = 14f, cooldown = 6f, knock = 3f, anim = "gore", desc = "뿔을 앞세워 돌진한다", source = "뿔" };
            else if (g.tusk == "acc_fangs_venom") sp = new Ability { name = "맹독 송곳니", power = 1.6f, range = 3f, cooldown = 7f, poison = 20, anim = "bite", color = new Color(.6f, 1f, .2f), desc = "송곳니로 맹독을 주입한다", source = "엄니" };
            else if (g.tusk != null) sp = new Ability { name = "엄니 들이받기", kind = AbilityKind.Charge, power = 2f, range = 10f, cooldown = 6f, knock = 4f, stun = .6f, anim = "gore", desc = "엄니로 들이받아 날려버린다", source = "엄니" };
            else if (g.frill == "acc_frill_membrane") sp = new Ability { name = "목깃 위협", kind = AbilityKind.Buff, slowBoss = .35f, duration = 6f, cooldown = 12f, anim = "puff", desc = "목깃을 펼쳐 적의 공격력을 낮춘다", source = "목 장식" };
            else if (g.frill == "acc_frill_mane") sp = new Ability { name = "갈기 포효", kind = AbilityKind.Buff, slowBoss = .25f, speedBuff = 1.3f, duration = 6f, cooldown = 12f, anim = "roar", desc = "갈기를 세우고 포효해 적을 위축시키고 빨라진다", source = "목 장식" };
            else if (g.frill == "acc_frill_spiked") sp = new Ability { name = "가시 목깃", kind = AbilityKind.Buff, reflect = .4f, duration = 6f, cooldown = 12f, anim = "puff", desc = "가시를 세워 받은 피해 일부를 되돌려준다", source = "목 장식" };
            else if (g.frill == "acc_frill_bone") sp = new Ability { name = "뼈 방패", kind = AbilityKind.Buff, shield = .5f, duration = 5f, cooldown = 12f, anim = "hunker", desc = "받는 피해를 절반으로 줄인다", source = "목 장식" };
            else if (g.back == "acc_back_spikes") sp = new Ability { name = "가시 갑옷", kind = AbilityKind.Buff, reflect = .35f, duration = 6f, cooldown = 12f, anim = "bristle", desc = "받은 피해 일부를 되돌려준다", source = "등" };
            else if (g.back == "acc_back_plates") sp = new Ability { name = "골판 방어", kind = AbilityKind.Buff, shield = .4f, duration = 6f, cooldown = 11f, anim = "hunker", desc = "골판으로 몸을 지킨다", source = "등" };
            else if (g.back == "acc_back_sail") sp = new Ability { name = "돛 충전", kind = AbilityKind.Heal, heal = .3f, cooldown = 14f, anim = "bask", desc = "햇빛을 모아 생명을 회복한다", source = "등" };
            else if (g.back == "acc_back_quills") sp = new Ability { name = "가시 발사", kind = AbilityKind.Projectile, power = .8f, hits = 3, range = 20f, cooldown = 6f, anim = "bristle", color = new Color(.9f, .85f, .7f), desc = "등의 가시를 연달아 날린다", source = "등" };
            else if (g.back == "acc_back_crystal") sp = new Ability { name = "수정 광선", kind = AbilityKind.Projectile, power = 2.6f, range = 24f, cooldown = 8f, stun = .4f, anim = "roar", color = new Color(.4f, .9f, 1f), desc = "수정에 모은 빛을 쏘아 보낸다", source = "등" };
            else if (g.back == "acc_fin_dorsal") sp = new Ability { name = "지느러미 베기", kind = AbilityKind.Dash, power = 1.9f, range = 12f, cooldown = 5f, anim = "dash", desc = "지느러미로 물살을 가르며 베고 지나간다", source = "등" };
            else if (g.fin == "acc_fins_manta") sp = new Ability { name = "만타 활공", kind = AbilityKind.Dash, power = 1.6f, range = 14f, cooldown = 6f, heal = .1f, anim = "glide", desc = "지느러미를 펼쳐 미끄러지며 벤다", source = "지느러미" };
            else if (g.fin == "acc_fins_spined") sp = new Ability { name = "가시 물보라", kind = AbilityKind.Area, power = 1.6f, radius = 4.5f, cooldown = 7f, poison = 5, anim = "splash", desc = "가시 지느러미를 휘둘러 주변을 찌른다", source = "지느러미" };
            else if (g.fin != null) sp = new Ability { name = "물보라", kind = AbilityKind.Heal, heal = .18f, speedBuff = 1.3f, duration = 4f, cooldown = 10f, anim = "splash", desc = "물보라를 일으켜 회복하고 빨라진다", source = "지느러미" };
            else if (g.gill != null) sp = new Ability { name = "아가미 호흡", kind = AbilityKind.Buff, regen = 12f, duration = 5f, cooldown = 12f, anim = "breathe", desc = "숨을 몰아쉬며 빠르게 회복한다", source = "아가미" };
            else if (g.shell == "shell_turtle") sp = new Ability { name = "등껍질 숨기", kind = AbilityKind.Buff, shield = .65f, duration = 4f, cooldown = 12f, anim = "hunker", desc = "껍질 속으로 몸을 숨겨 피해를 크게 줄인다", source = "등껍질" };
            else if (g.shell == "shell_spiked") sp = new Ability { name = "가시 등딱지", kind = AbilityKind.Buff, shield = .35f, reflect = .35f, duration = 5f, cooldown = 12f, anim = "hunker", desc = "웅크려 막고 피해를 되돌려준다", source = "등껍질" };
            s.special = sp;

            // 혀 gene: a move of its own (R) — the tongue shoots out of the mouth to the target
            s.tongue = g.tongue switch
            {
                "tongue_frog" => new Ability { name = "끈끈이 혀", power = 1.1f, range = 12f, cooldown = 4f, stun = .9f, heal = .25f, tongue = true, anim = "spit",
                                               color = new Color(1f, .45f, .55f), desc = "혀로 붙잡아 묶고 생명을 빨아들인다", source = "혀" },
                "tongue_chameleon" => new Ability { name = "카멜레온 혀", power = 1.5f, range = 18f, cooldown = 3.5f, armorBreak = .25f, tongue = true, anim = "spit",
                                                    color = new Color(1f, .5f, .45f), desc = "아주 멀리까지 혀를 쏘아 껍질을 뚫는다", source = "혀" },
                _ => null,
            };

            // passive genes
            if (g.shell == "shell_turtle") { s.def *= 1.3f; s.maxHp *= 1.1f; s.speed *= .92f; }
            if (g.shell == "shell_spiked") { s.def *= 1.15f; s.poisonTouch = Mathf.Max(s.poisonTouch, 3); }
            if (g.antenna != null)
            {
                float cd = g.antenna == "antenna_long" ? .85f : .92f;          // senses: moves come back sooner
                foreach (var a in s.All) a.cooldown *= cd;
                if (g.antenna == "antenna_plume") s.speed *= 1.1f;
            }
            s.maxHp = Mathf.Min(s.maxHp, MaxHp); s.atk = Mathf.Min(s.atk, MaxAtk);
            s.def = Mathf.Min(s.def, MaxDef); s.speed = Mathf.Min(s.speed, MaxSpeed);
            return s;
        }

        /// <summary>Damage after defence (diminishing returns).</summary>
        public static float Mitigate(float dmg, float def) => dmg * 40f / (40f + Mathf.Max(0, def));
    }
}
