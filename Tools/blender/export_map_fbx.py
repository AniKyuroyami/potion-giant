# Headless export of the island to FBX for Unity.
# Usage: blender.exe -b -P export_map_fbx.py -- <output.fbx>
import bpy, sys, os

HERE = os.path.dirname(os.path.abspath(__file__))
SCRIPT_PATH = os.path.join(HERE, "make_map.py")
out = sys.argv[sys.argv.index("--") + 1] if "--" in sys.argv else os.path.join(HERE, "IslandMap.fbx")

for ob in list(bpy.data.objects):
    bpy.data.objects.remove(ob, do_unlink=True)

src = open(SCRIPT_PATH).read()
src = src.replace('scene = bpy.data.scenes.get("Island Map")', 'scene = bpy.context.scene')
exec(compile(src, SCRIPT_PATH, "exec"), {"SCRIPT_PATH": SCRIPT_PATH, "__name__": "__main__"})

bpy.ops.export_scene.fbx(
    filepath=out, use_selection=False, object_types={'MESH'},
    apply_scale_options='FBX_SCALE_UNITS', axis_forward='-Z', axis_up='Y',
    bake_space_transform=True, mesh_smooth_type='FACE')
print("EXPORTED", out, len(bpy.context.scene.objects), "objects")