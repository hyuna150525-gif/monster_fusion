"""Ruined city kit for the outside world (loaded with the other Blender modules, same namespace).
Buildings are assembled floor by floor (slabs, columns, spandrel walls with window gaps, an inner core), then
'collapsed' by a noise height field: pieces above it are dropped, broken columns get rebar. Rubble, a broken
overpass and street props complete the kit. Tileable textures (concrete, asphalt) are generated with numpy.
Output: Assets/MonsterFusion/Models/City.fbx (one object per piece) + Textures/City/*.png."""
import math
import random
from mathutils import Vector, Matrix

CITY_FBX = os.path.join(PROJ, "Assets", "MonsterFusion", "Models", "City.fbx")
CITY_TEX = os.path.join(PROJ, "Assets", "MonsterFusion", "Textures", "City")
UV_M = 3.0          # metres per texture repeat


def _city_mat(name):
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    return m


def _box(bm, c, size, rot=None, uvl=None):
    """Add a box (centre c, full size) to bm with box-projected UVs."""
    res = bmesh.ops.create_cube(bm, size=1.0)
    vs = res["verts"]
    bmesh.ops.scale(bm, vec=Vector(size), verts=vs)
    if rot is not None:
        bmesh.ops.rotate(bm, verts=vs, cent=(0, 0, 0), matrix=rot)
    bmesh.ops.translate(bm, vec=Vector(c), verts=vs)
    return vs


def _chunk(bm, c, r, rng):
    """Irregular rubble chunk: a randomly deformed, rotated box."""
    vs = _box(bm, c, (r * rng.uniform(.6, 1.4), r * rng.uniform(.6, 1.4), r * rng.uniform(.3, .9)),
              Matrix.Rotation(rng.uniform(0, 6.28), 3, Vector((rng.random(), rng.random(), rng.random())).normalized()))
    for v in vs:
        v.co += Vector((rng.uniform(-1, 1), rng.uniform(-1, 1), rng.uniform(-1, 1))) * r * .18
    return vs


def _uv_box(bm):
    uv = bm.loops.layers.uv.verify()
    for f in bm.faces:
        n = f.normal
        ax = max(range(3), key=lambda i: abs(n[i]))
        a, b = [(1, 2), (0, 2), (0, 1)][ax]
        for l in f.loops:
            l[uv].uv = (l.vert.co[a] / UV_M, l.vert.co[b] / UV_M)


def _object(name, parts):
    """parts: {material name: bmesh}; joined into one object with material slots."""
    me = bpy.data.meshes.new(name)
    full = bmesh.new()
    mats = []
    for mi, (mname, bm) in enumerate(parts.items()):
        bm.normal_update()
        _uv_box(bm)
        tmp = bpy.data.meshes.new("tmp")
        bm.to_mesh(tmp)
        for p in tmp.polygons:
            p.material_index = mi
        full.from_mesh(tmp)
        bpy.data.meshes.remove(tmp)
        bm.free()
        mats.append(_city_mat(mname))
    full.to_mesh(me)
    full.free()
    for m in mats:
        me.materials.append(m)
    ob = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(ob)
    return ob


def ruined_tower(name, w, d, floors, fh=3.4, seed=1, damage=.5, x0=0.0):
    rng = random.Random(seed)
    con, dark, steel = bmesh.new(), bmesh.new(), bmesh.new()
    nx, ny = max(2, round(w / 4.2)), max(2, round(d / 4.2))
    ph = rng.uniform(0, 10)

    def limit(x, y):
        """Remaining floors at (x, y): collapse noise, deeper at one corner."""
        n = .5 + .25 * math.sin(x * .35 + ph) + .25 * math.sin(y * .42 + ph * 1.7)
        corner = ((x / w + .5) * .6 + (y / d + .5) * .4)
        return floors * (1 - damage * (.55 * n + .45 * corner))
    cols = [(-w / 2 + w * i / nx, -d / 2 + d * j / ny) for i in range(nx + 1) for j in range(ny + 1)]
    for f in range(floors + 1):
        z = f * fh
        # slab: drop whole slabs above the collapse, keep jagged partial slabs at the edge
        for i in range(nx):
            for j in range(ny):
                cx, cy = -w / 2 + w * (i + .5) / nx, -d / 2 + d * (j + .5) / ny
                lim = limit(cx, cy)
                if f > lim + .3:
                    continue
                tilt = None
                if f > lim - .7 and f > 0:
                    tilt = Matrix.Rotation(rng.uniform(-.25, .25), 3, Vector((rng.random() - .5, rng.random() - .5, 0)).normalized())
                _box(con, (cx, cy, z), (w / nx + .02, d / ny + .02, .32), tilt)
        if f == floors:
            break
        for (cx, cy) in cols:
            lim = limit(cx, cy)
            if f > lim:
                continue
            hgt = fh if f + 1 <= lim else fh * max(.15, lim - f)
            _box(con, (cx, cy, z + hgt / 2), (.55, .55, hgt))
            if f + 1 > lim:                                   # broken column: rebar sticking out
                for k in range(4):
                    a = Vector((cx + rng.uniform(-.2, .2), cy + rng.uniform(-.2, .2), z + hgt))
                    b = a + Vector((rng.uniform(-.3, .3), rng.uniform(-.3, .3), rng.uniform(.4, 1.1)))
                    _box(steel, (a + b) / 2, (.035, .035, (b - a).length),
                         Vector((0, 0, 1)).rotation_difference((b - a).normalized()).to_matrix())
        # perimeter spandrel walls (window gaps above them), some fallen out
        for side in range(4):
            n = nx if side < 2 else ny
            for i in range(n):
                t = (i + .5) / n
                if side < 2:
                    cx, cy, sx, sy = -w / 2 + w * t, (d / 2 if side == 0 else -d / 2), w / n - .55, .25
                else:
                    cx, cy, sx, sy = (w / 2 if side == 2 else -w / 2), -d / 2 + d * t, .25, d / n - .55
                if f + .5 > limit(cx, cy) or rng.random() < .12 * damage:
                    continue
                _box(con, (cx, cy, z + .16 + .55), (sx, sy, 1.1))
                if rng.random() < .3:                          # window header band
                    _box(con, (cx, cy, z + fh - .35), (sx, sy, .5))
    # dark inner core so the empty floors don't read as see-through
    core_h = max(fh, min(limit(0, 0), floors) * fh)
    _box(dark, (0, 0, core_h / 2), (w * .45, d * .45, core_h))
    # rubble skirt
    for k in range(int(20 + 40 * damage)):
        a = rng.uniform(0, 6.28)
        r = rng.uniform(.5, 1.0) * (max(w, d) / 2 + 3)
        _chunk(con, (math.cos(a) * r, math.sin(a) * r, rng.uniform(0, .6)), rng.uniform(.4, 1.6), rng)
    ob = _object(name, {"City_Concrete": con, "City_Dark": dark, "City_Rebar": steel})
    ob.location.x = x0
    return ob


def rubble_pile(name, size, seed, x0=0.0):
    rng = random.Random(seed)
    con, steel = bmesh.new(), bmesh.new()
    for k in range(int(size * 14)):
        a, r = rng.uniform(0, 6.28), rng.random() ** .6 * size
        h = (1 - r / size) * size * .45
        _chunk(con, (math.cos(a) * r, math.sin(a) * r, rng.uniform(0, h)), rng.uniform(.4, 1.8), rng)
    for k in range(int(size * 3)):                             # slabs leaning in the heap
        a, r = rng.uniform(0, 6.28), rng.uniform(0, size * .7)
        _box(con, (math.cos(a) * r, math.sin(a) * r, rng.uniform(.5, size * .3)), (rng.uniform(2, 4), rng.uniform(1.5, 3), .3),
             Matrix.Rotation(rng.uniform(-.8, .8), 3, Vector((rng.random() - .5, rng.random() - .5, 0)).normalized()))
        a2 = Vector((math.cos(a) * r, math.sin(a) * r, rng.uniform(.5, size * .3)))
        b2 = a2 + Vector((rng.uniform(-1, 1), rng.uniform(-1, 1), rng.uniform(.3, 1.5)))
        _box(steel, (a2 + b2) / 2, (.035, .035, (b2 - a2).length), Vector((0, 0, 1)).rotation_difference((b2 - a2).normalized()).to_matrix())
    ob = _object(name, {"City_Concrete": con, "City_Rebar": steel})
    ob.location.x = x0
    return ob


def overpass(name, seed=5, x0=0.0):
    rng = random.Random(seed)
    con, asph, steel = bmesh.new(), bmesh.new(), bmesh.new()
    L = 36
    for k, y in enumerate((-14, 0, 14)):
        _box(con, (0, y, 3.5), (1.6, 1.6, 7))
        _box(con, (0, y, 7.3), (9, 1.8, .9))
    # deck in segments; the last one has collapsed onto the ground at an angle
    for k in range(5):
        y = -16 + k * 7.5
        if k < 4:
            _box(con, (0, y, 8.1), (10, 7.4, .8))
            _box(asph, (0, y, 8.52), (9.6, 7.4, .06))
            for sx in (-4.9, 4.9):
                _box(con, (sx, y, 8.9), (.3, 7.4, .9))
        else:
            rot = Matrix.Rotation(.5, 3, "X")
            _box(con, (0, y + 2, 4.3), (10, 7.4, .8), rot)
            _box(asph, (0, y + 1.9, 4.75), (9.6, 7.4, .06), rot)
    for k in range(10):
        a = Vector((rng.uniform(-4, 4), 13.8, 7.8))
        b = a + Vector((rng.uniform(-.3, .3), rng.uniform(.4, 1.2), rng.uniform(-.8, -.2)))
        _box(steel, (a + b) / 2, (.035, .035, (b - a).length), Vector((0, 0, 1)).rotation_difference((b - a).normalized()).to_matrix())
    ob = _object(name, {"City_Concrete": con, "City_Asphalt": asph, "City_Rebar": steel})
    ob.location.x = x0
    return ob


def street_props(x0=0.0):
    rng = random.Random(9)
    obs = []
    con = bmesh.new()                                          # jersey barrier
    _box(con, (0, 0, .2), (.8, 3, .4))
    _box(con, (0, 0, .6), (.35, 3, .5))
    obs.append(_object("barrier", {"City_Concrete": con}))
    steel = bmesh.new()                                        # bent street lamp
    _box(steel, (0, 0, 2.5), (.18, .18, 5))
    _box(steel, (0, .9, 5.6), (.12, 2, .12), Matrix.Rotation(-.5, 3, "X"))
    _box(steel, (0, 1.8, 6.0), (.35, .6, .15))
    obs.append(_object("lamppost", {"City_Rebar": steel}))
    for i, o in enumerate(obs):
        o.location.x = x0 + i * 4
    return obs


# ───────────────────────────── tileable textures ─────────────────────────────
def _save_png(name, rgba, srgb):
    size = rgba.shape[0]
    img = bpy.data.images.new(name, size, size, alpha=True)
    img.colorspace_settings.name = "sRGB" if srgb else "Non-Color"
    img.pixels.foreach_set(np.ascontiguousarray(rgba, np.float32).ravel())
    img.filepath_raw = os.path.join(CITY_TEX, name + ".png")
    img.file_format = "PNG"
    img.save()
    bpy.data.images.remove(img)


def _normal_from(h, strength):
    gx = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) * .5 * strength
    gy = (np.roll(h, -1, 0) - np.roll(h, 1, 0)) * .5 * strength
    n = np.stack([-gx, -gy, np.ones_like(h)], -1)
    n /= np.linalg.norm(n, axis=-1, keepdims=True)
    return np.concatenate([n * .5 + .5, np.ones_like(h)[..., None]], -1)


def make_city_textures(size=1024):
    os.makedirs(CITY_TEX, exist_ok=True)
    rng = np.random.default_rng(11)
    # concrete: mottled grey, vertical rain streaks, pits, a few cracks (Voronoi edges)
    big = _fnoise(size, rng, 2, 10)
    mid = _fnoise(size, rng, 10, 60)
    fine = _fnoise(size, rng, 60, 300)
    streak = np.repeat(_fnoise(size, rng, 6, 80)[:1], size, 0) * .5 + _fnoise(size, rng, 1, 4) * .5
    F1, F2, _, _, _ = _vor(6, size, 1.0, rng)
    crack = np.clip(1 - (F2 - F1) / .03, 0, 1) * (np.clip(_fnoise(size, rng, 2, 8), 0, 1) > .25)
    pits = _vor(70, size, 1.0, rng)[0]
    pit = np.clip(1 - pits / .18, 0, 1) * (fine > .2)
    lum = .42 + .07 * big + .04 * mid + .03 * fine - .1 * np.clip(streak, 0, 1) - .2 * crack - .1 * pit
    alb = np.stack([lum * 1.0, lum * .99, lum * .96, np.ones_like(lum)], -1)
    alb[..., :3] = np.clip(alb[..., :3], 0, 1) ** 1.6                       # to roughly sRGB-looking darker greys
    h = .5 + .25 * mid + .2 * fine - .6 * crack - .3 * pit
    _save_png("concrete_albedo", alb, True)
    _save_png("concrete_normal", _normal_from(h, 6.0), False)
    sm = np.clip(.18 + .1 * np.clip(streak, 0, 1) - .05 * fine, 0, 1)
    _save_png("concrete_ms", np.stack([np.zeros_like(sm), np.zeros_like(sm), np.zeros_like(sm), sm], -1), False)
    # asphalt: dark aggregate, cracks, faded patches
    agg = _vor(160, size, 1.0, rng)[0]
    stone = np.clip(1 - agg / .5, 0, 1)
    F1, F2, _, _, _ = _vor(5, size, 1.0, rng)
    acr = np.clip(1 - (F2 - F1) / .025, 0, 1)
    lum = .11 + .05 * stone + .04 * big - .07 * acr + .02 * fine
    _save_png("asphalt_albedo", np.stack([lum, lum, lum * .97, np.ones_like(lum)], -1), True)
    _save_png("asphalt_normal", _normal_from(.5 + .3 * stone - .7 * acr + .1 * fine, 5.0), False)
    sm = np.clip(.12 + .1 * stone, 0, 1)
    _save_png("asphalt_ms", np.stack([np.zeros_like(sm)] * 3 + [sm], -1), False)


def build_city():
    for o in list(bpy.data.objects):
        if o.type != "LIGHT":
            bpy.data.objects.remove(o, do_unlink=True)
    if not os.path.exists(os.path.join(CITY_TEX, "asphalt_ms.png")):
        make_city_textures()
    obs = [ruined_tower("tower_a", 14, 14, 12, seed=1, damage=.4, x0=0),
           ruined_tower("tower_b", 20, 12, 8, seed=2, damage=.6, x0=30),
           ruined_tower("tower_c", 10, 10, 16, seed=3, damage=.3, x0=60),
           ruined_tower("tower_d", 16, 16, 5, seed=4, damage=.7, x0=90),
           ruined_tower("tower_e", 24, 10, 3, seed=5, damage=.85, x0=120),
           rubble_pile("rubble_a", 6, 6, x0=150), rubble_pile("rubble_b", 9, 7, x0=170),
           overpass("overpass", x0=200)]
    obs += street_props(x0=230)
    vl = bpy.context.view_layer
    vl.update()
    for o in list(vl.objects):
        if o is not None:
            o.select_set(o in obs)
    bpy.context.view_layer.objects.active = obs[0]
    loc = [o.location.copy() for o in obs]
    for o in obs:
        o.location = (0, 0, 0)
    bpy.ops.export_scene.fbx(filepath=CITY_FBX, use_selection=True, object_types={"MESH"}, axis_forward="-Z", axis_up="Y",
                             apply_scale_options="FBX_SCALE_ALL", path_mode="STRIP", mesh_smooth_type="FACE")
    for o, l in zip(obs, loc):
        o.location = l
    return [(o.name, len(o.data.polygons)) for o in obs]
