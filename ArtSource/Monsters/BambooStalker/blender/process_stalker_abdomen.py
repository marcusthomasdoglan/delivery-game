"""Turn the Tripo abdomen of the bamboo stalker into a game-ready model.

  blender --background --factory-startup --python-exit-code 1 --python <this file>

Source: ../source/stalker_abdomen.glb, Tripo HD v3.1 (text to model, 2026-12-29), task 01a2c3fd-12a6-7627-a68b-6558f4a6a5b7.
In Unity it points backwards along -Z and the origin is the middle of the waist, where it hangs on the front half.
"""
import os

import bpy
import numpy as np

LENGTH = 7.2       # metres, waist to spinnerets
HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.abspath(os.path.join(HERE, "..", "..", "..", "..", "Assets", "Game", "Art", "Monsters", "BambooStalker"))

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=os.path.join(HERE, "..", "source", "stalker_abdomen.glb"))
obj = next(o for o in bpy.context.scene.objects if o.type == "MESH")
mesh = obj.data
mesh.transform(obj.matrix_world)
obj.parent = None
obj.matrix_world.identity()

# The waist is at -Y, which Unity reads as +Z.
p = np.empty(len(mesh.vertices) * 3, np.float32)
mesh.vertices.foreach_get("co", p)
p = p.reshape(-1, 3)
front = p[:, 1].min()
stalk = p[p[:, 1] < front + .02]
p -= [(p[:, 0].min() + p[:, 0].max()) / 2, front, (stalk[:, 2].min() + stalk[:, 2].max()) / 2]
p *= LENGTH / np.ptp(p[:, 1])
mesh.vertices.foreach_set("co", p.ravel())
mesh.update()
print("SIZE", np.ptp(p, axis=0).round(2), "low", p[:, 2].min().round(2), "waist radius", (np.ptp(stalk[:, 0]) / 2 * LENGTH).round(2), "faces", len(mesh.polygons))

for image in list(bpy.data.images):
    name = {"Color": "Color", "NormalGL": "Normal"}.get(image.name.split("_")[0])
    if name is None:
        continue
    image.filepath_raw = os.path.join(OUT, f"StalkerAbdomen_{name}.png")
    image.file_format = "PNG"
    image.save()

mesh.materials.clear()
mesh.materials.append(bpy.data.materials.new("Abdomen"))
for other in list(bpy.context.scene.objects):
    other.select_set(other == obj)
bpy.context.view_layer.objects.active = obj
obj.name = mesh.name = "StalkerAbdomen"
bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, "StalkerAbdomen.fbx"), use_selection=True, object_types={"MESH"},
                         axis_forward="-Z", axis_up="Y", apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL",
                         bake_space_transform=True, mesh_smooth_type="OFF", bake_anim=False, path_mode="AUTO", embed_textures=False)
