# The player's two forearms with hands. Origin at the elbow, fingers along Blender -Y (Unity +Z).
# Usage: blender.exe -b -P export_arms.py -- <output.fbx>
import bpy, math, sys
from mathutils import Vector

out = sys.argv[sys.argv.index("--") + 1]
for ob in list(bpy.data.objects):
    bpy.data.objects.remove(ob, do_unlink=True)


def mat(name, rgb):
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    m.diffuse_color = rgb + (1,)
    return m


SLEEVE, LEATHER, SKIN = mat("Arm Sleeve", (.2, .32, .46)), mat("Arm Leather", (.35, .2, .1)), mat("Arm Skin", (.86, .6, .46))


def tube(points, radii, seg=20, wob=0.0):
    """Closed tube through points (along -Y mostly); returns an object."""
    vs, fs = [], []
    for i, (p, r) in enumerate(zip(points, radii)):
        a, b = points[max(0, i - 1)], points[min(len(points) - 1, i + 1)]
        d = (Vector(b) - Vector(a)).normalized()
        x = d.cross(Vector((0, 0, 1)))
        x = x.normalized() if x.length > 1e-3 else Vector((1, 0, 0))
        z = x.cross(d)
        for k in range(seg):
            t = k / seg * math.tau
            rr = r * (1 + wob * math.sin(t * 5 + i * 1.7) * math.sin(i * 2.1 + 1))
            vs.append(Vector(p) + x * math.cos(t) * rr + z * math.sin(t) * rr)
    n = len(points)
    for i in range(n - 1):
        for k in range(seg):
            a, b = i * seg + k, i * seg + (k + 1) % seg
            fs.append((a, b, b + seg, a + seg))
    fs.append(tuple(range(seg))[::-1])
    fs.append(tuple(range((n - 1) * seg, n * seg)))
    me = bpy.data.meshes.new("tube")
    me.from_pydata([tuple(v) for v in vs], [], fs)
    ob = bpy.data.objects.new("tube", me)
    bpy.context.scene.collection.objects.link(ob)
    return ob


def join(obs, name):
    bpy.ops.object.select_all(action='DESELECT')
    for o in obs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = obs[0]
    if len(obs) > 1:
        bpy.ops.object.join()
    ob = bpy.context.view_layer.objects.active
    ob.name = name
    return ob


def apply(ob, kind, **kw):
    m = ob.modifiers.new("m", kind)
    for k, v in kw.items():
        setattr(m, k, v)
    bpy.context.view_layer.objects.active = ob
    bpy.ops.object.modifier_apply(modifier=m.name)


def arm(name, s):
    """s = +1: thumb towards +X in Blender."""
    W = -0.275                                                   # wrist
    parts = [tube([(0, W + .05, 0), (0, W, 0), (0, W - .03, 0), (0, W - .075, .002), (0, W - .105, .0)], [.030, .028, .034, .040, .034])]
    parts[0].scale.x = 1.18
    for i, (x, l) in enumerate([(.033, .92), (.011, 1.0), (-.012, .95), (-.033, .78)]):      # index .. little, gently curled
        x *= s
        y0 = W - .098 + abs(i - 1) * .004
        pts, a, p = [], -.10, Vector((x, y0, .006))
        for j in range(8):
            pts.append(tuple(p))
            a += (.02, .10, .30, .22, .30, .22, .20, .1)[j]
            p = p + Vector((x * .035, -math.cos(a) * .0155 * l, -math.sin(a) * .0155 * l))
        parts.append(tube(pts, [.0125, .0120, .0112, .0118, .0106, .0104, .0094, .0060], 12))
    pts, p, a = [], Vector((.030 * s, W - .022, -.006)), .75
    for j in range(7):                                           # thumb
        pts.append(tuple(p))
        p = p + Vector((math.sin(a) * .0165 * s, -math.cos(a) * .0165, -.003))
        a -= .13
    parts.append(tube(pts, [.0170, .0165, .0150, .0135, .0132, .0118, .0070], 12))
    hand = join(parts, "hand")
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    apply(hand, 'REMESH', mode='VOXEL', voxel_size=.0034)
    apply(hand, 'SMOOTH', factor=.6, iterations=7)
    apply(hand, 'DECIMATE', ratio=.35)
    hand.data.materials.clear(); hand.data.materials.append(SKIN)

    ys = [.06, .03, 0, -.03, -.06, -.09, -.12, -.15, -.18, -.205, -.222]
    sleeve = tube([(0, y, 0) for y in ys], [.062, .060, .060, .058, .059, .055, .055, .051, .051, .049, .050], 28, .035)
    sleeve.data.materials.append(SLEEVE)
    cuff = tube([(0, y, 0) for y in (-.205, -.210, -.232, -.254, -.259, -.257)], [.046, .054, .0525, .0515, .047, .038], 28)
    cuff.data.materials.append(LEATHER)
    strap = tube([(0, y, 0) for y in (-.224, -.226, -.238, -.240)], [.052, .0565, .0562, .051], 28)
    strap.data.materials.append(LEATHER)
    ob = join([sleeve, cuff, strap, hand], name)
    for p in ob.data.polygons:
        p.use_smooth = True
    if not ob.data.uv_layers:
        ob.data.uv_layers.new(name="UVMap")
    uv = ob.data.uv_layers[0].data
    for p in ob.data.polygons:
        for li in p.loop_indices:
            v = ob.data.vertices[ob.data.loops[li].vertex_index].co
            uv[li].uv = (math.atan2(v.z, v.x) * .16, v.y * 2.0)
    print(name, len(ob.data.polygons), "faces")
    return ob


# Blender +X is Unity -X, so the left hand's thumb (pointing right in the game) points to Blender -X.
arm("Arm Left", -1)
arm("Arm Right", 1)
bpy.ops.object.select_all(action='DESELECT')
bpy.ops.export_scene.fbx(filepath=out, use_selection=False, object_types={'MESH'}, apply_scale_options='FBX_SCALE_UNITS',
                         axis_forward='-Z', axis_up='Y', bake_space_transform=True, mesh_smooth_type='FACE')
print("EXPORTED", out)
