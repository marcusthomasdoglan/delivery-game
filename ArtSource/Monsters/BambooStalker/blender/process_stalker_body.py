"""Turn the Tripo body of the bamboo stalker into a game-ready model.

  blender --background --factory-startup --python-exit-code 1 --python <this file>

Source: ../source/stalker_body.glb, Tripo HD v3.1 (text to model, 2026-12-29), task 01a2c407-bd59-758f-a15e-2043a161ab6e.
This is the front half: jaws, eyes and the eight stumps the legs grow out of. process_stalker_abdomen.py makes the rear.
Tripo made it standing upright with the underside forward. In Unity the underside looks straight down and the
jaws are at the +Z end. The legs, claws and silk are made in code (BambooStalker.Body.cs, BambooStalker.Face.cs).
"""
import os

import bpy
import numpy as np
from mathutils import Matrix

LENGTH = 5.0       # metres, front to back
ORIGIN = .18       # of the length: how far under the middle the origin lies, near the roots of the legs
FLAT = .6          # the shell is flattened to this; spiders are not balls
HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.abspath(os.path.join(HERE, "..", "..", "..", "..", "Assets", "Game", "Art", "Monsters", "BambooStalker"))
os.makedirs(OUT, exist_ok=True)

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=os.path.join(HERE, "..", "source", "stalker_body.glb"))
obj = next(o for o in bpy.context.scene.objects if o.type == "MESH")
mesh = obj.data
# Face +X to down, top of the head +Z to the front (-Y, which Unity reads as +Z).
turn = Matrix(((0, 1, 0, 0), (0, 0, -1, 0), (-1, 0, 0, 0), (0, 0, 0, 1)))
mesh.transform(turn @ obj.matrix_world)
obj.parent = None
obj.matrix_world.identity()

p = np.empty(len(mesh.vertices) * 3, np.float32)
mesh.vertices.foreach_get("co", p)
p = p.reshape(-1, 3)
low, high = p.min(0), p.max(0)
p -= (low + high) / 2
p /= (high - low)[1]
shell = p[:, 2] > -.1
p[shell, 2] = -.1 + (p[shell, 2] + .1) * FLAT
p[:, 2] += ORIGIN
p *= LENGTH
mesh.vertices.foreach_set("co", p.ravel())
mesh.update()
print("SIZE", np.ptp(p, axis=0).round(2), "faces", len(mesh.polygons))

# The ends of the leg stumps in Unity's axes: the lowest points on each side, away from the middle.
for side in (1, -1):
    for z in (.03, -.58, -1.18, -1.8):
        near = p[(np.abs(-p[:, 1] - z) < .2) & (-p[:, 0] * side > .95) & (-p[:, 0] * side < 1.9)]
        cap = near[near[:, 2] < near[:, 2].min() + .25]
        print(f"STUMP x {-cap[:, 0].mean():.2f} y {cap[:, 2].mean():.2f} z {-cap[:, 1].mean():.2f}")
# The belly along the middle line: how deep the mouth is and where the skin around it lies.
for z in np.arange(-2, 2.1, .2):
    line = p[(np.abs(-p[:, 1] - z) < .1) & (np.abs(p[:, 0]) < .15) & (p[:, 2] < 0)]
    if len(line):
        print(f"BELLY z {z:.1f}  lowest {line[:, 2].min():.2f}  highest {line[:, 2].max():.2f}")

for image in list(bpy.data.images):
    kind = image.name.split("_")[0]
    name = {"Color": "Color", "NormalGL": "Normal", "ORM": "Mask"}.get(kind)
    if name is None:
        continue
    if name == "Mask":
        # Unity wants metal in red and smoothness in alpha. The eyes stay wet, everything else is nearly matte.
        rough = np.array(image.pixels[:], np.float32).reshape(-1, 4)[:, 1]
        color = next(i for i in bpy.data.images if i.name.startswith("Color"))
        black = np.array(color.pixels[:], np.float32).reshape(-1, 4)[:, :3].max(1) < .13
        print("ROUGH", np.percentile(rough, [1, 5, 25, 50, 75, 95]).round(2))
        size = tuple(image.size)
        wet = np.clip((.4 - rough) / .15, 0, 1) * black
        print("WET share", wet.mean().round(3))
        out = np.zeros((len(rough), 4), np.float32)
        out[:, 3] = (1 - rough) * .3 * (1 - wet) + .74 * wet
        image = bpy.data.images.new("Mask", *size, alpha=True, is_data=True)
        image.alpha_mode = "CHANNEL_PACKED"
        image.pixels.foreach_set(out.ravel())
    image.filepath_raw = os.path.join(OUT, f"StalkerBody_{name}.png")
    image.file_format = "PNG"
    image.save()

mesh.materials.clear()
mesh.materials.append(bpy.data.materials.new("Body"))
for other in list(bpy.context.scene.objects):
    other.select_set(other == obj)
bpy.context.view_layer.objects.active = obj
obj.name = mesh.name = "StalkerBody"
bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, "StalkerBody.fbx"), use_selection=True, object_types={"MESH"},
                         axis_forward="-Z", axis_up="Y", apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL",
                         bake_space_transform=True, mesh_smooth_type="OFF", bake_anim=False, path_mode="AUTO", embed_textures=False)
