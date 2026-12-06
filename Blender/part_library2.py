"""Monster Fusion part library, expansion 2 (loaded after part_library.py, same namespace).

New parts for the existing gene kinds (heads, legs, tails, horns, tusks, frills, backs, fins, skins) and new
torsos (two-legged and four-legged), and two new gene kinds mounted on virtual sockets by MonsterFactory
(the third new kind, the tongue, has no mesh: it is drawn in battle):
  shell_*    carapace over the middle of the back — back frame: Z up, -Y forward
  antenna_*  a pair on top of the skull — Z up (out), -Y forward
Blender convention: creature faces -Y, Z up, feet on Z=0."""
import math
from mathutils import Vector

SHELL_K = dict(base=(.16, .13, .08), tip=(.5, .42, .26))


def _rgb_shell(c, name, base, tip, rough=.45):
    c.mats[name] = keratin_material(name + "_" + c.id, base, tip, rough)
    return c.mats[name]


# ═══════════════════════════════════════ torsos ═══════════════════════════════════════
def _rot(p, piv, a):
    """Pitch a point about the X axis through piv; positive a raises the front (-Y) end."""
    y, z = p[1] - piv[1], p[2] - piv[2]
    return (p[0], piv[1] + y * math.cos(a) + z * math.sin(a), piv[2] - y * math.sin(a) + z * math.cos(a)) + tuple(p[3:])


def biped_torso(pid, bulk=1.0, deep=1.0, long=1.0, tilt=0.0, belly=0.0):
    """Two-legged body: the hips (and the only leg pair) under the centre of mass, the body pitched up by `tilt`
    degrees (0 = horizontal, balanced by the tail like a theropod; ~60 = upright like a standing bear).
    No front-leg rings: MonsterFactory then attaches only the hind legs."""
    c = Creature(pid, 1.6)
    c.single = "torso"
    kit_mats(c)
    H = .66
    a = math.radians(tilt)
    piv = (0, .06 * long, H)
    raw = [(0, -.42, .05, .12, .13), (0, -.26, .03, .15, .17), (0, -.06, .0, .15, .17), (0, .1, -.01, .14, .15), (0, .24, -.02, .1, .1)]
    body = [_rot((x, y * long, H + z * deep, rw * bulk, rh * deep), piv, a) for x, y, z, rw, rh in raw]
    c.tube(body)
    R = lambda p: _rot(p, piv, a)
    for s in (1, -1):
        c.blob(R((.1 * bulk * s, -.2 * long, H - .02 * deep)), (.045 * bulk, .14 * long, .1 * deep), stiff=1.4)     # rib cage
        c.blob(R((.1 * bulk * s, .07 * long, H - .04 * deep)), (.075 * bulk, .11 * long, .11 * deep), stiff=1.5)    # thigh muscles
    c.blob(R((0, -.34 * long, H - .08 * deep)), (.12 * bulk, .12 * long, .1 * deep), stiff=1.5)                       # chest
    if belly:
        c.blob(R((0, -.1 * long, H - .1 * deep)), (.13 * bulk * belly, .18 * long, .1 * deep * belly), stiff=1.4)
    c.spine(body)
    # neck: always forward and up out of the front of the body, whatever the tilt
    f0 = Vector(body[0][:3])
    nd = Vector((0, -1, .55 + .3 * math.sin(a))).normalized()
    nr = [(*f0, .11 * bulk, .12 * deep), (*(f0 + nd * .13), .09 * bulk, .1 * deep), (*(f0 + nd * .23), .08 * bulk, .09 * deep)]
    c.stub("head", "head", nr, .42, "chest", "neck_root", "neck_0")
    # tail: back and slightly down out of the rump
    b0 = Vector(body[-1][:3])
    td = Vector((0, 1, -.15 - .6 * math.sin(a))).normalized()
    tr = [(*b0, .09 * bulk, .09 * deep), (*(b0 + td * .15), .07 * bulk, .07 * deep), (*(b0 + td * .25), .055 * bulk, .055 * deep)]
    c.stub("tail", "tail", tr, .4, "hips", "tail_root", "tail_0")
    # the one leg pair, straight down under the hips
    hip = Vector(piv)
    bot = hip.z - .12 * deep
    r = .075 * min(bulk, deep) ** .8
    rows = [(.1 * bulk, hip.y, bot + .1 * deep, r, r * 1.1), (.14 * bulk, hip.y, bot - .04, r * .8, r * .85), (.15 * bulk, hip.y, bot - .14, r * .65, r * .7)]
    for sd, rr in (("L", rows), ("R", [mirror(q) for q in rows])):
        c.stub(f"hind_{sd}", "hind", rr, .55, "hips", f"leg_B{sd}_root", f"leg_B{sd}_0", up=(0, -1, 0), side=sd, tube_up=(0, -1, 0))
    # back row along the (pitched) spine: rays come in along the back normal; flank fins on the chest
    n = 7
    bn = Vector(_rot((0, 0, 1), (0, 0, 0), a)[:3]).normalized()
    sn = c.spine_n
    for i in range(n):
        y = (-.4 + .6 * i / (n - 1)) * long
        p = Vector(R((0, y, H))[:3])
        rw = min(body, key=lambda q: (Vector(q[:3]) - p).length)[3]
        k = min(sn - 1, max(0, int((.24 * long - y) / (.66 * long) * sn)))
        c.socket(f"back_{i}", p + bn * 1.0, -bn, f"spine_{k}", size=rw, spacing=.6 * long / (n - 1))
    yfin = -.27 * long
    pf = Vector(R((0, yfin, H))[:3])
    rw = min(body, key=lambda q: (Vector(q[:3]) - pf).length)[3]
    c.socket("fin_L", (1.5, pf.y, pf.z), (-1, 0, 0), f"spine_{sn - 1}", size=rw)
    c.socket("fin_R", (-1.5, pf.y, pf.z), (1, 0, 0), f"spine_{sn - 1}", size=rw, mirror=True)
    return c


def torso_raptor():
    return biped_torso("torso_raptor", bulk=.85, deep=1.0, long=1.0, tilt=4)


def torso_upright():
    return biped_torso("torso_upright", bulk=1.25, deep=1.15, long=.95, tilt=58, belly=1.0)


def torso_hound():
    """Deep-chested, wasp-waisted runner."""
    c = quad_torso("torso_hound", bulk=.8, deep=1.15, long=1.2)
    H = .56
    c.blob((0, .02 * 1.2, H - .21 * 1.15), (.15, .15, .07), neg=True, stiff=1.6)        # tucked belly
    c.blob((0, -.36 * 1.2, H - .13 * 1.15), (.1, .12, .12), stiff=1.5)                  # deep brisket
    return c


def torso_low():
    """Broad, flat crawling body."""
    return quad_torso("torso_low", bulk=1.3, deep=.7, long=1.3, belly=1.2)


# ═══════════════════════════════════════ heads ═══════════════════════════════════════
def head_raptor():
    """Long narrow theropod snout with recurved teeth."""
    def crest(c, info):
        P = info["P"]
        for k in range(3):
            c.blob(P(.15 - k * .1, 1.05, 0), (.008, .03, .02), stiff=2.0)
    return head_kit("head_raptor", dict(L=.42, w=.07, h=.07, sw=.042, sh=.034, fwd=(0, -1, -.12), open_deg=8, teeth=16, tooth=.02,
                                        eye_r=.015, eye_at=(.24, .78, .6), brow=1.2, cheek=1.0, jaw_h=.75, nostril=True, snout_taper=.6),
                    iris=(.95, .7, .1), slit=True, extra=crest)


def head_bat():
    """Bat head: huge ears, a leaf-shaped nose, short muzzle with long fangs."""
    def ears(c, info):
        P = info["P"]
        for s in (1, -1):
            c.blob(P(-.05, 1.6, .75 * s), (.03, .022, .09), (0, 30 * s, 0), stiff=2.2)
            c.blob(P(-.02, 1.6, .7 * s), (.02, .03, .06), (0, 30 * s, 0), neg=True, stiff=2.6)   # ear hollow
        c.blob(P(1.0, .35), (.025, .01, .03), stiff=2.2)                                        # nose leaf
    return head_kit("head_bat", dict(L=.2, w=.11, h=.1, sw=.06, sh=.042, fwd=(0, -1, -.3), open_deg=12, teeth=6, tooth=.032,
                                     eye_r=.011, eye_at=(.35, .65, .45), brow=.8, cheek=1.0, jaw_h=.7, nostril=True, snout_taper=.25,
                                     skull_up=.25),
                    iris=(.15, .08, .05), slit=False, extra=ears)


def head_ape():
    """Great-ape head: heavy brow ridge, short flat face, sagittal crest."""
    def crest(c, info):
        P = info["P"]
        c.blob(P(.0, 1.25, 0), (.08, .02, .045), stiff=1.8)
        for s in (1, -1):
            c.blob(P(.85, .2, .35 * s), (.01, .014, .012), neg=True, stiff=2.5)                # wide flat nostrils
    return head_kit("head_ape", dict(L=.24, w=.12, h=.12, sw=.08, sh=.06, fwd=(0, -1, -.15), open_deg=4, teeth=8, tooth=.026,
                                     eye_r=.013, eye_at=(.42, .5, .45), brow=2.0, cheek=1.2, jaw_h=.85, nostril=False, snout_taper=.1,
                                     skull_up=.35),
                    iris=(.3, .17, .07), slit=False, extra=crest)


def head_chameleon():
    """Chameleon head: tall helmet-like casque, turret eyes, downturned mouth."""
    def casque(c, info):
        P = info["P"]
        c.blob(P(-.05, 1.45, 0), (.03, .1, .08), (25, 0, 0), stiff=1.8)
        c.blob(P(.2, 1.0, 0), (.025, .08, .05), stiff=1.8)
        for s in (1, -1):
            c.blob(P(.27, .55, .8 * s), (.03, .03, .03), stiff=2.0)                            # eye turrets
    return head_kit("head_chameleon", dict(L=.3, w=.09, h=.09, sw=.05, sh=.04, fwd=(0, -1, -.15), open_deg=2, teeth=0,
                                           eye_r=.022, eye_at=(.27, .9, .6), brow=.8, cheek=1.0, jaw_h=.7, nostril=True, snout_taper=.5),
                    iris=(.95, .55, .1), slit=False, extra=casque)


def head_viper():
    """Flat triangular pit-viper head: wide venom-gland cheeks, two long hinged fangs."""
    def fangs(c, info):
        P = info["P"]
        for s in (1, -1):
            c.spike(P(.84, -.42, .32 * s), P(.88, -1.55, .3 * s), .011, bend=info["f"] * .012, bone="head", name="fang",
                    mat=c.mats["tooth"], segs=8, rings=8)
            c.blob(P(.12, .2, .95 * s), (.065, .05, .04), stiff=1.6)                      # venom glands
            c.blob(P(.45, .95, .55 * s), (.05, .012, .012), neg=True, stiff=2.4)          # heat pits / brow groove
    return head_kit("head_viper", dict(L=.32, w=.12, h=.06, sw=.06, sh=.03, fwd=(0, -1, -.1), open_deg=10, teeth=0, eye_r=.015,
                                       eye_at=(.3, .8, .6), brow=1.5, cheek=1.5, jaw_h=.6, nostril=True, snout_taper=.7),
                    iris=(.9, .75, .1), slit=True, extra=fangs)


def head_boar():
    """Boar head: heavy brow, long wedge snout ending in a flat nose disc, upright ears, bristle ridge."""
    def snout(c, info):
        P, f, u, side = info["P"], info["f"], info["u"], info["side"]
        disc = P(1.02, -.05)
        c.blob(disc, (.062, .016, .05), stiff=1.8)
        for s in (1, -1):
            c.blob(disc - f * .012 + side * s * .022, (.012, .02, .014), neg=True, stiff=2.4)   # nostrils
            c.blob(P(.15, 1.15, .6 * s), (.024, .02, .06), (0, 22 * s, 0), stiff=2.2)        # ears
        for k in range(6):                                                                    # bristle ridge
            c.blob(P(.35 - k * .12, 1.0 + .05 * math.sin(k), 0), (.014, .05, .03), stiff=2.0)
    return head_kit("head_boar", dict(L=.38, w=.11, h=.1, sw=.07, sh=.062, fwd=(0, -1, -.42), open_deg=3, teeth=0, eye_r=.012,
                                      eye_at=(.32, .8, .5), brow=1.3, cheek=1.4, jaw_h=.7, nostril=False, snout_taper=.05, skull_up=.3),
                    iris=(.35, .2, .08), slit=False, extra=snout)


def head_mantis():
    """Triangular praying-mantis head: huge compound eyes on the corners, small mouthparts."""
    def parts(c, info):
        P, f, u, side = info["P"], info["f"], info["u"], info["side"]
        for s in (1, -1):
            c.spike(P(.8, -.5, .4 * s), P(1.15, -.9, .05 * s), .012, bend=side * s * .015, bone="jaw", name="mandible")
            c.blob(P(.1, .9, .3 * s), (.012, .012, .012), stiff=2.0)                            # ocelli bumps
    neck = [(0, -.5, .5, .09, .07), (0, -.58, .52, .075, .06), (0, -.63, .53, .07, .055)]
    return head_kit("head_mantis", dict(L=.17, w=.12, h=.07, sw=.05, sh=.03, fwd=(0, -1, -.55), open_deg=2, teeth=0, eye_r=.036,
                                        eye_at=(.22, .95, .55), brow=.3, cheek=.2, jaw_h=.5, nostril=False, snout_taper=.85),
                    neck=neck, chitin=True, iris=(.25, .35, .12), slit=False, extra=parts)


def head_dragon():
    """Dragon head: long toothy snout, spiked brow ridge and cheek spines, nostril horns."""
    def spines(c, info):
        P, f, u, side = info["P"], info["f"], info["u"], info["side"]
        for s in (1, -1):
            for k in range(4):
                b = P(.26 - k * .1, .85 - k * .08, .5 * s)
                c.spike(b, b - f * (.07 + .015 * k) + u * .03 + side * s * .02, .012 + .002 * k, bone="head", name="spine",
                        mat=c.mats["keratin"], segs=7, rings=6)
            for k in range(2):                                                                    # cheek spines
                b = P(.05 - k * .07, -.35, .9 * s)
                c.spike(b, b - f * .06 + side * s * .04 - u * .01, .01, bone="head", name="spine", mat=c.mats["keratin"], segs=7, rings=6)
            b = P(.92, .55, .3 * s)                                                               # nostril horns
            c.spike(b, b + u * .03 + f * .012, .008, bone="head", name="nose_horn", mat=c.mats["keratin"], segs=6, rings=5)
    return head_kit("head_dragon", dict(L=.46, w=.095, h=.08, sw=.055, sh=.04, fwd=(0, -1, -.1), open_deg=9, teeth=14, tooth=.022,
                                        eye_r=.015, eye_at=(.27, .75, .6), brow=1.7, cheek=1.2, jaw_h=.8, nostril=True, snout_taper=.5,
                                        skull_up=.1),
                    iris=(1.0, .45, .05), slit=True, extra=spines)


# ═══════════════════════════════════════ legs ═══════════════════════════════════════
def leg_hoof():
    """Long slender ungulate leg on a keratin hoof."""
    def hoof(c, sd, rr):
        foot = Vector(rr[3][:3])
        c.spike(foot + Vector((0, -.004, .05)), foot + Vector((0, -.012, -.004)), .036, bone=f"leg_F{sd}_2", name="hoof",
                mat=c.mats["keratin"], segs=14, rings=5, flat=1.1)
    return leg_kit("leg_hoof", [(.11, -.36, .64, .072, .09), (.13, -.47, .42, .042, .05), (.13, -.33, .17, .024, .027),
                                (.13, -.37, .045, .028, .024)],
                   dict(toes=0, toe_len=.03, toe_r=.01, claw=0, spread=0), .66, muscle=1.15, extra=hoof)


def leg_frog():
    """Frog leg: huge thigh, long foot with four webbed toes."""
    def web(c, sd, rr):
        s = 1 if sd == "L" else -1
        foot = Vector(rr[3][:3])
        c.blob(foot + Vector((.03 * s, -.08, -.004)), (.06, .065, .006), (0, 0, 15 * s), stiff=2.0)
    return leg_kit("leg_frog", [(.12, -.33, .42, .095, .1), (.3, -.4, .25, .062, .066), (.3, -.54, .075, .038, .034),
                                (.33, -.6, .022, .048, .02)],
                   dict(toes=4, toe_len=.12, toe_r=.0105, claw=0, spread=85), .44, fdir=(.3, -1, 0), muscle=1.6, extra=web)


def leg_crab():
    """Crab / spider-crab walking leg: spiny chitin segments ending in a sharp point."""
    def point(c, sd, rr):
        s = 1 if sd == "L" else -1
        P = [Vector(r[:3]) for r in rr]
        c.spike(P[2], P[3] + Vector((.01 * s, -.01, -.008)), .02, bone=f"leg_F{sd}_2", name="dactyl", mat=c.mats["keratin"],
                segs=8, rings=8)
        for k in range(4):                                                     # spines on the upper segment
            b = P[0].lerp(P[1], .3 + .17 * k) + Vector((0, 0, .025))
            c.spike(b, b + Vector((.012 * s, .01, .035)), .006, bone=f"leg_F{sd}_0", name="spine", mat=c.mats["keratin"], segs=6, rings=4)
    k = 1.1
    return leg_kit("leg_crab", rows_scale([(.12, -.3, .3, .042, .042), (.38, -.4, .44, .033, .033), (.5, -.5, .14, .024, .024),
                                           (.52, -.54, .02, .016, .012)], k, k, k, k),
                   dict(toes=0, toe_len=.03, toe_r=.008, claw=0, spread=0), .36, chitin=True, fdir=(.4, -1, 0), muscle=.55, extra=point)


# ═══════════════════════════════════════ tails ═══════════════════════════════════════
def tail_rattle():
    """Tapering tail ending in a stack of dry keratin rattle segments."""
    def rattle(c, rows, s, n):
        p, rw, rh, t = c.at(rows, 1.0)
        for k in range(6):
            c.spike(p + t * (.004 + k * .026), p + t * (.03 + k * .026), .028 - .0025 * k, bone=_tail_bone(1.0, s, n), name="rattle",
                    mat=c.mats["bone"], segs=10, rings=3, flat=.75)
    return tail_kit("tail_rattle", [(0, .04, .57, .1, .1), (0, .3, .52, .066, .066), (0, .55, .46, .042, .042), (0, .72, .43, .026, .024)], rattle)


def tail_blade():
    """Long tail ending in a flat, double-edged bone blade."""
    def blade(c, rows, s, n):
        p, rw, rh, t = c.at(rows, 1.0)
        bone = _tail_bone(1.0, s, n)
        c.spike(p - t * .02, p + t * .22, .06, bend=Vector((0, 0, .01)), bone=bone, name="blade", mat=c.mats["bone"], segs=12, rings=10, flat=.14)
        for sd in (1, -1):                                                     # barbs at the base of the blade
            c.spike(p + Vector((sd * .02, 0, 0)), p + Vector((sd * .07, -.03, 0)), .012, bone=bone, name="barb", mat=c.mats["bone"], segs=6, rings=5)
    return tail_kit("tail_blade", [(0, .04, .57, .1, .1), (0, .3, .52, .064, .064), (0, .62, .44, .04, .04), (0, .9, .38, .024, .022),
                                   (0, 1.05, .36, .016, .014)], blade)


def tail_scorpion():
    """Segmented scorpion tail arching up over the back, ending in a venom bulb and a curved sting."""
    def sting(c, rows, s, n):
        for k in range(9):                                                     # segment bulges (one per tail segment)
            p, rw, rh, t = c.at(rows, .2 + k * .085)
            c.blob(p, (rw * 1.12, rw * 1.12, rw * 1.12), stiff=2.2)
        p, rw, rh, t = c.at(rows, 1.0)
        bone = _tail_bone(1.0, s, n)
        c.blob(p + t * .03, (.04, .05, .04), stiff=1.8)                        # venom bulb
        c.spike(p + t * .05, p + t * .06 + Vector((0, -.06, -.1)), .022, bend=Vector((0, .03, -.01)), bone=bone, name="sting",
                mat=c.mats["keratin"], segs=10, rings=10)
    return tail_kit("tail_scorpion", [(0, .04, .57, .1, .1), (0, .26, .63, .075, .075), (0, .42, .8, .062, .06), (0, .47, .99, .052, .05),
                                      (0, .38, 1.14, .045, .043), (0, .22, 1.2, .038, .036)], sting, chitin=True)


# ═══════════════════════════════════════ horns / tusks ═══════════════════════════════════════
def acc_horns_crown():
    """A cluster of three short ridged horns on each side of the crown. Socket frame: Z out, -Y forward, X outward."""
    def build(c):
        main = None
        for dx, dy, ln in ((0, 0, .13), (.035, .045, .1), (-.02, .06, .085)):
            ob = sweep(c, [(dx, dy, -.015), (dx * 1.6, dy * 1.3 + .015, ln * .5), (dx * 2.4, dy * 1.6 + .035, ln)], .024, ridges=8, ridge_amp=.08, flat=.85)
            main = main or ob
        return main
    return acc_kit("acc_horns_crown", 1.0, build, "horn_pair")


def acc_horns_ram():
    """Heavy spiral ram horn curling back and down beside the head."""
    def build(c):
        pts = []
        for i in range(13):
            t = i / 12
            a = t * 1.75 * math.pi
            R = .12 - .055 * t
            pts.append((.03 + .11 * t, R * (1 - math.cos(a)), R * math.sin(a) - .015 * (1 - t)))
        return sweep(c, pts, .045, r1=.012, ridges=26, ridge_amp=.1, flat=.8, rings=80, power=.9)
    return acc_kit("acc_horns_ram", 1.0, build, "horn_pair")


def acc_horns_antler():
    """Branching deer antler: a beam sweeping up and back with forward tines."""
    def build(c):
        beam = [(0, 0, -.015), (.04, .03, .12), (.09, .08, .25), (.15, .1, .37), (.19, .06, .5)]
        main = sweep(c, beam, .024, r1=.008, ridges=10, ridge_amp=.05, rings=50)
        for i, (t, ln) in enumerate(((.18, .1), (.45, .13), (.7, .11), (.88, .08))):
            dense = spline([list(p) + [0, 0] for p in beam], 60)
            b = Vector(dense[int(t * (len(dense) - 1))][:3])
            d = Vector((.02 * (i % 2), -.8, .55)).normalized()
            sweep(c, [tuple(b), tuple(b + d * ln * .5 + Vector((0, 0, .01))), tuple(b + d * ln + Vector((0, .01, .03)))], .012, r1=.003,
                  segs=10, rings=16, name="tine")
        return main
    return acc_kit("acc_horns_antler", 1.0, build, "horn_pair")


def acc_tusks_boar():
    """Short thick boar tusks curving out and up from the jaw. Side socket frame: Z out, -Y forward, X down."""
    return acc_kit("acc_tusks_boar", 1.0, lambda c: sweep(c, [(0, 0, -.02), (.0, -.035, .03), (-.05, -.065, .06), (-.1, -.055, .07)],
                                                           .02, r1=.005, mat=c.mats["ivory"], segs=14, ridges=5, ridge_amp=.04),
                   "tusk_pair")


def acc_fangs_venom():
    """Long needle fangs hanging from the upper jaw."""
    return acc_kit("acc_fangs_venom", 1.0, lambda c: sweep(c, [(0, 0, -.02), (.06, -.012, 0), (.14, -.02, -.006), (.21, -.008, -.012)],
                                                            .01, r1=.0012, mat=c.mats["ivory"], segs=12),
                   "tusk_pair")


# ═══════════════════════════════════════ frills ═══════════════════════════════════════
def acc_frill_mane():
    """Thick mane of coarse strands around the neck. Centre socket frame: Z up, -Y forward, X left."""
    def build(c):
        main = None
        rnd = c.rnd
        for layer in range(2):
            for k in range(22):
                th = math.radians(-115 + 230 * (k + .5 * layer) / 21)
                r0 = .07 + .02 * layer
                b = Vector((math.sin(th) * r0, .0 + .03 * layer, math.cos(th) * r0))
                out = Vector((math.sin(th), 0, math.cos(th)))
                ln = .2 + .08 * rnd.random() - .04 * layer
                p1 = b + out * ln * .35 + Vector((0, ln * .4, 0))
                p2 = b + out * ln * .55 + Vector((0, ln * .85, -ln * .25))
                ob = sweep(c, [tuple(b), tuple(p1), tuple(p2)], .016, r1=.002, mat=c.mats["skin"], segs=6, rings=12, name="mane", flat=.6)
                main = main or ob
        return main
    return acc_kit("acc_frill_mane", 1.0, build, "frill")


def acc_frill_spiked():
    """Small neck frill with long bone spikes radiating past its edge."""
    def build(c):
        th0, th1 = math.radians(-110), math.radians(110)

        def F(u, v):
            th = th0 + (th1 - th0) * u
            r = .07 + .11 * v
            return Vector((math.sin(th) * r, .04 * v ** 1.6 - .01, math.cos(th) * r))
        main = sheet(c, F, 48, 8, .006, c.mats["skin"], "frill")
        for k in range(11):
            u = k / 10
            b = F(u, .2)
            tip = F(u, 1.0)
            out = (tip - b).normalized()
            sweep(c, [tuple(b), tuple(tip), tuple(tip + out * (.12 - .04 * abs(u - .5)) + Vector((0, .02, 0)))], .013, r1=.002,
                  mat=c.mats["bone"], segs=8, rings=16, name="spike")
        return main
    return acc_kit("acc_frill_spiked", 1.0, build, "frill", membrane=True)


# ═══════════════════════════════════════ back rows ═══════════════════════════════════════
def acc_back_quills():
    """One tuft of long thin quills (instanced along the back sockets)."""
    def build(c):
        main = None
        rnd = c.rnd
        for k in range(9):
            a = 2 * math.pi * k / 9
            dx, dy = math.cos(a) * .022, math.sin(a) * .03
            ln = .15 + .06 * rnd.random()
            tip = Vector((dx * 2.2, dy + .09, ln))
            ob = sweep(c, [(dx, dy, -.015), tuple(Vector((dx, dy, 0)).lerp(tip, .5)), tuple(tip)], .0055, r1=.0008,
                       mat=c.mats["bone"], segs=6, rings=10, name="quill")
            main = main or ob
        return main
    return acc_kit("acc_back_quills", .6, lambda c: build(c), "back_row", ref=.1, spacing=.1)


def acc_back_crystal():
    """A cluster of glowing hexagonal crystal shards (instanced along the back sockets)."""
    def build(c):
        c.mats["crystal"] = eye_material("crystal_" + c.id, (.35, .85, 1.0), False, (.35, .85, 1.0))
        main = None
        for dx, dy, h, tilt in ((0, 0, .2, 0), (.03, .03, .12, .35), (-.03, -.02, .13, -.4), (.0, .045, .09, .15)):
            tip = Vector((dx + math.sin(tilt) * h, dy + .02, h * math.cos(tilt)))
            ob = sweep(c, [(dx, dy, -.02), tuple(Vector((dx, dy, -.02)).lerp(tip, .5)), tuple(tip)], .026 * (h / .2) ** .5, r1=0,
                       mat=c.mats["crystal"], segs=6, rings=6, power=5, name="crystal")
            main = main or ob
        return main
    return acc_kit("acc_back_crystal", .6, build, "back_row", ref=.1, spacing=.1)


# ═══════════════════════════════════════ fins ═══════════════════════════════════════
def acc_fins_spined():
    """Flank fin whose bony rays stick out past the membrane as spines. Side socket frame: Z out, -Y forward, X down."""
    def build(c):
        rays = 6

        def F(u, v):
            a = math.radians(15 + 70 * u)
            ln = .24 - .1 * u
            r = .02 + ln * v
            return Vector((.05 * v * v + .02 * math.sin(math.pi * u) * v, math.sin(a) * r, math.cos(a) * r))
        main = sheet(c, F, 30, 10, .005, c.mats["skin"], "fin")
        for k in range(rays):
            u = k / (rays - 1)
            sweep(c, [tuple(F(u, v) + Vector((-.003, 0, 0))) for v in (0, .5, 1.0, 1.45)], .008, r1=.0012, mat=c.mats["bone"],
                  segs=7, rings=18, name="ray")
        return main
    return acc_kit("acc_fins_spined", 1.0, build, "fin_pair", membrane=True)


def _dome_z(x, y, a, b, h, z0):
    q = 1 - (x / a) ** 2 - (y / b) ** 2
    return z0 + h * math.sqrt(max(0.0, q))


SCUTES = [(0, -.17), (0, 0), (0, .17), (.085, -.09), (-.085, -.09), (.085, .09), (-.085, .09)]


def _shell(c, spiked):
    mat = _rgb_shell(c, "shell", (.1, .09, .06) if spiked else SHELL_K["base"], (.32, .28, .2) if spiked else SHELL_K["tip"])
    A, B, H, Z0 = .155, .3, .17, -.08
    main = c.plate((0, .0, Z0), (A, B, .34), mat=mat, thick=.18, curl=.5)
    main.name = "shell"
    for x, y in SCUTES:
        z = _dome_z(x, y, A, B, H, Z0)
        n = Vector((x / A ** 2, y / B ** 2, (z - Z0) / H ** 2)).normalized()
        q = Vector((0, 0, 1)).rotation_difference(n)
        ob = c.plate((x, y, z - .012), (.055, .065, .1), rot=q, mat=mat, thick=.12, curl=.25)
        if spiked:
            b = Vector((x, y, z + .01))
            sweep(c, [tuple(b - n * .02), tuple(b + n * .05), tuple(b + n * .1 + Vector((0, .02, 0)))], .022, r1=.002,
                  mat=c.mats["bone"], segs=8, rings=12, name="spike")
    # rim spikes on the spiked shell
    if spiked:
        for k in range(10):
            a = 2 * math.pi * (k + .5) / 10
            b = Vector((math.sin(a) * A * .96, math.cos(a) * B * .96, Z0 + .01))
            out = Vector((math.sin(a), math.cos(a), .25)).normalized()
            sweep(c, [tuple(b - out * .01), tuple(b + out * .05)], .016, r1=.002, mat=c.mats["bone"], segs=7, rings=8, name="rim")
    return main


def shell_turtle():
    """Domed tortoise carapace with raised scutes over the middle of the back. Frame: Z up, -Y forward."""
    return acc_kit("shell_turtle", 1.0, lambda c: _shell(c, False), "shell")


def shell_spiked():
    """Dark carapace with a spike on every scute and around the rim."""
    return acc_kit("shell_spiked", 1.0, lambda c: _shell(c, True), "shell")


def antenna_long():
    """Long segmented insect antenna arching forward. Frame: Z up (out of the skull), -Y forward."""
    def build(c):
        main = sweep(c, [(0, 0, -.01), (.008, -.04, .1), (.03, -.12, .2), (.065, -.24, .25), (.095, -.34, .24)], .009, r1=.0025,
                     ridges=34, ridge_amp=.22, segs=8, rings=90, name="antenna")
        c.spike((0, 0, -.01), (0, -.003, .025), .016, name="socket", mat=c.mats["keratin"], segs=8, rings=4)
        return main
    return acc_kit("antenna_long", 1.0, build, "antenna_pair")


def antenna_plume():
    """Broad feathery moth antenna."""
    def build(c):
        c.mats["skin"] = skin_material("plume_" + c.id, FEATHER, 1.6)
        shaft = [Vector((0, 0, -.01)), Vector((.01, -.03, .08)), Vector((.03, -.07, .16)), Vector((.05, -.1, .22))]
        main = sweep(c, [tuple(p) for p in shaft], .006, r1=.0015, mat=c.mats["keratin"], segs=6, rings=30, name="shaft")
        dense = spline([list(p) + [0, 0] for p in shaft], 40)
        for k in range(14):
            t = .12 + .84 * k / 13
            b = Vector(dense[int(t * (len(dense) - 1))][:3])
            ln = .055 * math.sin(math.pi * min(1, t + .05)) + .008
            for s in (1, -1):
                d = Vector((s * .9, .35, .1)).normalized()
                sweep(c, [tuple(b), tuple(b + d * ln * .6 + Vector((0, 0, .004))), tuple(b + d * ln)], .0032, r1=.0008,
                      mat=c.mats["skin"], segs=5, rings=6, name="barb")
        return main
    return acc_kit("antenna_plume", 1.0, build, "antenna_pair")


# ═══════════════════════════════════════ skins ═══════════════════════════════════════
def _write_skins(out):
    for name, (h, strength) in out.items():
        h = (h - h.min()) / (h.max() - h.min() + 1e-9)
        gx = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) * .5 * strength
        gy = (np.roll(h, -1, 0) - np.roll(h, 1, 0)) * .5 * strength
        n = np.stack([-gx, -gy, np.ones_like(h)], -1)
        n /= np.linalg.norm(n, axis=-1, keepdims=True)
        cav = np.clip(1 - (_blur(h, 4) - h) * 6, 0, 1)
        rgba = np.stack([n[..., 0] * .5 + .5, n[..., 1] * .5 + .5, cav, h], -1).astype(np.float32)
        img = bpy.data.images.new("skin_" + name, h.shape[1], h.shape[0], alpha=True)
        img.colorspace_settings.name = "Non-Color"
        img.pixels.foreach_set(rgba.ravel())
        img.filepath_raw = os.path.join(SKIN_DIR, f"skin_{name}.png")
        img.file_format = "PNG"
        img.save()
        bpy.data.images.remove(img)


def make_skins3(size=512):
    """Bark (long cracked ridges) and hex (interlocking hexagonal plates) detail maps."""
    os.makedirs(SKIN_DIR, exist_ok=True)
    rng = np.random.default_rng(33)
    out = {}
    F1, F2, DX, DY, ID = _vor(10, size, .9, rng, stretch=(1.0, .28))
    crack = _ss(0, .09, F2 - F1)
    h = crack * (.75 + .25 * _fnoise(size, rng, 6, 40)) + .08 * _fnoise(size, rng, 40, 160)
    out["bark"] = (h, 5.0)
    F1, F2, DX, DY, ID = _vor(12, size, .0, rng, stagger=1.0)
    pits = _vor(50, size, 1.0, rng)[0]
    h = _ss(0, .1, F2 - F1) * (.8 + .2 * np.clip(1 - F1, 0, 1)) - .05 * np.clip(1 - pits / .2, 0, 1)
    out["hex"] = (h, 5.0)
    _write_skins(out)
    return list(out)


PARTS.update({f.__name__: f for f in (torso_raptor, torso_upright, torso_hound, torso_low,
                                      head_raptor, head_bat, head_ape, head_chameleon, head_viper, head_boar, head_mantis, head_dragon, leg_hoof, leg_frog, leg_crab,
                                      tail_rattle, tail_blade, tail_scorpion)})
ACCS.update({f.__name__: f for f in (acc_horns_crown, acc_horns_ram, acc_horns_antler, acc_tusks_boar, acc_fangs_venom,
                                     acc_frill_mane, acc_frill_spiked, acc_back_quills, acc_back_crystal, acc_fins_spined,
                                     shell_turtle, shell_spiked, antenna_long, antenna_plume)})
NEW_PARTS2 = ["torso_raptor", "torso_upright", "torso_hound", "torso_low",
              "head_raptor", "head_bat", "head_ape", "head_chameleon", "head_viper", "head_boar", "head_mantis", "head_dragon", "leg_hoof", "leg_frog", "leg_crab",
              "tail_rattle", "tail_blade", "tail_scorpion"]
NEW_ACCS2 = ["acc_horns_crown", "acc_horns_ram", "acc_horns_antler", "acc_tusks_boar", "acc_fangs_venom", "acc_frill_mane",
             "acc_frill_spiked", "acc_back_quills", "acc_back_crystal", "acc_fins_spined",
             "shell_turtle", "shell_spiked", "antenna_long", "antenna_plume"]
