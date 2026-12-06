"""Batch builder: exec in Blender, then call MF_build(["toad", ...]). Progress goes to build_log.txt."""
import builtins
import time
import traceback

B = r"C:\Users\HYUNA\Desktop\원소 수집 게임\monster fusion\Blender"
LOG = B + r"\build_log.txt"


def MF_load():
    NS = {}
    for f in ("creature_kit.py", "creature_parts.py", "part_library.py", "part_library2.py", "player_model.py", "bosses.py", "city.py"):
        exec(compile(open(B + "\\" + f, encoding="utf-8").read(), f, "exec"), NS)
    builtins.MF_NS = NS
    return NS


def log(msg):
    with open(LOG, "a", encoding="utf-8") as f:
        f.write(time.strftime("%H:%M:%S ") + msg + "\n")


def MF_build(ids, slots=None):
    for cid in ids:
        t0 = time.time()
        try:
            NS = MF_load()
            NS["clear_scene"]()
            c = NS["SPECIES"][cid]()
            c.build()
            builtins.MF_C = c
            log(f"{cid}: meshed {[(s, len(b.data.polygons)) for s, b in c.bodies.items()]} teeth {getattr(c, 'teeth_placed', 0)} cuts {c.cut_log}")
            for s in list(c.bodies):
                if slots and s not in slots:
                    continue
                t = time.time()
                miss = c.finish_slot(s)
                log(f"{cid}: {s} done in {time.time() - t:.0f}s (unweighted {miss})")
            c.write_meta()
            log(f"{cid}: OK in {time.time() - t0:.0f}s")
        except Exception:
            log(f"{cid}: FAILED\n" + traceback.format_exc())


def MF_check(ids):
    """Sculpt + mesh + cut only (no baking) — finds anatomy/joint problems quickly."""
    import bmesh
    for cid in ids:
        t0 = time.time()
        try:
            NS = MF_load()
            NS["clear_scene"]()
            c = NS["SPECIES"][cid]()
            c.build()
            bnd = {}
            for s, b in c.bodies.items():
                bm = bmesh.new()
                bm.from_mesh(b.data)
                bnd[s] = (len(b.data.polygons), sum(1 for e in bm.edges if e.is_boundary))
                bm.free()
            log(f"CHECK {cid}: ok {time.time() - t0:.0f}s {bnd} cand {[x[:2] for x in c.cut_log]} decwarn {getattr(c, 'dec_warn', None)}")
        except Exception as e:
            log(f"CHECK {cid}: FAILED {time.time() - t0:.0f}s {str(e)[:400]}")


def MF_lineup(ids, cols=6, gap=1.3):
    """Sculpt the given species side by side (metaball → mesh, no cutting) for a visual check."""
    NS = MF_load()
    NS["clear_scene"]()
    dg = None
    x = y = 0.0
    row_h = 0.0
    for i, cid in enumerate(ids):
        c = NS["SPECIES"][cid]()
        dg = bpy.context.evaluated_depsgraph_get()
        me = bpy.data.meshes.new_from_object(c.mbo.evaluated_get(dg))
        ob = bpy.data.objects.new("V_" + cid, me)
        c.coll.objects.link(ob)
        bpy.data.objects.remove(c.mbo)
        bb = [ob.matrix_world @ Vector(v) for v in ob.bound_box]
        w = max(v.x for v in bb) - min(v.x for v in bb)
        ln = max(v.y for v in bb) - min(v.y for v in bb)
        if i and i % cols == 0:
            x = 0.0
            y -= row_h + gap
            row_h = 0.0
        off = Vector((x + w / 2, y, 0))
        for o in c.coll.objects:
            o.location += off
        x += w + gap
        row_h = max(row_h, ln)


def MF_parts(ids, check=False):
    """Part library: sculpt + cut (+ bake/export unless check) each part / accessory."""
    for pid in ids:
        t0 = time.time()
        try:
            NS = MF_load()
            NS["clear_scene"]()
            if pid == "player":
                log(f"player: OK in {time.time() - t0:.0f}s (unweighted {NS['build_player']()})")
                continue
            if pid == "skins3":
                log(f"skins3: {NS['make_skins3']()}")
                continue
            if pid == "skins2":
                log(f"skins2: {NS['make_skins_dlc']()}")
                continue
            if pid == "skins":
                log(f"skins: {NS['make_skins']()} in {time.time() - t0:.0f}s")
                continue
            if pid in NS.get("BOSSES", {}):
                c = NS["BOSSES"][pid]()
                log(f"{pid}: OK in {time.time() - t0:.0f}s {[(s, len(b.data.polygons)) for s, b in c.bodies.items()]}")
                continue
            if pid == "city":
                log(f"city: OK in {time.time() - t0:.0f}s {NS['build_city']()}")
                continue
            if pid in NS["ACCS"]:
                if not check:
                    NS["ACCS"][pid]()
                log(f"{pid}: OK in {time.time() - t0:.0f}s")
                continue
            c = NS["PARTS"][pid]()
            c.build()
            builtins.MF_C = c
            info = f"{[(s, len(b.data.polygons)) for s, b in c.bodies.items()]} cuts {[x[:2] for x in c.cut_log]} sockets {len(c.sockets)} warn {getattr(c, 'socket_warn', None)} {getattr(c, 'dec_warn', None)}"
            if check:
                log(f"CHECK {pid}: ok {time.time() - t0:.0f}s {info}")
                continue
            miss = c.finish_slot(c.single)
            c.write_part_meta(c.single, NS["KIND"][c.single])
            log(f"{pid}: OK in {time.time() - t0:.0f}s (unweighted {miss}) {info}")
        except Exception:
            log(f"{pid}: FAILED " + traceback.format_exc())


from mathutils import Vector
builtins.MF_lineup = MF_lineup
builtins.MF_load = MF_load
builtins.MF_build = MF_build
builtins.MF_check = MF_check
builtins.MF_parts = MF_parts
