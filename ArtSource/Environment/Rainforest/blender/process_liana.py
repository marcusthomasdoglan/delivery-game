"""Turn the Tripo liana into the light, straight piece that LianaKit bends into ropes.

  blender --background --factory-startup --python-exit-code 1 --python <this file> [-- --preview file.png]

Source: ArtSource/Environment/Rainforest/source/liana_a.glb, made with Tripo HD v3.1 (text to model,
task 01a2bf94-056e-71df-b21e-176efb298067, 2026-12-28). In the FBX the piece stands on Y=0 and is LENGTH tall,
with OVERLAP more at both ends so that repeated pieces run into each other.
"""
import math
import os
import sys

import bmesh
import bpy
import numpy as np

LENGTH, OVERLAP = 1.9, .06      # metres
CORE = .085                     # radius of the woody rope, metres
LEAF_REACH = 3.4                # how far leaves stand out, compared with the model
TWIST = math.radians(240)       # over one piece; thirds keep neighbouring strands in line
TRIANGLES, TEXTURE = 2400, 1024

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", "..", "..", ".."))
ART = os.path.join(REPO, "Assets", "Game", "Art", "Environment")

args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=os.path.join(HERE, "..", "source", "liana_a.glb"))
obj = next(o for o in bpy.context.scene.objects if o.type == "MESH")
bpy.context.view_layer.objects.active = obj
obj.select_set(True)
mesh = obj.data
mesh.transform(obj.matrix_world)
obj.parent = None
obj.matrix_world.identity()
if mesh.has_custom_normals:
    bpy.ops.mesh.customdata_custom_splitnormals_clear()

bm = bmesh.new()
bm.from_mesh(mesh)
bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)  # glTF splits vertices along UV seams
bm.to_mesh(mesh)
bm.free()
before = sum(len(p.vertices) - 2 for p in mesh.polygons)
modifier = obj.modifiers.new("light", "DECIMATE")
modifier.ratio = TRIANGLES / before
modifier.use_collapse_triangulate = True
bpy.ops.object.modifier_apply(modifier=modifier.name)

p = np.empty(len(mesh.vertices) * 3, np.float32)
mesh.vertices.foreach_get("co", p)
p = p.reshape(-1, 3)
low, high = p[:, 2].min(), p[:, 2].max()
middle = (p[:, :2].min(0) + p[:, :2].max(0)) / 2
t = (p[:, 2] - low) / (high - low)
x, y = (p[:, :2] - middle).T
radius, angle = np.hypot(x, y), np.arctan2(y, x)
core = np.percentile(radius, 75)
radius = np.where(radius < core, radius, core + (radius - core) * LEAF_REACH) * CORE / core
angle += TWIST * t
p = np.stack([radius * np.cos(angle), radius * np.sin(angle), t * (LENGTH + 2 * OVERLAP) - OVERLAP], 1)
mesh.vertices.foreach_set("co", p.astype(np.float32).ravel())
mesh.update()
mesh.polygons.foreach_set("use_smooth", [True] * len(mesh.polygons))

image = next(i for i in bpy.data.images if i.size[0] > 0)
image.scale(TEXTURE, TEXTURE)
pixels = np.empty(TEXTURE * TEXTURE * image.channels, np.float32)
image.pixels.foreach_get(pixels)
rgba = np.ones((TEXTURE * TEXTURE, 4), np.float32)
rgba[:, :3] = pixels.reshape(-1, image.channels)[:, :3]
copy = bpy.data.images.new("export", TEXTURE, TEXTURE, alpha=False)
copy.pixels.foreach_set(rgba.ravel())
copy.update()
copy.filepath_raw = os.path.join(ART, "Textures", "T_Env_Liana_A_BaseColor.png")
copy.file_format = "PNG"
copy.save()

if args:
    scene = bpy.context.scene
    camera = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    scene.collection.objects.link(camera)
    scene.camera = camera
    camera.location, camera.rotation_euler = (0, -5, LENGTH / 2), (math.pi / 2, 0, 0)
    camera.data.type, camera.data.ortho_scale = "ORTHO", LENGTH * 1.12
    scene.render.engine = "BLENDER_WORKBENCH"
    scene.display.shading.color_type = "TEXTURE"
    scene.display.shading.light = "FLAT"
    scene.render.resolution_x, scene.render.resolution_y = 500, 1200
    scene.render.filepath = args[args.index("--preview") + 1]
    bpy.ops.render.render(write_still=True)

mesh.materials.clear()
mesh.materials.append(bpy.data.materials.new("M_Env_Liana_A"))
obj.name = mesh.name = "PF_Env_Liana_A"
bpy.ops.export_scene.fbx(filepath=os.path.join(ART, "Models", "PF_Env_Liana_A.fbx"), use_selection=True,
                         object_types={"MESH"}, axis_forward="-Z", axis_up="Y", apply_unit_scale=True,
                         apply_scale_options="FBX_SCALE_ALL", bake_space_transform=True, use_mesh_modifiers=False,
                         mesh_smooth_type="OFF", bake_anim=False, path_mode="AUTO", embed_textures=False)
print("LIANA OK triangles", before, "->", len(mesh.polygons), "core radius", round(float(core), 4),
      "size", np.ptp(p, axis=0).round(3), "mean colour", rgba[:, :3].mean(0).round(3))
