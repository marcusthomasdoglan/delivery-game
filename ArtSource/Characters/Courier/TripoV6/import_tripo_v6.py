"""Import, orient, scale, measure and preview the Tripo v6 courier. Preview pass only.

Run from the repo root:
  blender --background --factory-startup --python-exit-code 1 \
    --python ArtSource/Characters/Courier/TripoV6/import_tripo_v6.py -- [options]

Check Previews/front.png after the first run, then re-run with corrections:
  --rotate-z 0|90|180|270   turn the model so the face points to -Y
  --eye-z M / --chin-z M    levels in meters read off front.png (see
                            "front_render_mapping" in stats.json)
  --force-matte             roughness 0.9 for the renders only, not in the .blend
"""
import argparse
import json
import math
import sys
from pathlib import Path

import bpy
import numpy as np
from mathutils import Matrix, Vector

HERE = Path(__file__).resolve().parent
GLB = HERE / "courier-tripo-v6.glb"
BLEND = HERE / "CHR_Courier_TripoV6.blend"
PREVIEWS = HERE / "Previews"
HEIGHT = 1.35
RES = 1024
GAP = 0.012  # an empty X gap wider than this (m) separates arm from torso


def parse_args():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    p = argparse.ArgumentParser()
    p.add_argument("--rotate-z", type=int, choices=(0, 90, 180, 270), default=0)
    p.add_argument("--eye-z", type=float)
    p.add_argument("--chin-z", type=float)
    p.add_argument("--face-z", type=float, default=1.00, help="face camera center height")
    p.add_argument("--face-scale", type=float, default=0.85, help="face view size in meters")
    p.add_argument("--force-matte", action="store_true")
    return p.parse_args(argv)


def coords(objects):
    parts = []
    for ob in objects:
        a = np.empty(len(ob.data.vertices) * 3, dtype=np.float32)
        ob.data.vertices.foreach_get("co", a)
        parts.append(a.reshape(-1, 3))
    return np.concatenate(parts)


def import_and_normalize(rotate_z):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    result = bpy.ops.import_scene.gltf(filepath=str(GLB))
    if "FINISHED" not in result:
        raise RuntimeError(f"glTF import failed: {result}")
    bpy.context.view_layer.update()
    meshes = [o for o in bpy.context.scene.objects if o.type == "MESH"]
    if not meshes:
        raise RuntimeError("No mesh imported (check meshopt decoding in the log)")

    # Bake world transforms and rotation into the mesh data.
    rot = Matrix.Rotation(math.radians(rotate_z), 4, "Z")
    world = {o: o.matrix_world.copy() for o in meshes}
    for ob in meshes:
        if ob.data.users > 1:
            ob.data = ob.data.copy()
        ob.data.transform(rot @ world[ob])
        ob.parent = None
        ob.matrix_world = Matrix.Identity(4)
    for ob in [o for o in bpy.context.scene.objects if o not in meshes]:
        bpy.data.objects.remove(ob)

    # Center XY by bounding box, soles at Z = 0, uniform scale to HEIGHT.
    pts = coords(meshes)
    lo, hi = pts.min(0), pts.max(0)
    scale = HEIGHT / float(hi[2] - lo[2])
    offset = Vector((-(lo[0] + hi[0]) / 2, -(lo[1] + hi[1]) / 2, -lo[2]))
    for ob in meshes:
        ob.data.transform(Matrix.Scale(scale, 4) @ Matrix.Translation(offset))
        ob.data.update()
    bpy.context.view_layer.update()
    return meshes, scale


def x_runs(x):
    """Split the X values of one Z slice into contiguous (min, max) runs."""
    x = np.sort(x)
    cuts = np.flatnonzero(np.diff(x) > GAP)
    starts = np.concatenate(([0], cuts + 1))
    ends = np.concatenate((cuts, [len(x) - 1]))
    return [(float(x[a]), float(x[b])) for a, b in zip(starts, ends)]


def measure_slice(pts, z, half=0.005):
    x = pts[np.abs(pts[:, 2] - z) <= half, 0]
    if not len(x):
        return None
    runs = x_runs(x)
    # The run containing X = 0, or the one nearest to it (between the legs).
    center = min(runs, key=lambda r: max(r[0], -r[1], 0.0))
    return {
        "z_m": round(z, 4),
        "full_width_m": round(float(x.max() - x.min()), 4),
        "central_run_width_m": round(center[1] - center[0], 4),
        "runs_x_m": [[round(a, 4), round(b, 4)] for a, b in runs],
    }


def collect_stats(meshes, args, scale):
    deps = bpy.context.evaluated_depsgraph_get()
    objects = []
    for ob in meshes:
        ev = ob.evaluated_get(deps)
        me = ev.to_mesh()
        me.calc_loop_triangles()
        objects.append({"name": ob.name, "triangles": len(me.loop_triangles),
                        "vertices": len(me.vertices)})
        ev.to_mesh_clear()

    pts = coords(meshes)
    lo, hi = pts.min(0), pts.max(0)
    size = hi - lo

    # The arm band starts at the first slice (from 30% height up) whose central
    # run is over 60% of the full T-pose width. The belly is searched below it.
    slices = [measure_slice(pts, float(z), 0.004) for z in np.arange(0.30, 0.90, 0.01) * HEIGHT]
    slices = [s for s in slices if s]
    armpit = next((s["z_m"] for s in slices
                   if s["central_run_width_m"] > 0.6 * float(size[0])), None)
    below = [s for s in slices if armpit is None or s["z_m"] < armpit - 0.02]
    belly = max(below, key=lambda s: s["central_run_width_m"]) if below else None

    stats = {
        "source": GLB.name,
        "blender": bpy.app.version_string,
        "rotate_z_deg": args.rotate_z,
        "applied_scale": scale,
        "objects": objects,
        "total_triangles": sum(o["triangles"] for o in objects),
        "total_vertices": sum(o["vertices"] for o in objects),
        "bbox_m": {"height_z": round(float(size[2]), 4), "full_width_x": round(float(size[0]), 4),
                   "depth_y": round(float(size[1]), 4),
                   "min": [round(float(v), 5) for v in lo], "max": [round(float(v), 5) for v in hi]},
        "belly": {"widest_below_arms": belly, "detected_arm_band_start_z_m": armpit,
                  "method": f"Widest X run through the body center in 8 mm Z slices below the arm "
                            f"band; arms are separate runs when an X gap over {GAP} m exists. The "
                            f"bag or strap can widen the run: check against the front render."},
        "width_every_5_percent": [s for s in (measure_slice(pts, p / 100 * HEIGHT)
                                              for p in range(5, 100, 5)) if s],
        "eye_height_m": args.eye_z,
        "chin_height_m": args.chin_z,
        "eye_chin_method": "Read visually from the orthographic front render",
        "materials": [m.name for m in bpy.data.materials],
        "images": [{"name": i.name, "size": list(i.size), "packed": i.packed_file is not None}
                   for i in bpy.data.images if i.source == "FILE"],
    }
    if args.chin_z is not None:
        head = HEIGHT - args.chin_z
        stats["head_height_m"] = round(head, 4)
        stats["head_percent_of_height"] = round(100 * head / HEIGHT, 1)
    return stats


def write_stats(stats):
    (HERE / "stats.json").write_text(json.dumps(stats, indent=2), encoding="utf-8")
    lines = []
    for key, value in stats.items():
        if isinstance(value, list):
            lines.append(f"{key}:")
            lines += [f"  {json.dumps(v)}" for v in value]
        else:
            lines.append(f"{key}: {json.dumps(value)}")
    text = "\n".join(lines) + "\n"
    (HERE / "stats.txt").write_text(text, encoding="utf-8")
    print(text)


def aim(ob, target):
    ob.rotation_euler = (Vector(target) - ob.location).to_track_quat("-Z", "Y").to_euler()


def setup_studio():
    scene = bpy.context.scene
    engines = scene.render.bl_rna.properties["engine"].enum_items.keys()
    scene.render.engine = "BLENDER_EEVEE" if "BLENDER_EEVEE" in engines else "BLENDER_EEVEE_NEXT"
    scene.render.resolution_x = scene.render.resolution_y = RES
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    scene.view_settings.view_transform = "AgX"

    world = bpy.data.worlds.new("Studio")
    world.use_nodes = True
    background = next(n for n in world.node_tree.nodes if n.type == "BACKGROUND")
    background.inputs["Color"].default_value = (0.065, 0.065, 0.065, 1)
    scene.world = world

    # The rig turns with the camera so every view gets the same 3-point light.
    rig = bpy.data.objects.new("StudioRig", None)
    scene.collection.objects.link(rig)
    for name, loc, energy, size in (("Key", (-2.0, -2.6, 2.6), 110, 2.0),
                                    ("Fill", (2.6, -2.2, 1.3), 40, 2.5),
                                    ("Rim", (1.2, 2.6, 2.6), 110, 1.5)):
        light = bpy.data.lights.new(name, "AREA")
        light.energy, light.size = energy, size
        ob = bpy.data.objects.new(name, light)
        scene.collection.objects.link(ob)
        ob.location = loc
        aim(ob, (0, 0, 0.7))
        ob.parent = rig

    cam = bpy.data.objects.new("StudioCamera", bpy.data.cameras.new("StudioCamera"))
    cam.data.type = "ORTHO"
    scene.collection.objects.link(cam)
    scene.camera = cam
    return rig, cam


def render_previews(stats, args):
    if args.force_matte:
        for mat in bpy.data.materials:
            for node in (mat.node_tree.nodes if mat.node_tree else ()):
                if node.type == "BSDF_PRINCIPLED":
                    socket = node.inputs["Roughness"]
                    for link in list(socket.links):
                        mat.node_tree.links.remove(link)
                    socket.default_value = 0.9
    rig, cam = setup_studio()
    PREVIEWS.mkdir(exist_ok=True)
    box = stats["bbox_m"]
    full = max(box["height_z"], math.hypot(box["full_width_x"], box["depth_y"])) * 1.08
    mid = HEIGHT / 2
    for name, yaw, elevation, center_z, view in (
            ("front", 0, 0, mid, full), ("three_quarter", 35, 10, mid, full),
            ("side", 90, 0, mid, full), ("back", 180, 0, mid, full),
            ("face", 0, 0, args.face_z, args.face_scale)):
        a, e = math.radians(yaw), math.radians(elevation)
        rig.rotation_euler = (0, 0, a)
        cam.location = Vector((math.sin(a) * math.cos(e) * 5, -math.cos(a) * math.cos(e) * 5,
                               center_z + math.sin(e) * 5))
        cam.data.ortho_scale = view
        aim(cam, (0, 0, center_z))
        bpy.context.scene.render.filepath = str(PREVIEWS / f"{name}.png")
        bpy.ops.render.render(write_still=True)
    return {"engine": bpy.context.scene.render.engine, "forced_matte": args.force_matte,
            "front_render_mapping": f"z_m = {mid:.4f} + (0.5 - pixel_y / {RES}) * {full:.5f}"}


def main():
    args = parse_args()
    meshes, scale = import_and_normalize(args.rotate_z)
    bpy.ops.file.pack_all()
    stats = collect_stats(meshes, args, scale)
    # Saved before the studio setup, so the .blend holds only the unmodified courier.
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=str(BLEND))
    stats["render"] = render_previews(stats, args)
    write_stats(stats)


main()
