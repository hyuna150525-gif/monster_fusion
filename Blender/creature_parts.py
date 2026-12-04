"""Modular creature parts (loaded after creature_kit.py into the same namespace).

A gene-donor species is sculpted as ONE continuous creature (so the pure species is seamless), then cut
at its joints into parts: torso (spine_*), head (neck_*/head/jaw), front legs (leg_FL/FR_*),
hind legs (leg_BL/BR_*), tail (tail_*).
Every cut is replaced by a standard ring: an ellipse of RING_N vertices with a fixed aspect per joint
type, built from the joint frame (point p, outward direction d, reference 'up' e2). Torso and part
get identical rings, so ANY species' part scaled by (socket b / part b) and rotated from its frame
to the socket frame welds onto any torso vertex-for-vertex. Ring vertices carry radial normals and are
skinned 100% to a static bone (torso side: chest/hips/mid spine bone; part side: '<chain>_root'), so the
weld never opens while animating.
Each part gets its own UV atlas + textures (albedo, normal, mask = R tint, G AO, B pattern, A smoothness,
[+ emission]) and armature, exported as Resources/Parts/{id}_{slot}.fbx; joints/palette go to {id}.json.
"""
import json

SLOTS = ("torso", "head", "front", "hind", "tail")
TRIS = dict(torso=11000, head=10000, front=6000, hind=6000, tail=3500)
TEX = dict(torso=2048, head=2048, front=1024, hind=1024, tail=1024, acc=1024)
RING_N = 24
ASPECT = dict(head=1.15, tail=1.0, front=1.0, mid=1.0, hind=1.0)
PARTS_DIR = os.path.join(PROJ, "Assets", "MonsterFusion", "Resources", "Parts")
PTEX_DIR = os.path.join(PROJ, "Assets", "MonsterFusion", "Textures", "Parts")


def bone_slot(name):
    n = (name or "").lower()
    if n.startswith("spine"):
        return "torso"
    if n.startswith(("neck", "head", "jaw")):
        return "head"
    if n.startswith("leg_m"):
        return "mid"          # hexapod mid legs are rebuilt from the front-leg gene in Unity
    if n.startswith("leg_f"):
        return "front"
    if n.startswith("leg_b"):
        return "hind"
    if n.startswith("tail"):
        return "tail"
    return "torso"


def U(v):
    """Blender → Unity coordinates (creature faces -Y in Blender, +Z in Unity)."""
    return [round(-v[0], 5), round(v[2], 5), round(-v[1], 5)]


class Creature:
    def __init__(self, cid, length, info=None, budget=1.0):
        self.id = cid
        self.L = length
        self.res = length / 360.0
        self.info = dict(info or {})
        self.coll = bpy.data.collections.new("C_" + cid)
        bpy.context.scene.collection.children.link(self.coll)
        self.mb = bpy.data.metaballs.new("MB_" + cid)
        self.mb.resolution = self.mb.render_resolution = self.res
        self.mb.threshold = .6
        self.mbo = link(bpy.data.objects.new("MB_" + cid, self.mb), self.coll)
        self.slot = "torso"
        self.slot_mat = {}
        self.bones = {}
        self.parts = []          # (obj, bone, slot)
        self.mats = {}
        self.teeth_req = []
        self.joints = {}         # name -> dict(slot, p, d, up, seed, torso_bone, side, root, chain0)
        self.bodies = {}
        self.rigs = {}
        self.lum = {}
        self.budget = budget
        self.skin_cfg = {}
        self.spine_n = 3
        self.rnd = random.Random(sum(map(ord, cid)))
        self.single = None       # part-library kit: the one slot exported as '{id}'
        self.sock_req = []       # accessory sockets (rays onto the final surface)
        self.sockets = []
        self.uvm = {}            # metres per UV unit, per slot (skin detail tiling)
        self.whole = False       # boss: one uncut creature, every bone in one rig
        self.out_dir = None

    def slot_of(self, bone):
        return "torso" if self.whole else bone_slot(bone)

    def fname(self, slot):
        return self.id if self.single == slot else f"{self.id}_{slot}"

    # ───────────── accessory sockets ─────────────
    def socket(self, name, origin, direction, bone, fwd=(0, -1, 0), size=.1, mirror=False, center=False, spacing=0.0):
        """Mount point for horns/tusks/frills/back rows/fins. Surface sockets cast a ray from `origin`
        along `direction` onto the final mesh (p = hit, n = surface normal); center sockets use origin
        as p and -direction as n."""
        self.sock_req.append(dict(name=name, o=Vector(origin), d=Vector(direction).normalized(), bone=bone,
                                  f=Vector(fwd).normalized(), s=size, mirror=mirror, center=center, spacing=spacing))

    def resolve_sockets(self):
        from mathutils.bvhtree import BVHTree
        verts, polys = [], []
        for ob in self.bodies.values():
            off = len(verts)
            verts += [v.co.copy() for v in ob.data.vertices]
            polys += [tuple(i + off for i in pl.vertices) for pl in ob.data.polygons]
        bvh = BVHTree.FromPolygons(verts, polys) if polys else None
        self.sockets = []
        for r in self.sock_req:
            if r["center"]:
                p, n = r["o"], -r["d"]
            else:
                hit = bvh.ray_cast(r["o"], r["d"], 10.0) if bvh else (None,)
                if hit[0] is None:
                    self.socket_warn = getattr(self, "socket_warn", []) + [r["name"]]
                    continue
                p, n = hit[0] - hit[1] * r["s"] * .08, hit[1]
                if n.dot(r["d"]) > 0:
                    n = -n
            f = r["f"] - n * r["f"].dot(n)
            if f.length < 1e-4:
                f = Vector((0, 0, 1)) - n * n.z
            self.sockets.append(dict(name=r["name"], bone=r["bone"], p=p, n=n.normalized(), f=f.normalized(), s=r["s"],
                                     mirror=r["mirror"], spacing=r["spacing"]))

    # ───────────── clay ─────────────
    def blob(self, c, r, rot=(0, 0, 0), neg=False, stiff=2.0):
        """Single ellipsoid. r = (rx, ry, rz) surface radii (m). rot: euler degrees or Quaternion."""
        e = self.mb.elements.new(type="ELLIPSOID")
        e.co = Vector(c)
        e.radius = 1.0
        e.size_x, e.size_y, e.size_z = (max(1e-4, v / K) for v in r)
        if isinstance(rot, Quaternion):
            e.rotation = rot
        else:
            from mathutils import Euler
            e.rotation = Euler([math.radians(a) for a in rot]).to_quaternion()
        e.use_negative = neg
        e.stiffness = stiff
        return e

    @staticmethod
    def _dense(pts):
        dense = spline(pts, 60)
        P = [Vector(p[:3]) for p in dense]
        cum = [0.0]
        for a, b in zip(P, P[1:]):
            cum.append(cum[-1] + (b - a).length)
        return dense, P, cum

    def at(self, pts, u):
        """Point on a tube at arc fraction u: (pos, rw, rh, tangent)."""
        dense, P, cum = self._dense(pts)
        d = u * cum[-1]
        for k in range(1, len(cum)):
            if cum[k] >= d:
                f = (d - cum[k - 1]) / max(1e-9, cum[k] - cum[k - 1])
                a, b = dense[k - 1], dense[k]
                return (P[k - 1].lerp(P[k], f), a[3] + (b[3] - a[3]) * f, a[4] + (b[4] - a[4]) * f,
                        (P[k] - P[k - 1]).normalized())
        return P[-1], dense[-1][3], dense[-1][4], (P[-1] - P[-2]).normalized()

    def sub(self, pts, u0, u1, n=5):
        return [tuple(self.at(pts, u0 + (u1 - u0) * i / (n - 1))[0]) for i in range(n)]

    def tube(self, pts, up=(0, 0, 1), stiff=2.0, spacing=.4):
        """Tapered elliptical tube through rows (x,y,z,rw,rh): rw lateral, rh along 'up'."""
        dense, P, cum = self._dense(pts)
        last = None
        n = len(dense)
        for k, p in enumerate(dense):
            rw, rh = p[3], p[4]
            step = spacing * min(rw, rh)
            if last is not None and cum[k] - last < step and k != n - 1:
                continue
            last = cum[k]
            t = P[min(k + 1, n - 1)] - P[max(k - 1, 0)]
            if t.length < 1e-6:
                t = Vector((0, -1, 0))
            e = self.mb.elements.new(type="ELLIPSOID")
            e.co = P[k]
            e.radius = 1.0
            e.rotation = _frame(t, up)
            e.size_x = min(rw, rh) / (K * CF)
            e.size_y = rw / (K * CF)
            e.size_z = rh / (K * CF)
            e.stiffness = stiff
        return dense

    def joint(self, name, slot, p, d, seed, torso_bone, root, chain0, up=(0, 0, 1), side="", cands=None):
        """A cut between the torso and a part. p: ring centre, d: outward limb direction,
        seed: a point deep inside the part, torso_bone: 'chest' | 'hips' | 'mid',
        root: the part's static socket bone, chain0: its first animated bone (pivots at the ring).
        cands: alternative (p, d) further out along the limb, tried in order if the section is not clean."""
        d = Vector(d).normalized()
        up = Vector(up)
        e2 = (up - d * up.dot(d)).normalized()
        self.joints[name] = dict(slot=slot, p=Vector(p), d=d, up=e2, upref=up, seed=Vector(seed), torso_bone=torso_bone,
                                 root=root, chain0=chain0, bone0=chain0, side=side, kind=name.split("_")[0],
                                 cands=cands or [(Vector(p), d)])

    def bone(self, name, head, tail, parent=None):
        self.bones[name] = (Vector(head), Vector(tail), parent)

    def chain_bones(self, prefix, pts, n, parent, start=0):
        """n bones evenly along a polyline of points."""
        dense = spline([list(p[:3]) + [0, 0] for p in pts], 30)
        P = [Vector(p[:3]) for p in dense]
        lens = [0]
        for a, b in zip(P, P[1:]):
            lens.append(lens[-1] + (b - a).length)
        total = lens[-1]

        def at(d):
            for k in range(1, len(lens)):
                if lens[k] >= d:
                    f = (d - lens[k - 1]) / max(1e-9, lens[k] - lens[k - 1])
                    return P[k - 1].lerp(P[k], f)
            return P[-1]
        prev = parent
        for k in range(n):
            nm = f"{prefix}_{k + start}"
            self.bone(nm, at(total * k / n), at(total * (k + 1) / n), prev)
            prev = nm
        return prev

    # ───────────── joints of a typical body ─────────────
    def neck_joint(self, neck, s, seed, n=2):
        """Head part = neck from arc fraction s onwards + skull. Bones neck_0..n-1 start at the ring."""
        p, rw, rh, t = self.at(neck, s)
        cands = [self.at(neck, min(.9, s + k * .05))[0::3] for k in range(7)]
        self.joint("head", "head", p, t, seed, "chest", "neck_root", "neck_0", up=(0, 0, 1), cands=cands)
        self.chain_bones("neck", self.sub(neck, s, 1, 4), n, None)
        h = self.bones.get("head")
        if h:
            self.bones["head"] = (h[0], h[1], f"neck_{n - 1}")

    def tail_joint(self, tail, s, n=6):
        p, rw, rh, t = self.at(tail, s)
        cands = [self.at(tail, min(.6, s + k * .04))[0::3] for k in range(8)]
        self.joint("tail", "tail", p, t, tail[-1][:3], "hips", "tail_root", "tail_0", up=(0, 0, 1), cands=cands)
        self.chain_bones("tail", self.sub(tail, s, 1, 6), n, None)

    def spine(self, body, n=3):
        """spine_0 (hips) .. spine_n-1 (chest) along torso rows given front→back."""
        self.spine_n = n
        self.chain_bones("spine", [b[:3] for b in reversed(body)], n, None)

    # ───────────── detail parts ─────────────
    def _part_mesh(self, name, bm, bone, mat):
        me = bpy.data.meshes.new(name)
        bm.to_mesh(me)
        bm.free()
        ob = link(bpy.data.objects.new(name, me), self.coll)
        ob.data.materials.append(mat)
        for p in me.polygons:
            p.use_smooth = True
        a = me.attributes.new("ao", "FLOAT", "POINT")
        a.data.foreach_set("value", [1.0] * len(me.vertices))
        self.parts.append((ob, bone, self.slot_of(bone) if bone else self.slot))
        return ob

    def spike(self, base, tip, r, bend=(0, 0, 0), bone=None, mat=None, segs=8, rings=7, flat=1.0, name="spike"):
        """Curved tapered horn/claw/tooth. bend = offset of the curve's middle control point."""
        base, tip, bend = Vector(base), Vector(tip), Vector(bend)
        mid = (base + tip) / 2 + bend
        bm = bmesh.new()
        grad = bm.verts.layers.float.new("grad")
        rings_v = []
        for i in range(rings + 1):
            t = i / rings
            p = (1 - t) ** 2 * base + 2 * (1 - t) * t * mid + t * t * tip
            d = 2 * (1 - t) * (mid - base) + 2 * t * (tip - mid)
            q = _frame(d, (0, 0, 1) if abs(d.normalized().z) < .9 else (0, -1, 0))
            rad = r * (1 - t) ** .85 + r * .03
            ring = []
            for s in range(segs):
                a = 2 * math.pi * s / segs
                v = bm.verts.new(p + q @ Vector((0, math.cos(a) * rad, math.sin(a) * rad * flat)))
                v[grad] = t
                ring.append(v)
            rings_v.append(ring)
        for i in range(rings):
            for s in range(segs):
                bm.faces.new((rings_v[i][s], rings_v[i][(s + 1) % segs], rings_v[i + 1][(s + 1) % segs], rings_v[i + 1][s]))
        cap = bm.verts.new(tip + (tip - mid).normalized() * r * .05)
        cap[grad] = 1.0
        for s in range(segs):
            bm.faces.new((rings_v[-1][s], rings_v[-1][(s + 1) % segs], cap))
        bc = bm.verts.new(base)
        bc[grad] = 0
        for s in range(segs):
            bm.faces.new((rings_v[0][(s + 1) % segs], rings_v[0][s], bc))
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        return self._part_mesh(name, bm, bone, mat or self.mats["keratin"])

    def eye(self, c, r, look, bone="head", mat=None):
        bm = bmesh.new()
        bmesh.ops.create_uvsphere(bm, u_segments=20, v_segments=14, radius=r)
        ob = self._part_mesh("eye", bm, bone, mat or self.mats["eye"])
        ob.location = Vector(c)
        ob.rotation_mode = "QUATERNION"
        ob.rotation_quaternion = Vector((0, 0, 1)).rotation_difference(Vector(look).normalized())
        return ob

    def plate(self, c, r, rot=(0, 0, 0), bone=None, mat=None, thick=.18, curl=.5):
        """Carapace / armour plate: a shallow curved shell with a thick rim."""
        bm = bmesh.new()
        bmesh.ops.create_uvsphere(bm, u_segments=24, v_segments=12, radius=1.0)
        bmesh.ops.delete(bm, geom=[v for v in bm.verts if v.co.z < -.05], context="VERTS")
        for v in bm.verts:
            v.co.z = v.co.z * curl
        ret = bmesh.ops.extrude_face_region(bm, geom=bm.faces[:])
        ev = [e for e in ret["geom"] if isinstance(e, bmesh.types.BMVert)]
        for v in ev:
            v.co.z -= thick
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        bmesh.ops.scale(bm, vec=Vector(r), verts=bm.verts)
        from mathutils import Euler
        q = rot if isinstance(rot, Quaternion) else Euler([math.radians(a) for a in rot]).to_quaternion()
        bmesh.ops.rotate(bm, verts=bm.verts, cent=(0, 0, 0), matrix=q.to_matrix())
        bmesh.ops.translate(bm, verts=bm.verts, vec=Vector(c))
        g = bm.verts.layers.float.new("grad")
        for v in bm.verts:
            v[g] = .5
        return self._part_mesh("plate", bm, bone, mat or self.mats.get("chitin") or self.mats["keratin"])

    # ───────────── anatomy helpers ─────────────
    # ───────────── anatomy helpers ─────────────
    def leg(self, side, pts, parent=None, toes=5, toe_len=.1, toe_r=.02, claw=.04, spread=60, muscle=1.0,
            foot_dir=None, claw_mat=None, toe_down=0.0, cut=.62):
        """pts: 4 rows (x,y,z,rw,rh) = hip/shoulder, knee/elbow, ankle/wrist, foot centre.
        The leg is cut from the torso at fraction `cut` of the upper segment; leg_{side}_0 pivots there."""
        P = [Vector(p[:3]) for p in pts]
        self.tube(pts, up=(0, -1, 0))
        if muscle > 0:
            m = P[0].lerp(P[1], .35)
            d = P[1] - P[0]
            self.blob(m, (d.length * .42, pts[0][3] * muscle, pts[0][4] * 1.05 * muscle), _frame(d, (0, -1, 0)), stiff=1.6)
            m2 = P[1].lerp(P[2], .25)
            d2 = P[2] - P[1]
            self.blob(m2, (d2.length * .32, pts[1][3] * .85 * muscle, pts[1][4] * .95 * muscle), _frame(d2, (0, -1, 0)), stiff=1.6)
        fd = Vector(foot_dir or (0, -1, 0)).normalized()
        sgn = 1 if side.endswith("L") else -1   # creature's left is +X (it faces -Y)
        foot = P[3]
        for t in range(toes):
            a = math.radians(-spread / 2 + spread * t / max(1, toes - 1)) if toes > 1 else 0
            a *= sgn
            dirv = Matrix.Rotation(a, 3, "Z") @ fd
            ln = toe_len * (1 - .35 * abs(t - (toes - 1) / 2) / max(1, (toes - 1) / 2))
            base = foot + dirv * pts[3][3] * .5
            tip = base + dirv * ln
            tip.z = max(toe_r * .8, tip.z - toe_down)
            knuck = base.lerp(tip, .5) + Vector((0, 0, toe_r * .6))
            self.tube([(*base, toe_r * 1.2, toe_r), (*knuck, toe_r * .9, toe_r * .85), (*tip, toe_r * .7, toe_r * .6)], up=(0, 0, 1))
            if claw:
                cb = tip + dirv * toe_r * .2
                ct = cb + dirv * claw + Vector((0, 0, -claw * .55))
                ct.z = max(.002, ct.z)
                self.spike(cb, ct, toe_r * .62, bend=Vector((0, 0, claw * .2)), bone=f"leg_{side}_2",
                           mat=claw_mat, name="claw", flat=1.15)
        pc = P[0].lerp(P[1], cut)
        kind = {"F": "front", "M": "mid", "B": "hind"}[side[0]]
        slot = {"front": "front", "mid": "mid", "hind": "hind"}[kind]
        tb = {"front": "chest", "mid": "mid", "hind": "hips"}[kind]
        cands = [(P[0].lerp(P[1], f), P[1] - P[0]) for f in (cut, cut + .08, cut + .16, cut + .24, .9, cut + .04, cut + .12, cut + .2, cut - .05, cut - .1)]
        cands += [(P[1].lerp(P[2], f), P[2] - P[1]) for f in (.12, .25, .4, .55)]
        self.joint(f"{kind}_{side[1]}", slot, pc, P[1] - P[0], foot, tb, f"leg_{side}_root", f"leg_{side}_0",
                   up=(0, -1, 0), side=side[1], cands=cands)
        self.bone(f"leg_{side}_0", pc, P[1], parent)
        self.bone(f"leg_{side}_1", P[1], P[2], f"leg_{side}_0")
        self.bone(f"leg_{side}_2", P[2], foot + fd * pts[3][3] * .6, f"leg_{side}_1")

    def tentacle(self, side, pts, n_bones=6, cut=.22, seed_row=4, suckers=True):
        """Octopus arm used as a leg: rows run from the hip out, down onto the ground and curl at the tip.
        Bones leg_{side}_0..n-1 follow the arm from the ring outwards."""
        self.tube(pts, up=(0, 0, 1), stiff=2.0)
        dense, P, cum = self._dense(pts)
        total = cum[-1]
        if suckers:
            u = cut + .1
            while u < .96:
                p, rw, rh, t = self.at(pts, u)
                r = min(rw, rh)
                if r < .013:
                    break
                dn = Vector((0, 0, -1)) - t * (-t.z)
                if dn.length < .2:
                    dn = t.cross(Vector((1, 0, 0)))
                dn.normalize()
                lat = t.cross(dn).normalized()
                sr = r * .3
                for s in (1, -1):
                    c0 = p + dn * r * .8 + lat * s * r * .45
                    self.blob(c0, (sr * .55, sr, sr), _frame(dn, tuple(t)), stiff=2.0)
                    self.blob(c0 + dn * sr * .5, (sr * .45,) * 3, neg=True, stiff=2.2)
                u += r * .85 / total
        kind = {"F": "front", "M": "mid", "B": "hind"}[side[0]]
        tb = {"front": "chest", "mid": "mid", "hind": "hips"}[kind]
        p, rw, rh, t = self.at(pts, cut)
        cands = [self.at(pts, min(.6, cut + k * .035))[0::3] for k in range(10)]
        self.joint(f"{kind}_{side[1]}", kind, p, t, pts[seed_row][:3], tb, f"leg_{side}_root", f"leg_{side}_0",
                   up=(0, -1, 0), side=side[1], cands=cands)
        self.chain_bones(f"leg_{side}", self.sub(pts, cut, 1, 12), n_bones, None)

    def stub(self, name, slot, rows, s, torso_bone, root, chain0, up=(0, 0, 1), side="", tube_up=(0, 0, 1)):
        """Short limb stump on a torso kit: only the torso side of its ring is kept."""
        self.tube(rows, up=tube_up)
        p, rw, rh, t = self.at(rows, s)
        cands = [self.at(rows, min(.85, s + k * .06))[0::3] for k in range(6)] + \
                [self.at(rows, max(.08, s - k * .06))[0::3] for k in (1, 2, 3)]
        self.joint(name, slot, p, t, rows[-1][:3], torso_bone, root, chain0, up=up, side=side, cands=cands)

    def head(self, N, L, w, h, snout_w, snout_h, parent, fwd=(0, -1, 0), open_deg=6, teeth=12, tooth=.03,
             eye_r=.03, eye_at=(.32, .78, .52), brow=1.0, cheek=1.0, jaw_h=.7, nostril=True,
             tooth_mat=None, prefix="", eye_mat=None, skull_up=0.0, snout_taper=1.0):
        """Reptile/predator head in the current slot. N = neck end (skull base)."""
        N = Vector(N)
        f = Vector(fwd).normalized()
        side = Vector((0, 0, 1)).cross(f).normalized()
        u = f.cross(side).normalized()
        if u.z < 0:
            u = -u
        P = lambda a, b=0.0, c=0.0: N + f * (a * L) + u * (b * h) + side * (c * w)
        st = snout_taper
        sk = [
            (*P(-.05, .05), w * .85, h * .8),
            (*P(.25, .2 + skull_up), w, h),
            (*P(.55, .05), snout_w * 1.12, snout_h * 1.12),
            (*P(.8, -.03), snout_w * (1 - .12 * st), snout_h * .9),
            (*P(.94, -.08), snout_w * (1 - .4 * st), snout_h * .68),
            (*P(1.0, -.12), snout_w * (1 - .7 * st), snout_h * .42),
        ]
        self.tube(sk, up=tuple(u))
        mouth_z = -.05 - .9 * snout_h / h
        hinge = P(.12, -.35)
        R = Matrix.Rotation(math.radians(open_deg), 3, side)
        rot = lambda p: hinge + R @ (Vector(p) - hinge)
        jh = snout_h * jaw_h
        jz = mouth_z - jh / h * 1.05
        chin = P(.97, jz - .05)
        jw = [
            (*hinge, w * .78, h * .5),
            (*rot(P(.45, jz)), snout_w * 1.0, jh),
            (*rot(P(.8, jz - .02)), snout_w * (1 - .18 * st), jh * .9),
            (*rot(P(.93, jz - .04)), snout_w * (1 - .45 * st), jh * .75),
            (*rot(chin), snout_w * (1 - .7 * st), jh * .55),
        ]
        self.tube(jw, up=tuple(u))
        m0, m1 = P(.5, mouth_z), P(1.02, mouth_z - .08)
        mc = (m0 + rot(m0)) / 2 * .5 + (m1 + rot(m1)) / 2 * .5
        self.blob(mc, ((m1 - m0).length * .5, snout_w * 1.4, snout_h * .05), _frame(m1 - m0, tuple(u)), neg=True, stiff=1.0)
        for s in (1, -1):
            if cheek:
                self.blob(P(.12, -.1, .7 * s), (L * .14, w * .32 * cheek, h * .42 * cheek), _frame(f, tuple(u)), stiff=1.6)
            if brow:
                self.blob(P(eye_at[0], eye_at[2] + .28, eye_at[1] * s * .92), (L * .09, w * .2 * brow, h * .14 * brow),
                          _frame(f, tuple(u)), stiff=1.8)
            if nostril:
                self.blob(P(.94, .3, .45 * s * snout_w / w), (L * .018, w * .05, h * .05), neg=True, stiff=2.5)
        if eye_r:
            for s in (1, -1):
                ec = P(eye_at[0], eye_at[2], eye_at[1] * s)
                self.blob(ec, (eye_r * 1.05,) * 3, neg=True, stiff=2.0)
                for k in (1, -1):
                    self.blob(ec + u * (eye_r * .95 * k) + side * s * eye_r * .1,
                              (eye_r * 1.25, eye_r * .45, eye_r * .38), _frame(f, tuple(u)), stiff=2.2)
                look = side * s * .85 + f * .45 + u * .1
                self.eye(ec - side * s * eye_r * .5, eye_r, look, bone=prefix + "head", mat=eye_mat)
        if teeth:
            tm = tooth_mat or self.mats["tooth"]
            up_r, f_r = R @ u, R @ f
            for s in (1, -1):
                for k in range(teeth):
                    t = .44 + .52 * k / max(1, teeth - 1)
                    ln = tooth * (.55 + .7 * math.sin(math.pi * (t - .2) / .9)) * (1.0 + .25 * self.rnd.random())
                    self.teeth_req.append(dict(m=P(t, mouth_z + .35 * snout_h / h), up=u, f=f, lat=side * s, ln=ln,
                                               reach=snout_h * 2.5, gum=snout_h * .9, bone=prefix + "head", mat=tm, slot=self.slot))
                    lt = t - .03
                    self.teeth_req.append(dict(m=rot(P(lt, mouth_z - .45 * jaw_h * snout_h / h)), up=-up_r, f=f_r, lat=side * s,
                                               ln=ln * .8, reach=snout_h * 2.0, gum=jh * .9, bone=prefix + "jaw", mat=tm, slot=self.slot))
        self.bone(prefix + "head", N, P(.6, .1), parent)
        self.bone(prefix + "jaw", hinge, rot(chin), prefix + "head")
        return dict(P=P, f=f, u=u, side=side, hinge=hinge)

    # ───────────── meshing ─────────────
    def build(self, displace=1.0, smooth=3):
        dg = bpy.context.evaluated_depsgraph_get()
        me = bpy.data.meshes.new_from_object(self.mbo.evaluated_get(dg))
        body = link(bpy.data.objects.new(f"{self.id}_full", me), self.coll)
        bpy.data.objects.remove(self.mbo)
        bpy.data.metaballs.remove(self.mb)
        rm = body.modifiers.new("remesh", "REMESH")
        rm.mode = "VOXEL"
        rm.voxel_size = self.res * 1.1
        tex = bpy.data.textures.get("lump_" + self.id) or bpy.data.textures.new("lump_" + self.id, "CLOUDS")
        tex.noise_scale = self.L * .06
        tex.noise_depth = 3
        d = body.modifiers.new("lumps", "DISPLACE")
        d.texture = tex
        d.texture_coords = "GLOBAL"
        d.strength = self.L * .006 * displace
        sm = body.modifiers.new("smooth", "SMOOTH")
        sm.factor = .5
        sm.iterations = smooth
        self._apply(body)
        for p in body.data.polygons:
            p.use_smooth = True
        body.data.materials.append(self.mats[self.slot_mat.get("torso", "skin")])
        self.place_teeth(body)
        # cut the dense mesh (thin limbs keep enough resolution for clean rings), then decimate each
        # part with its ring vertices locked, then occlusion against the whole re-assembled body
        self.cut(body)
        for slot, ob in self.bodies.items():
            self._decimate(ob, int(TRIS[slot] * self.budget))
        from mathutils.bvhtree import BVHTree
        verts, polys = [], []
        for ob in self.bodies.values():
            off = len(verts)
            verts += [v.co.copy() for v in ob.data.vertices]
            polys += [tuple(i + off for i in pl.vertices) for pl in ob.data.polygons]
        whole = BVHTree.FromPolygons(verts, polys)
        for ob in self.bodies.values():
            self.vertex_ao(ob, bvh=whole)
        self.resolve_sockets()
        return self.bodies

    def clay_mesh(self, name, tris=4000, displace=1.0, smooth=3, mat="skin"):
        """Metaball clay → organic mesh without cutting (accessories)."""
        dg = bpy.context.evaluated_depsgraph_get()
        me = bpy.data.meshes.new_from_object(self.mbo.evaluated_get(dg))
        ob = link(bpy.data.objects.new(name, me), self.coll)
        bpy.data.objects.remove(self.mbo)
        rm = ob.modifiers.new("remesh", "REMESH")
        rm.mode = "VOXEL"
        rm.voxel_size = self.res * 1.1
        tex = bpy.data.textures.get("lump_" + self.id) or bpy.data.textures.new("lump_" + self.id, "CLOUDS")
        tex.noise_scale = self.L * .06
        d = ob.modifiers.new("lumps", "DISPLACE")
        d.texture = tex
        d.texture_coords = "GLOBAL"
        d.strength = self.L * .006 * displace
        sm = ob.modifiers.new("smooth", "SMOOTH")
        sm.factor = .5
        sm.iterations = smooth
        self._apply(ob)
        self._decimate(ob, tris)
        for p in ob.data.polygons:
            p.use_smooth = True
        ob.data.materials.append(self.mats[mat])
        return ob

    def _decimate(self, ob, target):
        me = ob.data
        n = sum(len(p.vertices) - 2 for p in me.polygons)
        if n <= target:
            return
        ra = me.attributes.get("ring")
        vals = [0] * len(me.vertices)
        if ra:
            ra.data.foreach_get("value", vals)
        vg = ob.vertex_groups.new(name="_dec")
        free = [i for i, r in enumerate(vals) if r == 0]
        vg.add(free, 1.0, "REPLACE")
        rings_before = sum(1 for r in vals if r)
        dc = ob.modifiers.new("dec", "DECIMATE")
        dc.ratio = target / n
        dc.vertex_group = "_dec"
        dc.vertex_group_factor = 1.0
        backup = me.copy()
        self._apply(ob)
        ra = ob.data.attributes.get("ring")
        after = [0] * len(ob.data.vertices)
        if ra:
            ra.data.foreach_get("value", after)
        if sum(1 for r in after if r) != rings_before:
            # a ring vertex was collapsed: keep the undecimated part rather than break the weld
            old = ob.data
            ob.data = backup
            bpy.data.meshes.remove(old)
            self.dec_warn = getattr(self, "dec_warn", []) + [ob.name]
        else:
            bpy.data.meshes.remove(backup)
        g = ob.vertex_groups.get("_dec")
        if g:
            ob.vertex_groups.remove(g)

    def place_teeth(self, body):
        """Plant each tooth on the actual gum: find the lip wall sideways, then the gum surface vertically."""
        from mathutils.bvhtree import BVHTree
        dg = bpy.context.evaluated_depsgraph_get()
        bvh = BVHTree.FromObject(body, dg)
        placed = 0
        for r in self.teeth_req:
            m, up, f, lat, ln = Vector(r["m"]), Vector(r["up"]).normalized(), Vector(r["f"]), Vector(r["lat"]), r["ln"]
            hit = bvh.ray_cast(m, lat, r["reach"])
            if hit[0] is None:
                continue
            width = (hit[0] - m).length
            col_p = m + lat * width * .72
            g = bvh.ray_cast(col_p, -up, r["gum"])
            if g[0] is None or g[1].dot(-up) < .3:
                continue
            base = g[0] + up * ln * .3
            tip = g[0] - up * ln + f * ln * .12 + lat * ln * .05
            self.spike(base, tip, ln * .2, bend=f * (-ln * .1), bone=r["bone"], mat=r["mat"], name="tooth", segs=7, rings=5)
            placed += 1
        self.teeth_placed = placed

    def vertex_ao(self, ob, rays=14, bvh=None):
        """Ambient occlusion per vertex by ray casting (attribute 'ao', baked into the mask)."""
        from mathutils.bvhtree import BVHTree
        me = ob.data
        if bvh is None:
            bvh = BVHTree.FromPolygons([v.co for v in me.vertices], [tuple(p.vertices) for p in me.polygons])
        dist = self.L * .12
        ga = math.pi * (3 - math.sqrt(5))
        dirs = []
        for i in range(rays):
            z = 1 - (i + .5) / rays
            r = math.sqrt(1 - z * z)
            dirs.append(Vector((math.cos(i * ga) * r, math.sin(i * ga) * r, z)))
        vals = []
        zup = Vector((0, 0, 1))
        for v in me.vertices:
            n = v.normal
            q = zup.rotation_difference(n)
            o = v.co + n * self.res * .6
            occ = sum(1 for d in dirs if bvh.ray_cast(o, q @ d, dist)[0] is not None)
            vals.append(1.0 - .85 * occ / rays)
        a = me.attributes.get("ao") or me.attributes.new("ao", "FLOAT", "POINT")
        a.data.foreach_set("value", vals)

    # ───────────── cutting into parts ─────────────
    @staticmethod
    def _cycle(verts):
        """Longest closed boundary cycle through the given verts, in walking order."""
        vs = set(verts)
        adj = {v: [] for v in vs}
        for v in vs:
            for e in v.link_edges:
                o = e.other_vert(v)
                if o in vs and e.is_boundary:
                    adj[v].append(o)
        seen, best = set(), []
        for v0 in vs:
            if v0 in seen or len(adj[v0]) != 2:
                continue
            cyc, prev, cur = [v0], None, v0
            seen.add(v0)
            while True:
                nxt = [o for o in adj[cur] if o is not prev]
                if not nxt:
                    cyc = []
                    break
                prev, cur = cur, nxt[0]
                if cur is v0:
                    break
                if cur in seen:
                    cyc = []
                    break
                seen.add(cur)
                cyc.append(cur)
            if len(cyc) > len(best):
                best = cyc
        return best

    @staticmethod
    def _zip(bm, loop, ring, p, e1, e2):
        """Stitch an ordered boundary cycle to the ordered ring with triangles (merge by unwrapped angle)."""
        tau = 2 * math.pi
        ang = lambda co: math.atan2((co - p).dot(e2), (co - p).dot(e1))
        a = [ang(v.co) for v in loop]
        turn = sum((x1 - x0 + math.pi) % tau - math.pi for x0, x1 in zip(a, a[1:] + a[:1]))
        if turn < 0:
            loop = loop[::-1]
            a = a[::-1]
        k0 = min(range(len(a)), key=lambda k: a[k] % tau)
        loop = loop[k0:] + loop[:k0]
        a = a[k0:] + a[:k0]
        un = [a[0] % tau]
        for x0, x1 in zip(a, a[1:]):
            un.append(un[-1] + (x1 - x0 + math.pi) % tau - math.pi)
        un.append(un[0] + tau)
        nL, nR = len(loop), len(ring)
        aR = [tau * k / nR for k in range(nR + 1)]
        i = j = 0
        made = []
        while i < nL or j < nR:
            adv_l = j >= nR or (i < nL and un[i + 1] <= aR[j + 1])
            if adv_l:
                vs = (loop[i % nL], loop[(i + 1) % nL], ring[j % nR])
                i += 1
            else:
                vs = (loop[i % nL], ring[(j + 1) % nR], ring[j % nR])
                j += 1
            if len(set(vs)) == 3:
                try:
                    made.append(bm.faces.new(vs))
                except ValueError:
                    pass
        return made

    def _section(self, bm, bvh, jn, p, d, e2):
        """Validate a candidate cut plane. Returns (r, dists, crossing component, cylinder) or None."""
        tau = 2 * math.pi
        e1 = e2.cross(d).normalized()
        # re-centre on the actual cross-section (muscle masses push the limb off its spline)
        for it in range(3):
            dists, hits = [], []
            for k in range(16):
                w = e1 * math.cos(tau * k / 16) + e2 * math.sin(tau * k / 16)
                h = bvh.ray_cast(p, w, self.L * .5)
                if h[0] is None:
                    return None
                dists.append((h[0] - p).length)
                hits.append(h[0])
            if it < 2:
                med0 = sorted(dists)[8]
                good = [q for q, x in zip(hits, dists) if x < med0 * 2]
                cen = sum(good, Vector()) / len(good)
                p = cen - d * (cen - p).dot(d)
        med = sorted(dists)[8]
        inl = [x for x in dists if x < med * 1.6]       # a grazing ray can slip through the surface
        if len(inl) < 12:
            return None
        r = sum(inl) / len(inl)
        cyl = max(inl) * 1.35
        sd = lambda co: (co - p).dot(d)
        rad = lambda co: ((co - p) - d * (co - p).dot(d)).length
        near = [f for f in bm.faces if all(rad(v.co) < cyl for v in f.verts)]
        cross = {f for f in near if min(sd(v.co) for v in f.verts) < 0 < max(sd(v.co) for v in f.verts)}
        comps = []
        while cross:
            comp, stack = set(), [cross.pop()]
            while stack:
                f = stack.pop()
                comp.add(f)
                for e in f.edges:
                    for g in e.link_faces:
                        if g in cross:
                            cross.discard(g)
                            stack.append(g)
            comps.append(comp)
        wrap = []
        for comp in comps:
            angs = []
            for f in comp:
                c = f.calc_center_median() - p
                angs.append(math.atan2(c.dot(e2), c.dot(e1)))
            angs.sort()
            gaps = [b - a for a, b in zip(angs, angs[1:])] + [angs[0] + tau - angs[-1]] if angs else [tau]
            if len(angs) >= 8 and max(gaps) < math.radians(55):
                wrap.append(comp)
        if len(wrap) != 1:
            return None
        comp = wrap[0]
        if max(rad(v.co) for f in comp for v in f.verts) > max(inl) * 1.3:
            return None          # the section also slices into the body
        return r, inl, comp, cyl, p

    def _cut_at(self, bm, jn, J, ji, found):
        """Cut one joint on bm (raises RuntimeError if the boundary cannot be turned into rings)."""
        tau = 2 * math.pi
        ao_l = bm.verts.layers.float.get("ao")
        ring_l = bm.verts.layers.int.get("ring")
        p, d, e2, (r, dists, comp, cyl, p), ci = found
        J.update(p=p, d=d, up=e2)
        e1 = e2.cross(d).normalized()
        asp = ASPECT[jn.split("_")[0]]
        a_r, b_r = r * math.sqrt(asp), r / math.sqrt(asp)
        band = max(r * .3, self.res * 2.5)
        sd = lambda co: (co - p).dot(d)
        rad = lambda co: ((co - p) - d * (co - p).dot(d)).length
        kill, stack = set(comp), list(comp)
        while stack:
            f = stack.pop()
            for e in f.edges:
                for g in e.link_faces:
                    if g not in kill and all(abs(sd(v.co)) < band and rad(v.co) < cyl for v in g.verts):
                        kill.add(g)
                        stack.append(g)
        bmesh.ops.delete(bm, geom=list(kill), context="FACES")
        bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context="VERTS")
        # clean the cut edges into simple loops: drop 'ear' faces and pinch points
        local = lambda v: abs(sd(v.co)) < band * 3 and rad(v.co) < cyl and not v[ring_l]
        for _ in range(8):
            bv = [v for v in bm.verts if v.is_boundary and local(v)]
            bad = [v for v in bv if sum(1 for e in v.link_edges if e.is_boundary) > 2]
            ears = {f for v in bv for f in v.link_faces if sum(1 for e in f.edges if e.is_boundary) >= 2}
            dead = ears | {f for v in bad for f in v.link_faces}
            if not dead:
                break
            bmesh.ops.delete(bm, geom=list(dead), context="FACES")
            bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context="VERTS")
        bnd = [v for v in bm.verts if v.is_boundary and local(v)]
        # the two big boundary cycles; which side each is on is decided by its mean distance
        cyc, pool = [], {v for v in bm.verts if v.is_boundary and not v[ring_l]}
        near = set(bnd)
        while pool:
            cy = self._cycle(pool)
            if len(cy) < 6:
                break
            pool -= set(cy)
            if sum(1 for v in cy if v in near) > len(cy) * .5:
                cyc.append(cy)
        cyc.sort(key=len, reverse=True)
        cyc = cyc[:2]
        loops = ([], [])
        if len(cyc) == 2:
            m0 = sum(sd(v.co) for v in cyc[0]) / len(cyc[0])
            m1 = sum(sd(v.co) for v in cyc[1]) / len(cyc[1])
            loops = (cyc[0], cyc[1]) if m0 > m1 else (cyc[1], cyc[0])
        if len(loops[0]) < 6 or len(loops[1]) < 6:
            info = []
            for side in (0, 1):
                vs = [v for v in bnd if (sd(v.co) > 0) == (side == 0)]
                deg = {}
                for v in vs:
                    k = sum(1 for e in v.link_edges if e.is_boundary and e.other_vert(v) in vs)
                    deg[k] = deg.get(k, 0) + 1
                info.append((len(vs), deg))
            raise RuntimeError(f"{self.id}: joint {jn} cut produced no boundary loop ({len(loops[0])}/{len(loops[1])}) {info}")
        pts = [p + e1 * (a_r * math.cos(tau * k / RING_N)) + e2 * (b_r * math.sin(tau * k / RING_N)) for k in range(RING_N)]
        for si, loop in enumerate(loops):
            ring = [bm.verts.new(q) for q in pts]
            aov = sum(v[ao_l] for v in loop) / len(loop) if ao_l else 1
            for v in ring:
                v[ring_l] = 1 if si == 0 else 2 + ji
                if ao_l:
                    v[ao_l] = aov
            made = self._zip(bm, loop, ring, p, e1, e2)
            # even out the stitch: better triangles, then relax the old cut edge towards the ring
            ms = set(made)
            inner = list({e for f in made for e in f.edges if not e.is_boundary and len(e.link_faces) == 2
                          and all(g in ms for g in e.link_faces)})
            if inner:
                bmesh.ops.beautify_fill(bm, faces=made, edges=inner)
            relax = set(loop)
            for v in loop:
                for e in v.link_edges:
                    o = e.other_vert(v)
                    if not o[ring_l]:
                        relax.add(o)
            for _ in range(4):
                bmesh.ops.smooth_vert(bm, verts=[v for v in relax if v.is_valid], factor=.5,
                                      use_axis_x=True, use_axis_y=True, use_axis_z=True)
        # tiny leftover holes from the band (rare): close them
        stray = [e for e in bm.edges if e.is_boundary and not any(v[ring_l] for v in e.verts)
                 and abs(sd(e.verts[0].co)) < band * 3 and rad(e.verts[0].co) < cyl]
        if stray:
            bmesh.ops.holes_fill(bm, edges=stray, sides=0)
        J.update(p=p, d=d, up=e2, r=r, a=a_r, b=b_r, ji=ji)
        if J.get("bone0") in self.bones:          # the first animated bone pivots at the ring
            h, t, par = self.bones[J["bone0"]]
            self.bones[J["bone0"]] = (p.copy(), t, par)
        self.cut_log.append((jn, ci, len(comp), len(kill), len(loops[0]), len(loops[1]), len(stray)))


    def cut(self, body):
        from mathutils.bvhtree import BVHTree
        bm = bmesh.new()
        bm.from_mesh(body.data)
        ao_l = bm.verts.layers.float.get("ao")
        ring_l = bm.verts.layers.int.new("ring")
        slot_l = bm.faces.layers.int.new("slot")
        tau = 2 * math.pi
        self.cut_log = []
        for ji, (jn, J) in enumerate(self.joints.items()):
            done, last_err = False, "no clean cross-section along the limb"
            for ci, (p, d) in enumerate(J.get("cands") or [(J["p"], J["d"])]):
                p, d = Vector(p), Vector(d).normalized()
                e2 = (J["upref"] - d * J["upref"].dot(d)).normalized()
                work = bm.copy()
                sec = self._section(work, BVHTree.FromBMesh(work), jn, p, d, e2)
                if not sec:
                    work.free()
                    continue
                try:
                    self._cut_at(work, jn, J, ji, (p, d, e2, sec, ci))
                except RuntimeError as e:
                    last_err = str(e)
                    work.free()
                    continue
                bm.free()
                bm = work
                done = True
                break
            if not done:
                raise RuntimeError(f"{self.id}: joint {jn}: {last_err}")
        ring_l = bm.verts.layers.int.get("ring")
        slot_l = bm.faces.layers.int.get("slot")
        # flood-fill each part from its seed; everything else is torso
        bm.faces.ensure_lookup_table()
        bvh = BVHTree.FromBMesh(bm)
        code = {s: i for i, s in enumerate(SLOTS + ("mid",))}
        for f in bm.faces:
            f[slot_l] = 0
        for jn, J in self.joints.items():
            hit = bvh.find_nearest(J["seed"])
            start = bm.faces[hit[2]]
            seen = {start}
            stack = [start]
            while stack:
                f = stack.pop()
                for e in f.edges:
                    for g in e.link_faces:
                        if g not in seen:
                            seen.add(g)
                            stack.append(g)
            torso_ring = any(v[ring_l] >= 2 for f in seen for v in f.verts)
            if len(seen) > len(bm.faces) * .6 or torso_ring:
                raise RuntimeError(f"{self.id}: part {jn} leaked into the torso (its limb touches another body part)")
            for f in seen:
                f[slot_l] = code[J["slot"]]
        for slot in SLOTS:
            sc = code[slot]
            b2 = bm.copy()
            sl = b2.faces.layers.int.get("slot")
            bmesh.ops.delete(b2, geom=[f for f in b2.faces if f[sl] != sc], context="FACES")
            bmesh.ops.delete(b2, geom=[v for v in b2.verts if not v.link_faces], context="VERTS")
            if not b2.faces:
                b2.free()
                continue
            bmesh.ops.recalc_face_normals(b2, faces=b2.faces)
            me = bpy.data.meshes.new(f"{self.id}_{slot}")
            b2.to_mesh(me)
            b2.free()
            ob = link(bpy.data.objects.new(f"{self.id}_{slot}", me), self.coll)
            for p in me.polygons:
                p.use_smooth = True
            ob.data.materials.append(self.mats[self.slot_mat.get(slot, "skin")])
            self.bodies[slot] = ob
        bm.free()
        bpy.data.objects.remove(body)

    def ring_info(self, slot, v_co, ring_val):
        """Joint that a ring vertex belongs to."""
        if ring_val >= 2:
            return next(J for J in self.joints.values() if J["ji"] == ring_val - 2)
        cands = [J for J in self.joints.values() if J["slot"] == slot]
        return min(cands, key=lambda J: (v_co - J["p"]).length)

    @staticmethod
    def _apply(ob):
        dg = bpy.context.evaluated_depsgraph_get()
        me = bpy.data.meshes.new_from_object(ob.evaluated_get(dg), preserve_all_data_layers=True, depsgraph=dg)
        old = ob.data
        ob.modifiers.clear()
        ob.data = me
        bpy.data.meshes.remove(old)

    def slot_objects(self, slot):
        return [self.bodies[slot]] + [p for p, _, s in self.parts if s == slot]

    def _select(self, objs, active):
        vl = bpy.context.view_layer
        vl.update()
        for o in list(vl.objects):
            if o is not None:
                o.select_set(False)
        for o in objs:
            o.select_set(True)
        vl.objects.active = active

    # ───────────── texturing ─────────────
    def unwrap(self, slot):
        objs = self.slot_objects(slot)
        self._select(objs, self.bodies[slot])
        bpy.ops.object.mode_set(mode="EDIT")
        bpy.ops.mesh.select_all(action="SELECT")
        bpy.ops.uv.smart_project(angle_limit=math.radians(60), island_margin=.002, area_weight=0.0, scale_to_bounds=False)
        bpy.ops.uv.select_all(action="SELECT")
        bpy.ops.uv.average_islands_scale()
        bpy.ops.uv.pack_islands(margin=.003, rotate=True)
        bpy.ops.object.mode_set(mode="OBJECT")
        a3 = a2 = 0.0
        for o in objs:
            me = o.data
            uv = me.uv_layers.active.data
            for p in me.polygons:
                a3 += p.area
                co = [uv[li].uv for li in p.loop_indices]
                a2 += abs(sum(co[k].x * co[k - 1].y - co[k - 1].x * co[k].y for k in range(len(co)))) * .5
        self.uvm[slot] = math.sqrt(a3 / max(a2, 1e-9))

    def bake(self, slot):
        scn = bpy.context.scene
        scn.render.engine = "CYCLES"
        scn.cycles.device = "CPU"
        scn.cycles.samples = 1
        scn.render.bake.margin = 6
        objs = self.slot_objects(slot)
        mats = []
        for o in objs:
            for m in o.data.materials:
                if m and m not in mats:
                    mats.append(m)
        size = TEX[slot]
        glow = any(m.get("glow") for m in mats)
        passes = [("albedo", "DIFFUSE", size), ("rough", "ROUGHNESS", size), ("normal", "NORMAL", size)]
        if glow:
            passes.append(("emission", "EMIT", size // 2))
        passes.append(("info", "INFO", size // 2))
        imgs = {}
        for key, kind, sz in passes:
            nm = f"{self.id}_{slot}_{key}"
            if nm in bpy.data.images:
                bpy.data.images.remove(bpy.data.images[nm])
            img = bpy.data.images.new(nm, sz, sz, alpha=False, float_buffer=(key == "normal"))
            if key not in ("albedo", "emission"):
                img.colorspace_settings.name = "Non-Color"
            relink = []
            for m in mats:
                nt = m.node_tree
                node = nt.nodes.get("BAKE") or nt.nodes.new("ShaderNodeTexImage")
                node.name = "BAKE"
                node.image = img
                nt.nodes.active = node
                if kind == "INFO":
                    out = next(n for n in nt.nodes if n.type == "OUTPUT_MATERIAL")
                    surf = out.inputs[0]
                    old = surf.links[0].from_socket if surf.links else None
                    nt.links.new(nt.nodes["INFO"].outputs[0], surf)
                    relink.append((nt, old, surf))
            self._select(objs, self.bodies[slot])
            kw = dict(type="EMIT" if kind == "INFO" else kind, margin=6, use_clear=True)
            if kind == "DIFFUSE":
                kw["pass_filter"] = {"COLOR"}
            bpy.ops.object.bake(**kw)
            for nt, old, surf in relink:
                if old:
                    nt.links.new(old, surf)
            imgs[key] = img
        return imgs

    def save_textures(self, slot, imgs):
        os.makedirs(PTEX_DIR, exist_ok=True)
        sz = TEX[slot]

        def px(img):
            a = np.empty(img.size[0] * img.size[1] * 4, np.float32)
            img.pixels.foreach_get(a)
            a = a.reshape(img.size[1], img.size[0], 4)
            if img.size[0] != sz:
                k = sz // img.size[0]
                a = a.repeat(k, 0).repeat(k, 1)
            return a
        alb = px(imgs["albedo"])
        info = px(imgs["info"])
        ro = px(imgs["rough"])[..., 0]
        tint, patt, ao = info[..., 0], info[..., 1], info[..., 2]
        alb[..., :3] *= (0.5 + 0.5 * ao)[..., None]
        lin = np.power(np.clip(alb[..., :3], 0, 1), 2.2)          # Unity samples the sRGB albedo as linear
        lum = lin[..., 0] * .3 + lin[..., 1] * .59 + lin[..., 2] * .11
        sk = tint > .5
        self.lum[slot] = float(lum[sk].mean()) if sk.any() else .3

        def save(name, arr, srgb=True, alpha=False):
            img = bpy.data.images.new(name, sz, sz, alpha=alpha)
            img.colorspace_settings.name = "sRGB" if srgb else "Non-Color"
            img.pixels.foreach_set(np.ascontiguousarray(arr, np.float32).ravel())
            img.filepath_raw = os.path.join(PTEX_DIR, name + ".png")
            img.file_format = "PNG"
            img.save()
            bpy.data.images.remove(img)
        base = self.fname(slot)
        alb[..., 3] = 1
        save(base + "_albedo", alb)
        save(base + "_mask", np.stack([tint, ao, patt, 1.0 - ro], -1), srgb=False, alpha=True)
        nrm = px(imgs["normal"])
        nrm[..., 3] = 1
        save(base + "_normal", nrm, srgb=False)
        if "emission" in imgs:
            em = px(imgs["emission"])
            em[..., 3] = 1
            save(base + "_emission", em)
        for im in imgs.values():
            bpy.data.images.remove(im)

    def preview_material(self, slot):
        """One material per part using the baked maps (what Unity's CreatureSkin samples)."""
        name = "MP_" + self.fname(slot)
        m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
        nb = NB(m)
        out = nb.n("ShaderNodeOutputMaterial")
        bsdf = nb.n("ShaderNodeBsdfPrincipled")
        nb.nt.links.new(nb.o(bsdf, "BSDF"), nb.i(out, "Surface"))

        def tex(nm, srgb=True):
            img = bpy.data.images.load(os.path.join(PTEX_DIR, nm + ".png"), check_existing=True)
            img.reload()
            img.colorspace_settings.name = "sRGB" if srgb else "Non-Color"
            t = nb.n("ShaderNodeTexImage")
            t.image = img
            return t
        base = self.fname(slot)
        a = tex(base + "_albedo")
        nb.nt.links.new(nb.o(a, "Color"), nb.i(bsdf, "Base Color"))
        mk = tex(base + "_mask", False)
        nb.nt.links.new(nb.math("SUBTRACT", 1.0, nb.o(mk, "Alpha")), nb.i(bsdf, "Roughness"))
        nm = tex(base + "_normal", False)
        nmap = nb.n("ShaderNodeNormalMap")
        nb.nt.links.new(nb.o(nm, "Color"), nb.i(nmap, "Color"))
        nb.nt.links.new(nb.o(nmap, "Normal"), nb.i(bsdf, "Normal"))
        if os.path.exists(os.path.join(PTEX_DIR, base + "_emission.png")):
            e = tex(base + "_emission")
            nb.nt.links.new(nb.o(e, "Color"), nb.i(bsdf, "Emission Color"))
            nb.set(bsdf, "Emission Strength", 3.0)
        for o in self.slot_objects(slot):
            o.data.materials.clear()
            o.data.materials.append(m)
        return m

    # ───────────── rigging / export ─────────────
    def torso_bone(self, key):
        return {"chest": f"spine_{self.spine_n - 1}", "hips": "spine_0", "mid": f"spine_{self.spine_n // 2}"}[key]

    def rig(self, slot):
        names = [n for n in self.bones if self.slot_of(n) == slot]
        bones = {n: self.bones[n] for n in names}
        # static socket bones at the rings: '<chain>_root' parents the part's first animated bone
        for J in self.joints.values():
            if J["slot"] == slot:
                bones[J["root"]] = (J["p"], J["p"] + J["d"] * max(J["b"], .02), None)
                h, t, _ = bones[J["chain0"]]
                bones[J["chain0"]] = (h, t, J["root"])
        arm = bpy.data.armatures.new(f"{self.id}_{slot}_rig")
        ao = link(bpy.data.objects.new(f"{self.id}_{slot}_rig", arm), self.coll)
        self._select([ao], ao)
        bpy.ops.object.mode_set(mode="EDIT")
        eb = {}
        for nm, (h, t, par) in bones.items():
            b = arm.edit_bones.new(nm)
            b.head, b.tail = h, t
            if (t - h).length < 1e-3:
                b.tail = h + Vector((0, 0, .02))
            eb[nm] = b
        for nm, (h, t, par) in bones.items():
            if par in eb:
                eb[nm].parent = eb[par]
        bpy.ops.object.mode_set(mode="OBJECT")
        names = list(bones)
        body = self.bodies[slot]
        self._select([body, ao], ao)
        bpy.ops.object.parent_set(type="ARMATURE_AUTO")
        parts = []
        for ob, bn, s in self.parts:
            if s != slot:
                continue
            parts.append(ob)
            if bn not in eb:
                c = sum((v.co for v in ob.data.vertices), Vector()) / max(1, len(ob.data.vertices))
                c = ob.matrix_world @ c
                bn = min(names, key=lambda n: (c - (bones[n][0] + bones[n][1]) / 2).length)
            vg = ob.vertex_groups.new(name=bn)
            vg.add(range(len(ob.data.vertices)), 1.0, "REPLACE")
        if parts:
            self._select(parts + [body], body)
            bpy.ops.object.join()
        self.parts = [p for p in self.parts if p[2] != slot]
        self.rigs[slot] = ao
        self._seal_rings(slot, body)
        return sum(1 for v in body.data.vertices if not any(g.weight > 1e-3 for g in v.groups))

    def _seal_rings(self, slot, body):
        """Ring vertices: 100% weight on the static bone shared by both sides, radial normals."""
        me = body.data
        ra = me.attributes.get("ring")
        if ra is None:
            return
        vals = [0] * len(me.vertices)
        ra.data.foreach_get("value", vals)
        groups = {g.name: g for g in body.vertex_groups}
        normals = [(0.0, 0.0, 0.0)] * len(me.vertices)
        all_idx = list(range(len(me.vertices)))
        for vi, rv in enumerate(vals):
            if rv == 0:
                continue
            co = me.vertices[vi].co
            J = self.ring_info(slot, co, rv)
            target = J["root"] if rv == 1 else self.torso_bone(J["torso_bone"])
            for g in body.vertex_groups:
                g.remove([vi])
            g = groups.get(target) or body.vertex_groups.new(name=target)
            groups[target] = g
            g.add([vi], 1.0, "REPLACE")
            q = co - J["p"]
            q = (q - J["d"] * q.dot(J["d"])).normalized()
            normals[vi] = tuple(q)
        me.normals_split_custom_set_from_vertices(normals)

    def export(self, slot):
        os.makedirs(PARTS_DIR, exist_ok=True)
        body, ao = self.bodies[slot], self.rigs[slot]
        self._select([body, ao], ao)
        os.makedirs(self.out_dir or PARTS_DIR, exist_ok=True)
        path = os.path.join(self.out_dir or PARTS_DIR, self.fname(slot) + ".fbx")
        bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={"ARMATURE", "MESH"},
                                 add_leaf_bones=False, bake_anim=False, axis_forward="-Z", axis_up="Y",
                                 apply_scale_options="FBX_SCALE_ALL", path_mode="STRIP", mesh_smooth_type="FACE",
                                 use_armature_deform_only=True, primary_bone_axis="Y", secondary_bone_axis="X")
        return path

    def finish_slot(self, slot):
        self.unwrap(slot)
        imgs = self.bake(slot)
        self.save_textures(slot, imgs)
        self.preview_material(slot)
        miss = self.rig(slot)
        self.export(slot)
        return miss

    def write_meta(self):
        os.makedirs(PARTS_DIR, exist_ok=True)
        cfg = self.skin_cfg
        parts = [s for s in SLOTS if s in self.bodies]
        # flat layout so Unity's JsonUtility can read it (no dictionaries)
        meta = dict(id=self.id, length=self.L, body=self.info.get("body", "Quadruped"), parts=parts, spineN=self.spine_n,
                    joints=[dict(name=k, slot=j["slot"], p=U(j["p"]), d=U(j["d"]), up=U(j["up"]), a=round(j["a"], 5),
                                 b=round(j["b"], 5), root=j["root"], chain0=j["chain0"], seed=U(j["seed"]),
                                 torsoBone=self.torso_bone(j["torso_bone"])) for k, j in self.joints.items()],
                    dorsal=list(cfg.get("dorsal", (.3, .28, .24))), ventral=list(cfg.get("ventral", (.5, .45, .38))),
                    accent=list(cfg.get("accent", (.15, .13, .1))), glow=list(cfg.get("glow", (0, 0, 0))),
                    lum=[round(self.lum.get(s, .3), 4) for s in parts])
        with open(os.path.join(PARTS_DIR, self.id + ".json"), "w", encoding="utf-8") as f:
            json.dump(meta, f, ensure_ascii=False, indent=1)
        return meta

    def _sock_json(self):
        return [dict(name=s["name"], bone=s["bone"], p=U(s["p"]), n=U(s["n"]), f=U(s["f"]), s=round(s["s"], 5),
                     mirror=s["mirror"], spacing=round(s["spacing"], 5)) for s in self.sockets]

    def write_part_meta(self, slot, kind, **extra):
        """Part-library json ({id}.json): the part's ring(s) (a torso lists every socket ring), accessory sockets,
        palette luminance and UV density."""
        os.makedirs(PARTS_DIR, exist_ok=True)
        js = [(k, j) for k, j in self.joints.items() if kind == "torso" or j["slot"] == slot]
        meta = dict(id=self.id, kind=kind, length=self.L, spineN=self.spine_n,
                    joints=[dict(name=k, slot=j["slot"], p=U(j["p"]), d=U(j["d"]), up=U(j["up"]), a=round(j["a"], 5),
                                 b=round(j["b"], 5), root=j["root"], chain0=j["chain0"], seed=U(j["seed"]),
                                 torsoBone=self.torso_bone(j["torso_bone"])) for k, j in js],
                    sockets=self._sock_json(), lum=round(self.lum.get(slot, .3), 4), uvm=round(self.uvm.get(slot, 1.0), 5),
                    bones=sorted(n for n in self.bones if bone_slot(n) == slot))
        meta.update(extra)
        with open(os.path.join(PARTS_DIR, self.id + ".json"), "w", encoding="utf-8") as f:
            json.dump(meta, f, ensure_ascii=False, indent=1)
        return meta

    def finish_acc(self, main, ref, **extra):
        """Accessory (horn, tusk, frill, back element, fin): one static mesh in its socket frame
        (Z = out of the skin, -Y = forward), baked like a part, exported as {id}.fbx + {id}.json."""
        others = [p for p, _, _ in self.parts if p is not main]
        if others:
            self._select(others + [main], main)
            bpy.ops.object.join()
        self.parts = []
        self.bodies = {"acc": main}
        self.single = "acc"
        self.vertex_ao(main)
        self.unwrap("acc")
        imgs = self.bake("acc")
        self.save_textures("acc", imgs)
        self.preview_material("acc")
        os.makedirs(PARTS_DIR, exist_ok=True)
        self._select([main], main)
        bpy.ops.export_scene.fbx(filepath=os.path.join(PARTS_DIR, self.id + ".fbx"), use_selection=True, object_types={"MESH"},
                                 axis_forward="-Z", axis_up="Y", apply_scale_options="FBX_SCALE_ALL", path_mode="STRIP",
                                 mesh_smooth_type="FACE", bake_anim=False)
        meta = dict(id=self.id, kind="acc", ref=ref, lum=round(self.lum.get("acc", .3), 4), uvm=round(self.uvm.get("acc", 1.0), 5))
        meta.update(extra)
        with open(os.path.join(PARTS_DIR, self.id + ".json"), "w", encoding="utf-8") as f:
            json.dump(meta, f, ensure_ascii=False, indent=1)
        return meta


def clear_scene():
    for o in list(bpy.data.objects):
        if o.type == "LIGHT":
            continue
        bpy.data.objects.remove(o, do_unlink=True)
    for c in list(bpy.data.collections):
        bpy.data.collections.remove(c)
    for coll in (bpy.data.meshes, bpy.data.metaballs, bpy.data.armatures, bpy.data.materials, bpy.data.textures, bpy.data.images):
        for d in list(coll):
            if d.users == 0:
                coll.remove(d)


def std_mats(c, skin_cfg, tooth=((.35, .3, .2), (.9, .86, .75)), claw=((.05, .045, .04), (.45, .4, .32)),
             iris=(.75, .5, .08), slit=True, eye_glow=None, chitin=None):
    c.skin_cfg = skin_cfg
    c.mats["skin"] = skin_material("skin_" + c.id, skin_cfg, c.L)
    c.mats["tooth"] = keratin_material("tooth_" + c.id, tooth[0], tooth[1], .3)
    c.mats["keratin"] = keratin_material("claw_" + c.id, claw[0], claw[1], .35)
    c.mats["eye"] = eye_material("eye_" + c.id, iris, slit, eye_glow)
    if chitin:
        c.mats["chitin"] = skin_material("chitin_" + c.id, chitin, c.L)
