"""Turn the Tripo body of the bamboo stalker into a game-ready model.

  blender --background --factory-startup --python-exit-code 1 --python <this file>

Source: ../source/stalker_body.glb, Tripo HD v3.1 (text to model, 2026-12-29), task 01a2c082-8ca8-7c2d-8271-7acb2ac18416.
In Unity the belly is down, the head points along +Z and the origin is where the legs meet.
The legs, claws and tongue are made in code (BambooStalker.Body.cs).
"""
import math
import os

import bpy
import numpy as np
from mathutils import Matrix

LENGTH = 4.9       # metres, nose to tail
NOSE_UP = 9        # degrees; Tripo made it look at the ground
HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.abspath(os.path.join(HERE, "..", "..", "..", "..", "Assets", "Game", "Art", "Monsters", "BambooStalker"))
os.makedirs(OUT, exist_ok=True)

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=os.path.join(HERE, "..", "source", "stalker_body.glb"))
obj = next(o for o in bpy.context.scene.objects if o.type == "MESH")
mesh = obj.data
turn = Matrix.Rotation(math.radians(-90), 4, "Z") @ Matrix.Rotation(math.radians(-NOSE_UP), 4, "Y")
mesh.transform(turn @ obj.matrix_world)
obj.parent = None
obj.matrix_world.identity()

p = np.empty(len(mesh.vertices) * 3, np.float32)
mesh.vertices.foreach_get("co", p)
p = p.reshape(-1, 3)
low, high = p.min(0), p.max(0)
p -= (low + high) / 2
p *= LENGTH / (high - low)[1]
mesh.vertices.foreach_set("co", p.ravel())
mesh.update()
print("SIZE", np.ptp(p, axis=0).round(2), "faces", len(mesh.polygons))

# The leg sockets: the outermost points on each side, in Unity's axes.
for z in np.arange(-2.2, 2.3, .2):
    here = np.abs(-p[:, 1] - z) < .1
    side = p[here]
    a, b = side[side[:, 0].argmax()], side[side[:, 0].argmin()]
    print(f"RIM z {z:.1f}  x {-b[0]:.2f} y {b[2]:.2f}   x {-a[0]:.2f} y {a[2]:.2f}   belly {side[:, 2].min():.2f} back {side[:, 2].max():.2f}")

for image in bpy.data.images:
    kind = image.name.split("_")[0]
    name = {"Color": "Color", "NormalGL": "Normal"}.get(kind)
    if name is None:
        continue
    image.filepath_raw = os.path.join(OUT, f"StalkerBody_{name}.png")
    image.file_format = "PNG"
    image.save()
    if name == "Color":
        print("COLOR mean", np.array(image.pixels[:]).reshape(-1, 4).mean(0).round(3))

mesh.materials.clear()
mesh.materials.append(bpy.data.materials.new("Body"))
for other in list(bpy.context.scene.objects):
    other.select_set(other == obj)
bpy.context.view_layer.objects.active = obj
obj.name = mesh.name = "StalkerBody"
bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, "StalkerBody.fbx"), use_selection=True, object_types={"MESH"},
                         axis_forward="-Z", axis_up="Y", apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL",
                         bake_space_transform=True, mesh_smooth_type="OFF", bake_anim=False, path_mode="AUTO", embed_textures=False)
