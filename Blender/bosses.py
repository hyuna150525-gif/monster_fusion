"""Invader bosses (loaded after creature_kit, creature_parts and part_library, same namespace).
Each boss is one uncut creature (Creature.whole) with every bone in one rig, alien skin with glowing veins,
exported to Resources/Bosses/{id}.fbx + .json. Designs are written for a 1.6 m creature and scaled by k.
Faces -Y, Z up, feet on Z=0."""
import math
from mathutils import Vector

BOSS_DIR = os.path.join(PROJ, "Assets", "MonsterFusion", "Resources", "Bosses")


def KR(rows, k):
    return [(x * k, y * k, z * k, rw * k, rh * k) for x, y, z, rw, rh in rows]


def V3(p, k):
    return tuple(c * k for c in p)


def boss_mats(c, dorsal, ventral, accent, glow, plates=.05, extra=None):
    cfg = dict(dorsal=dorsal, ventral=ventral, accent=accent, pattern="mottle", pattern_scale=c.L * .05,
               plates=c.L * plates, plate_bump=1.3, wrinkle=1.3, rough=.42, glow=glow, glow_amount=.65, tint=0.0)
    if extra:
        cfg.update(extra)
    c.skin_cfg = cfg
    c.mats["skin"] = skin_material("skin_" + c.id, cfg, c.L)
    c.mats["tooth"] = keratin_material("tooth_" + c.id, (.25, .2, .14), (.85, .8, .7), .3)
    c.mats["keratin"] = keratin_material("claw_" + c.id, (.03, .025, .03), (.3, .26, .24), .3)
    c.mats["eye"] = eye_material("eye_" + c.id, glow, False, glow)
    c.mats["crystal"] = eye_material("crystal_" + c.id, glow, False, glow)


def new_boss(bid, length):
    c = Creature(bid, length, budget=3.0)
    c.whole = True
    c.single = "torso"
    c.out_dir = BOSS_DIR
    return c


def finish_boss(c):
    c.joints = {}                     # whole creature: nothing is cut
    c.build(displace=1.2)
    c.finish_slot("torso")
    with open(os.path.join(BOSS_DIR, c.id + ".json"), "w", encoding="utf-8") as f:
        json.dump(dict(id=c.id, kind="boss", length=c.L, lum=round(c.lum.get("torso", .3), 4),
                       uvm=round(c.uvm.get("torso", 1.0), 5), bones=sorted(c.bones)), f)
    return c


def rename_bone(c, old, new):
    """head(prefix='l') names bones 'lhead'/'ljaw'; the rig expects 'headl'/'jawl' (extra heads)."""
    if old not in c.bones:
        return
    c.bones[new] = c.bones.pop(old)
    c.bones = {n: (h, t, new if par == old else par) for n, (h, t, par) in c.bones.items()}
    c.parts = [(o, new if b == old else b, sl) for o, b, sl in c.parts]
    for r in c.teeth_req:
        if r.get("bone") == old:
            r["bone"] = new


def eyes_cluster(c, P, pairs, r, bone="head"):
    """Rows of small glowing eyes along the skull (alien look)."""
    for i, (a, b, s) in enumerate(pairs):
        for sd in (1, -1):
            ec = P(a, b, s * sd)
            c.blob(ec, (r * 1.1,) * 3, neg=True, stiff=2.0)
            c.eye(ec, r, Vector((s * sd, -.6, .25)), bone=bone)


# ───────────────────────────── 1. 재앙의 사냥꾼 — six-legged stalker ─────────────────────────────
def boss_ravager():
    k = 4.0
    c = new_boss("boss_ravager", 6.4)
    boss_mats(c, (.05, .045, .05), (.13, .1, .09), (.3, .08, .04), (1.0, .38, .08))
    body = KR([(0, -.55, .66, .12, .13), (0, -.38, .67, .15, .16), (0, -.15, .68, .13, .13), (0, .1, .68, .12, .12), (0, .28, .66, .1, .1)], k)
    c.tube(body)
    for s in (1, -1):
        c.blob(V3((.09 * s, -.35, .75), k), V3((.05, .16, .05), k), stiff=1.5)          # shoulder masses
        c.blob(V3((.08 * s, .05, .72), k), V3((.05, .14, .05), k), stiff=1.5)
    neck = KR([(0, -.55, .7, .1, .11), (0, -.72, .79, .08, .09), (0, -.86, .83, .07, .08)], k)
    c.tube(neck)
    info = c.head(neck[-1][:3], .5 * k, .085 * k, .07 * k, .05 * k, .035 * k, None, fwd=(0, -1, -.15), open_deg=20, teeth=16,
                  tooth=.032 * k, eye_r=0, brow=1.6, cheek=1.2, snout_taper=.5)
    eyes_cluster(c, info["P"], [(.3, .55, .6), (.4, .45, .55), (.5, .35, .48)], .009 * k)
    P = info["P"]
    for s in (1, -1):                                                                     # side mandibles
        c.spike(P(.55, -1.2, .9 * s), P(1.0, -1.6, .35 * s), .018 * k, bend=V3((.03 * s, 0, 0), k), bone="jaw", name="mandible")
    tail = KR([(0, .28, .66, .09, .09), (0, .6, .62, .06, .06), (0, .95, .54, .035, .035), (0, 1.3, .5, .02, .02)], k)
    c.tube(tail)
    tp = Vector(tail[-1][:3])
    c.spike(tp - Vector((0, .05 * k, 0)), tp + Vector((0, .3 * k, .05 * k)), .04 * k, flat=.3, bone="tail_5", name="blade")
    for i in range(9):                                                                    # dorsal armour + spines
        u = i / 8
        y = -.5 + u * .75
        c.plate(V3((0, y, .79 - .02 * abs(u - .4)), k), V3((.085, .07, .03), k), (-8, 0, 0), thick=.35, curl=.6)
        c.spike(V3((0, y, .8), k), V3((0, y + .05, .92 - .05 * abs(u - .4)), k), .016 * k, name="spine")
    c.spine(body)
    c.neck_joint(neck, .3, tuple(P(.9)))
    c.tail_joint(tail, .1)
    toe = dict(toes=3, toe_len=.06 * k, toe_r=.012 * k, claw=.05 * k, spread=50)
    for key, y in (("F", -.4), ("M", -.12), ("B", .16)):
        rows = KR([(.1, y, .64, .06, .07), (.34, y - .05, .78, .045, .05), (.44, y - .03, .28, .03, .032), (.46, y - .07, .02, .036, .02)], k)
        c.leg(key + "L", rows, None, foot_dir=(.3, -1, 0), muscle=.9, **toe)
        c.leg(key + "R", [mirror(r) for r in rows], None, foot_dir=(-.3, -1, 0), muscle=.9, **toe)
    return finish_boss(c)


# ───────────────────────────── 2. 철갑 거신 — crystal-backed colossus ─────────────────────────────
def boss_colossus():
    k = 5.2
    c = new_boss("boss_colossus", 8.0)
    boss_mats(c, (.07, .075, .08), (.15, .15, .15), (.05, .25, .3), (.2, .85, 1.0), plates=.07)
    H = .6
    body = KR([(0, -.5, H + .03, .2, .2), (0, -.3, H + .05, .24, .24), (0, -.05, H + .04, .23, .22), (0, .2, H + .02, .21, .2), (0, .32, H, .16, .16)], k)
    c.tube(body)
    c.blob(V3((0, -.25, H + .22), k), V3((.18, .28, .12), k), stiff=1.4)                 # hump
    c.blob(V3((0, -.1, H - .15), k), V3((.2, .25, .1), k), stiff=1.4)                    # belly
    neck = KR([(0, -.5, H + .06, .15, .16), (0, -.62, H + .05, .13, .13), (0, -.7, H + .03, .12, .12)], k)
    c.tube(neck)
    info = c.head(neck[-1][:3], .42 * k, .12 * k, .12 * k, .085 * k, .07 * k, None, fwd=(0, -1, -.55), open_deg=6, teeth=10,
                  tooth=.02 * k, eye_r=.012 * k, eye_at=(.3, .8, .45), brow=1.8, cheek=1.5, snout_taper=.15, skull_up=.3)
    P = info["P"]
    for s in (1, -1):                                                                     # forward tusks
        b = P(.75, -.9, .5 * s)
        c.spike(b, b + Vector((.1 * s, -.45, .15)) * k * .55, .04 * k, bend=Vector((.04 * s, -.05, -.06)) * k * .55, bone="head",
                name="tusk", mat=c.mats["tooth"])
    c.spike(P(.85, .6), P(1.0, 2.6), .06 * k, bone="head", name="horn", mat=c.mats["crystal"], segs=6, rings=4)
    rng = random.Random(3)
    for i in range(16):                                                                   # crystal growths on the back
        x, y = rng.uniform(-.15, .15), rng.uniform(-.42, .25)
        zz = H + .3 - abs(x) * .6 - abs(y + .1) * .25
        nrm = Vector((x * 2.5, (y + .1) * .5, 1)).normalized()
        ln = rng.uniform(.12, .26)
        b = Vector((x, y, zz)) * k
        c.spike(b - nrm * .03 * k, b + nrm * ln * k, rng.uniform(.03, .05) * k, bone="spine_1", name="crystal", mat=c.mats["crystal"],
                segs=6, rings=3)
    tail = KR([(0, .32, H, .12, .12), (0, .55, H - .08, .08, .08), (0, .78, H - .16, .06, .06), (0, .95, H - .2, .05, .05)], k)
    c.tube(tail)
    c.blob(Vector(tail[-1][:3]) + Vector((0, .04 * k, 0)), V3((.12, .13, .09), k), stiff=1.8)
    c.spine(body)
    c.neck_joint(neck, .3, tuple(P(.9)))
    c.tail_joint(tail, .12)
    toe = dict(toes=4, toe_len=.04 * k, toe_r=.028 * k, claw=.03 * k, spread=70)
    for key, y in (("F", -.36), ("B", .18)):
        rows = KR([(.17, y, H - .02, .12, .13), (.2, y + .02, .36, .09, .09), (.2, y, .13, .08, .08), (.2, y - .02, .04, .1, .04)], k)
        c.leg(key + "L", rows, None, foot_dir=(.2, -1, 0), muscle=1.3, **toe)
        c.leg(key + "R", [mirror(r) for r in rows], None, foot_dir=(-.2, -1, 0), muscle=1.3, **toe)
    return finish_boss(c)


# ───────────────────────────── 3. 심연의 촉수왕 — tentacled horror ─────────────────────────────
def boss_abyss():
    k = 4.2
    c = new_boss("boss_abyss", 6.0)
    boss_mats(c, (.06, .03, .07), (.14, .08, .12), (.35, .05, .3), (1.0, .2, .8), plates=.0, extra=dict(wart_size=.012 * 4.2, wart_bump=2.0))
    H = .7
    body = KR([(0, -.3, H + .05, .2, .2), (0, -.12, H + .1, .27, .26), (0, .08, H + .12, .28, .27), (0, .25, H + .1, .22, .22), (0, .38, H + .05, .12, .12)], k)
    c.tube(body)
    for i in range(10):                                                                   # pulsing sacs
        a = i * 2.4
        c.blob(V3((math.cos(a) * .2, .05 + math.sin(a) * .15, H + .28), k), V3((.07, .07, .06), k), stiff=1.6)
    neck = KR([(0, -.3, H + .05, .16, .15), (0, -.42, H + .02, .14, .13), (0, -.5, H, .13, .12)], k)
    c.tube(neck)
    info = c.head(neck[-1][:3], .26 * k, .13 * k, .1 * k, .11 * k, .06 * k, None, fwd=(0, -1, -.2), open_deg=28, teeth=14, tooth=.03 * k,
                  eye_r=0, brow=1.0, cheek=.8, jaw_h=.9, snout_taper=.05)
    eyes_cluster(c, info["P"], [(.2, .7, .55), (.3, .85, .35), (.38, .6, .7), (.45, .9, .15), (.15, .45, .8)], .012 * k)
    P = info["P"]
    for s in (1, -1):                                                                     # hooked grasping arms
        b = V3((.2 * s, -.32, H + .12), k)
        c.tube([(*b, .05 * k, .05 * k), (*V3((.38 * s, -.5, H + .25), k), .04 * k, .04 * k), (*V3((.42 * s, -.75, H + .1), k), .03 * k, .03 * k)],
               up=(0, 0, 1))
        c.spike(V3((.42 * s, -.75, H + .1), k), V3((.36 * s, -.88, H - .08), k), .03 * k, bend=V3((0, -.06, .04), k), name="hook")
    tail = KR([(0, .38, H + .05, .1, .1), (0, .6, H - .05, .07, .07), (0, .85, H - .2, .045, .045), (0, 1.05, H - .32, .02, .02)], k)
    c.tube(tail)
    c.spine(body)
    c.neck_joint(neck, .3, tuple(P(.9)))
    c.tail_joint(tail, .1)
    for key, y in (("F", -.18), ("M", .05), ("B", .28)):
        rows = KR([(.16, y, H - .05, .085, .085), (.32, y - .04, H - .3, .075, .07), (.45, y - .08, .1, .06, .05), (.6, y - .14, .05, .045, .04),
                  (.78, y - .2, .045, .034, .03), (.92, y - .2, .05, .024, .022), (.98, y - .12, .08, .016, .015), (.94, y - .07, .11, .01, .01)], k)
        c.tentacle(key + "L", rows)
        c.tentacle(key + "R", [mirror(r) for r in rows])
    return finish_boss(c)


# ───────────────────────────── 4. 침략자 여왕 — three-headed winged queen (final) ─────────────────────────────
def boss_queen():
    k = 5.5
    c = new_boss("boss_queen", 9.0)
    boss_mats(c, (.06, .045, .03), (.16, .12, .08), (.45, .3, .08), (1.0, .15, .1), plates=.06)
    c.mats["membrane"] = skin_material("wing_" + c.id, dict(dorsal=(.09, .05, .04), ventral=(.25, .1, .07), accent=(.5, .1, .05),
                                                            pattern="spots", pattern_scale=c.L * .02, wrinkle=.8, rough=.5,
                                                            glow=(1.0, .15, .1), glow_amount=.4, tint=0.0), c.L)
    H = .62
    body = KR([(0, -.5, H + .04, .15, .16), (0, -.32, H + .06, .18, .19), (0, -.08, H + .05, .16, .16), (0, .16, H + .03, .14, .14), (0, .3, H, .11, .11)], k)
    c.tube(body)
    c.blob(V3((0, -.32, H - .08), k), V3((.14, .16, .12), k), stiff=1.5)
    necks = {"": (0, 0), "l": (.1, 25), "r": (-.1, -25)}
    heads = {}
    for sfx, (x0, yaw) in necks.items():
        d = Vector((math.sin(math.radians(yaw)), -math.cos(math.radians(yaw)), 0))
        base = Vector((x0, -.5, H + .08))
        pts = [base, base + d * .16 + Vector((0, 0, .12)), base + d * .3 + Vector((0, 0, .26)), base + d * .4 + Vector((0, 0, .32))]
        neck = [(*(p * k), (.09 - .012 * i) * k, (.095 - .012 * i) * k) for i, p in enumerate(pts)]
        c.tube(neck)
        fwd = (d.x, d.y, -.2)
        info = c.head(neck[-1][:3], .36 * k, .075 * k, .07 * k, .045 * k, .035 * k, None, fwd=fwd, open_deg=14, teeth=12, tooth=.02 * k,
                      eye_r=.011 * k, eye_at=(.28, .75, .5), brow=1.7, cheek=1.1, snout_taper=.55, prefix=sfx)
        P = info["P"]
        hn = "head" + sfx
        for s in (1, -1):                                                                 # crown of horns
            for j in range(3):
                c.spike(P(.05 - j * .08, .9, .5 * s), P(-.25 - j * .1, 2.4 - j * .3, (.75 + j * .1) * s), (.018 - j * .003) * k,
                        bend=V3((0, .03, .02), k), bone=sfx + "head", name="horn", mat=c.mats["crystal"] if j == 0 else c.mats["keratin"])
        if sfx:
            rename_bone(c, sfx + "head", hn)
            rename_bone(c, sfx + "jaw", "jaw" + sfx)
        nb = "neck" + sfx
        c.chain_bones(nb, [p * k for p in pts], 3, "spine_2")
        hb = c.bones[hn]
        c.bones[hn] = (hb[0], hb[1], f"{nb}_2")
        heads[sfx] = info
    tail = KR([(0, .3, H, .1, .1), (0, .6, H - .06, .07, .07), (0, .95, H - .16, .045, .045), (0, 1.3, H - .24, .025, .025), (.05, 1.55, H - .28, .01, .01)], k)
    c.tube(tail)
    tp = Vector(tail[-1][:3])
    c.spike(tp, tp + Vector((0, .25 * k, .04 * k)), .035 * k, flat=.35, bone="tail_5", name="blade", mat=c.mats["crystal"])
    for i in range(8):
        y = -.42 + i * .1
        c.spike(V3((0, y, H + .18 - .01 * abs(i - 3)), k), V3((0, y + .06, H + .32 - .02 * abs(i - 3)), k), .022 * k, name="spine")
    c.spine(body)
    c.tail_joint(tail, .1)
    toe = dict(toes=3, toe_len=.07 * k, toe_r=.014 * k, claw=.055 * k, spread=50)
    for key, y in (("F", -.36), ("B", .16)):
        rows = KR([(.12, y, H - .02, .08, .1), (.16, y - .12, .38, .055, .06), (.15, y + .05, .15, .035, .035), (.15, y - .02, .025, .042, .022)], k)
        c.leg(key + "L", rows, None, foot_dir=(.2, -1, 0), muscle=1.2, **toe)
        c.leg(key + "R", [mirror(r) for r in rows], None, foot_dir=(-.2, -1, 0), muscle=1.2, **toe)
    # membrane wings from the shoulders, raised and half spread, with bony finger rays
    for s in (1, -1):
        root = Vector((.12 * s, -.3, H + .14)) * k
        rays = 5

        def F(u, v, s=s, root=root):
            a = math.radians(10 + 75 * u)
            ln = (1.05 - .45 * u) * k
            tip = root + Vector((math.cos(a) * s * .9, math.sin(a) * .55, .55 - .45 * u)).normalized() * ln
            arm = root + Vector((s * .55, -.05, .35)) * k * .9
            edge = arm.lerp(tip, u * .9 + .1)
            p = root.lerp(edge, v)
            p.z -= math.sin(math.pi * v) * .06 * k * (1 - u * .5)
            return p
        sheet(c, F, 28, 12, .012 * k, c.mats["membrane"], "wing")
        for j in range(rays):
            u = j / (rays - 1)
            sweep(c, [tuple(F(u, v)) for v in (0, .35, .7, 1.0)], .022 * k * (1 - .4 * u), r1=.004 * k, mat=c.mats["keratin"],
                  segs=8, rings=20, name="wingbone")
    return finish_boss(c)


def bind_last(c, bone):
    """Rigidly bind the part just created to a given bone (wings / fins that flap from their root)."""
    ob, _, sl = c.parts[-1]
    c.parts[-1] = (ob, bone, sl)


# ───────────────────────────── DLC 1. 심해의 군주 — deep-sea leviathan (fin monsters only) ─────────────────────────────
def boss_leviathan():
    k = 5.4
    c = new_boss("boss_leviathan", 14.0)
    boss_mats(c, (.015, .03, .045), (.16, .19, .2), (.03, .14, .18), (.1, 1.0, .8), plates=.0,
              extra=dict(pattern="spots", pattern_scale=14.0 * .015))
    c.mats["fin"] = skin_material("fin_" + c.id, dict(dorsal=(.02, .04, .06), ventral=(.08, .14, .16), accent=(.05, .4, .4),
                                                      pattern="spots", pattern_scale=c.L * .01, wrinkle=.5, rough=.35,
                                                      glow=(.1, 1.0, .8), glow_amount=.5, tint=0.0), c.L)
    H = .3
    body = KR([(0, -.6, H, .13, .15), (0, -.35, H + .02, .17, .19), (0, -.05, H + .02, .18, .19), (0, .25, H, .15, .16), (0, .5, H - .01, .11, .12)], k)
    c.tube(body)
    neck = KR([(0, -.6, H, .13, .15), (0, -.72, H + .01, .12, .13), (0, -.8, H + .01, .11, .12)], k)
    c.tube(neck)
    info = c.head(neck[-1][:3], .44 * k, .13 * k, .1 * k, .1 * k, .05 * k, None, fwd=(0, -1, -.05), open_deg=32, teeth=26, tooth=.036 * k,
                  eye_r=0, brow=1.2, cheek=.9, jaw_h=1.0, snout_taper=.6)
    P = info["P"]
    eyes_cluster(c, P, [(.25, .6, .7), (.33, .5, .62)], .012 * k)
    # glowing lure on a stalk from the forehead
    st, tip = P(.35, 1.0), P(1.25, 2.6)
    c.spike(st, tip, .02 * k, bend=V3((0, -.05, .12), k), bone="head", name="lure_stalk", mat=c.mats["keratin"], segs=8, rings=12)
    c.eye(tip, .04 * k, Vector((0, -1, .3)), bone="head", mat=c.mats["crystal"])
    tail = KR([(0, .5, H - .01, .11, .12), (0, .8, H - .02, .08, .085), (0, 1.1, H - .03, .055, .06), (0, 1.4, H - .03, .035, .04), (0, 1.65, H - .03, .02, .025)], k)
    c.tube(tail)
    c.spine(body)
    c.neck_joint(neck, .3, tuple(P(.9)))
    c.tail_joint(tail, .08)
    # photophores along both flanks
    for i in range(14):
        y = -.5 + i * .14
        zz = H - .02 - .002 * i
        rw = .17 if y < .25 else max(.03, .15 - (y - .25) * .25)
        for sd in (1, -1):
            b = Vector(V3((sd * rw * .92, y, zz), k))
            c.spike(b, b + Vector((sd * .015, 0, 0)) * k, .009 * k, bone=None, name="photophore", mat=c.mats["crystal"], segs=6, rings=2)
    # pectoral fins (bones finl_0 / finr_0 so they can paddle)
    for sd, nm in ((1, "finl"), (-1, "finr")):
        root = Vector((.15 * sd, -.38, H - .06)) * k

        def F(u, v, sd=sd, root=root):
            span = (.85 - .25 * v) * k
            lead = root + Vector((sd * .9, .25, -.12)).normalized() * span * u
            p = lead + Vector((0, .4 * v * (1 - .45 * u), .02 * math.sin(math.pi * u))) * k
            return p
        c.chain_bones(nm, [root, root + Vector((sd * .5, .15, -.07)) * k], 1, "spine_2")
        sheet(c, F, 16, 8, .012 * k, c.mats["fin"], "pec_fin")
        bind_last(c, nm + "_0")
    # dorsal sail in segments (each follows its own bone) and a crescent tail fluke
    for j in range(7):
        y0, y1 = -.3 + j * .2, -.1 + j * .2
        zb = H + (.17 if y0 < .3 else max(.05, .16 - (y0 - .3) * .3))

        def D(u, v, y0=y0, y1=y1, zb=zb, j=j):
            y = y0 + (y1 - y0) * u
            hgt = (.2 - .02 * j) * math.sin(math.pi * (.15 + .7 * u)) + .02
            return Vector((0, y + .06 * v, zb + hgt * v - .02)) * k
        sheet(c, D, 8, 6, .01 * k, c.mats["fin"], "dorsal")
    tp = Vector(tail[-1][:3])

    def T(u, v):
        a = (u - .5) * 2
        return tp + Vector((0, (.05 + .22 * abs(a) ** 1.4) * k * (1 - .2 * v) + .02 * k * v, a * .32 * k * (.3 + .7 * v)))
    sheet(c, T, 14, 6, .014 * k, c.mats["fin"], "fluke")
    bind_last(c, "tail_5")
    return finish_boss(c)


# ───────────────────────────── DLC 2. 폭풍의 날개 — storm wyvern (winged monsters only) ─────────────────────────────
def boss_stormwing():
    k = 5.0
    c = new_boss("boss_stormwing", 10.0)
    boss_mats(c, (.035, .04, .055), (.2, .2, .23), (.1, .2, .42), (.4, .7, 1.0), plates=.04)
    c.mats["membrane"] = skin_material("wing_" + c.id, dict(dorsal=(.05, .055, .075), ventral=(.16, .18, .24), accent=(.15, .3, .6),
                                                            pattern="spots", pattern_scale=c.L * .015, wrinkle=.8, rough=.5,
                                                            glow=(.4, .7, 1.0), glow_amount=.45, tint=0.0), c.L)
    H = .62
    body = KR([(0, -.35, H + .06, .11, .13), (0, -.18, H + .06, .13, .15), (0, .02, H + .04, .12, .13), (0, .2, H + .01, .09, .1)], k)
    c.tube(body)
    c.blob(V3((0, -.22, H + .02), k), V3((.12, .14, .1), k), stiff=1.5)                    # flight muscles
    neck = KR([(0, -.35, H + .08, .08, .09), (0, -.48, H + .15, .062, .066), (0, -.6, H + .2, .052, .056), (0, -.7, H + .23, .046, .05)], k)
    c.tube(neck)
    info = c.head(neck[-1][:3], .27 * k, .055 * k, .05 * k, .032 * k, .022 * k, None, fwd=(0, -1, -.3), open_deg=9, teeth=14, tooth=.018 * k,
                  eye_r=.009 * k, eye_at=(.32, .72, .55), brow=2.0, cheek=1.2, snout_taper=.5)
    P = info["P"]
    for sd in (1, -1):                                                                    # crystal crest swept back
        for j in range(3):
            c.spike(P(.1 - j * .1, .9, .4 * sd), P(-.4 - j * .15, 1.8 - j * .3, (.7 + j * .1) * sd), (.016 - j * .003) * k,
                    bend=V3((0, .03, .02), k), bone="head", name="crest", mat=c.mats["crystal"] if j == 0 else c.mats["keratin"])
    tail = KR([(0, .2, H + .01, .08, .09), (0, .5, H - .02, .05, .055), (0, .85, H - .04, .03, .032), (0, 1.2, H - .05, .018, .02), (0, 1.45, H - .05, .01, .01)], k)
    c.tube(tail)
    tp = Vector(tail[-1][:3])
    for sd in (1, -1):                                                                    # tail vanes
        c.spike(tp - Vector((0, .1 * k, 0)), tp + Vector((sd * .12, .05, 0)) * k, .03 * k, flat=.25, bone="tail_5", name="vane", mat=c.mats["crystal"])
    for i in range(7):
        y = -.32 + i * .09
        c.spike(V3((0, y, H + .17), k), V3((0, y + .05, H + .26), k), .014 * k, name="spine", mat=c.mats["crystal"] if i % 2 else c.mats["keratin"])
    c.spine(body)
    c.neck_joint(neck, .3, tuple(P(.9)))
    c.tail_joint(tail, .1)
    toe = dict(toes=3, toe_len=.08 * k, toe_r=.014 * k, claw=.06 * k, spread=55)
    rows = KR([(.1, .08, H - .02, .07, .08), (.14, -.04, .36, .05, .055), (.13, .1, .14, .03, .032), (.13, .03, .025, .04, .02)], k)
    c.leg("BL", rows, None, foot_dir=(.2, -1, 0), muscle=1.2, **toe)
    c.leg("BR", [mirror(r) for r in rows], None, foot_dir=(-.2, -1, 0), muscle=1.2, **toe)
    # great membrane wings on their own shoulder bones (wingl_0 / wingr_0) so they flap
    for sd, nm in ((1, "wingl"), (-1, "wingr")):
        root = Vector((.1 * sd, -.22, H + .12)) * k
        arm = root + Vector((sd * .62, -.06, .14)) * k

        def F(u, v, sd=sd, root=root, arm=arm):
            a = math.radians(8 + 80 * u)
            ln = (1.55 - .6 * u) * k
            tip = root + Vector((math.cos(a) * sd, math.sin(a) * .6, .22 - .3 * u)).normalized() * ln
            edge = arm.lerp(tip, u * .9 + .1)
            p = root.lerp(edge, v)
            p.z -= math.sin(math.pi * v) * .05 * k * (1 - u * .5)
            return p
        c.chain_bones(nm, [root, arm], 1, "spine_2")
        sheet(c, F, 30, 12, .012 * k, c.mats["membrane"], "wing")
        bind_last(c, nm + "_0")
        for j in range(5):
            u = j / 4
            sweep(c, [tuple(F(u, v)) for v in (0, .35, .7, 1.0)], .022 * k * (1 - .4 * u), r1=.004 * k, mat=c.mats["keratin"],
                  segs=8, rings=20, name="wingbone")
            bind_last(c, nm + "_0")
    return finish_boss(c)


BOSSES = {f.__name__: f for f in (boss_ravager, boss_colossus, boss_abyss, boss_queen, boss_leviathan, boss_stormwing)}
