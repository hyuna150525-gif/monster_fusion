"""
Creature Kit — procedural organic creature builder for Monster Fusion.

Pipeline per creature:
  1. "Clay" stage: anatomy is sculpted from blended metaball ellipsoids (tubes for spine/limbs,
     extra blobs for muscle masses, negative blobs to carve mouth/nostrils).
  2. Meshing: metaball -> voxel remesh -> organic displacement -> smoothing -> decimation.
  3. Detail parts: teeth, claws, horns, spines, eyes, carapace plates (separate meshes).
  4. One shared UV atlas; procedural skin shaders (scales, wrinkles, warts, chitin, moss, glow)
     are baked to Albedo / Normal / Roughness / AO (+ Emission) textures.
  5. Armature using the CreatureRig naming convention, automatic weights for the body,
     rigid weights for parts, everything joined into one skinned mesh and exported as FBX.

Blender convention: creature faces -Y, Z up, feet on Z=0. (Unity: faces +Z.)
"""
import bpy, bmesh, math, os, random
import numpy as np
from mathutils import Vector, Matrix, Quaternion

PROJ = r"C:\Users\HYUNA\Desktop\원소 수집 게임\monster fusion"
TEX_DIR = os.path.join(PROJ, "Assets", "MonsterFusion", "Textures", "Monsters")
OUT_DIR = os.path.join(PROJ, "Assets", "MonsterFusion", "Resources", "Monsters")
K = 0.575      # surface radius of an isolated ellipsoid element relative to its size
CF = 1.24      # fattening of densely chained elements

V = lambda *a: Vector(a if len(a) == 3 else a[0])


def _frame(t, up):
    t = t.normalized()
    up = Vector(up)
    if abs(t.dot(up.normalized())) > .97:
        up = Vector((0, -1, 0)) if abs(t.y) < .9 else Vector((0, 0, 1))
    side = up.cross(t).normalized()
    up2 = t.cross(side).normalized()
    return Matrix((t, side, up2)).transposed().to_quaternion()


def _cr(p0, p1, p2, p3, t):
    return [0.5 * ((2 * b) + (-a + c) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (-a + 3 * b - 3 * c + d) * t * t * t)
            for a, b, c, d in zip(p0, p1, p2, p3)]


def spline(pts, n=40):
    """Catmull-Rom through control rows (x,y,z,rw,rh)."""
    P = [list(p) for p in pts]
    if len(P) == 2:
        return [[a + (b - a) * i / n for a, b in zip(P[0], P[1])] for i in range(n + 1)]
    ext = [[2 * a - b for a, b in zip(P[0], P[1])]] + P + [[2 * a - b for a, b in zip(P[-1], P[-2])]]
    out = []
    for s in range(len(P) - 1):
        for i in range(n):
            out.append(_cr(ext[s], ext[s + 1], ext[s + 2], ext[s + 3], i / n))
    out.append(P[-1])
    return out


def link(obj, coll=None):
    (coll or bpy.context.scene.collection).objects.link(obj)
    return obj


# ─────────────────────────────────────────── node helpers ───────────────────────────────────────────
class NB:
    def __init__(self, mat):
        mat.use_nodes = True
        self.nt = mat.node_tree
        self.nt.nodes.clear()

    def n(self, kind, **kw):
        node = self.nt.nodes.new(kind)
        for k, v in kw.items():
            setattr(node, k, v)
        return node

    @staticmethod
    def sock(coll, key):
        if isinstance(key, int):
            return coll[key]
        for s in coll:
            if s.identifier == key and s.enabled:
                return s
        for s in coll:
            if s.name == key and s.enabled:
                return s
        for s in coll:
            if s.identifier == key or s.name == key:
                return s
        raise KeyError(key)

    def o(self, node, key=0):
        return self.sock(node.outputs, key)

    def i(self, node, key):
        return self.sock(node.inputs, key)

    def set(self, node, key, val):
        s = self.i(node, key)
        if isinstance(val, bpy.types.NodeSocket):
            self.nt.links.new(val, s)
        else:
            s.default_value = val
        return node

    def math(self, op, a, b=0.0, clamp=False):
        m = self.n("ShaderNodeMath", operation=op, use_clamp=clamp)
        for idx, v in ((0, a), (1, b)):
            if isinstance(v, bpy.types.NodeSocket):
                self.nt.links.new(v, m.inputs[idx])
            else:
                m.inputs[idx].default_value = v
        return m.outputs[0]

    def ramp(self, fac, stops, color=False):
        r = self.n("ShaderNodeValToRGB")
        el = r.color_ramp.elements
        while len(el) > 2:
            el.remove(el[-1])
        for k, (pos, val) in enumerate(stops):
            e = el[k] if k < 2 else el.new(pos)
            e.position = pos
            e.color = val if color else (val, val, val, 1)
        self.nt.links.new(fac, r.inputs[0])
        return r.outputs[0]

    def mix(self, fac, a, b, blend="MIX"):
        m = self.n("ShaderNodeMix", data_type="RGBA", blend_type=blend, clamp_factor=True)
        self.set(m, "Factor_Float", fac)
        self.set(m, "A_Color", a)
        self.set(m, "B_Color", b)
        return self.sock(m.outputs, "Result_Color")

    def noise(self, vec, scale, detail=4.0, rough=.55, distort=0.0, out="Fac"):
        t = self.n("ShaderNodeTexNoise")
        self.set(t, "Vector", vec)
        self.set(t, "Scale", scale)
        self.set(t, "Detail", detail)
        self.set(t, "Roughness", rough)
        self.set(t, "Distortion", distort)
        return self.o(t, out)

    def voronoi(self, vec, scale, feature="F1", out="Distance", rand=1.0):
        t = self.n("ShaderNodeTexVoronoi", feature=feature)
        self.set(t, "Vector", vec)
        self.set(t, "Scale", scale)
        self.set(t, "Randomness", rand)
        return self.o(t, out)

    def vadd(self, a, b, op="ADD"):
        m = self.n("ShaderNodeVectorMath", operation=op)
        self.nt.links.new(a, m.inputs[0])
        if isinstance(b, bpy.types.NodeSocket):
            self.nt.links.new(b, m.inputs[1])
        else:
            m.inputs[1].default_value = b
        return m.outputs[0]


def col(c, a=1.0):
    return (c[0], c[1], c[2], a)


# ─────────────────────────────────────────── materials ───────────────────────────────────────────
def skin_material(name, cfg, L):
    """Procedural creature skin. cfg keys (all optional):
      dorsal, ventral, accent (RGB), pattern ('bands'|'spots'|'mottle'|'none'), pattern_scale,
      scale_size (m), scale_bump, wart_size, wart_bump, wrinkle, rough, wet, moss, glow (RGB), glow_amount,
      plates (chitin plate cells size)"""
    mat = bpy.data.materials.new(name)
    nb = NB(mat)
    out = nb.n("ShaderNodeOutputMaterial")
    bsdf = nb.n("ShaderNodeBsdfPrincipled")
    nb.nt.links.new(nb.o(bsdf, "BSDF"), nb.i(out, "Surface"))
    tc = nb.n("ShaderNodeTexCoord")
    geo = nb.n("ShaderNodeNewGeometry")
    obj = nb.o(tc, "Object")
    # organic warp so scales/warts are never on a grid
    warp = nb.noise(obj, 2.5 / L, 2, .5, 0, out="Color")
    warp = nb.vadd(warp, (-.5, -.5, -.5))
    warp = nb.vadd(warp, (L * .03, L * .03, L * .03), "MULTIPLY")
    wobj = nb.vadd(obj, warp)

    sep = nb.n("ShaderNodeSeparateXYZ")
    nb.nt.links.new(nb.o(geo, "Normal"), sep.inputs[0])
    nz = nb.o(sep, "Z")
    dorsal_m = nb.ramp(nz, [(.25, 0.0), (.75, 1.0)])

    height = None

    def addh(h, k):
        nonlocal height
        s = nb.math("MULTIPLY", h, k)
        height = s if height is None else nb.math("ADD", height, s)

    crevice = None
    ss = cfg.get("scale_size", 0)
    if ss:
        edge = nb.voronoi(wobj, 1.0 / ss, "DISTANCE_TO_EDGE")
        dome = nb.voronoi(wobj, 1.0 / ss, "F1")
        plate = nb.ramp(edge, [(0.0, 0.0), (.09, 1.0)])
        domeh = nb.ramp(dome, [(0.0, 1.0), (.6, .55)])
        addh(nb.math("MULTIPLY", plate, domeh), cfg.get("scale_bump", 1.0))
        crevice = nb.ramp(edge, [(0.0, 1.0), (.07, 0.0)])
        cellc = nb.voronoi(wobj, 1.0 / ss, "F1", "Color")
    pl = cfg.get("plates", 0)
    if pl:
        pedge = nb.voronoi(wobj, 1.0 / pl, "DISTANCE_TO_EDGE")
        ph = nb.ramp(pedge, [(0.0, 0.0), (.05, .8), (.25, 1.0)])
        addh(ph, cfg.get("plate_bump", 2.0))
        pc = nb.ramp(pedge, [(0.0, 1.0), (.04, 0.0)])
        crevice = pc if crevice is None else nb.math("MAXIMUM", crevice, pc)
        pits = nb.voronoi(obj, 1.0 / (pl * .06), "F1")
        addh(nb.ramp(pits, [(0.0, -1.0), (.25, 0.0)]), .25)
    ws = cfg.get("wart_size", 0)
    if ws:
        wd = nb.voronoi(wobj, 1.0 / ws, "F1")
        wn = nb.noise(obj, 1.0 / (ws * 3), 2)
        wm = nb.ramp(wn, [(.42, 0.0), (.58, 1.0)])
        wart = nb.math("MULTIPLY", nb.ramp(wd, [(0.0, 1.0), (.42, 0.0)]), wm)
        addh(wart, cfg.get("wart_bump", 3.0))
        fine = nb.voronoi(obj, 1.0 / (ws * .25), "F1")
        addh(nb.ramp(fine, [(0.0, 1.0), (.5, 0.0)]), .35)
    wr = cfg.get("wrinkle", .6)
    if wr:
        wn1 = nb.noise(wobj, 1.0 / (L * .035), 8, .62, .6)
        wrk = nb.ramp(wn1, [(.44, 0.0), (.5, 1.0), (.56, 0.0)])
        addh(wrk, wr)
        pores = nb.voronoi(obj, 1.0 / (L * .0022), "F1")
        addh(nb.ramp(pores, [(0.0, -1.0), (.3, 0.0)]), .12 * wr)
    big = nb.noise(obj, 1.0 / (L * .12), 3)
    addh(big, .6)
    if height is None:
        height = nb.math("ADD", big, 0)

    bump = nb.n("ShaderNodeBump")
    nb.set(bump, "Strength", cfg.get("bump", .9))
    nb.set(bump, "Distance", L * .0025)
    nb.nt.links.new(height, nb.i(bump, "Height"))
    nb.nt.links.new(nb.o(bump, "Normal"), nb.i(bsdf, "Normal"))

    # ── colour ──
    c = nb.mix(dorsal_m, col(cfg.get("ventral", (.5, .45, .38))), col(cfg.get("dorsal", (.3, .28, .24))))
    mott = nb.noise(obj, 1.0 / (L * .05), 5, .6)
    mott2 = nb.ramp(mott, [(.3, 0.0), (.7, 1.0)])
    c = nb.mix(nb.math("MULTIPLY", mott2, .35), c, nb.mix(.5, c, (0, 0, 0, 1), "MULTIPLY"))
    pat = cfg.get("pattern", "mottle")
    patf = 0.0
    acc = col(cfg.get("accent", (.15, .13, .1)))
    ps = cfg.get("pattern_scale", L * .08)
    if pat == "bands":
        sep2 = nb.n("ShaderNodeSeparateXYZ")
        nb.nt.links.new(wobj, sep2.inputs[0])
        yy = nb.math("ADD", nb.math("MULTIPLY", nb.o(sep2, "Y"), 6.283 / ps), nb.math("MULTIPLY", mott, 3.0))
        band = nb.ramp(nb.math("SINE", yy), [(.35, 0.0), (.7, 1.0)])
        band = nb.math("MULTIPLY", band, dorsal_m)
        patf = band
        c = nb.mix(nb.math("MULTIPLY", band, .8), c, acc)
    elif pat == "spots":
        sp = nb.voronoi(wobj, 1.0 / ps, "F1")
        spot = nb.math("MULTIPLY", nb.ramp(sp, [(.18, 1.0), (.3, 0.0)]), dorsal_m)
        patf = spot
        c = nb.mix(nb.math("MULTIPLY", spot, .9), c, acc)
    elif pat == "mottle":
        m3 = nb.noise(wobj, 1.0 / ps, 6, .65, .4)
        patf = nb.ramp(m3, [(.45, 0.0), (.62, .8)])
        c = nb.mix(patf, c, acc)
    if ss:
        jit = nb.math("ADD", nb.math("MULTIPLY", cellc_fac(nb, cellc), .35), .82)
        c = nb.mix(1.0, c, _gray(nb, jit), "MULTIPLY")
    if crevice is not None:
        c = nb.mix(nb.math("MULTIPLY", crevice, .55), c, col(cfg.get("crevice", (.05, .045, .04))))
    mo = cfg.get("moss", 0)
    rough = nb.math("ADD", nb.math("MULTIPLY", nb.noise(obj, 1.0 / (L * .02), 3), .2), cfg.get("rough", .55) - .1)
    if crevice is not None:
        rough = nb.math("ADD", rough, nb.math("MULTIPLY", crevice, .15), True)
    if mo:
        mn = nb.noise(wobj, 1.0 / (L * .05), 6, .6, .3)
        mm = nb.math("MULTIPLY", nb.ramp(mn, [(.5 - mo * .3, 0.0), (.56 - mo * .3, 1.0)]), dorsal_m)
        mcol = nb.mix(nb.noise(obj, 1.0 / (L * .004), 4), col((.09, .14, .03)), col((.22, .27, .07)))
        c = nb.mix(mm, c, mcol)
        rough = nb.mix(mm, _gray(nb, rough), (.92, .92, .92, 1))
        rough = nb.math("ADD", nb.o(_tofloat(nb, rough)), 0)
        fluff = nb.noise(obj, 1.0 / (L * .003), 4)
        addh_m = nb.math("MULTIPLY", mm, nb.math("MULTIPLY", fluff, 3.0))
        nb.nt.links.new(nb.math("ADD", height, addh_m), nb.i(bump, "Height"))
    nb.nt.links.new(c, nb.i(bsdf, "Base Color"))
    nb.nt.links.new(rough, nb.i(bsdf, "Roughness"))
    g = cfg.get("glow")
    if g:
        gedge = nb.voronoi(wobj, 1.0 / (L * .07), "DISTANCE_TO_EDGE")
        gn = nb.noise(obj, 1.0 / (L * .15), 3)
        gm = nb.math("MULTIPLY", nb.ramp(gedge, [(0.0, 1.0), (.035, 0.0)]),
                     nb.ramp(gn, [(.5 - cfg.get("glow_amount", .5) * .3, 0.0), (.6 - cfg.get("glow_amount", .5) * .3, 1.0)]))
        gm = nb.math("MULTIPLY", gm, nb.ramp(nz, [(-.2, .25), (.4, 1.0)]))
        gc = nb.mix(gm, (0, 0, 0, 1), col(g))
        nb.nt.links.new(gc, nb.i(bsdf, "Emission Color"))
        nb.set(bsdf, "Emission Strength", 1.0)
        mat["glow"] = True
    _info(nb, cfg.get("tint", 1.0), patf)
    return mat


def _info(nb, tint, pattern):
    """Emission node 'INFO' (not connected): R = palette tint weight, G = pattern mask, B = vertex AO.
    Baked as the part's mask texture for the CreatureSkin shader in Unity."""
    at = nb.n("ShaderNodeAttribute", attribute_name="ao")
    cc = nb.n("ShaderNodeCombineColor")
    nb.set(cc, 0, tint)
    nb.set(cc, 1, pattern)
    nb.nt.links.new(nb.o(at, "Fac"), cc.inputs[2])
    em = nb.n("ShaderNodeEmission")
    em.name = "INFO"
    nb.nt.links.new(cc.outputs[0], nb.i(em, "Color"))
    nb.set(em, "Strength", 1.0)
    return em


def _gray(nb, f):
    cc = nb.n("ShaderNodeCombineColor")
    for k in range(3):
        nb.nt.links.new(f, cc.inputs[k])
    return cc.outputs[0]


def _tofloat(nb, c):
    r = nb.n("ShaderNodeRGBToBW")
    nb.nt.links.new(c, r.inputs[0])
    return r


def cellc_fac(nb, c):
    r = nb.n("ShaderNodeRGBToBW")
    nb.nt.links.new(c, r.inputs[0])
    return r.outputs[0]


def keratin_material(name, base=(.12, .1, .08), tip=(.75, .7, .6), rough=.38):
    mat = bpy.data.materials.new(name)
    nb = NB(mat)
    out = nb.n("ShaderNodeOutputMaterial")
    bsdf = nb.n("ShaderNodeBsdfPrincipled")
    nb.nt.links.new(nb.o(bsdf, "BSDF"), nb.i(out, "Surface"))
    at = nb.n("ShaderNodeAttribute", attribute_name="grad")
    g = nb.o(at, "Fac")
    tc = nb.n("ShaderNodeTexCoord")
    n1 = nb.noise(nb.o(tc, "Object"), 60.0, 6, .6)
    c = nb.mix(nb.ramp(g, [(0.0, 0.0), (1.0, 1.0)]), col(base), col(tip))
    c = nb.mix(nb.math("MULTIPLY", n1, .3), c, (0, 0, 0, 1))
    nb.nt.links.new(c, nb.i(bsdf, "Base Color"))
    nb.set(bsdf, "Roughness", rough)
    bump = nb.n("ShaderNodeBump")
    nb.set(bump, "Strength", .3)
    nb.nt.links.new(n1, nb.i(bump, "Height"))
    nb.nt.links.new(nb.o(bump, "Normal"), nb.i(bsdf, "Normal"))
    _info(nb, 0.0, 0.0)
    return mat


def eye_material(name, iris=(.75, .5, .08), slit=True, glow=None):
    mat = bpy.data.materials.new(name)
    nb = NB(mat)
    out = nb.n("ShaderNodeOutputMaterial")
    bsdf = nb.n("ShaderNodeBsdfPrincipled")
    nb.nt.links.new(nb.o(bsdf, "BSDF"), nb.i(out, "Surface"))
    tc = nb.n("ShaderNodeTexCoord")
    p = nb.vadd(nb.vadd(nb.o(tc, "Generated"), (-.5, -.5, -.5)), (2, 2, 2), "MULTIPLY")
    sep = nb.n("ShaderNodeSeparateXYZ")
    nb.nt.links.new(p, sep.inputs[0])
    x, y, z = nb.o(sep, "X"), nb.o(sep, "Y"), nb.o(sep, "Z")
    rr = nb.math("SQRT", nb.math("ADD", nb.math("MULTIPLY", x, x), nb.math("MULTIPLY", y, y)))
    front = nb.ramp(z, [(0.0, 0.0), (.15, 1.0)])
    irism = nb.math("MULTIPLY", nb.ramp(rr, [(.78, 1.0), (.84, 0.0)]), front)
    if slit:
        e = nb.math("ADD", nb.math("POWER", nb.math("DIVIDE", x, .13), 2.0), nb.math("POWER", nb.math("DIVIDE", y, .62), 2.0))
    else:
        e = nb.math("POWER", nb.math("DIVIDE", rr, .3), 2.0)
    pupil = nb.math("MULTIPLY", nb.ramp(e, [(.8, 1.0), (1.0, 0.0)]), front)
    streak = nb.noise(nb.vadd(p, (8, 8, 1), "MULTIPLY"), 3.0, 4)
    ic = nb.mix(nb.ramp(rr, [(.2, 0.0), (.8, 1.0)]), col(iris), nb.mix(.6, col(iris), (0, 0, 0, 1), "MULTIPLY"))
    ic = nb.mix(nb.math("MULTIPLY", streak, .5), ic, nb.mix(.5, ic, (1, 1, 1, 1), "SCREEN"))
    c = nb.mix(irism, (.06, .05, .04, 1), ic)
    c = nb.mix(pupil, c, (.005, .005, .005, 1))
    nb.nt.links.new(c, nb.i(bsdf, "Base Color"))
    nb.set(bsdf, "Roughness", .04)
    if glow:
        gc = nb.mix(nb.math("MULTIPLY", irism, nb.math("SUBTRACT", 1.0, pupil)), (0, 0, 0, 1), col(glow))
        nb.nt.links.new(gc, nb.i(bsdf, "Emission Color"))
        nb.set(bsdf, "Emission Strength", 1.0)
        mat["glow"] = True
    _info(nb, 0.0, 0.0)
    return mat


