"""Turn the Tripo flashlights and lantern into game-ready models with a separate glowing part.

  blender --background --factory-startup --python-exit-code 1 --python <this file> [-- --preview folder]

Sources in ../source, all made with Tripo HD v3.1 (text to model, 2026-12-29):
  flashlight_1.glb  task 01a2c04e-4b7a-7b24-a7ea-adfe3cf62dc4   dented red tin, starting flashlight
  flashlight_2.glb  task 01a2c04e-5669-7454-8c39-8215b952b6c9   yellow work flashlight
  flashlight_3.glb  task 01a2c04e-6170-7c55-8172-9cd4008f5c1d   black expedition flashlight
  lantern.glb       task 01a2c04e-3936-7c45-895b-51a8d4bb8475   old oil lantern
In Unity a flashlight points along +Z with its middle at the origin; the lantern hangs from the origin.
Material slots: body, glass (glows), cap (plain dark back end; Tripo gave two of them a second lens).
"""
import math
import os
import sys

import bpy
import numpy as np
from mathutils import Matrix

# name: size in metres, turn about Z that makes the lens face -Y, cap needed
MODELS = {"flashlight_1": (.17, 180, True), "flashlight_2": (.21, 0, False), "flashlight_3": (.27, -90, True), "lantern": (.34, 0, False)}
TEXTURE = 1024
HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.abspath(os.path.join(HERE, "..", "..", "..", "..", "Assets", "Game", "Art", "Items", "HandLights"))
args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
preview = args[args.index("--preview") + 1] if "--preview" in args else None


def pixels(image, size=None):
    if size:
        image = image.copy()
        image.scale(size, size)
    data = np.empty(image.size[0] * image.size[1] * image.channels, np.float32)
    image.pixels.foreach_get(data)
    return data.reshape(image.size[1], image.size[0], image.channels)


def save(rgba, name, linear):
    image = bpy.data.images.new(name, rgba.shape[1], rgba.shape[0], alpha=True, is_data=linear)
    image.alpha_mode = "CHANNEL_PACKED"
    image.pixels.foreach_set(rgba.astype(np.float32).ravel())
    image.update()
    image.filepath_raw = os.path.join(OUT, name + ".png")
    image.file_format = "PNG"
    image.save()


for name, (size, turn, needs_cap) in MODELS.items():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=os.path.join(HERE, "..", "source", name + ".glb"))
    obj = next(o for o in bpy.context.scene.objects if o.type == "MESH")
    mesh = obj.data
    mesh.transform(Matrix.Rotation(math.radians(turn), 4, "Z") @ obj.matrix_world)
    obj.parent = None
    obj.matrix_world.identity()

    p = np.empty(len(mesh.vertices) * 3, np.float32)
    mesh.vertices.foreach_get("co", p)
    p = p.reshape(-1, 3)
    low, high = p.min(0), p.max(0)
    torch = name != "lantern"
    p -= (low + high) / 2 if torch else np.array([(low[0] + high[0]) / 2, (low[1] + high[1]) / 2, high[2]])
    p *= size / (high - low).max()
    mesh.vertices.foreach_set("co", p.ravel())
    mesh.update()

    count = len(mesh.polygons)
    center, normal = np.empty(count * 3, np.float32), np.empty(count * 3, np.float32)
    mesh.polygons.foreach_get("center", center)
    mesh.polygons.foreach_get("normal", normal)
    center, normal = center.reshape(-1, 3), normal.reshape(-1, 3)
    images = {i.name.rsplit("_", 1)[1]: i for i in bpy.data.images if i.name.startswith(name + "_")}
    base = pixels(images["basecolor"])
    uv = np.empty(len(mesh.loops) * 2, np.float32)
    mesh.uv_layers[0].data.foreach_get("uv", uv)
    uv = uv.reshape(-1, 2)
    middle = np.array([uv[list(f.loop_indices)].mean(0) for f in mesh.polygons])
    h, w = base.shape[:2]
    color = base[np.clip((middle[:, 1] % 1 * h).astype(int), 0, h - 1), np.clip((middle[:, 0] % 1 * w).astype(int), 0, w - 1), :3]
    pale = (color.min(1) > .3) & (color.max(1) - color.min(1) < .17)

    slot = np.zeros(count, np.int32)
    if torch:
        def disc(front):
            """The faces that close one end, inside its rim."""
            side = -1 if front else 1
            tip = (p[:, 1] * side).max()
            near = p[:, 1] * side > tip - size * .06
            axis = (p[near][:, [0, 2]].min(0) + p[near][:, [0, 2]].max(0)) / 2
            rim = np.hypot(*(p[near][:, [0, 2]] - axis).T).max()
            radius = np.hypot(*(center[:, [0, 2]] - axis).T)
            return (center[:, 1] * side > tip - size * .16) & (normal[:, 1] * side > .35) & (radius < rim * .88), axis, tip * side
        lens, axis, tip = disc(True)
        slot[lens & (pale | (normal[:, 1] < -.8))] = 1
        if needs_cap:
            slot[disc(False)[0]] = 2
        print("LENS", name, "unity x,y,z", round(-float(axis[0]), 4), round(float(axis[1]), 4), round(-float(tip), 4))
    else:
        height = 1 + center[:, 2] / size
        around = np.hypot(center[:, 0], center[:, 1])
        slot[(height > .23) & (height < .51) & (around < .0515) & pale] = 1  # not the wires and side tubes
        glass = center[slot == 1]
        print("GLASS unity", (-glass[:, 0].mean()).round(4), glass[:, 2].mean().round(4), (-glass[:, 1].mean()).round(4), "z range", glass[:, 2].min().round(3), glass[:, 2].max().round(3))
    print("MODEL", name, "faces", count, "glass", int((slot == 1).sum()), "cap", int((slot == 2).sum()), "size", np.ptp(p, axis=0).round(3))

    mesh.materials.clear()
    for part in ("Body", "Glass", "Cap") if needs_cap else ("Body", "Glass"):
        mesh.materials.append(bpy.data.materials.new(part))
    mesh.polygons.foreach_set("material_index", slot)
    mesh.update()

    def flat(key):
        data = pixels(images[key], TEXTURE)
        out = np.ones((TEXTURE, TEXTURE, 4), np.float32)
        out[..., :3] = data[..., :3]
        return out
    color_map, normal_map, rough = flat("basecolor"), flat("normal"), flat("rm")
    save(color_map, f"T_{name}_BaseColor", False)
    save(normal_map, f"T_{name}_Normal", True)
    # Unity reads metal from red and smoothness from alpha; glTF keeps roughness in green and metal in blue.
    mask = np.zeros_like(rough)
    mask[..., :3] = rough[..., 2:3]
    mask[..., 3] = 1 - rough[..., 1]
    save(mask, f"T_{name}_MetalSmooth", True)

    if preview:
        scene = bpy.context.scene
        for material, rgb in zip(mesh.materials, ((.35, .35, .35, 1), (1, .5, .05, 1), (.1, .2, 1, 1))):
            material.diffuse_color = rgb
        camera = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
        scene.collection.objects.link(camera)
        scene.camera = camera
        camera.data.type, camera.data.ortho_scale = "ORTHO", size * 1.15
        scene.render.engine = "BLENDER_WORKBENCH"
        scene.display.shading.color_type = "MATERIAL"
        scene.render.resolution_x = scene.render.resolution_y = 500
        for k, angle in enumerate((35, 215)):
            turned = Matrix.Rotation(math.radians(angle), 4, "Z") @ Matrix.Rotation(math.radians(75), 4, "X")
            middle_z = 0 if torch else -size / 2
            camera.matrix_world = Matrix.Translation((0, 0, middle_z)) @ turned @ Matrix.Translation((0, 0, 2))
            scene.render.filepath = os.path.join(preview, f"parts_{name}_{k}.png")
            bpy.ops.render.render(write_still=True)

    for other in list(bpy.context.scene.objects):
        other.select_set(other == obj)
    bpy.context.view_layer.objects.active = obj
    obj.name = mesh.name = "SM_" + name
    bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, f"SM_{name}.fbx"), use_selection=True, object_types={"MESH"},
                             axis_forward="-Z", axis_up="Y", apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL",
                             bake_space_transform=True, mesh_smooth_type="OFF", bake_anim=False, path_mode="AUTO", embed_textures=False)
