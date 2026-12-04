"""The player character: the lab's last researcher in a sealed hazmat suit (loaded after creature_kit,
creature_parts and part_library, same namespace). Sculpted with the same metaball clay, baked with the same
pipeline (CreatureSkin material, palette tint 0), rigged with a simple humanoid skeleton.
Output: Resources/Player/researcher.fbx. Faces -Y, Z up, feet on Z=0, 1.75 m tall."""
import math
from mathutils import Vector

PLAYER_DIR = os.path.join(PROJ, "Assets", "MonsterFusion", "Resources", "Player")
TEX["player"] = 2048


def suit_material(name, base, stripe=(.62, .55, .3)):
    """Rubberised hazmat fabric: large folds, fine weave, grime in the creases, reflective bands."""
    mat = bpy.data.materials.new(name)
    nb = NB(mat)
    out = nb.n("ShaderNodeOutputMaterial")
    bsdf = nb.n("ShaderNodeBsdfPrincipled")
    nb.nt.links.new(nb.o(bsdf, "BSDF"), nb.i(out, "Surface"))
    tc = nb.n("ShaderNodeTexCoord")
    obj = nb.o(tc, "Object")
    folds = nb.noise(obj, 7.0, 5, .55, .9)
    fr = nb.ramp(folds, [(.43, 0.0), (.5, 1.0), (.57, 0.0)])
    fine = nb.noise(obj, 26.0, 3, .5, .4)
    fr2 = nb.ramp(fine, [(.46, 0.0), (.5, 1.0), (.54, 0.0)])
    weave = nb.voronoi(obj, 900.0, "F1")
    wv = nb.ramp(weave, [(0.0, 1.0), (.6, 0.0)])
    h = nb.math("ADD", nb.math("ADD", fr, nb.math("MULTIPLY", fr2, .35)), nb.math("MULTIPLY", wv, .08))
    bump = nb.n("ShaderNodeBump")
    nb.set(bump, "Strength", .55)
    nb.set(bump, "Distance", .006)
    nb.nt.links.new(h, nb.i(bump, "Height"))
    nb.nt.links.new(nb.o(bump, "Normal"), nb.i(bsdf, "Normal"))
    c = nb.mix(nb.math("MULTIPLY", fr, .35), col(base), col(tuple(x * .45 for x in base)))
    sep = nb.n("ShaderNodeSeparateXYZ")
    nb.nt.links.new(obj, sep.inputs[0])
    z = nb.math("MULTIPLY", nb.o(sep, "Z"), .5)          # colour-ramp positions must stay in 0..1
    band = nb.math("MAXIMUM", nb.ramp(z, [(.15, 0.0), (.1525, 1.0), (.1725, 1.0), (.175, 0.0)]),
                   nb.ramp(z, [(.59, 0.0), (.5925, 1.0), (.6125, 1.0), (.615, 0.0)]))
    c = nb.mix(band, c, col(stripe))
    dirt = nb.noise(obj, 2.5, 6, .6)
    grime = nb.math("MAXIMUM", nb.ramp(dirt, [(.52, 0.0), (.72, .55)]), nb.ramp(z, [(.0, .75), (.225, 0.0)]))
    c = nb.mix(nb.math("MULTIPLY", grime, .7), c, col((.06, .05, .035)))
    rough = nb.math("ADD", nb.math("MULTIPLY", band, -.35), nb.math("ADD", nb.math("MULTIPLY", grime, .15), .62))
    nb.nt.links.new(c, nb.i(bsdf, "Base Color"))
    nb.nt.links.new(rough, nb.i(bsdf, "Roughness"))
    _info(nb, 0.0, 0.0)
    return mat


def plain_material(name, color, rough, bump=.25, scale=180.0, emit=None, scuff=0.0):
    mat = bpy.data.materials.new(name)
    nb = NB(mat)
    out = nb.n("ShaderNodeOutputMaterial")
    bsdf = nb.n("ShaderNodeBsdfPrincipled")
    nb.nt.links.new(nb.o(bsdf, "BSDF"), nb.i(out, "Surface"))
    tc = nb.n("ShaderNodeTexCoord")
    obj = nb.o(tc, "Object")
    n1 = nb.noise(obj, scale, 4, .6)
    c = col(color)
    if scuff:
        sc = nb.noise(obj, 9.0, 6, .7)
        c = nb.mix(nb.ramp(sc, [(.55, 0.0), (.75, scuff)]), c, col(tuple(min(1, x * 2.2 + .08) for x in color)))
        c = nb.mix(nb.ramp(nb.noise(obj, 3.0, 4), [(.55, 0.0), (.8, .5)]), c, col((.05, .045, .035)))
    if isinstance(c, tuple):
        nb.set(bsdf, "Base Color", c)
    else:
        nb.nt.links.new(c, nb.i(bsdf, "Base Color"))
    nb.set(bsdf, "Roughness", rough)
    bp = nb.n("ShaderNodeBump")
    nb.set(bp, "Strength", bump)
    nb.nt.links.new(n1, nb.i(bp, "Height"))
    nb.nt.links.new(nb.o(bp, "Normal"), nb.i(bsdf, "Normal"))
    if emit:
        nb.set(bsdf, "Emission Color", (*emit, 1))
        nb.set(bsdf, "Emission Strength", 1.0)
        mat["glow"] = True
    _info(nb, 0.0, 0.0)
    return mat


def _sphere_part(c, name, center, r, scale, mat, bone, keep=None, solid=0.0, seg=(32, 20)):
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=seg[0], v_segments=seg[1], radius=r)
    if keep:
        bmesh.ops.delete(bm, geom=[v for v in bm.verts if not keep(v.co / r)], context="VERTS")
    bmesh.ops.scale(bm, vec=Vector(scale), verts=bm.verts)
    bmesh.ops.translate(bm, vec=Vector(center), verts=bm.verts)
    ob = c._part_mesh(name, bm, bone, mat)
    if solid:
        so = ob.modifiers.new("solid", "SOLIDIFY")
        so.thickness = solid
        sub = ob.modifiers.new("sub", "SUBSURF")
        sub.levels = 1
        c._apply(ob)
    for p in ob.data.polygons:
        p.use_smooth = True
    return ob


def _box_part(c, name, center, size, mat, bone, bevel=.02):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=Vector(size), verts=bm.verts)
    bmesh.ops.translate(bm, vec=Vector(center), verts=bm.verts)
    ob = c._part_mesh(name, bm, bone, mat)
    bv = ob.modifiers.new("bevel", "BEVEL")
    bv.width = bevel
    bv.segments = 4
    c._apply(ob)
    for p in ob.data.polygons:
        p.use_smooth = True
    return ob


def _cyl_part(c, name, a, b, r, mat, bone, segs=20):
    a, b = Vector(a), Vector(b)
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, segments=segs, radius1=r, radius2=r, depth=(b - a).length)
    q = Vector((0, 0, 1)).rotation_difference((b - a).normalized())
    bmesh.ops.rotate(bm, verts=bm.verts, cent=(0, 0, 0), matrix=q.to_matrix())
    bmesh.ops.translate(bm, vec=(a + b) / 2, verts=bm.verts)
    ob = c._part_mesh(name, bm, bone, mat)
    bv = ob.modifiers.new("bevel", "BEVEL")
    bv.width = r * .25
    bv.segments = 3
    c._apply(ob)
    return ob


def build_player():
    c = Creature("researcher", 1.75)
    c.single = "player"
    c.res = .0045
    c.mb.resolution = c.mb.render_resolution = c.res
    suit = suit_material("suit_researcher", (.2, .22, .2))
    rubber = plain_material("rubber_researcher", (.035, .033, .03), .62, bump=.35, scale=260)
    shell = plain_material("helmet_researcher", (.16, .17, .16), .4, bump=.1, scale=60, scuff=.6)
    glass = plain_material("visor_researcher", (.008, .01, .012), .04, bump=0.0)
    metal = plain_material("metal_researcher", (.22, .22, .23), .3, bump=.15, scale=400, scuff=.4)
    lamp = plain_material("lamp_researcher", (.8, .9, 1.0), .2, bump=0.0, emit=(.75, .9, 1.0))
    c.mats.update(skin=suit, rubber=rubber)

    # ── body clay (suit is roomy: soft volumes, folds come from displacement + the fabric shader) ──
    c.tube([(0, 0, .9, .16, .11), (0, .0, 1.0, .165, .11), (0, -.005, 1.12, .155, .1), (0, -.01, 1.27, .185, .115),
            (0, 0, 1.4, .19, .11), (0, 0, 1.46, .14, .09)], up=(0, -1, 0))
    c.blob((0, -.03, 1.3), (.15, .09, .1), stiff=1.5)                      # chest
    for s in (1, -1):
        c.blob((.19 * s, 0, 1.42), (.07, .07, .065), stiff=1.6)              # shoulders
        c.blob((.09 * s, .02, .93), (.09, .09, .08), stiff=1.5)              # seat / hips
    c.tube([(0, 0, 1.44, .065, .065), (0, 0, 1.56, .058, .058)], up=(0, -1, 0))   # neck (under the helmet seal)
    for s in (1, -1):
        sh, el, wr, hd = Vector((.2 * s, 0, 1.42)), Vector((.29 * s, .01, 1.16)), Vector((.36 * s, -.02, .93)), Vector((.39 * s, -.03, .84))
        c.tube([(*sh, .058, .06), (*sh.lerp(el, .5), .056, .056), (*el, .05, .05), (*el.lerp(wr, .5), .052, .05), (*wr, .044, .04)], up=(0, -1, 0))
        c.blob(sh.lerp(el, .35), (.06, .062, .1), (0, -20 * s, 0), stiff=1.5)          # baggy sleeve
        c.blob(hd, (.028, .042, .05), (0, -15 * s, 0), stiff=1.8)                       # glove (mitten)
        c.blob(hd + Vector((-.012 * s, -.03, .02)), (.014, .014, .028), (25, 0, 0), stiff=2.0)   # thumb
        c.blob(wr + Vector((0, 0, .02)), (.05, .05, .03), stiff=1.8)                     # glove cuff
        hp, kn, an, toe = Vector((.1 * s, 0, .93)), Vector((.11 * s, -.015, .52)), Vector((.11 * s, .01, .1)), Vector((.11 * s, -.14, .04))
        c.tube([(*hp, .09, .095), (*hp.lerp(kn, .5), .08, .08), (*kn, .063, .065), (*kn.lerp(an, .45), .066, .066), (*an, .055, .055)], up=(0, -1, 0))
        c.blob(kn + Vector((0, -.01, .04)), (.07, .065, .07), stiff=1.6)                  # knee fold
        c.blob(Vector((.11 * s, -.045, .055)), (.058, .125, .055), stiff=1.8)            # boot
        c.blob(an + Vector((0, 0, .06)), (.065, .065, .08), stiff=1.7)                   # boot shaft
    c.bone("hips", (0, 0, .93), (0, 0, 1.05))
    c.bone("spine", (0, 0, 1.05), (0, 0, 1.25), "hips")
    c.bone("chest", (0, 0, 1.25), (0, 0, 1.45), "spine")
    c.bone("neck", (0, 0, 1.45), (0, 0, 1.56), "chest")
    c.bone("head", (0, 0, 1.56), (0, 0, 1.8), "neck")
    for s, k in ((1, "L"), (-1, "R")):
        c.bone(f"upperarm_{k}", (.2 * s, 0, 1.42), (.29 * s, .01, 1.16), "chest")
        c.bone(f"forearm_{k}", (.29 * s, .01, 1.16), (.36 * s, -.02, .93), f"upperarm_{k}")
        c.bone(f"hand_{k}", (.36 * s, -.02, .93), (.4 * s, -.035, .8), f"forearm_{k}")
        c.bone(f"thigh_{k}", (.1 * s, 0, .93), (.11 * s, -.015, .52), "hips")
        c.bone(f"shin_{k}", (.11 * s, -.015, .52), (.11 * s, .01, .1), f"thigh_{k}")
        c.bone(f"foot_{k}", (.11 * s, .01, .1), (.11 * s, -.15, .04), f"shin_{k}")
    body = c.clay_mesh("researcher_body", tris=22000, displace=.8, smooth=3, mat="skin")
    body.data.materials.append(rubber)
    for p in body.data.polygons:                     # boots and gloves are rubber
        cz = p.center
        glove = any((cz - Vector((.36 * s, -.02, .93))).dot(Vector((.03 * s, -.01, -.09)).normalized()) > -.005 and abs(cz.x) > .3
                    for s in (1, -1) if cz.x * s > 0)
        if cz.z < .17 or glove:
            p.material_index = 1

    # ── hard parts ──
    parts = []
    hc = Vector((0, -.012, 1.68))
    parts.append(_sphere_part(c, "helmet", hc, .155, (1, 1.06, 1.08), shell, "head", keep=lambda v: v.z > -.62 and not (v.y < -.35 and -.45 < v.z < .55)))
    parts.append(_sphere_part(c, "visor", hc + Vector((0, -.004, 0)), .152, (1, 1.06, 1.08), glass, "head",
                              keep=lambda v: v.y < -.3 and -.5 < v.z < .6, solid=.004))
    parts.append(_sphere_part(c, "collar", Vector((0, -.005, 1.535)), .11, (1.25, 1.2, .45), rubber, "neck"))
    parts.append(_cyl_part(c, "lamp", hc + Vector((.13, -.09, .07)), hc + Vector((.15, -.15, .08)), .018, metal, "head"))
    parts.append(_cyl_part(c, "lamp_lens", hc + Vector((.149, -.148, .08)), hc + Vector((.152, -.155, .08)), .015, lamp, "head"))
    parts.append(_box_part(c, "backpack", (0, .165, 1.24), (.3, .13, .4), shell, "chest", bevel=.03))
    for s in (1, -1):
        parts.append(_cyl_part(c, "canister", (.1 * s, .25, 1.06), (.1 * s, .25, 1.3), .045, metal, "chest"))
        parts.append(_cyl_part(c, "strap", (.12 * s, -.11, 1.43), (.13 * s, -.13, 1.08), .012, rubber, "chest", segs=10))
        parts.append(sweep(c, [(.08 * s, .2, 1.43), (.12 * s, .17, 1.58), (.1 * s, .1, 1.66), (.13 * s, .03, 1.66)], .016, r1=.014,
                           mat=rubber, ridges=26, ridge_amp=.25, segs=10, rings=60, name="hose"))
    belt = [(math.sin(a) * .178, math.cos(a) * .125 + .005, .985) for a in [2 * math.pi * k / 24 for k in range(25)]]
    parts.append(sweep(c, belt, .022, r1=.022, mat=rubber, segs=8, rings=48, name="belt"))
    parts.append(_box_part(c, "buckle", (0, -.13, .985), (.07, .015, .05), metal, "hips", bevel=.006))
    parts.append(_box_part(c, "pouch", (.15, -.07, .95), (.06, .05, .08), rubber, "hips", bevel=.012))
    parts.append(_box_part(c, "badge", (-.09, -.11, 1.33), (.07, .01, .05), metal, "chest", bevel=.004))
    # sweep() parts have no bone: assign
    bone_of = {"hose": "chest", "belt": "hips"}
    c.parts = [(ob, bn or bone_of.get(ob.name.split(".")[0], "chest"), "player") for ob, bn, _ in c.parts]

    # ── occlusion, UVs, bake ──
    from mathutils.bvhtree import BVHTree
    verts, polys = [], []
    for ob in [body] + [p for p, _, _ in c.parts]:
        off = len(verts)
        verts += [ob.matrix_world @ v.co for v in ob.data.vertices]
        polys += [tuple(i + off for i in pl.vertices) for pl in ob.data.polygons]
    c.L = 1.0
    c.vertex_ao(body, bvh=BVHTree.FromPolygons(verts, polys))
    c.bodies = {"player": body}
    c.unwrap("player")
    imgs = c.bake("player")
    c.save_textures("player", imgs)
    c.preview_material("player")

    # ── rig: auto weights on the suit, rigid hard parts, one skinned mesh ──
    arm = bpy.data.armatures.new("researcher_rig")
    ao = link(bpy.data.objects.new("researcher_rig", arm), c.coll)
    c._select([ao], ao)
    bpy.ops.object.mode_set(mode="EDIT")
    eb = {}
    for nm, (h, t, par) in c.bones.items():
        b = arm.edit_bones.new(nm)
        b.head, b.tail = h, t
        eb[nm] = b
    for nm, (h, t, par) in c.bones.items():
        if par in eb:
            eb[nm].parent = eb[par]
    bpy.ops.object.mode_set(mode="OBJECT")
    c._select([body, ao], ao)
    bpy.ops.object.parent_set(type="ARMATURE_AUTO")
    hard = []
    for ob, bn, _ in c.parts:
        vg = ob.vertex_groups.new(name=bn)
        vg.add(range(len(ob.data.vertices)), 1.0, "REPLACE")
        hard.append(ob)
    c._select(hard + [body], body)
    bpy.ops.object.join()
    c.parts = []
    miss = sum(1 for v in body.data.vertices if not any(g.weight > 1e-3 for g in v.groups))
    os.makedirs(PLAYER_DIR, exist_ok=True)
    c._select([body, ao], ao)
    bpy.ops.export_scene.fbx(filepath=os.path.join(PLAYER_DIR, "researcher.fbx"), use_selection=True, object_types={"ARMATURE", "MESH"},
                             add_leaf_bones=False, bake_anim=False, axis_forward="-Z", axis_up="Y",
                             apply_scale_options="FBX_SCALE_ALL", path_mode="STRIP", mesh_smooth_type="FACE",
                             use_armature_deform_only=True, primary_bone_axis="Y", secondary_bone_axis="X")
    with open(os.path.join(PLAYER_DIR, "researcher.json"), "w", encoding="utf-8") as f:
        json.dump(dict(id="researcher", lum=round(c.lum.get("player", .3), 4)), f)
    return miss
