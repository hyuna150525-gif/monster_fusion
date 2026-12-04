"""Monster Fusion part library (loaded after creature_kit.py + creature_parts.py, same namespace).

Every gene is its own part, not a piece of an animal:
  torso_*  bodies of different build, with standard rings for head / legs / tail and accessory sockets
  head_*   neck + skull (sockets for horns, tusks and frills)
  leg_*    a left/right pair (usable as front, mid or hind legs)
  tail_*   tails (spiked, club, fin, whip, stub)
  acc_*    rigid accessories mounted on sockets (horns, tusks, frills, back rows, fins)
  skin     tileable detail maps (scales, scutes, warts, chitin, smooth) applied by the Unity shader

Body parts are sculpted on a neutral mount, cut at the standard ring and exported alone ({id}.fbx/.json).
Blender convention: creature faces -Y, Z up, feet on Z=0."""
import math
from mathutils import Vector


def mirror(p):
    return (-p[0],) + tuple(p[1:])


SKIN = dict(dorsal=(.3, .27, .22), ventral=(.52, .47, .38), accent=(.13, .11, .09), pattern="mottle",
            pattern_scale=.09, wrinkle=1.0, rough=.55)
CHITIN = dict(dorsal=(.13, .12, .1), ventral=(.22, .19, .15), accent=(.08, .07, .06), pattern="none",
              wrinkle=.15, rough=.3, plates=.1, plate_bump=.5)
MEMBRANE = dict(dorsal=(.36, .3, .24), ventral=(.5, .42, .34), accent=(.16, .1, .08), pattern="spots",
                pattern_scale=.025, wrinkle=.6, rough=.45)


def kit_mats(c, chitin=False, iris=(.75, .5, .08), slit=True):
    std_mats(c, CHITIN if chitin else SKIN, iris=iris, slit=slit,
             claw=((.06, .05, .04), (.5, .45, .36)) if not chitin else ((.04, .035, .03), (.2, .16, .12)))
    c.mats["bone"] = keratin_material("bone_" + c.id, (.2, .17, .13), (.62, .56, .44), .45)
    c.mats["ivory"] = keratin_material("ivory_" + c.id, (.5, .43, .32), (.93, .89, .8), .3)


def rows_scale(rows, kx=1, ky=1, kz=1, kr=1):
    return [(x * kx, y * ky, z * kz, rw * kr, rh * kr) for x, y, z, rw, rh in rows]


# ═══════════════════════════════════════ torsos ═══════════════════════════════════════
def _torso_sockets(c, body, y0, y1, H, top, n=7):
    """Back row (dorsal midline, front→back) and flank fin sockets."""
    sn = c.spine_n
    ys = [y0 + (y1 - y0) * i / (n - 1) for i in range(n)]
    yb, yf = body[-1][1], body[0][1]
    for i, y in enumerate(ys):
        k = min(sn - 1, max(0, int((yb - y) / (yb - yf) * sn)))
        rw = min(body, key=lambda r: abs(r[1] - y))[3]
        c.socket(f"back_{i}", (0, y, top + 1.0), (0, 0, -1), f"spine_{k}", size=rw, spacing=abs(y1 - y0) / (n - 1))
    yfin = y0 + (y1 - y0) * .22
    rw = min(body, key=lambda r: abs(r[1] - yfin))[3]
    c.socket("fin_L", (1.5, yfin, H + .02), (-1, 0, 0), f"spine_{sn - 1}", size=rw)
    c.socket("fin_R", (-1.5, yfin, H + .02), (1, 0, 0), f"spine_{sn - 1}", size=rw, mirror=True)


def quad_torso(pid, bulk=1.0, deep=1.0, long=1.0, hump=0.0, belly=0.0):
    c = Creature(pid, 1.6)
    c.single = "torso"
    kit_mats(c)
    H = .56
    body = rows_scale([(0, -.5, .02, .13, .15), (0, -.36, .0, .15, .17), (0, -.12, .01, .13, .14), (0, .12, .02, .14, .14),
                       (0, .26, .01, .12, .12)], 1, long, 1, 1)
    body = [(x, y, H + z, rw * bulk, rh * deep) for x, y, z, rw, rh in body]
    c.tube(body)
    for s in (1, -1):
        c.blob((.08 * bulk * s, -.38 * long, H + .13 * deep), (.05 * bulk, .09 * long, .04), stiff=1.6)     # shoulder blades
        c.blob((.1 * bulk * s, -.2 * long, H - .03 * deep), (.04 * bulk, .15 * long, .09 * deep), stiff=1.4)  # rib cage
        c.blob((.09 * bulk * s, .14 * long, H + .05 * deep), (.06 * bulk, .1 * long, .07 * deep), stiff=1.5)  # rump
    c.blob((0, -.36 * long, H - .1 * deep), (.12 * bulk, .13 * long, .1 * deep), stiff=1.5)                    # chest
    if hump:
        c.blob((0, -.3 * long, H + .15 * deep), (.11 * bulk, .2 * long, .09 * hump), stiff=1.4)
    if belly:
        c.blob((0, -.08 * long, H - .1 * deep), (.13 * bulk * belly, .2 * long, .1 * deep * belly), stiff=1.4)
    c.spine(body)
    yf, yb = body[0][1], body[-1][1]
    c.stub("head", "head", [(0, yf, H + .02, .11 * bulk, .12 * deep), (0, yf - .14, H + .08, .09 * bulk, .1 * deep),
                            (0, yf - .24, H + .12, .08 * bulk, .09 * deep)], .42, "chest", "neck_root", "neck_0")
    c.stub("tail", "tail", [(0, yb, H + .01, .09 * bulk, .09 * deep), (0, yb + .16, H - .02, .07 * bulk, .07 * deep),
                            (0, yb + .26, H - .04, .055 * bulk, .055 * deep)], .4, "hips", "tail_root", "tail_0")
    bot = H - .15 * deep
    r = .07 * min(bulk, deep) ** .8
    for key, y in (("F", -.37 * long), ("B", .14 * long)):
        kind = "front" if key == "F" else "hind"
        rows = [(.08 * bulk, y, bot + .1 * deep, r, r * 1.1), (.13 * bulk, y, bot - .04, r * .8, r * .85),
                (.14 * bulk, y, bot - .14, r * .65, r * .7)]
        for sd, rr in (("L", rows), ("R", [mirror(q) for q in rows])):
            c.stub(f"{kind}_{sd}", kind, rr, .55, "chest" if key == "F" else "hips", f"leg_{key}{sd}_root", f"leg_{key}{sd}_0",
                   up=(0, -1, 0), side=sd, tube_up=(0, -1, 0))
    _torso_sockets(c, body, -.4 * long, .2 * long, H, H + .17 * deep + .09 * hump)
    return c


def torso_lean():
    return quad_torso("torso_lean", bulk=.72, deep=.8, long=1.15)


def torso_mid():
    return quad_torso("torso_mid", bulk=1.0, deep=1.0, long=1.0)


def torso_heavy():
    return quad_torso("torso_heavy", bulk=1.5, deep=1.35, long=.95, hump=1.2, belly=1.1)


def torso_hexa():
    """Insect body: thorax + domed abdomen, six leg rings."""
    c = Creature("torso_hexa", 1.6)
    c.single = "torso"
    kit_mats(c, chitin=True)
    k = 1.15
    body = rows_scale([(0, -.35, .32, .15, .1), (0, -.22, .34, .19, .12), (0, -.08, .36, .24, .16), (0, .15, .37, .26, .18),
                       (0, .35, .33, .22, .15), (0, .48, .27, .12, .09)], k, k, k, k)
    c.tube(body)
    c.blob((0, .15 * k, .55 * k), (.012 * k, .34 * k, .03 * k), neg=True, stiff=2.0)       # elytra seam
    c.blob((0, -.12 * k, .5 * k), (.26 * k, .012 * k, .05 * k), neg=True, stiff=2.0)       # pronotum joint
    c.spine(body)
    y0, z0 = body[0][1], body[0][2]
    c.stub("head", "head", [(0, y0 + .01, z0 - .02, .1 * k, .08 * k), (0, y0 - .08, z0 - .03, .09 * k, .07 * k),
                            (0, y0 - .14, z0 - .035, .085 * k, .065 * k)], .4, "chest", "neck_root", "neck_0")
    yb, zb = body[-1][1], body[-1][2]
    c.stub("tail", "tail", [(0, yb - .02, zb, .09 * k, .07 * k), (0, yb + .1, zb - .02, .07 * k, .055 * k),
                            (0, yb + .18, zb - .03, .055 * k, .045 * k)], .45, "hips", "tail_root", "tail_0")
    for key, y in (("F", -.28 * k), ("M", -.02 * k), ("B", .2 * k)):
        kind = {"F": "front", "M": "mid", "B": "hind"}[key]
        rows = [(.12 * k, y, .24 * k, .04 * k, .04 * k), (.26 * k, y - .02, .27 * k, .032 * k, .032 * k),
                (.34 * k, y - .03, .28 * k, .028 * k, .028 * k)]
        for sd, rr in (("L", rows), ("R", [mirror(q) for q in rows])):
            c.stub(f"{kind}_{sd}", kind, rr, .5, {"front": "chest", "mid": "mid", "hind": "hips"}[kind],
                   f"leg_{key}{sd}_root", f"leg_{key}{sd}_0", up=(0, -1, 0), side=sd, tube_up=(0, -1, 0))
    _torso_sockets(c, body, -.25 * k, .35 * k, .36 * k, .56 * k)
    return c


# ═══════════════════════════════════════ heads ═══════════════════════════════════════
MOUNT_NECK = [(0, -.5, .58, .11, .12), (0, -.64, .64, .09, .1), (0, -.76, .69, .08, .09)]


def head_kit(pid, hp, neck=None, chitin=False, iris=(.75, .5, .08), slit=True, extra=None):
    c = Creature(pid, 1.6)
    c.single = "head"
    c.slot = "head"          # loose detail meshes (no bone) belong to the exported part
    kit_mats(c, chitin, iris, slit)
    neck = neck or MOUNT_NECK
    c.tube([(0, -.15, .56, .15, .16), (0, -.38, .57, .14, .15), (0, neck[0][1], neck[0][2], neck[0][3] * 1.1, neck[0][4] * 1.1)])
    c.tube(neck)
    hp = dict(hp)
    L, w, h, sw, sh = hp.pop("L"), hp.pop("w"), hp.pop("h"), hp.pop("sw"), hp.pop("sh")
    info = c.head(neck[-1][:3], L, w, h, sw, sh, None, **hp)
    P, f, u, side = info["P"], info["f"], info["u"], info["side"]
    if extra:
        extra(c, info)
    c.neck_joint(neck, .3, tuple(P(.9)))
    ea = hp.get("eye_at", (.32, .78, .52))
    mz = -.05 - .9 * sh / h
    c.socket("horn_L", P(ea[0] - .02, 8, .55), -u, "head", fwd=f, size=w)
    c.socket("horn_R", P(ea[0] - .02, 8, -.55), -u, "head", fwd=f, size=w, mirror=True)
    c.socket("horn_N", P(.84, 8, 0), -u, "head", fwd=f, size=w)
    c.socket("tusk_L", P(.66, mz + .25, 8 * w / max(sw, 1e-3)), -side, "head", fwd=f, size=sw)
    c.socket("tusk_R", P(.66, mz + .25, -8 * w / max(sw, 1e-3)), side, "head", fwd=f, size=sw, mirror=True)
    c.socket("frill", P(-.02, .15), -u, "head", fwd=f, size=w, center=True)
    return c


def head_predator():
    return head_kit("head_predator", dict(L=.44, w=.09, h=.065, sw=.055, sh=.034, fwd=(0, -1, -.08), open_deg=7, teeth=14,
                                          tooth=.019, eye_r=.016, eye_at=(.25, .72, .75), brow=1.4, cheek=1.0, snout_taper=.4),
                    iris=(.7, .6, .2))


def head_beast():
    def ears(c, info):
        for s in (1, -1):
            c.blob(info["P"](.18, 1.1, .7 * s), (.026, .02, .064), (0, 18 * s, 0), stiff=2.2)
    return head_kit("head_beast", dict(L=.38, w=.09, h=.095, sw=.052, sh=.047, fwd=(0, -1, -.35), open_deg=9, teeth=10,
                                       tooth=.026, eye_r=.016, eye_at=(.32, .72, .5), brow=1.3, cheek=1.3, jaw_h=.75,
                                       snout_taper=.6, skull_up=.15),
                    iris=(.85, .35, .05), slit=False, extra=ears)


def head_heavy():
    return head_kit("head_heavy", dict(L=.42, w=.11, h=.11, sw=.075, sh=.062, fwd=(0, -1, -.5), open_deg=3, teeth=0,
                                       eye_r=.011, eye_at=(.3, .8, .45), brow=1.5, cheek=1.4, snout_taper=.15, skull_up=.25),
                    iris=(.3, .15, .05), slit=False)


def head_amphibian():
    def glands(c, info):
        for s in (1, -1):
            c.blob(info["P"](.05, .8, .75 * s), (.045, .06, .03), stiff=1.6)
    return head_kit("head_amphibian", dict(L=.26, w=.15, h=.07, sw=.12, sh=.038, fwd=(0, -1, -.12), open_deg=2, teeth=0,
                                           eye_r=.026, eye_at=(.28, .62, .95), brow=.7, cheek=.6, jaw_h=.6, nostril=True,
                                           snout_taper=.25),
                    iris=(.8, .55, .12), slit=False, extra=glands)


def head_insect():
    def mand(c, info):
        P = info["P"]
        for s in (1, -1):
            c.spike(P(.75, -.6, .55 * s), P(1.3, -.8, -.05 * s), .02, bend=(.045 * s, 0, 0), bone="head", name="mandible")
            c.spike(P(.6, .5, .45 * s), P(.6, .5, .45 * s) + Vector((.18 * s, -.3, .12)), .006,
                    bend=(.02 * s, -.05, .08), bone="head", name="antenna", segs=6)
    neck = [(0, -.5, .5, .1, .08), (0, -.58, .49, .09, .07), (0, -.63, .485, .085, .065)]
    return head_kit("head_insect", dict(L=.18, w=.095, h=.07, sw=.065, sh=.038, fwd=(0, -1, -.3), open_deg=2, teeth=0,
                                        eye_r=.024, eye_at=(.34, .85, .3), brow=.4, cheek=.3, jaw_h=.5, nostril=False,
                                        snout_taper=.5),
                    neck=neck, chitin=True, iris=(.08, .06, .05), slit=False, extra=mand)


# ═══════════════════════════════════════ legs (left/right pair) ═══════════════════════════════════════
def leg_kit(pid, rows, toe, hip_z, chitin=False, fdir=(0, -1, 0), muscle=1.0, extra=None, tentacle=False):
    c = Creature(pid, 1.6)
    c.single = "front"
    kit_mats(c, chitin)
    y = rows[0][1]
    r = max(.1, rows[0][3] * 1.6)
    c.tube([(0, y - .25, hip_z, r, r * 1.05), (0, y, hip_z, r * 1.1, r * 1.1), (0, y + .25, hip_z, r, r)])
    for sd, rr in (("L", rows), ("R", [mirror(q) for q in rows])):
        if tentacle:
            c.tentacle("F" + sd, rr)
        else:
            d = (fdir[0] if sd == "L" else -fdir[0], fdir[1], fdir[2])
            c.leg("F" + sd, rr, None, foot_dir=d, muscle=muscle, **toe)
        if extra:
            extra(c, sd, rr)
    return c


def leg_clawed():
    return leg_kit("leg_clawed", [(.12, -.47, .26, .08, .08), (.29, -.43, .2, .06, .065), (.33, -.5, .065, .042, .038),
                                  (.35, -.56, .022, .055, .022)],
                   dict(toes=5, toe_len=.085, toe_r=.0125, claw=.034, spread=70), .28, fdir=(.25, -1, 0), muscle=1.1)


def leg_talon():
    """Digitigrade raptor leg: three long toes with hooked talons and a raised sickle claw."""
    def sickle(c, sd, rr):
        s = 1 if sd == "L" else -1
        foot = Vector(rr[3][:3])
        b = foot + Vector((-.025 * s, -.035, .03))
        c.spike(b, b + Vector((-.01 * s, -.07, .05)), .012, bend=(0, -.035, .03), bone=f"leg_F{sd}_2", name="claw", flat=1.3)
    return leg_kit("leg_talon", [(.11, -.36, .62, .08, .1), (.14, -.5, .4, .055, .06), (.13, -.33, .16, .032, .034),
                                 (.13, -.4, .025, .04, .022)],
                   dict(toes=3, toe_len=.12, toe_r=.014, claw=.055, spread=45), .64, muscle=1.25, extra=sickle)


def leg_pillar():
    return leg_kit("leg_pillar", [(.12, -.38, .6, .1, .12), (.13, -.35, .36, .075, .08), (.13, -.37, .12, .068, .068),
                                  (.13, -.39, .035, .085, .035)],
                   dict(toes=4, toe_len=.035, toe_r=.022, claw=.022, spread=80), .62, muscle=1.2)


def leg_insect():
    k = 1.15
    return leg_kit("leg_insect", rows_scale([(.12, -.28, .22, .035, .035), (.42, -.4, .3, .026, .026), (.5, -.52, .06, .016, .016),
                                             (.53, -.57, .012, .012, .008)], k, k, k, k),
                   dict(toes=2, toe_len=.035, toe_r=.007, claw=.018, spread=30), .36, chitin=True, fdir=(.4, -1, 0), muscle=.6)


def leg_tentacle():
    rows = [(.1, -.38, .5, .075, .075), (.22, -.42, .36, .066, .062), (.32, -.5, .17, .052, .047), (.38, -.62, .045, .04, .034),
            (.46, -.78, .032, .03, .026), (.56, -.86, .03, .021, .019), (.62, -.8, .05, .014, .013), (.58, -.74, .075, .008, .008)]
    return leg_kit("leg_tentacle", rows, {}, .52, tentacle=True)


# ═══════════════════════════════════════ tails ═══════════════════════════════════════
def tail_kit(pid, rows, extra=None, n=6, s=.12, chitin=False):
    c = Creature(pid, 1.6)
    c.single = "tail"
    c.slot = "tail"
    kit_mats(c, chitin)
    c.tube([(0, -.35, .56, .14, .15), (0, -.12, .57, .13, .14), (0, rows[0][1], rows[0][2], rows[0][3] * 1.15, rows[0][4] * 1.15)])
    c.tube(rows, stiff=2.2)
    c.tail_joint(rows, s, n)
    if extra:
        extra(c, rows, s, n)
    return c


def _tail_bone(u, s, n):
    return f"tail_{min(n - 1, max(0, int((u - s) / (1 - s) * n)))}"


def tail_whip():
    return tail_kit("tail_whip", [(0, .04, .57, .1, .1), (0, .3, .52, .065, .065), (0, .65, .42, .04, .04), (.05, 1.0, .32, .022, .022),
                                  (.12, 1.28, .26, .014, .014), (.16, 1.4, .24, .009, .009)])


def tail_spiked():
    """Armoured tail with paired dorsal spikes and a four-spike thagomizer at the end."""
    def spikes(c, rows, s, n):
        for i in range(6):
            u = .26 + i * .1
            p, rw, rh, t = c.at(rows, u)
            for sd in (1, -1):
                side = Vector((sd, 0, 0))
                b = p + side * rw * .45 + Vector((0, 0, rh * .55))
                ln = .06 + .012 * i
                c.spike(b, b + (side * .55 + Vector((0, 0, .8)) + t * .35).normalized() * ln, .016 + .002 * i,
                        bend=t * ln * .15, bone=_tail_bone(u, s, n), name="spike")
        for j, u in enumerate((.86, .93)):
            p, rw, rh, t = c.at(rows, u)
            for sd in (1, -1):
                side = Vector((sd, 0, 0))
                b = p + side * rw * .5 + Vector((0, 0, rh * .3))
                c.spike(b, b + (side * .9 + Vector((0, 0, .45)) + t * .3).normalized() * (.2 - .03 * j), .03,
                        bend=t * .03, bone=_tail_bone(u, s, n), name="spike")
    return tail_kit("tail_spiked", [(0, .04, .57, .11, .11), (0, .3, .53, .08, .08), (0, .6, .47, .056, .056), (0, .85, .43, .036, .036),
                                    (0, 1.02, .41, .02, .018)], spikes)


def tail_club():
    def club(c, rows, s, n):
        p, rw, rh, t = c.at(rows, .97)
        c.blob(p + t * .03, (.08, .1, .055), stiff=1.8)
        for sd in (1, -1):
            c.blob(p + Vector((.055 * sd, 0, 0)), (.06, .075, .045), (0, 0, 10 * sd), stiff=1.8)
        for k, (dx, dz) in enumerate(((.11, .0), (-.11, .0), (.06, .045), (-.06, .045), (0, .055))):
            b = p + Vector((dx, 0, dz))
            out = Vector((dx, 0, dz)).normalized()
            c.spike(b - out * .01, b + out * .04, .018, bone=_tail_bone(.97, s, n), name="knob", mat=c.mats["bone"], segs=7, rings=4)
    return tail_kit("tail_club", [(0, .04, .57, .11, .11), (0, .3, .53, .075, .075), (0, .6, .48, .05, .05), (0, .85, .45, .045, .04),
                                  (0, .95, .45, .04, .035)], club)


def tail_fin():
    """Aquatic paddle tail: flattened sideways, a dorsal ridge fin and a deep two-lobed caudal fin."""
    def fins(c, rows, s, n):
        for i in range(10):
            u = .35 + i * .06
            p, rw, rh, t = c.at(rows, u)
            hf = .02 + .05 * i / 9
            c.blob(p + Vector((0, 0, rh + hf * .4)), (.006, .045, hf), stiff=2.0)
            c.blob(p - Vector((0, 0, rh + hf * .3)), (.006, .04, hf * .7), stiff=2.0)
        p, rw, rh, t = c.at(rows, 1.0)
        c.blob(p + Vector((0, .07, .1)), (.006, .1, .12), (-35, 0, 0), stiff=2.0)
        c.blob(p + Vector((0, .07, -.07)), (.006, .09, .09), (35, 0, 0), stiff=2.0)
    return tail_kit("tail_fin", [(0, .04, .57, .1, .11), (0, .3, .53, .068, .085), (0, .6, .49, .045, .07), (0, .9, .46, .025, .05),
                                 (0, 1.1, .45, .012, .03)], fins)


def tail_stub():
    return tail_kit("tail_stub", [(0, .04, .57, .1, .1), (0, .18, .55, .07, .07), (0, .3, .52, .036, .036), (0, .36, .51, .01, .01)],
                    n=3, s=.2)


# ═══════════════════════════════════════ accessories ═══════════════════════════════════════
def sweep(c, pts, r0, r1=None, mat=None, ridges=0, ridge_amp=.1, flat=1.0, segs=14, rings=40, name="horn", power=1.0):
    """Tapered tube along a spline (horns, tusks, rays) with optional growth ridges; base buried, tip capped."""
    r1 = r0 * .06 if r1 is None else r1
    dense = spline([list(p) + [0, 0] for p in pts], 90)
    P = [Vector(d[:3]) for d in dense]
    cum = [0.0]
    for a, b in zip(P, P[1:]):
        cum.append(cum[-1] + (b - a).length)

    def at(t):
        d = t * cum[-1]
        for k in range(1, len(cum)):
            if cum[k] >= d:
                f = (d - cum[k - 1]) / max(1e-9, cum[k] - cum[k - 1])
                return P[k - 1].lerp(P[k], f), (P[k] - P[k - 1]).normalized()
        return P[-1], (P[-1] - P[-2]).normalized()
    bm = bmesh.new()
    grad = bm.verts.layers.float.new("grad")
    ring_v, side = [], None
    for i in range(rings + 1):
        t = i / rings
        p, tg = at(t)
        if side is None:
            ref = Vector((1, 0, 0)) if abs(tg.x) < .9 else Vector((0, 1, 0))
            side = (ref - tg * ref.dot(tg)).normalized()
        else:
            side = (side - tg * side.dot(tg)).normalized()
        up = tg.cross(side)
        rad = r0 + (r1 - r0) * t ** power
        if ridges:
            rad *= 1 + ridge_amp * (1 - t) * (.5 + .5 * math.cos(t * ridges * 2 * math.pi))
        ring = []
        for s in range(segs):
            a = 2 * math.pi * s / segs
            v = bm.verts.new(p + side * math.cos(a) * rad + up * math.sin(a) * rad * flat)
            v[grad] = t
            ring.append(v)
        ring_v.append(ring)
    for i in range(rings):
        for s in range(segs):
            bm.faces.new((ring_v[i][s], ring_v[i][(s + 1) % segs], ring_v[i + 1][(s + 1) % segs], ring_v[i + 1][s]))
    tipc = bm.verts.new(at(1.0)[0] + at(1.0)[1] * r1)
    tipc[grad] = 1.0
    for s in range(segs):
        bm.faces.new((ring_v[-1][s], ring_v[-1][(s + 1) % segs], tipc))
    bc = bm.verts.new(at(0.0)[0])
    bc[grad] = 0.0
    for s in range(segs):
        bm.faces.new((ring_v[0][(s + 1) % segs], ring_v[0][s], bc))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return c._part_mesh(name, bm, None, mat or c.mats["keratin"])


def sheet(c, F, nu, nv, thick, mat, name="membrane"):
    """Membrane surface F(u, v) -> point, given thickness (solidified)."""
    bm = bmesh.new()
    vs = [[bm.verts.new(F(i / nu, j / nv)) for j in range(nv + 1)] for i in range(nu + 1)]
    for i in range(nu):
        for j in range(nv):
            bm.faces.new((vs[i][j], vs[i + 1][j], vs[i + 1][j + 1], vs[i][j + 1]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    ob = c._part_mesh(name, bm, None, mat)
    so = ob.modifiers.new("solid", "SOLIDIFY")
    so.thickness = thick
    so.offset = 0
    sub = ob.modifiers.new("sub", "SUBSURF")
    sub.levels = 1
    c._apply(ob)
    for p in ob.data.polygons:
        p.use_smooth = True
    return ob


def acc_kit(pid, L, build, mount, ref=.1, membrane=False, **extra):
    c = Creature(pid, L)
    kit_mats(c)
    if membrane:
        c.mats["skin"] = skin_material("membrane_" + pid, MEMBRANE, 1.6)
    main = build(c)
    try:
        bpy.data.objects.remove(c.mbo)
    except ReferenceError:
        pass
    bpy.context.view_layer.update()
    return c.finish_acc(main, ref, mount=mount, **extra)


def acc_horns_curved():
    """Pair of ridged horns sweeping up, back and out (ibex-like). Socket frame: Z out, -Y forward, X outward."""
    return acc_kit("acc_horns_curved", 1.0, lambda c: sweep(c, [(0, 0, -.015), (.02, .03, .1), (.05, .1, .2), (.08, .2, .27),
                                                               (.1, .31, .3)], .036, ridges=16, ridge_amp=.12, flat=.85),
                   "horn_pair")


def acc_horns_long():
    """Pair of long horns curving out then forward and up (bull-like)."""
    return acc_kit("acc_horns_long", 1.0, lambda c: sweep(c, [(0, 0, -.015), (.07, .0, .06), (.15, -.03, .1), (.21, -.08, .17),
                                                             (.23, -.13, .26)], .032, ridges=6, ridge_amp=.05),
                   "horn_pair")


def acc_horn_nose():
    """Single heavy nose horn."""
    return acc_kit("acc_horn_nose", 1.0, lambda c: sweep(c, [(0, 0, -.02), (0, -.02, .08), (0, .0, .17), (0, .045, .25)], .055,
                                                         ridges=4, ridge_amp=.04, flat=.8, power=.8),
                   "horn_nose")


def acc_tusks_long():
    """Pair of long curving tusks out of the upper jaw. Side socket frame: Z out, -Y forward, X down."""
    return acc_kit("acc_tusks_long", 1.0, lambda c: sweep(c, [(0, 0, -.02), (.08, -.05, .03), (.18, -.18, .07), (.2, -.34, .1),
                                                             (.12, -.47, .08)], .03, r1=.006, mat=c.mats["ivory"], segs=16),
                   "tusk_pair")


def acc_tusks_sabre():
    """Pair of long blade-like sabre fangs hanging from the upper jaw."""
    return acc_kit("acc_tusks_sabre", 1.0, lambda c: sweep(c, [(0, 0, -.02), (.07, -.02, -.005), (.16, -.035, -.015),
                                                              (.25, -.03, -.025)], .017, r1=.002, mat=c.mats["ivory"], flat=.55),
                   "tusk_pair")


def acc_frill_membrane():
    """Frilled-lizard neck fan: thin ribbed membrane around the skull base, cupped forward.
    Centre socket frame: Z up, -Y forward, X left."""
    def build(c):
        th0, th1 = math.radians(-115), math.radians(115)
        ribs = 9

        def R(th):
            k = (th - th0) / (th1 - th0) * (ribs - 1)
            return .26 + .03 * (1 - abs(math.sin(math.pi * k)))

        def F(u, v):
            th = th0 + (th1 - th0) * u
            r = .07 + (R(th) - .07) * v
            return Vector((math.sin(th) * r, .05 * v ** 1.6 - .01, math.cos(th) * r))
        main = sheet(c, F, 72, 10, .005, c.mats["skin"], "frill")
        for k in range(ribs):
            th = th0 + (th1 - th0) * k / (ribs - 1)
            pts = [F((th - th0) / (th1 - th0), v) + Vector((0, -.004, 0)) for v in (0, .35, .7, .98)]
            sweep(c, [tuple(p) for p in pts], .007, r1=.002, mat=c.mats["skin"], segs=8, rings=16, name="rib")
        return main
    return acc_kit("acc_frill_membrane", 1.0, build, "frill", membrane=True)


def acc_frill_bone():
    """Bony neck shield (ceratopsian) with knobs along the rim."""
    def build(c):
        c.blob((0, .03, .13), (.25, .022, .19), (20, 0, 0), stiff=2.0)
        c.blob((0, .0, .02), (.13, .04, .07), stiff=1.8)
        for s in (1, -1):
            c.blob((.13 * s, .05, .18), (.07, .012, .06), (20, 0, 0), neg=True, stiff=2.5)   # fenestrae dimples
        main = c.clay_mesh("frill", tris=5000, displace=.6)
        for k in range(11):
            a = math.radians(-100 + 200 * k / 10)
            rim = Vector((math.sin(a) * .25, .03 + math.cos(a) * .19 * math.sin(math.radians(20)), .13 + math.cos(a) * .19 * math.cos(math.radians(20))))
            out = Vector((math.sin(a), 0, math.cos(a))).normalized()
            sweep(c, [tuple(rim - out * .01), tuple(rim + out * .03), tuple(rim + out * .055)], .017, mat=c.mats["bone"],
                  segs=8, rings=10, name="knob")
        return main
    return acc_kit("acc_frill_bone", 1.0, build, "frill")


def acc_back_spikes():
    """One element of a dorsal spike row (instanced along the back sockets)."""
    return _acc_back("acc_back_spikes", "spike")


def _acc_back(pid, kind):
    def build(c):
        if kind == "spike":
            return sweep(c, [(0, 0, -.02), (0, .01, .07), (0, .035, .16)], .026, ridges=5, ridge_amp=.05, flat=.7, segs=12)
        if kind == "plate":
            c.blob((0, 0, .08), (.011, .075, .1), stiff=2.0)
            c.blob((0, .015, .15), (.009, .05, .055), stiff=2.0)
            c.blob((0, 0, .0), (.02, .05, .03), stiff=1.6)
            return c.clay_mesh("plate", tris=2500, displace=.5, mat="bone")
        # sail panel: one spine ray with membrane spanning the gap to its neighbours
        ob = sheet(c, lambda u, v: Vector((0, -.065 + .13 * u, -.01 + (.22 + .03 * math.sin(math.pi * u)) * v * (1 - .25 * abs(2 * u - 1) * v))),
                   14, 12, .004, c.mats["skin"], "sail")
        sweep(c, [(0, 0, -.02), (0, .005, .12), (0, .015, .25)], .009, r1=.002, mat=c.mats["bone"], segs=8, rings=20, name="ray")
        return ob
    return acc_kit(pid, .6, build, "back_row", ref=.1, membrane=(kind == "sail"), spacing=.1)


def acc_back_plates():
    return _acc_back("acc_back_plates", "plate")


def acc_back_sail():
    return _acc_back("acc_back_sail", "sail")


def acc_fins_side():
    """Pectoral fin on the flank. Side socket frame: Z out, -Y forward, X down."""
    def build(c):
        rays = 6

        def F(u, v):
            a = math.radians(15 + 70 * u)                      # sweep back from 'out'
            ln = .26 - .12 * u
            r = .02 + ln * v
            return Vector((.05 * v * v + .02 * math.sin(math.pi * u) * v, math.sin(a) * r, math.cos(a) * r))
        main = sheet(c, F, 30, 10, .005, c.mats["skin"], "fin")
        for k in range(rays):
            u = k / (rays - 1)
            sweep(c, [tuple(F(u, v) + Vector((-.003, 0, 0))) for v in (0, .4, .8, 1.0)], .006, r1=.0015, mat=c.mats["bone"],
                  segs=7, rings=14, name="ray")
        return main
    return acc_kit("acc_fins_side", 1.0, build, "fin_pair", membrane=True)


# ═══════════════════════════ DLC "육지의 한계를 넘어서": wings, gills, dorsal fin ═══════════════════════════
def acc_wings_membrane():
    """Dragon/bat wing on the shoulder. Side socket frame: Z out (sideways), -Y forward, X down (so -X is up).
    A bony arm sweeps out and up, finger rays fan back, the membrane hangs between them."""
    def build(c):
        rays = 5
        arm = Vector((-.22, .02, .3))                          # wrist: up and out

        def F(u, v):
            a = math.radians(-35 + 80 * u)                     # fan from 'up-out' to 'back'
            ln = .55 - .2 * u
            tip = arm + Vector((-math.cos(a) * .55, .2 + math.sin(a) * .9, .25 - .1 * u)).normalized() * ln
            edge = Vector((0, 0, 0)).lerp(arm, 1 - u * .6).lerp(tip, v)
            base = Vector((.02, .05 + .3 * u, .02))
            p = base.lerp(edge, min(1, v * 1.15))
            p.x += math.sin(math.pi * v) * .03
            return p
        main = sheet(c, F, 24, 10, .006, c.mats["skin"], "wing")
        sweep(c, [(0, 0, 0), tuple(arm * .5 + Vector((-.02, 0, 0))), tuple(arm)], .022, r1=.014, mat=c.mats["bone"], segs=10, rings=20, name="arm")
        for j in range(rays):
            u = j / (rays - 1)
            sweep(c, [tuple(F(u, v)) for v in (.0, .4, .75, 1.0)], .01, r1=.002, mat=c.mats["bone"], segs=7, rings=16, name="ray")
        return main
    return acc_kit("acc_wings_membrane", 1.0, build, "wing_pair", membrane=True)


def acc_wings_insect():
    """Two pairs of long veined insect wings (fore and hind), held flat and swept back."""
    def build(c):
        main = None
        for k, (ang, ln, w) in enumerate(((-10, .6, .13), (15, .5, .15))):
            a = math.radians(ang)
            d = Vector((0, math.sin(a), math.cos(a)))           # along the wing: out and slightly back
            side = Vector((0, math.cos(a), -math.sin(a)))       # across the wing (chord)

            def F(u, v, d=d, side=side, ln=ln, w=w, k=k):
                chord = w * math.sin(math.pi * min(1, .1 + u * .95)) ** .7
                p = d * (u * ln) + side * ((v - .3) * chord) + Vector((-.02 * k, 0, 0))
                p.x -= .03 * u * u
                return p
            ob = sheet(c, F, 26, 8, .003, c.mats["skin"], "wing")
            main = main or ob
            for j in range(5):                                   # veins
                v = .1 + .8 * j / 4
                sweep(c, [tuple(F(u, v)) for u in (0, .35, .7, .97)], .0035, r1=.001, mat=c.mats["bone"], segs=6, rings=14, name="vein")
        return main
    return acc_kit("acc_wings_insect", 1.0, build, "wing_pair", membrane=True)


def acc_gills():
    """Feathery external gills (axolotl-like): three stalks per side with fringes.
    Side socket frame: Z out, -Y forward, X down."""
    def build(c):
        main = None
        for j, ang in enumerate((-40, 0, 40)):
            a = math.radians(ang)
            d = Vector((-math.sin(a) * .8 - .3, .55, .6)).normalized()   # out, back, and fanned up/down
            pts = [Vector((0, 0, 0)), d * .06 + Vector((0, 0, .01)), d * .13, d * .19]
            ob = sweep(c, [tuple(p) for p in pts], .012, r1=.004, mat=c.mats["skin"], segs=8, rings=18, name="gill")
            main = main or ob
            for f in range(9):                                            # fringe filaments
                t = .15 + .8 * f / 8
                b = pts[0].lerp(pts[3], t)
                for s in (1, -1):
                    side = d.cross(Vector((1, 0, 0))).normalized() * s
                    sweep(c, [tuple(b), tuple(b + side * .03 + d * .01), tuple(b + side * .05 + d * .025)], .0035, r1=.0012,
                          mat=c.mats["skin"], segs=5, rings=6, name="fringe")
        return main
    return acc_kit("acc_gills", 1.0, build, "gill_pair", membrane=True)


def acc_fin_dorsal():
    """Tall swept-back dorsal fin (shark/orca-like) on the middle of the back. Socket frame: Z up, -Y forward."""
    def build(c):
        prof = [(-.1, 0), (-.06, .12), (.0, .26), (.08, .36), (.16, .38), (.14, .3), (.12, .16), (.14, 0)]
        for i in range(len(prof) - 1):
            (y0, z0), (y1, z1) = prof[i], prof[i + 1]
            for t in (0, .5):
                y, z = y0 + (y1 - y0) * t, z0 + (z1 - z0) * t
                c.blob((0, y * .5 + .02, z * .5 * 1.0), (.008 + .01 * (1 - z / .4), .05, .04), stiff=2.0)
        c.blob((0, .0, .0), (.03, .1, .03), stiff=1.6)
        return c.clay_mesh("fin", tris=3000, displace=.3)
    return acc_kit("acc_fin_dorsal", .5, build, "back_mid", membrane=True)


# ═══════════════════════════ DLC part 2: sky and sea body parts ═══════════════════════════
FEATHER = dict(dorsal=(.24, .2, .15), ventral=(.55, .5, .42), accent=(.08, .06, .05), pattern="bands", pattern_scale=.035, wrinkle=.3, rough=.6)


def head_beak():
    """Raptor-bird head: feathered skull, huge hooked keratin beak."""
    def beak(c, info):
        P = info["P"]
        c.spike(P(.5, .15), P(1.18, -.9), .05, bend=Vector((0, -.05, .06)), bone="head", name="beak", mat=c.mats["keratin"], segs=14, rings=12, flat=.75)
        c.spike(P(.55, -.9), P(1.02, -1.25), .035, bend=Vector((0, -.02, -.01)), bone="jaw", name="beak", mat=c.mats["keratin"], segs=12, rings=10, flat=.7)
        for s in (1, -1):
            c.blob(P(-.05, .7, .5 * s), (.05, .03, .06), (0, 25 * s, 0), stiff=2.0)       # crest tufts
    return head_kit("head_beak", dict(L=.3, w=.09, h=.085, sw=.04, sh=.035, fwd=(0, -1, -.25), open_deg=6, teeth=0, eye_r=.022,
                                      eye_at=(.32, .72, .45), brow=1.7, cheek=.5, jaw_h=.6, nostril=False, snout_taper=.9),
                    iris=(.95, .7, .1), slit=False, extra=beak)


def head_shark():
    """Shark head: long conical snout, rows of triangular teeth, gill slits behind the jaw."""
    def gills(c, info):
        P = info["P"]
        for s in (1, -1):
            for k in range(5):
                c.blob(P(-.06 - k * .07, -.15, .95 * s), (.006, .012, .05), (0, 0, 0), neg=True, stiff=2.5)
            c.blob(P(.1, -.6, 1.1 * s), (.03, .07, .015), (0, 0, 25 * s), stiff=2.0)             # pectoral bulge
    return head_kit("head_shark", dict(L=.5, w=.1, h=.09, sw=.06, sh=.05, fwd=(0, -1, -.05), open_deg=14, teeth=18, tooth=.022,
                                       eye_r=.012, eye_at=(.4, .7, .25), brow=.6, cheek=1.2, jaw_h=.8, nostril=True, snout_taper=1.0, skull_up=.05),
                    iris=(.05, .05, .06), slit=False, extra=gills)


def head_angler():
    """Deep-sea angler head: enormous fanged mouth and a glowing lure on a stalk."""
    def lure(c, info):
        P = info["P"]
        c.mats["lure"] = eye_material("lure_" + c.id, (.4, 1.0, .9), False, (.4, 1.0, .9))
        stalk = [P(.3, 1.0), P(.45, 2.6), P(.8, 3.6), P(1.15, 3.2)]
        sweep(c, [tuple(p) for p in stalk], .009, r1=.005, mat=c.mats["skin"], segs=8, rings=24, name="stalk")
        bm = bmesh.new(); bmesh.ops.create_uvsphere(bm, u_segments=16, v_segments=12, radius=.025)
        bmesh.ops.translate(bm, vec=stalk[-1] + Vector((0, 0, -.02)), verts=bm.verts)
        c._part_mesh("lure", bm, "head", c.mats["lure"])
    return head_kit("head_angler", dict(L=.3, w=.14, h=.11, sw=.13, sh=.07, fwd=(0, -1, .05), open_deg=24, teeth=16, tooth=.04,
                                        eye_r=.01, eye_at=(.25, .7, .8), brow=.5, cheek=.6, jaw_h=1.1, nostril=False, snout_taper=.05),
                    iris=(.6, .9, .85), slit=False, extra=lure)


def tail_feather():
    """Short tail ending in a fan of long feathers."""
    def fan(c, rows, s, n):
        c.mats["feather"] = skin_material("feather_" + c.id, FEATHER, 1.6)
        p, rw, rh, t = c.at(rows, 1.0)
        for k in range(11):
            a = math.radians(-50 + 100 * k / 10)
            d = Vector((math.sin(a), math.cos(a), .12)).normalized()
            ln = .42 - .1 * abs(k - 5) / 5
            side = d.cross(Vector((0, 0, 1))).normalized()

            def F(u, v, d=d, side=side, ln=ln):
                w = .045 * math.sin(math.pi * min(1, .15 + u)) ** .6
                return p + d * (u * ln) + side * ((v - .5) * w) + Vector((0, 0, u * u * .03))
            sheet(c, F, 12, 3, .004, c.mats["feather"], "feather")
            sweep(c, [tuple(F(u, .5)) for u in (0, .5, 1.0)], .004, r1=.0012, mat=c.mats["keratin"], segs=5, rings=10, name="rachis")
    return tail_kit("tail_feather", [(0, .04, .57, .1, .1), (0, .18, .56, .07, .065), (0, .3, .55, .045, .04)], fan, n=3, s=.2)


def tail_fluke():
    """Whale/dolphin tail: thick muscular stock ending in wide horizontal flukes."""
    def fluke(c, rows, s, n):
        p, rw, rh, t = c.at(rows, 1.0)
        for sd in (1, -1):
            c.blob(p + Vector((.13 * sd, .06, 0)), (.16, .07, .012), (0, 0, -28 * sd), stiff=2.0)
            c.blob(p + Vector((.24 * sd, .1, 0)), (.08, .05, .01), (0, 0, -40 * sd), stiff=2.0)
    return tail_kit("tail_fluke", [(0, .04, .57, .11, .12), (0, .35, .53, .08, .09), (0, .7, .47, .05, .06), (0, 1.0, .44, .03, .032)], fluke)


def tail_shark():
    """Shark tail: flattened sideways, tall crescent caudal fin with a longer upper lobe."""
    def caudal(c, rows, s, n):
        p, rw, rh, t = c.at(rows, 1.0)
        c.blob(p + Vector((0, .1, .16)), (.007, .07, .2), (-40, 0, 0), stiff=2.0)
        c.blob(p + Vector((0, .07, -.1)), (.007, .05, .12), (35, 0, 0), stiff=2.0)
        q, rw2, rh2, t2 = c.at(rows, .35)
        c.blob(q + Vector((0, 0, rh2 + .05)), (.006, .06, .07), (-25, 0, 0), stiff=2.0)       # second dorsal fin
    return tail_kit("tail_shark", [(0, .04, .57, .1, .11), (0, .35, .53, .065, .085), (0, .7, .5, .04, .06), (0, .98, .48, .022, .035)], caudal)


def leg_flipper():
    """Sea-turtle / seal flipper: short limb ending in a long flat paddle."""
    def paddle(c, sd, rr):
        s = 1 if sd == "L" else -1
        foot = Vector(rr[3][:3])
        c.blob(foot + Vector((.06 * s, -.1, .005)), (.07, .2, .016), (0, 0, 22 * s), stiff=2.0)
        c.blob(foot + Vector((.1 * s, -.25, .006)), (.04, .1, .012), (0, 0, 28 * s), stiff=2.0)
    return leg_kit("leg_flipper", [(.12, -.4, .4, .085, .09), (.26, -.45, .26, .062, .06), (.34, -.5, .1, .05, .04), (.38, -.56, .03, .05, .02)],
                   dict(toes=0, toe_len=.03, toe_r=.01, claw=0, spread=0), .42, fdir=(.3, -1, 0), muscle=1.0, extra=paddle)


def acc_wings_feather():
    """Feathered bird wing: a covert-covered arm with long primary flight feathers fanning back.
    Side socket frame: Z out, -Y forward, X down."""
    def build(c):
        c.mats["skin"] = skin_material("feather_" + c.id, FEATHER, 1.6)
        wrist = Vector((-.2, .05, .38))
        arm = sweep(c, [(0, 0, 0), tuple(wrist * .5 + Vector((-.03, 0, 0))), tuple(wrist)], .03, r1=.018, mat=c.mats["skin"], segs=10, rings=20, name="arm")
        for k in range(12):                                         # primaries and secondaries
            u = k / 11
            base = Vector((0, 0, 0)).lerp(wrist, 1 - u * .85) + Vector((0, .02, 0))
            a = math.radians(-20 + 85 * u)
            d = Vector((-math.cos(a) * .35, math.sin(a) * .9 + .25, .2 * (1 - u))).normalized()
            ln = .5 - .22 * u
            side = d.cross(Vector((1, 0, 0))).normalized()

            def F(uu, v, base=base, d=d, side=side, ln=ln):
                w = .05 * math.sin(math.pi * min(1, .12 + uu)) ** .5
                return base + d * (uu * ln) + side * ((v - .3) * w) + Vector((.012 * k / 11, 0, 0))
            sheet(c, F, 10, 3, .004, c.mats["skin"], "feather")
            sweep(c, [tuple(F(uu, .3)) for uu in (0, .5, 1.0)], .004, r1=.001, mat=c.mats["bone"], segs=5, rings=10, name="rachis")
        # covert layer over the arm
        sheet(c, lambda uu, v: Vector((0, 0, 0)).lerp(wrist, uu) + Vector((.01, .03 + .12 * v, -.02 * v)), 12, 4, .01, c.mats["skin"], "coverts")
        return arm
    return acc_kit("acc_wings_feather", 1.0, build, "wing_pair")


def acc_wings_ptero():
    """Pterosaur wing: one enormously long fourth finger carrying a narrow leathery membrane."""
    def build(c):
        wrist = Vector((-.12, .02, .24))
        tip = Vector((.02, .45, .78))

        def F(u, v):
            lead = wrist.lerp(tip, u) if u > 0 else wrist
            arm_p = Vector((0, 0, 0)).lerp(wrist, 1.0)
            edge = lead
            body = Vector((.03, .1 + .35 * u, .02 + .15 * u))
            p = body.lerp(edge, v)
            p.x += math.sin(math.pi * v) * .025
            return p
        main = sheet(c, F, 26, 8, .005, c.mats["skin"], "wing")
        sweep(c, [(0, 0, 0), tuple(wrist)], .02, r1=.014, mat=c.mats["bone"], segs=10, rings=12, name="arm")
        sweep(c, [tuple(wrist), tuple(wrist.lerp(tip, .5) + Vector((-.02, 0, 0))), tuple(tip)], .012, r1=.003, mat=c.mats["bone"], segs=8, rings=24, name="finger")
        for k in range(3):                                        # small grasping fingers at the wrist
            sweep(c, [tuple(wrist), tuple(wrist + Vector((-.01, -.03 - .01 * k, .02 + .01 * k)))], .005, mat=c.mats["keratin"], segs=6, rings=6, name="claw")
        return main
    return acc_kit("acc_wings_ptero", 1.0, build, "wing_pair", membrane=True)


def acc_fins_manta():
    """Manta-like wide pectoral fins along the flanks. Side socket frame: Z out, -Y forward, X down."""
    def build(c):
        c.blob((0, -.02, .1), (.025, .14, .12), stiff=2.0)
        c.blob((0, .04, .26), (.016, .1, .14), (12, 0, 0), stiff=2.0)
        c.blob((.0, .12, .36), (.01, .05, .07), (25, 0, 0), stiff=2.0)
        return c.clay_mesh("fin", tris=3000, displace=.3)
    return acc_kit("acc_fins_manta", .8, build, "fin_pair", membrane=True)


def make_skins_dlc(size=512):
    """Extra skin-gene detail maps: shark denticles and feathers."""
    os.makedirs(SKIN_DIR, exist_ok=True)
    rng = np.random.default_rng(21)
    out = {}
    F1, F2, DX, DY, ID = _vor(26, size, .3, rng, stagger=1.0, stretch=(1.0, 1.4))
    ridge = np.clip(1 - np.abs(DX) / .18, 0, 1) ** 2
    h = (np.clip(1 - F1 / .7, 0, 1) ** .8 * (.7 + .3 * ridge)) * _ss(0, .1, F2 - F1)
    out["denticle"] = (h, 3.0)
    F1, F2, DX, DY, ID = _vor(9, size, .2, rng, stagger=1.0, stretch=(1.0, .6))
    shaft = np.clip(1 - np.abs(DX) / .06, 0, 1) * .25
    barbs = .5 + .5 * np.sin((DY * 40 + np.abs(DX) * 25))
    h = np.clip(1 - F1 / .9, 0, 1) ** .5 * (.75 + .25 * np.clip(-DY, -1, 1)) * (.85 + .15 * barbs) + shaft
    h *= _ss(0, .08, F2 - F1)
    out["feather"] = (h, 4.0)
    for name, (h, strength) in out.items():
        h = (h - h.min()) / (h.max() - h.min() + 1e-9)
        gx = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) * .5 * strength
        gy = (np.roll(h, -1, 0) - np.roll(h, 1, 0)) * .5 * strength
        n = np.stack([-gx, -gy, np.ones_like(h)], -1)
        n /= np.linalg.norm(n, axis=-1, keepdims=True)
        cav = np.clip(1 - (_blur(h, 4) - h) * 6, 0, 1)
        rgba = np.stack([n[..., 0] * .5 + .5, n[..., 1] * .5 + .5, cav, h], -1).astype(np.float32)
        img = bpy.data.images.new("skin_" + name, size, size, alpha=True)
        img.colorspace_settings.name = "Non-Color"
        img.pixels.foreach_set(rgba.ravel())
        img.filepath_raw = os.path.join(SKIN_DIR, f"skin_{name}.png")
        img.file_format = "PNG"
        img.save()
        bpy.data.images.remove(img)
    return list(out)


# ═══════════════════════════════════════ skin detail maps ═══════════════════════════════════════
SKIN_DIR = os.path.join(PROJ, "Assets", "MonsterFusion", "Resources", "Skin")


def _vor(N, size, jitter, rng, stagger=0.0, stretch=(1.0, 1.0)):
    """Tileable Voronoi: F1, F2 (in cell units), and offset (dx, dy) to the nearest point."""
    gy, gx = np.mgrid[0:N, 0:N]
    px = (gx + .5 + stagger * .5 * (gy % 2) + (rng.random((N, N)) - .5) * jitter) / N
    py = (gy + .5 + (rng.random((N, N)) - .5) * jitter) / N
    ys, xs = (np.mgrid[0:size, 0:size] + .5) / size
    F1 = np.full((size, size), 9.0)
    F2 = np.full((size, size), 9.0)
    DX = np.zeros((size, size))
    DY = np.zeros((size, size))
    ID = np.zeros((size, size), np.int32)
    for k, (x0, y0) in enumerate(zip(px.ravel(), py.ravel())):
        dx = xs - x0
        dx -= np.round(dx)
        dy = ys - y0
        dy -= np.round(dy)
        d = np.sqrt((dx * N * stretch[0]) ** 2 + (dy * N * stretch[1]) ** 2)
        closer = d < F1
        F2 = np.where(closer, F1, np.minimum(F2, d))
        F1 = np.where(closer, d, F1)
        DX = np.where(closer, dx * N, DX)
        DY = np.where(closer, dy * N, DY)
        ID = np.where(closer, k, ID)
    return F1, F2, DX, DY, ID


def _fnoise(size, rng, lo, hi, beta=1.0):
    """Tileable band-limited fractal noise in [-1, 1]."""
    w = rng.standard_normal((size, size))
    f = np.fft.fftfreq(size) * size
    fr = np.sqrt(f[None, :] ** 2 + f[:, None] ** 2)
    filt = np.where((fr >= lo) & (fr <= hi), 1.0 / np.maximum(fr, 1) ** beta, 0)
    n = np.real(np.fft.ifft2(np.fft.fft2(w) * filt))
    return n / (np.abs(n).max() + 1e-9)


def _blur(h, r=2):
    out = h.copy()
    for _ in range(r):
        out = (out + np.roll(out, 1, 0) + np.roll(out, -1, 0) + np.roll(out, 1, 1) + np.roll(out, -1, 1)) / 5
    return out


def _ss(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def make_skins(size=512):
    os.makedirs(SKIN_DIR, exist_ok=True)
    rng = np.random.default_rng(7)
    out = {}
    # fine overlapping scales
    F1, F2, DX, DY, ID = _vor(14, size, .35, rng, stagger=1.0)
    dome = np.clip(1 - F1 / .75, 0, 1) ** .6 * (.75 + .25 * np.clip(-DY / .6, -1, 1))
    h = dome * _ss(0, .14, F2 - F1) + .04 * _fnoise(size, rng, 30, 120)
    out["scales"] = (h, 5.0)
    # big keeled scutes
    F1, F2, DX, DY, ID = _vor(5, size, .25, rng, stagger=1.0, stretch=(1.0, 1.25))
    keel = np.clip(1 - np.abs(DX) / .25, 0, 1) ** 2 * .25
    h = _ss(0, .12, F2 - F1) * (.7 + .2 * np.clip(1 - F1, 0, 1) + keel) + .05 * _fnoise(size, rng, 20, 90)
    pits = _vor(40, size, 1.0, rng)[0]
    h -= .08 * np.clip(1 - pits / .25, 0, 1)
    out["scutes"] = (h, 6.0)
    # warts of mixed size
    F1, F2, DX, DY, ID = _vor(9, size, 1.0, rng)
    rad = .3 + .25 * ((ID * 7919) % 97) / 97
    big = np.clip(1 - F1 / rad, 0, 1) ** 1.6 * (((ID * 104729) % 10) < 7)
    F1b = _vor(22, size, 1.0, rng)[0]
    small = np.clip(1 - F1b / .35, 0, 1) ** 1.6 * .45
    h = np.maximum(big, small) + .06 * _fnoise(size, rng, 25, 140)
    out["warts"] = (h, 4.0)
    # chitin: few smooth plates, sharp seams, fine pits
    F1, F2, DX, DY, ID = _vor(3, size, .7, rng)
    pits = _vor(48, size, 1.0, rng)[0]
    h = _ss(0, .06, F2 - F1) * (.85 + .15 * np.clip(1 - F1 / 1.2, 0, 1)) - .05 * np.clip(1 - pits / .2, 0, 1)
    out["chitin"] = (h, 5.0)
    # smooth wet skin: soft creases and pores
    n1 = _fnoise(size, rng, 3, 14)
    n2 = _fnoise(size, rng, 10, 40)
    crease = 1 - np.abs(n1) ** .5
    pores = _vor(60, size, 1.0, rng)[0]
    h = .55 * (1 - crease) + .25 * n2 - .12 * np.clip(1 - pores / .22, 0, 1)
    out["smooth"] = (h, 3.0)
    for name, (h, strength) in out.items():
        h = (h - h.min()) / (h.max() - h.min() + 1e-9)
        gx = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) * .5 * strength
        gy = (np.roll(h, -1, 0) - np.roll(h, 1, 0)) * .5 * strength
        n = np.stack([-gx, -gy, np.ones_like(h)], -1)
        n /= np.linalg.norm(n, axis=-1, keepdims=True)
        cav = np.clip(1 - (_blur(h, 4) - h) * 6, 0, 1)
        rgba = np.stack([n[..., 0] * .5 + .5, n[..., 1] * .5 + .5, cav, h], -1).astype(np.float32)
        img = bpy.data.images.new("skin_" + name, size, size, alpha=True)
        img.colorspace_settings.name = "Non-Color"
        img.pixels.foreach_set(rgba.ravel())
        img.filepath_raw = os.path.join(SKIN_DIR, f"skin_{name}.png")
        img.file_format = "PNG"
        img.save()
        bpy.data.images.remove(img)
    return list(out)


PARTS = {f.__name__: f for f in (torso_lean, torso_mid, torso_heavy, torso_hexa,
                                 head_predator, head_beast, head_heavy, head_amphibian, head_insect,
                                 leg_clawed, leg_talon, leg_pillar, leg_insect, leg_tentacle,
                                 tail_whip, tail_spiked, tail_club, tail_fin, tail_stub,
                                 head_beak, head_shark, head_angler, tail_feather, tail_fluke, tail_shark, leg_flipper)}
ACCS = {f.__name__: f for f in (acc_horns_curved, acc_horns_long, acc_horn_nose, acc_tusks_long, acc_tusks_sabre,
                                acc_frill_membrane, acc_frill_bone, acc_back_spikes, acc_back_plates, acc_back_sail,
                                acc_fins_side, acc_wings_membrane, acc_wings_insect, acc_gills, acc_fin_dorsal,
                                acc_wings_feather, acc_wings_ptero, acc_fins_manta)}
KIND = {"torso": "torso", "head": "head", "front": "leg", "tail": "tail"}
