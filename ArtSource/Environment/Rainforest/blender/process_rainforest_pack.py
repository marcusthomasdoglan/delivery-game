"""Clean up the 24 Tripo rainforest models and export them for Unity.

Run from the repo root:
  blender --background --factory-startup --python-exit-code 1 --python <this file> -- --source <pack folder>

<pack folder> holds models/*.fbx and manifest.md. It is only ever read.
Options:
  --check            only parse the manifest and list the target sizes (also works in plain Python)
  --only A,B         process just these prefab names (the report keeps the other entries)
  --targets f.json   override sizes: {"PF_Env_Palm_A": ["tall", 9.0]}
  --vine-box a,b,c,d override the Vine_A cut: remove faces with a<=u<=b and c<=h<=d, where u runs along
                     the widest horizontal axis and h up the model, both 0..1
  --preview dir      also render PNG previews there (before/after for Vine_A and Palm_A); keep it outside Assets
"""
import argparse
import json
import math
import os
import re
import sys

import numpy as np

try:
    import bmesh
    import bpy
    from mathutils import Matrix, Vector
    from mathutils.kdtree import KDTree
except ImportError:  # --check and the pure helpers work without Blender
    bpy = None

NAMES = ["PF_Env_" + n for n in (
    "CanopyTree_A CanopyTree_B Palm_A Broadleaf_A Bush_A Fern_A Undergrowth_A Rock_L_A Rock_L_B Rock_S_A "
    "WaterPlant_A FallenLog_A Vine_A Tree_Fig_A Tree_Understory_A Bush_B Bush_C Bush_D Plant_Heliconia_A "
    "Rock_M_A FallenLog_B Vine_B Stump_A RootCluster_A").split()]
UPRIGHT = {"PF_Env_CanopyTree_A", "PF_Env_CanopyTree_B", "PF_Env_Palm_A", "PF_Env_Tree_Fig_A",
           "PF_Env_Tree_Understory_A"}
LOGS = {"PF_Env_FallenLog_A", "PF_Env_FallenLog_B"}
DARKEN = {"PF_Env_Rock_L_A", "PF_Env_Rock_S_A", "PF_Env_Bush_B"}
VERTICAL = {"tall", "high", "height", "drop"}
MAX_TEXTURE = 2048

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", "..", "..", ".."))
OUT = os.path.join(REPO, "Assets", "Game", "Art", "Environment")
REPORT = os.path.join(HERE, "process_report.json")


# ---------------------------------------------------------------- manifest
NUMBER = r"(\d+(?:\.\d+)?)(?:\s*m)?(?:\s*(?:-|\u2013|\u2014|to)\s*(\d+(?:\.\d+)?))?\s*(?:m|meters?|metres?)\b"
KEYWORD = r"(tall|high|height|wide|width|long|length|span|drop)\b"
SIZE = re.compile(rf"{NUMBER}\s*{KEYWORD}|{KEYWORD}\s*[:=~\u2248]*\s*{NUMBER}", re.I)


def sizes_in(text):
    found = []
    for m in SIZE.finditer(re.sub(r"[*`]", "", text)):
        low, high, word = (m[1], m[2], m[3]) if m[3] else (m[5], m[6], m[4])
        low = float(low)
        found.append((word.lower(), low, float(high) if high else low))
    return found


def parse_targets(text, names=NAMES):
    """Returns {name: {axis, meters, range, line}} and a list of problems. Never guesses."""
    lines = text.splitlines()
    full = re.compile(r"PF_Env_[A-Za-z]+(?:_[A-Za-z]+)*")
    mentions = [set(full.findall(line)) for line in lines]
    targets, problems = {}, []
    for name in names:
        hits = []
        for i, line in enumerate(lines):
            if name not in mentions[i]:
                continue
            block = [line] if len(mentions[i]) == 1 else []
            for j in range(i + 1, min(i + 9, len(lines))):  # heading followed by detail lines
                if mentions[j] - {name} or lines[j].startswith("#"):
                    break
                block.append(lines[j])
            for candidate in block:
                sizes = sizes_in(candidate)
                if sizes:
                    hits.append((sizes[0], candidate.strip()))
                    break
        if not hits:
            problems.append(f"{name}: no size found in the manifest")
        elif len({h[0] for h in hits}) > 1:
            problems.append(f"{name}: conflicting sizes {[h[0] for h in hits]}")
        else:
            (word, low, high), line = hits[0]
            targets[name] = dict(axis=word, meters=round((low + high) / 2, 4), range=[low, high], line=line)
    return targets, problems


# ---------------------------------------------------------------- texture edits (sRGB-encoded 0..1)
def smooth(low, high, x):
    t = np.clip((x - low) / (high - low), 0, 1)
    return t * t * (3 - 2 * t)


def recolor_understory(rgb):
    """Purple-brown bark -> dark wood brown, blue-grey leaves -> deep forest green. Keeps luminance detail."""
    lum = rgb @ np.array([.299, .587, .114], rgb.dtype)
    leaf = smooth(-.04, .04, (rgb[:, 1] - rgb[:, 0]) / np.maximum(rgb.max(1), 1e-4))[:, None]
    green, brown = np.array([.62, 1.22, .55]), np.array([1.32, .92, .62])
    target = lum[:, None] * (leaf * green + (1 - leaf) * brown) * .85
    out = np.clip(rgb * .15 + target * .85, 0, 1).astype(np.float32)
    return out, dict(edit="bark to dark wood brown, foliage to deep forest green",
                     foliage_fraction=round(float(leaf.mean()), 4))


def darken_bright_areas(rgb, amount=.18):
    """Darken and desaturate only bright lime moss and sandy tan, by at most `amount`."""
    high, low = rgb.max(1), rgb.min(1)
    chroma = high - low
    sat = chroma / np.maximum(high, 1e-4)
    r, g, b = rgb.T
    c = np.maximum(chroma, 1e-6)
    hue = np.where(high == r, ((g - b) / c) % 6, np.where(high == g, (b - r) / c + 2, (r - g) / c + 4)) * 60
    lime = smooth(45, 60, hue) * (1 - smooth(120, 145, hue)) * smooth(.25, .45, sat) * smooth(.32, .55, high)
    tan = smooth(15, 25, hue) * (1 - smooth(50, 60, hue)) * smooth(.10, .22, sat) * smooth(.40, .62, high)
    w = np.maximum(lime, tan)[:, None]
    out = high[:, None] - (high[:, None] - rgb) * (1 - amount * w)
    out = np.clip(out * (1 - amount * w), 0, 1).astype(np.float32)
    return out, dict(edit=f"darken and desaturate lime moss / sandy tan by up to {amount:.0%}",
                     affected_fraction=round(float((w > .1).mean()), 4),
                     mean_brightness=[round(float(rgb.mean()), 4), round(float(out.mean()), 4)])


# ---------------------------------------------------------------- geometry selection
def face_islands(points, faces):
    """Island label per face. Welds coincident vertices first, so UV splits do not count as gaps."""
    size = float(np.ptp(points, axis=0).max())
    _, weld = np.unique(np.round(points / (size * 1e-5)).astype(np.int64), axis=0, return_inverse=True)
    weld = weld.reshape(-1)
    parent = list(range(int(weld.max()) + 1))

    def find(a):
        while parent[a] != a:
            parent[a] = parent[parent[a]]
            a = parent[a]
        return a
    for face in faces:
        first = find(int(weld[face[0]]))
        for v in face[1:]:
            parent[find(int(weld[v]))] = first
    roots = [find(int(weld[face[0]])) for face in faces]
    return np.unique(roots, return_inverse=True)[1].reshape(-1)


def connecting_bar(centers, box=None, bins=40):
    """Mask of the low horizontal bar that joins the two hanging ends of the vine.

    Looking along the thin axis, each column between the ends has the swag above, empty space, then the bar.
    The bar is the part under the widest gap, if it is low, and it must continue across the middle.
    """
    low, size = centers.min(0), np.maximum(np.ptp(centers, axis=0), 1e-9)
    wide = 0 if size[0] >= size[1] else 1
    u, h = (centers[:, wide] - low[wide]) / size[wide], (centers[:, 2] - low[2]) / size[2]
    if box:
        return (u >= box[0]) & (u <= box[1]) & (h >= box[2]) & (h <= box[3])
    column = np.minimum((u * bins).astype(int), bins - 1)
    tops = np.full(bins, np.nan)
    for i in range(bins):
        heights = np.sort(h[column == i])
        if len(heights) < 2:
            continue
        gaps = np.diff(heights)
        k = int(gaps.argmax())
        if gaps[k] > .08 and heights[k] < .35:
            tops[i] = heights[k] + gaps[k] / 2
    # Longest run of columns that have a bar; bridge single-column misses.
    valid = ~np.isnan(tops)
    for i in range(1, bins - 1):
        if not valid[i] and valid[i - 1] and valid[i + 1]:
            valid[i], tops[i] = True, min(tops[i - 1], tops[i + 1])
    best, start = (0, 0), None
    for i in range(bins + 1):
        if i < bins and valid[i]:
            start = i if start is None else start
        elif start is not None:
            best, start = max(best, (i - start, start)), None
    length, first = best
    if length < bins * .25 or not first <= bins // 2 < first + length:
        raise RuntimeError("Vine_A: no clear connecting bar found. Look at --preview and pass --vine-box.")
    run = (column >= first) & (column < first + length)
    return run & (h < np.where(valid, tops, -1)[column])


def mesh_arrays(mesh):
    points = np.empty(len(mesh.vertices) * 3, np.float32)
    mesh.vertices.foreach_get("co", points)
    return points.reshape(-1, 3), [tuple(p.vertices) for p in mesh.polygons]


def delete_faces(mesh, mask):
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bm.faces.ensure_lookup_table()
    bmesh.ops.delete(bm, geom=[bm.faces[i] for i in np.flatnonzero(mask)], context="FACES")
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()


def remove_vine_bar(mesh, box):
    points, faces = mesh_arrays(mesh)
    mask = connecting_bar(np.array([points[list(f)].mean(0) for f in faces]), box)
    share = float(mask.mean())
    if not .002 < share < .25:
        raise RuntimeError(f"Vine_A: cut would remove {share:.1%} of the faces. Check --preview, use --vine-box.")
    delete_faces(mesh, mask)
    # The cut can leave crumbs of the bar behind. They are tiny, low and separate.
    points, faces = mesh_arrays(mesh)
    label = face_islands(points, faces)
    height = np.array([points[list(f), 2].mean() for f in faces])
    limit = points[:, 2].min() + .35 * np.ptp(points[:, 2])
    counts = np.bincount(label)
    crumbs = [i for i, n in enumerate(counts) if n < len(faces) * .002 and height[label == i].max() < limit]
    crumb_mask = np.isin(label, crumbs)
    if crumbs:
        delete_faces(mesh, crumb_mask)
    return dict(edit="removed the bottom connecting bar", removed_faces=int(mask.sum() + crumb_mask.sum()),
                removed_islands=len(crumbs), removed_share=round(share, 4), manual_box=box)


def remove_floating_bits(mesh, gap=.02, tiny=.01):
    """Remove small islands that are further than `gap` (of the model size) from everything attached to the trunk."""
    points, faces = mesh_arrays(mesh)
    label = face_islands(points, faces)
    count = int(label.max()) + 1
    owner = np.full(len(points), -1)
    for face, island in zip(faces, label):
        owner[list(face)] = island
    tree = KDTree(len(points))
    for i, p in enumerate(points):
        if owner[i] >= 0:
            tree.insert(p, i)
    tree.balance()
    near = [set() for _ in range(count)]
    radius = gap * float(np.ptp(points, axis=0).max())
    for i, p in enumerate(points):
        if owner[i] >= 0:
            near[owner[i]].update(int(owner[j]) for _, j, _ in tree.find_range(p, radius))
    sizes = np.bincount(label)
    attached = {int(sizes.argmax())}
    queue = list(attached)
    while queue:
        for other in near[queue.pop()] - attached:
            attached.add(other)
            queue.append(other)
    loose = [i for i in range(count) if i not in attached]
    strays = [i for i in loose if sizes[i] <= len(faces) * tiny]
    mask = np.isin(label, strays)
    if strays:
        delete_faces(mesh, mask)
    return dict(edit="removed floating leaf bits", removed_faces=int(mask.sum()), removed_islands=len(strays),
                total_islands=count, large_detached_islands_kept=len(loose) - len(strays))


# ---------------------------------------------------------------- Blender pipeline
def import_model(path):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    try:
        bpy.ops.preferences.addon_enable(module="io_scene_fbx")
    except Exception as error:
        print("io_scene_fbx:", error)
    try:
        bpy.ops.import_scene.fbx(filepath=path)
    except AttributeError:
        bpy.ops.wm.fbx_import(filepath=path)
    bpy.context.view_layer.update()
    objects = [o for o in bpy.context.scene.objects if o.type == "MESH"]
    if not objects:
        raise RuntimeError("no mesh in " + path)
    world = [(o, o.matrix_world.copy()) for o in objects]
    for obj, matrix in world:
        if obj.data.users > 1:
            obj.data = obj.data.copy()
        obj.parent = None
        obj.modifiers.clear()
        obj.data.transform(matrix)
        if matrix.determinant() < 0:
            obj.data.flip_normals()
        obj.matrix_world = Matrix.Identity(4)
    bpy.ops.object.select_all(action="DESELECT")
    for obj in objects:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = objects[0]
    if len(objects) > 1:
        bpy.ops.object.join()
    result = bpy.context.view_layer.objects.active
    for obj in list(bpy.data.objects):
        if obj != result:
            bpy.data.objects.remove(obj, do_unlink=True)
    return result


def upstream_image(socket, depth=0):
    """The image feeding a shader socket, through mix/normal-map nodes if needed."""
    if not socket or depth > 8:
        return None
    for link in socket.links:
        node = link.from_node
        if node.type == "TEX_IMAGE" and node.image:
            return node.image
        for inner in node.inputs:
            image = upstream_image(inner, depth + 1)
            if image:
                return image
    return None


def find_maps(obj):
    maps = {}
    for material in obj.data.materials:
        nodes = material.node_tree.nodes if material and material.node_tree else []
        for node in nodes:
            if node.type != "BSDF_PRINCIPLED":
                continue
            for key, socket in (("BaseColor", "Base Color"), ("Normal", "Normal"), ("Roughness", "Roughness"),
                                ("Metallic", "Metallic"), ("Emission", "Emission Color")):
                image = upstream_image(node.inputs.get(socket))
                if image:
                    maps.setdefault(key, set()).add(image)
    images = [i for i in bpy.data.images if i.size[0] > 0 and i.type == "IMAGE"]
    if "BaseColor" not in maps and len(images) == 1:
        maps["BaseColor"] = {images[0]}
    if len(maps.get("BaseColor", ())) != 1:
        raise RuntimeError(f"expected one base color image, found {maps.get('BaseColor')} in {images}")
    extra = {k: next(iter(v)) for k, v in maps.items() if len(v) == 1}
    skipped = [k for k, v in maps.items() if len(v) > 1]
    return extra, skipped


def save_png(image, path, edit=None):
    if max(image.size) > MAX_TEXTURE:
        factor = MAX_TEXTURE / max(image.size)
        image.scale(max(1, round(image.size[0] * factor)), max(1, round(image.size[1] * factor)))
    width, height = image.size
    pixels = np.empty(width * height * image.channels, np.float32)
    image.pixels.foreach_get(pixels)
    pixels = pixels.reshape(-1, image.channels)
    rgba = np.ones((len(pixels), 4), np.float32)
    rgba[:, :3] = pixels[:, :3] if image.channels >= 3 else pixels[:, :1]
    alpha = image.channels == 4 and float(pixels[:, 3].min()) < .5
    if alpha:
        rgba[:, 3] = pixels[:, 3]
    info = None
    if edit:
        rgba[:, :3], info = edit(rgba[:, :3])
    # A fresh image: saving a packed JPEG directly could write JPEG bytes into the .png.
    copy = bpy.data.images.new("export", width, height, alpha=alpha)
    copy.colorspace_settings.name = image.colorspace_settings.name
    copy.pixels.foreach_set(rgba.ravel())
    copy.update()
    copy.filepath_raw = path
    copy.file_format = "PNG"
    copy.save()
    bpy.data.images.remove(copy)
    return info, [width, height], alpha


def bounds(mesh):
    points, _ = mesh_arrays(mesh)
    return points.min(0), points.max(0)


def triangles(mesh):
    return sum(len(p.vertices) - 2 for p in mesh.polygons)


def align_log(mesh):
    """Turn a log about the vertical so its length runs along X; capsule colliders are axis-aligned."""
    points, _ = mesh_arrays(mesh)
    flat = points[:, :2] - points[:, :2].mean(0)
    axis = np.linalg.eigh(flat.T @ flat)[1][:, -1]
    angle = math.atan2(axis[1], axis[0])
    angle = (angle + math.pi / 2) % math.pi - math.pi / 2
    mesh.transform(Matrix.Rotation(-angle, 4, "Z"))
    return round(math.degrees(-angle), 2)


def render_preview(obj, path):
    scene = bpy.context.scene
    low, high = (Vector([float(c) for c in v]) for v in bounds(obj.data))
    center, size = (low + high) / 2, (high - low).length
    camera = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    scene.collection.objects.link(camera)
    side = Vector((.35, -1, .25)) if high.x - low.x >= high.y - low.y else Vector((1, .35, .25))
    camera.location = center + side.normalized() * size * 2
    camera.rotation_euler = (center - camera.location).to_track_quat("-Z", "Y").to_euler()
    camera.data.type, camera.data.ortho_scale = "ORTHO", size * 1.05
    camera.data.clip_end = size * 10
    scene.camera = camera
    scene.render.engine = "BLENDER_WORKBENCH"
    scene.display.shading.color_type = "TEXTURE"
    scene.render.resolution_x = scene.render.resolution_y = 768
    scene.render.filepath = path
    bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(camera, do_unlink=True)


def process(name, source, target, args):
    short = name[len("PF_Env_"):]
    obj = import_model(source)
    mesh = obj.data
    low, high = bounds(mesh)
    entry = dict(name=name, source=os.path.basename(source), source_size_z_up=[round(float(v), 4) for v in high - low],
                 triangles_before=triangles(mesh), geometry_edits=[], warnings=[])

    def preview(tag):
        if args.preview:
            render_preview(obj, os.path.join(args.preview, f"{name}{tag}.png"))

    if name in ("PF_Env_Vine_A", "PF_Env_Palm_A"):
        preview("_before")
    if name == "PF_Env_Vine_A":
        entry["geometry_edits"].append(remove_vine_bar(mesh, args.vine_box))
    if name == "PF_Env_Palm_A":
        edit = remove_floating_bits(mesh)
        entry["geometry_edits"].append(edit)
        if edit["large_detached_islands_kept"]:
            entry["warnings"].append("large detached islands were kept, check the preview")
    if name in LOGS:
        entry["yaw_degrees_to_align_with_x"] = align_log(mesh)

    low, high = bounds(mesh)
    size = high - low
    vertical = target["axis"] in VERTICAL
    if name in UPRIGHT and size[2] < .6 * max(size[0], size[1]):
        entry["warnings"].append("wider than tall, check that it is upright")
    if name in LOGS and size[2] > max(size[0], size[1]):
        raise RuntimeError("the log stands on end")
    factor = target["meters"] / float(size[2] if vertical else max(size[0], size[1]))
    pivot = Vector((-(low[0] + high[0]) / 2, -(low[1] + high[1]) / 2, -low[2]))
    mesh.transform(Matrix.Scale(factor, 4) @ Matrix.Translation(pivot))
    mesh.update()
    low, high = bounds(mesh)
    size = high - low
    entry.update(target_axis=target["axis"], target_vertical=vertical, target_m=target["meters"],
                 manifest_line=target["line"], scale_factor=round(factor, 5),
                 final_size_m=[round(float(size[i]), 4) for i in (0, 2, 1)],  # Unity X, Y, Z
                 base_height_m=round(float(low[2]), 5), triangles_after=triangles(mesh))
    preview("")

    maps, skipped = find_maps(obj)
    edit = recolor_understory if name == "PF_Env_Tree_Understory_A" else darken_bright_areas if name in DARKEN else None
    outputs, entry["texture_edits"] = [], []
    for key, image in sorted(maps.items()):
        path = os.path.join(OUT, "Textures", f"T_Env_{short}_{key}.png")
        info, resolution, alpha = save_png(image, path, edit if key == "BaseColor" else None)
        if info:
            entry["texture_edits"].append(info)
        if alpha and key == "BaseColor":
            entry["warnings"].append("base color has transparent pixels, but the Unity material is opaque")
        outputs.append(dict(file=os.path.relpath(path, REPO).replace("\\", "/"), resolution=resolution))
    if skipped:
        entry["warnings"].append("several images for " + ", ".join(skipped) + "; not exported")

    # One plain slot: the Unity setup script owns the materials, and no local texture path ends up in the FBX.
    material = bpy.data.materials.new("M_Env_" + short)
    mesh.materials.clear()
    mesh.materials.append(material)
    mesh.polygons.foreach_set("material_index", [0] * len(mesh.polygons))
    obj.name = mesh.name = name
    path = os.path.join(OUT, "Models", name + ".fbx")
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={"MESH"}, axis_forward="-Z", axis_up="Y",
                             global_scale=1, apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL",
                             bake_space_transform=True, use_mesh_modifiers=False, mesh_smooth_type="OFF",
                             add_leaf_bones=False, bake_anim=False, path_mode="AUTO", embed_textures=False)
    outputs.append(dict(file=os.path.relpath(path, REPO).replace("\\", "/")))
    entry["outputs"] = outputs
    return entry


def main(argv):
    parser = argparse.ArgumentParser()
    parser.add_argument("--source", required=True)
    parser.add_argument("--targets")
    parser.add_argument("--only")
    parser.add_argument("--preview")
    parser.add_argument("--vine-box", type=lambda s: [float(v) for v in s.split(",")])
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args(argv)
    if args.vine_box and len(args.vine_box) != 4:
        parser.error("--vine-box needs four numbers")
    names = args.only.split(",") if args.only else NAMES
    if set(names) - set(NAMES):
        parser.error(f"unknown names {set(names) - set(NAMES)}")

    with open(os.path.join(args.source, "manifest.md"), encoding="utf-8-sig") as file:
        targets, problems = parse_targets(file.read(), names)
    if args.targets:
        with open(args.targets, encoding="utf-8-sig") as file:
            for name, (axis, meters) in json.load(file).items():
                targets[name] = dict(axis=axis, meters=float(meters), range=[meters, meters], line="--targets override")
                problems = [p for p in problems if not p.startswith(name + ":")]
    for name in names:
        if name in targets:
            t = targets[name]
            print(f"{name}: {t['meters']} m {t['axis']}  <- {t['line']}")
    for name in names:
        path = os.path.join(args.source, "models", name + ".fbx")
        if not os.path.isfile(path):
            problems.append("missing " + path)
    if problems:
        raise SystemExit("Fix these first:\n  " + "\n  ".join(problems))
    if args.check:
        return
    if bpy is None:
        raise SystemExit("Run this inside Blender.")

    for folder in ("Models", "Textures"):
        os.makedirs(os.path.join(OUT, folder), exist_ok=True)
    if args.preview:
        args.preview = os.path.abspath(args.preview)
        os.makedirs(args.preview, exist_ok=True)
    done = {}
    if args.only and os.path.exists(REPORT):
        with open(REPORT, encoding="utf-8") as file:
            done = {m["name"]: m for m in json.load(file)["models"]}
    failures = []
    for name in names:
        try:
            done[name] = process(name, os.path.join(args.source, "models", name + ".fbx"), targets[name], args)
            print("DONE", name, done[name]["final_size_m"], done[name]["warnings"])
        except Exception as error:
            done.pop(name, None)
            failures.append(f"{name}: {error}")
            print("FAILED", failures[-1])
    with open(REPORT, "w", encoding="utf-8", newline="\n") as file:
        json.dump(dict(note="final_size_m is Unity X, Y, Z in meters", failures=failures,
                       models=[done[n] for n in NAMES if n in done]), file, indent=1)
        file.write("\n")
    if failures:
        raise SystemExit("RAINFOREST_PROCESS FAIL\n  " + "\n  ".join(failures))
    print("RAINFOREST_PROCESS OK", len(names))


if __name__ == "__main__":
    main(sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else sys.argv[1:])
