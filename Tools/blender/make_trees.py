import bpy, bmesh, math, random, json, traceback, os
from mathutils import Vector, Matrix, Euler, noise

LOG = os.path.join(os.path.dirname(os.path.abspath(SCRIPT_PATH)), "make_trees_log.json")
TWO_PI = 2.0 * math.pi


def ground_h(x, y):
    a = noise.noise(Vector((x * 0.07, y * 0.07, 0.0)))
    b = noise.noise(Vector((x * 0.25, y * 0.25, 5.0)))
    return 0.7 * a + 0.12 * b


def make_mat(name, rgb, rough=0.85):
    mat = bpy.data.materials.get(name)
    if mat is None:
        mat = bpy.data.materials.new(name)
    col = (rgb[0], rgb[1], rgb[2], 1.0)
    mat.diffuse_color = col
    mat.roughness = rough
    try:
        mat.use_nodes = True
    except Exception:
        pass
    nt = getattr(mat, "node_tree", None)
    if nt:
        for n in nt.nodes:
            if n.type == 'BSDF_PRINCIPLED':
                n.inputs["Base Color"].default_value = col
                n.inputs["Roughness"].default_value = rough
    return mat


def perp_frame(t):
    up = Vector((0.0, 0.0, 1.0)) if abs(t.z) < 0.9 else Vector((1.0, 0.0, 0.0))
    a = t.cross(up).normalized()
    b = t.cross(a).normalized()
    return a, b


def add_tube(bm, pts, radii, seg=8):
    rings = []
    n = len(pts)
    prev_a = None
    for i, p in enumerate(pts):
        if i == 0:
            t = pts[1] - pts[0]
        elif i == n - 1:
            t = pts[-1] - pts[-2]
        else:
            t = pts[i + 1] - pts[i - 1]
        t = t.normalized()
        a = None
        if prev_a is not None:
            a = prev_a - t * prev_a.dot(t)
            if a.length < 1e-5:
                a = None
            else:
                a.normalize()
        if a is None:
            a, b = perp_frame(t)
        else:
            b = t.cross(a).normalized()
        prev_a = a
        r = radii[i]
        ring = []
        for k in range(seg):
            ang = TWO_PI * k / seg
            ring.append(bm.verts.new(p + (a * math.cos(ang) + b * math.sin(ang)) * r))
        rings.append(ring)
    for i in range(n - 1):
        r0, r1 = rings[i], rings[i + 1]
        for k in range(seg):
            k2 = (k + 1) % seg
            f = bm.faces.new((r0[k], r0[k2], r1[k2], r1[k]))
            f.smooth = True
            f.material_index = 0
    try:
        f = bm.faces.new(rings[-1])
        f.material_index = 0
    except Exception:
        pass


def grow(bm, tips, rng, start, direction, length, radius, depth, max_depth):
    steps = 5
    d = direction.normalized()
    p = start.copy()
    pts = [p.copy()]
    end_r = radius * 0.62
    radii = [radius * (1.7 if depth == 0 else 1.0)]
    wob = 0.07 if depth == 0 else 0.2
    for i in range(1, steps + 1):
        w = Vector((rng.uniform(-1, 1), rng.uniform(-1, 1), rng.uniform(-0.3, 0.6))) * wob
        d = (d + w + Vector((0.0, 0.0, 0.07))).normalized()
        p = p + d * (length / steps)
        pts.append(p.copy())
        rr = radius + (end_r - radius) * (i / steps)
        if depth == 0 and i == 1:
            rr *= 1.2
        radii.append(rr)
    add_tube(bm, pts, radii, seg=10 if depth == 0 else (8 if depth == 1 else 6))
    if depth >= max_depth:
        tips.append((p.copy(), 1.0))
        tips.append((pts[3].copy(), 0.75))
        return
    if depth == max_depth - 1:
        tips.append((p.copy(), 0.85))
    n_child = 3 if depth == 0 else rng.choice([2, 2, 3])
    base_ang = rng.uniform(0.0, TWO_PI)
    a, b = perp_frame(d)
    for c in range(n_child):
        spread = math.radians(rng.uniform(28.0, 50.0))
        around = base_ang + c * TWO_PI / n_child + rng.uniform(-0.4, 0.4)
        side = a * math.cos(around) + b * math.sin(around)
        nd = (d * math.cos(spread) + side * math.sin(spread)).normalized()
        grow(bm, tips, rng, p, nd, length * rng.uniform(0.62, 0.78),
             end_r * rng.uniform(0.8, 0.95), depth + 1, max_depth)


def add_foliage(bm, rng, center, r):
    geom = bmesh.ops.create_icosphere(bm, subdivisions=2, radius=r,
                                      matrix=Matrix.Translation(center))
    off = Vector((rng.uniform(0, 100), rng.uniform(0, 100), rng.uniform(0, 100)))
    faces = set()
    for v in geom["verts"]:
        local = v.co - center
        nz = noise.noise(local * (1.4 / r) + off)
        local *= 1.0 + 0.3 * nz
        local.z *= 0.8
        v.co = center + local
        for f in v.link_faces:
            faces.add(f)
    for f in faces:
        f.material_index = 1
        f.smooth = False


def finish(bm, name, mats, coll, loc, rot_z):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    for m in mats:
        me.materials.append(m)
    ob = bpy.data.objects.new(name, me)
    ob.location = loc
    ob.rotation_euler = Euler((0.0, 0.0, rot_z))
    ob["made_by_tree_script"] = True
    coll.objects.link(ob)
    return ob


def build_broadleaf(rng, s):
    bm = bmesh.new()
    tips = []
    grow(bm, tips, rng, Vector((0.0, 0.0, 0.0)), Vector((0.0, 0.0, 1.0)),
         2.1 * s, 0.2 * s, 0, 3)
    for pos, k in tips:
        add_foliage(bm, rng, pos, rng.uniform(0.6, 0.95) * s * k)
    return bm


def build_pine(rng, height):
    bm = bmesh.new()
    lean = Vector((rng.uniform(-0.03, 0.03), rng.uniform(-0.03, 0.03), 0.0))
    n = 6
    pts = []
    radii = []
    for i in range(n + 1):
        f = i / n
        z = height * 0.96 * f
        pts.append(Vector((lean.x * z, lean.y * z, z)))
        radii.append(height * (0.038 * (1.0 - f) + 0.006) * (1.5 if i == 0 else 1.0))
    add_tube(bm, pts, radii, seg=8)
    layers = 7
    z0 = height * 0.2
    h_top = height * 0.2
    for i in range(layers):
        f = i / (layers - 1)
        r = height * (0.27 * (1.0 - f) + 0.07 * f)
        h = height * (0.3 * (1.0 - f) + 0.2 * f)
        z = z0 + (height - h_top - z0) * f
        mat = Matrix.Translation((lean.x * z, lean.y * z, z + h * 0.5)) @ Matrix.Rotation(rng.uniform(0.0, TWO_PI), 4, 'Z')
        geom = bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=11,
                                     radius1=r, radius2=0.0, depth=h, matrix=mat)
        faces = set()
        for v in geom["verts"]:
            dx = v.co.x - lean.x * z
            dy = v.co.y - lean.y * z
            if math.hypot(dx, dy) > 1e-4:
                k = 1.0 + rng.uniform(-0.16, 0.16)
                v.co.x = lean.x * z + dx * k
                v.co.y = lean.y * z + dy * k
                v.co.z -= rng.uniform(0.0, 0.14) * h
            for fc in v.link_faces:
                faces.add(fc)
        for fc in faces:
            fc.material_index = 1
            fc.smooth = False
    return bm


def build_ground(size, segs):
    bm = bmesh.new()
    bmesh.ops.create_grid(bm, x_segments=segs, y_segments=segs, size=size)
    for v in bm.verts:
        v.co.z = ground_h(v.co.x, v.co.y)
    for f in bm.faces:
        f.smooth = True
        f.material_index = 0
    return bm


def main():
    info = {"blender": bpy.app.version_string, "existing": [o.name for o in bpy.context.scene.objects]}
    scene = bpy.context.scene
    coll = bpy.data.collections.get("Trees")
    if coll is None:
        coll = bpy.data.collections.new("Trees")
    if coll.name not in [c.name for c in scene.collection.children]:
        scene.collection.children.link(coll)
    for ob in list(coll.objects):
        if ob.get("made_by_tree_script"):
            me = ob.data
            bpy.data.objects.remove(ob, do_unlink=True)
            if me is not None and me.users == 0:
                bpy.data.meshes.remove(me)

    rng = random.Random(29)
    bark = make_mat("Tree Bark", (0.20, 0.12, 0.07), 0.9)
    pine_bark = make_mat("Pine Bark", (0.15, 0.09, 0.06), 0.9)
    leaf_cols = [
        ("Leaves Green", (0.13, 0.42, 0.10)),
        ("Leaves Light Green", (0.24, 0.52, 0.12)),
        ("Leaves Deep Green", (0.08, 0.31, 0.11)),
        ("Leaves Autumn", (0.78, 0.33, 0.05)),
        ("Leaves Gold", (0.74, 0.58, 0.08)),
    ]
    leaves = [make_mat(nm, c, 0.8) for nm, c in leaf_cols]
    pine_mats = [make_mat("Pine Needles", (0.04, 0.22, 0.11), 0.8),
                 make_mat("Pine Needles Blue", (0.06, 0.26, 0.19), 0.8)]
    grass = make_mat("Grass", (0.34, 0.47, 0.17), 0.95)

    created = []
    g = finish(build_ground(16.0, 48), "Ground", [grass], coll, (0.0, 0.0, 0.0), 0.0)
    created.append(g.name)

    spots = []
    tries = 0
    while len(spots) < 10 and tries < 4000:
        tries += 1
        x = rng.uniform(-10.0, 10.0)
        y = rng.uniform(-7.0, 7.0)
        if math.hypot(x, y) < 2.8:
            continue
        if all(math.hypot(x - sx, y - sy) > 3.6 for sx, sy in spots):
            spots.append((x, y))

    kinds = ["leaf", "pine", "leaf", "leaf", "pine", "leaf", "pine", "leaf", "pine", "leaf"]
    li = 0
    for i, (x, y) in enumerate(spots):
        kind = kinds[i % len(kinds)]
        z = ground_h(x, y) - 0.06
        if kind == "leaf":
            s = rng.uniform(0.85, 1.25)
            bm = build_broadleaf(rng, s)
            ob = finish(bm, "Tree", [bark, leaves[li % len(leaves)]], coll, (x, y, z), rng.uniform(0.0, TWO_PI))
            li += 1
        else:
            hgt = rng.uniform(4.5, 7.5)
            bm = build_pine(rng, hgt)
            ob = finish(bm, "Pine", [pine_bark, pine_mats[i % 2]], coll, (x, y, z), rng.uniform(0.0, TWO_PI))
        created.append(ob.name)

    views = 0
    rot = Euler((math.radians(74.0), 0.0, math.radians(32.0))).to_quaternion()
    for screen in bpy.data.screens:
        for area in screen.areas:
            if area.type != 'VIEW_3D':
                continue
            for space in area.spaces:
                if space.type != 'VIEW_3D':
                    continue
                try:
                    if space.shading.type == 'WIREFRAME':
                        space.shading.type = 'SOLID'
                    if space.shading.type == 'SOLID':
                        space.shading.color_type = 'MATERIAL'
                        space.shading.show_cavity = True
                    r3d = space.region_3d
                    if r3d is not None:
                        r3d.view_perspective = 'PERSP'
                        r3d.view_location = Vector((0.0, 0.0, 2.8))
                        r3d.view_rotation = rot
                        r3d.view_distance = 27.0
                        views += 1
                except Exception:
                    pass
            area.tag_redraw()

    info["created"] = created
    info["views_set"] = views
    info["ok"] = True
    return info


try:
    _info = main()
except Exception:
    _info = {"ok": False, "error": traceback.format_exc()}
with open(LOG, "w") as _f:
    json.dump(_info, _f, indent=1)
print("TREES:", "done" if _info.get("ok") else "FAILED - see log")