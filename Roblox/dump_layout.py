# Writes Roblox/data/layout.json: where every object of the island stands, the ground heights, and the building shapes as
# plain boxes, cones and balls. Usage: blender.exe -b -P Roblox/dump_layout.py -- <copy of Tools/blender/make_map.py> <out.json>
# (Give it a copy in a folder of its own: without the pg_* modules beside it the generator uses its simple shapes.)
import bpy, bmesh, json, math, sys
from mathutils import Matrix, Vector

path, out = sys.argv[sys.argv.index("--") + 1:][:2]
for ob in list(bpy.data.objects):
    bpy.data.objects.remove(ob, do_unlink=True)
src = open(path, encoding="utf-8").read().replace('scene = bpy.data.scenes.get("Island Map")', 'scene = bpy.context.scene')
ns = {"SCRIPT_PATH": path, "__name__": "__main__"}
exec(compile(src, path, "exec"), ns)

objs = []
for ob in bpy.context.scene.objects:
    if ob.type != 'MESH':
        continue
    r = lambda v: round(v, 3)
    objs.append({"name": ob.name.split(".")[0], "p": [r(v) for v in ob.location], "a": round(ob.rotation_euler.z, 4),
                 "s": [r(v) for v in ob.scale], "d": [r(v) for v in ob.dimensions]})

rec = []
row = lambda m: [round(v, 5) for rw in m.to_3x3().normalized() for v in rw]
ns["box"] = lambda bm, c, size, mi: rec.append({"t": "box", "c": list(c), "size": list(size), "mi": mi, "r": row(Matrix.Identity(4))})
ns["rbox"] = lambda bm, c, size, mi, axis, ang: rec.append({"t": "box", "c": list(c), "size": list(size), "mi": mi, "r": row(Matrix.Rotation(ang, 4, axis))})
ns["cone"] = lambda bm, r1, r2, depth, m, mi, seg=16, smooth=False: rec.append(
    {"t": "cone", "r1": r1, "r2": r2, "h": depth, "c": list(m.to_translation()), "r": row(m), "mi": mi, "seg": seg})
shapes = {}
for key in ("lookout", "shelter", "clearing", "wall", "arch", "tunnel", "boardwalk", "tower", "house"):
    rec = []
    ns["build_" + key]()
    shapes[key] = rec

N, CELL = 161, 8.0 / 3.0                       # 8-stud grid, 3 studs = 1 metre, centred on the giant
H = [[round(ns["terrain_h"]((i - 80) * CELL, -(j - 80) * CELL), 3) for i in range(N)] for j in range(N)]   # row = Roblox z
spots = {k: [[key, off, r] + [round(v, 3) for v in ns["at"](key, off, r)] for key, off, r in ns[k]] for k in ("LOOKOUTS", "SHELTERS", "CIRCLES")}
json.dump({"objects": objs, "shapes": shapes, "heights": H, "spots": spots}, open(out, "w"))
print("DUMPED", len(objs), "objects", {k: len(v) for k, v in shapes.items()})
