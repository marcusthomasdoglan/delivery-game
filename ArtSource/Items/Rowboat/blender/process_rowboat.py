"""Turn the Tripo rowboat and oar into light game models.

  blender --background --factory-startup --python-exit-code 1 --python <this file>

Sources in ../source, both made with Tripo HD v3.1 (text to model, 2026-12-30):
  rowboat.glb  task 01a2c62f-cafa-7773-8204-7f1545bb0dcd
  oar.glb      task 01a2c62f-d637-7abf-b60d-c8174a19112b
In Unity the boat looks along +Z with its keel at y = 0 and its middle at the origin. The oar turns around its rope
at the origin; the blade points along +X and lies flat.
"""
import math
import os

import bpy
import numpy as np
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree

LENGTH, OAR = 3.0, 2.1
HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.abspath(os.path.join(HERE, "..", "..", "..", "..", "Assets", "Game", "Art", "Items", "Rowboat"))


def pixels(image, size):
    if image.size[0] != size:
        image = image.copy()
        image.scale(size, size)
    data = np.empty(image.size[0] * image.size[1] * image.channels, np.float32)
    image.pixels.foreach_get(data)
    return data.reshape(size, size, image.channels)


def save(rgba, name, linear):
    image = bpy.data.images.new(name, rgba.shape[1], rgba.shape[0], alpha=True, is_data=linear)
    image.alpha_mode = "CHANNEL_PACKED"
    image.pixels.foreach_set(rgba.astype(np.float32).ravel())
    image.update()
    image.filepath_raw = os.path.join(OUT, name + ".png")
    image.file_format = "PNG"
    image.save()


for name, faces, texture in (("rowboat", 11000, 2048), ("oar", 1500, 1024)):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=os.path.join(HERE, "..", "source", name + ".glb"))
    obj = next(o for o in bpy.context.scene.objects if o.type == "MESH")
    mesh = obj.data
    world = obj.matrix_world.copy()
    obj.parent = None
    obj.matrix_world.identity()
    if name == "rowboat":
        # The bow of the source points to +Y; Blender's -Y becomes Unity's +Z.
        mesh.transform(Matrix.Scale(LENGTH, 4) @ Matrix.Rotation(math.pi, 4, "Z") @ world)
        low = min(v.co.z for v in mesh.vertices)
        mesh.transform(Matrix.Translation((0, 0, -low)))
    else:
        # Rope at .135 above the middle. The blade hangs down in the source; Blender's -X becomes Unity's +X.
        mesh.transform(Matrix.Scale(OAR, 4) @ Matrix.Rotation(math.radians(90), 4, "Y") @ Matrix.Translation((0, 0, -.135)) @ world)
    for other in list(bpy.context.scene.objects):
        other.select_set(other == obj)
    bpy.context.view_layer.objects.active = obj
    before = len(mesh.polygons)
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.mesh.remove_doubles(threshold=.00005)
    bpy.ops.object.mode_set(mode="OBJECT")
    if mesh.has_custom_normals:
        bpy.ops.mesh.customdata_custom_splitnormals_clear()
    light = obj.modifiers.new("Light", "DECIMATE")
    light.ratio = faces / len(mesh.polygons)
    light.use_collapse_triangulate = True
    bpy.ops.object.modifier_apply(modifier=light.name)
    bpy.ops.object.shade_smooth()
    p = np.array([v.co for v in mesh.vertices])
    print("MODEL", name, before, "->", len(mesh.polygons), "faces; unity size x,y,z", np.ptp(p[:, 0]).round(3), np.ptp(p[:, 2]).round(3), np.ptp(p[:, 1]).round(3),
          "x", (-p[:, 0].max()).round(3), (-p[:, 0].min()).round(3), "z", (-p[:, 1].max()).round(3), (-p[:, 1].min()).round(3))
    if name == "rowboat":
        tree = BVHTree.FromPolygons([v.co for v in mesh.vertices], [f.vertices for f in mesh.polygons])
        for z in np.arange(-1.45, 1.5, .1):
            row = []
            for x in (0, .3, .5, .6, .7, .8, .9):
                hit = tree.ray_cast(Vector((-x, -z, 5)), Vector((0, 0, -1)))[0]
                row.append("  -  " if hit is None else f"{hit.z:5.2f}")
            print("TOP z", f"{z:5.2f}", *row)
        pegs = p[(np.abs(p[:, 0]) > .7) & (p[:, 2] > 1.12) & (np.abs(p[:, 1]) < 1)]
        for side in (-1, 1):
            peg = pegs[pegs[:, 0] * side > 0]
            print("PEG unity x", (-peg[:, 0].mean()).round(3), "y", peg[:, 2].min().round(3), peg[:, 2].max().round(3), "z", (-peg[:, 1].mean()).round(3), len(peg))
    images = {i.name.split("_", 1)[0]: i for i in bpy.data.images}

    def flat(key):
        out = np.ones((texture, texture, 4), np.float32)
        out[..., :3] = pixels(images[key], texture)[..., :3]
        return out
    save(flat("Color"), f"T_{name}_BaseColor", False)
    save(flat("NormalGL"), f"T_{name}_Normal", True)
    # Unity reads metal from red and smoothness from alpha; glTF keeps occlusion in red, roughness in green, metal in blue.
    orm = flat("ORM")
    mask = np.zeros_like(orm)
    mask[..., 1] = orm[..., 0]
    mask[..., 3] = 1 - orm[..., 1]
    save(mask, f"T_{name}_Smooth", True)
    mesh.materials.clear()
    mesh.materials.append(bpy.data.materials.new("Wood"))
    obj.name = mesh.name = "SM_" + name
    bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, f"SM_{name}.fbx"), use_selection=True, object_types={"MESH"},
                             axis_forward="-Z", axis_up="Y", apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL",
                             bake_space_transform=True, mesh_smooth_type="OFF", use_tspace=True, add_leaf_bones=False)
