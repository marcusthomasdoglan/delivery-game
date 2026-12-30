"""Wide-spacing variant of apply_varA_eyes.py (v3: slightly less wide, smooth outer cheeks, pupils flush with the eyeball): adds --eye-out, which moves each
eye and its brow outward by the same amount. Writes only
CHR_Courier_TripoV6_VarA_Wide.blend and PreviewsVarAWide/.

Apply the approved eye Variation A to the Tripo v6 courier (eyes and eyebrows only).

Run from the repo root:
  blender --background --python-exit-code 1 \
    --python ArtSource/Characters/Courier/TripoV6/apply_varA_eyes.py -- [options]

Start with --detect-only to check the detected regions without writing anything.
CHR_Courier_TripoV6.blend is only read. Lengths are in meters, angles in degrees.

"left"/"right" mean image left (X < 0) and image right (X > 0) in the face render.
Every displacement is a function of vertex position only, never of per-vertex color,
because the glTF import split vertices along UV seams and coincident copies must
move together.
"""
import argparse
import hashlib
import json
import math
import re
import sys
from pathlib import Path

import bpy
import numpy as np
from mathutils import Vector

HERE = Path(__file__).resolve().parent
SOURCE = HERE / "CHR_Courier_TripoV6.blend"
HEIGHT = 1.35
RES = 1024
FACE_Z = 1.00
FACE_SCALE = 0.85
PX = FACE_SCALE / RES

SIDES = {"left": -1.0, "right": 1.0}

FRONT_Y = -0.10  # everything edited is on the front of the head, Y below this
# Search windows as (|x| min, |x| max, z min, z max).
EYE_WINDOW = (0.025, 0.165, 0.815, 0.925)
BROW_WINDOW = (0.040, 0.140, 0.945, 1.005)
FACE_WINDOW = (0.0, 0.175, 0.790, 1.040)
# Sizes read off the current face render, used only to reject a bad detection.
EXPECTED = {
    "eye": {"abs_x": 0.092, "z": 0.867, "width": 126 * PX, "height": 82 * PX},
    "pupil": {"abs_x": 0.084, "z": 0.867, "width": 46 * PX, "height": 50 * PX},
    "brow": {"abs_x": 0.090, "z": 0.971, "width": 79 * PX, "height": 30 * PX},
}
# Whole eye (lid hood + opening) height divided by the opening height.
LID_RATIO = 1.53
# The detected radii are a little smaller than the visible eye. The full transform
# applies out to these multiples of them, so the whole eye moves as one piece.
CORE_SIDE = 1.15
CORE_VERTICAL = 1.25
# The eye falloff ends inside these limits, clear of the midline, the side of the
# head, the mouth (top at about z 0.768) and the brows.
EYE_MIN_X = 0.008
EYE_MAX_X = 0.175
EYE_MIN_Z = 0.787
BROW_CLEARANCE = 0.003
PUPIL_MARGIN = 0.0015  # the pupil outline is this much outside the detected one


def parse_args():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    p = argparse.ArgumentParser()
    p.add_argument("--eye-scale-x", type=float, default=1.20)
    p.add_argument("--eye-scale-z", type=float, default=1.10,
                   help="also the scale of the pupil, which stays round")
    p.add_argument("--eye-tilt-deg", type=float, default=5.0, help="positive drops the outer corner")
    p.add_argument("--eye-down", type=float, default=0.012,
                   help="move the whole eye (opening, lids and pupil) down")
    p.add_argument("--eye-out", type=float, default=0.0,
                   help="move each eye and its matching brow outward, away from the midline")
    p.add_argument("--eye-falloff", type=float, default=0.60,
                   help="blend width beside and above the eye, as a fraction of the eye radius")
    p.add_argument("--eye-falloff-down", type=float, default=1.0,
                   help="blend width below the eye, as a fraction of the eye radius")
    p.add_argument("--pupil-up", type=float, default=0.0, help="shift the pupil as one piece")
    p.add_argument("--pupil-out", type=float, default=0.0, help="pupil shift to the outer side")
    p.add_argument("--pupil-falloff", type=float, default=0.012)
    p.add_argument("--lid-guard", type=float, default=0.0,
                   help="ignored; accepted so older command lines still work")
    p.add_argument("--lid-drop", type=float, default=0.0,
                   help="lower the upper lid line; the band can reach the top of the pupil")
    p.add_argument("--lid-band", type=float, default=0.015, help="half height of the lid-drop band")
    p.add_argument("--flatten", type=float, default=0.12, help="fraction of dome protrusion removed")
    p.add_argument("--brow-tilt-deg", type=float, default=5.0, help="positive drops the outer end")
    p.add_argument("--brow-drop", type=float, default=0.0, help="move the whole brow down")
    p.add_argument("--brow-thickness", type=float, default=1.0)
    p.add_argument("--brow-falloff", type=float, default=0.014)
    p.add_argument("--out-suffix", default="", help="appended to the output names, e.g. _t2")
    p.add_argument("--detect-only", action="store_true", help="print the detection and stop")
    p.add_argument("--skip-render", action="store_true")
    args = p.parse_args(argv)
    if not re.fullmatch(r"[A-Za-z0-9_-]*", args.out_suffix):
        p.error("--out-suffix may only contain letters, digits, _ and -")
    for name in ("eye_scale_x", "eye_scale_z", "eye_falloff", "eye_falloff_down",
                 "pupil_falloff", "lid_band", "brow_thickness", "brow_falloff"):
        if getattr(args, name) <= 0:
            p.error(f"--{name.replace('_', '-')} must be positive")
    if not 0 <= args.flatten < 1:
        p.error("--flatten must be in [0, 1)")
    return args


def file_state(path):
    digest = hashlib.sha256()
    with open(path, "rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            digest.update(chunk)
    stat = path.stat()
    return {"sha256": digest.hexdigest(), "size": stat.st_size, "mtime_ns": stat.st_mtime_ns}


def smooth(t):
    t = np.clip(t, 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


# --- Reading the mesh and its base color -------------------------------------

def get_courier():
    meshes = [o for o in bpy.context.scene.objects if o.type == "MESH"]
    if len(meshes) != 1:
        raise RuntimeError(f"Expected one mesh, found {[o.name for o in meshes]}")
    ob = meshes[0]
    if not np.allclose(np.array(ob.matrix_world), np.eye(4), atol=1e-6):
        raise RuntimeError("The courier has an unapplied transform")
    if ob.data.shape_keys:
        raise RuntimeError("The courier has shape keys, which this script does not handle")
    return ob


def read_array(collection, attribute, width, dtype):
    a = np.empty(len(collection) * width, dtype=dtype)
    collection.foreach_get(attribute, a)
    return a.reshape(-1, width) if width > 1 else a


def base_color_image(ob):
    for mat in ob.data.materials:
        if not mat or not mat.node_tree:
            continue
        for node in mat.node_tree.nodes:
            if node.type != "BSDF_PRINCIPLED":
                continue
            # Walk upstream from Base Color to the first image texture.
            pending, seen = [node.inputs["Base Color"]], set()
            while pending:
                for link in pending.pop().links:
                    source = link.from_node
                    if source.type == "TEX_IMAGE" and source.image:
                        return source.image
                    if source.name not in seen:
                        seen.add(source.name)
                        pending.extend(source.inputs)
    raise RuntimeError("No base color image is linked to the Principled BSDF")


def vertex_colors(ob, loop_verts, n_verts):
    """Stored (display-encoded) RGB of the base color texture at every vertex."""
    me = ob.data
    layer = me.uv_layers.active
    if layer is None:
        raise RuntimeError("The courier has no UV map")
    uv = np.zeros((n_verts, 2), dtype=np.float32)
    uv[loop_verts] = read_array(layer.uv, "vector", 2, np.float32)
    image = base_color_image(ob)
    w, h = image.size
    if not w or not h:
        raise RuntimeError(f"Base color image {image.name} has no pixel data")
    pixels = np.empty(w * h * image.channels, dtype=np.float32)
    image.pixels.foreach_get(pixels)
    pixels = pixels.reshape(h, w, image.channels)
    if image.channels < 3:
        raise RuntimeError(f"Base color image {image.name} is not RGB")
    col = np.floor(uv[:, 0] * w).astype(np.int64) % w
    row = np.floor(uv[:, 1] * h).astype(np.int64) % h
    return pixels[row, col, :3].copy(), image.name


# --- Detection ---------------------------------------------------------------

def in_window(co, side, window):
    s = co[:, 0] * side
    return ((s >= window[0]) & (s <= window[1]) & (co[:, 2] >= window[2])
            & (co[:, 2] <= window[3]) & (co[:, 1] < FRONT_Y))


def components(xz, cell=0.005):
    """Label points by 8-connected occupied cells of a small XZ grid."""
    ij = np.floor((xz - xz.min(0)) / cell).astype(np.int64)
    cells, inverse = np.unique(ij, axis=0, return_inverse=True)
    index = {tuple(c): k for k, c in enumerate(cells.tolist())}
    label = np.full(len(cells), -1, dtype=np.int64)
    count = 0
    for start in range(len(cells)):
        if label[start] >= 0:
            continue
        label[start] = count
        stack = [start]
        while stack:
            i, j = cells[stack.pop()].tolist()
            for di in (-1, 0, 1):
                for dj in (-1, 0, 1):
                    k = index.get((i + di, j + dj))
                    if k is not None and label[k] < 0:
                        label[k] = count
                        stack.append(k)
        count += 1
    return label[inverse.reshape(-1)]


def largest_component(co, ids, what):
    if len(ids) < 20:
        raise RuntimeError(f"Detection failed: only {len(ids)} candidate vertices for {what}")
    label = components(co[ids][:, [0, 2]])
    return ids[label == np.bincount(label).argmax()]


def describe(co, rgb, ids):
    lo = np.percentile(co[ids], 1, axis=0)
    hi = np.percentile(co[ids], 99, axis=0)
    return {"vertices": int(len(ids)),
            "center": [float(v) for v in (lo + hi) / 2],
            "min": [float(v) for v in lo], "max": [float(v) for v in hi],
            "width": float(hi[0] - lo[0]), "height": float(hi[2] - lo[2]),
            "median_rgb": [float(v) for v in np.median(rgb[ids], axis=0)]}


def check_expected(info, kind, name, side):
    want = EXPECTED[kind]
    problems = []
    if abs(info["center"][0] * side - want["abs_x"]) > 0.015:
        problems.append(f"center x {info['center'][0]:.4f}, expected {want['abs_x'] * side:.4f}")
    if abs(info["center"][2] - want["z"]) > 0.015:
        problems.append(f"center z {info['center'][2]:.4f}, expected {want['z']:.4f}")
    for key in ("width", "height"):
        if not 0.6 * want[key] <= info[key] <= 1.5 * want[key]:
            problems.append(f"{key} {info[key]:.4f}, expected about {want[key]:.4f}")
    if problems:
        raise RuntimeError(f"Detection failed for the {name}: {'; '.join(problems)}")


def show(name, info):
    c, lo, hi = info["center"], info["min"], info["max"]
    print(f"[detect] {name:12s} verts {info['vertices']:6d}  center ({c[0]:+.4f}, {c[1]:+.4f}, "
          f"{c[2]:.4f})  x {lo[0]:+.4f}..{hi[0]:+.4f}  z {lo[2]:.4f}..{hi[2]:.4f}  "
          f"rgb {[round(v, 2) for v in info['median_rgb']]}")


def detect_eye(co, rgb, lum, sat, skin, side, name):
    ids = np.flatnonzero(in_window(co, side, EYE_WINDOW))
    if len(ids) < 200:
        raise RuntimeError(f"Detection failed: only {len(ids)} vertices in the {name} eye window")
    dark = np.percentile(lum[ids], 1)
    if dark > 0.6 * skin["lum"]:
        raise RuntimeError(f"Detection failed: no dark pupil color in the {name} eye window")
    pupil_cut = dark + 0.35 * (skin["lum"] - dark)
    pupil = largest_component(co, ids[lum[ids] < pupil_cut], f"{name} pupil")

    bright = ids[lum[ids] > 0.6 * skin["lum"]]
    grey = np.percentile(sat[bright], 5)
    if skin["sat"] - grey < 0.08:
        raise RuntimeError(f"Detection failed: no grey/white sclera in the {name} eye window")
    sclera = bright[sat[bright] < (grey + skin["sat"]) / 2]
    # The opening is the sclera patch connected to the pupil.
    both = np.union1d(sclera, pupil)
    label = components(co[both][:, [0, 2]])
    opening = both[label == np.bincount(label[np.isin(both, pupil)]).argmax()]

    eye_info, pupil_info = describe(co, rgb, opening), describe(co, rgb, pupil)
    show(f"{name} eye", eye_info)
    show(f"{name} pupil", pupil_info)
    check_expected(eye_info, "eye", f"{name} eye", side)
    check_expected(pupil_info, "pupil", f"{name} pupil", side)

    # Upper lid line: top of the opening in vertical strips, as a parabola in X.
    x, z = co[opening, 0], co[opening, 2]
    cx, half = eye_info["center"][0], eye_info["width"] / 2
    edges = np.linspace(cx - 0.9 * half, cx + 0.9 * half, 13)
    tops = [((a + b) / 2, np.percentile(z[(x >= a) & (x < b)], 98))
            for a, b in zip(edges[:-1], edges[1:]) if np.count_nonzero((x >= a) & (x < b)) >= 5]
    if len(tops) < 6:
        raise RuntimeError(f"Detection failed: could not trace the {name} upper lid line")
    tops = np.array(tops)
    lid = np.polyfit((tops[:, 0] - cx) / half, tops[:, 1], 2)

    whole = eye_info["height"] * LID_RATIO
    return {"side": side, "opening": opening, "info": eye_info, "pupil_info": pupil_info,
            "pivot": np.array([cx, eye_info["center"][2]]),
            "center": np.array([cx, eye_info["min"][2] + whole / 2]),
            "radii": np.array([half, whole / 2]),
            "pupil_center": np.array([pupil_info["center"][0], pupil_info["center"][2]]),
            "pupil_radii": np.array([pupil_info["width"], pupil_info["height"]]) / 2,
            "lid": lid}


def detect_brow(co, rgb, lum, side, name):
    ids = np.flatnonzero(in_window(co, side, BROW_WINDOW))
    if len(ids) < 100:
        raise RuntimeError(f"Detection failed: only {len(ids)} vertices in the {name} brow window")
    skin, dark = np.median(lum[ids]), np.percentile(lum[ids], 2)
    if dark > 0.88 * skin:
        raise RuntimeError(f"Detection failed: no brown brow color in the {name} brow window")
    brow = largest_component(co, ids[lum[ids] < (skin + dark) / 2], f"{name} brow")
    info = describe(co, rgb, brow)
    show(f"{name} brow", info)
    check_expected(info, "brow", f"{name} brow", side)

    # Main axis pointing to the outer end; the brow is a capsule around it.
    xz = co[brow][:, [0, 2]].astype(np.float64)
    center = np.array([info["center"][0], info["center"][2]])
    _, vectors = np.linalg.eigh(np.cov((xz - xz.mean(0)).T))
    axis = vectors[:, 1]
    if axis[0] * side < 0:
        axis = -axis
    across = np.array([-axis[1], axis[0]])
    along_lo, along_hi = np.percentile((xz - center) @ axis, (1, 99))
    across_lo, across_hi = np.percentile((xz - center) @ across, (1, 99))
    center = center + axis * (along_lo + along_hi) / 2 + across * (across_lo + across_hi) / 2
    radius = (across_hi - across_lo) / 2
    info["outer_end_slope_deg"] = math.degrees(math.atan2(axis[1], abs(axis[0])))
    return {"side": side, "verts": brow, "info": info, "center": center, "axis": axis,
            "across": across, "radius": radius,
            "half_segment": max((along_hi - along_lo) / 2 - radius, 0.0)}


def eye_distance(eye, xz):
    """Normalized elliptical distance: 1 on the outline of the eye including the lid."""
    return np.linalg.norm((xz - eye["center"]) / eye["radii"], axis=1)


def brow_distance(brow, xz):
    """Distance in meters outside the brow capsule, 0 inside."""
    d = xz - brow["center"]
    along = d @ brow["axis"]
    beyond = along - np.clip(along, -brow["half_segment"], brow["half_segment"])
    return np.maximum(np.hypot(beyond, d @ brow["across"]) - brow["radius"], 0.0)


# --- Smooth face surface -----------------------------------------------------

def poly_terms(xz):
    u, v = xz[:, 0] / 0.175, (xz[:, 1] - 0.915) / 0.125
    return np.stack([u ** i * v ** j for i in range(5) for j in range(5 - i)], axis=1)


def fit_face(co, eyes, brows):
    """Quartic Y = f(X, Z) of the bare face skin, leaving out the eyes and brows."""
    front = ((np.abs(co[:, 0]) <= FACE_WINDOW[1]) & (co[:, 2] >= FACE_WINDOW[2])
             & (co[:, 2] <= FACE_WINDOW[3]) & (co[:, 1] < FRONT_Y))
    pts = co[front].astype(np.float64)
    xz = pts[:, [0, 2]]
    keep = np.ones(len(pts), dtype=bool)
    for eye in eyes.values():
        keep &= eye_distance(eye, xz) > 1.2
    for brow in brows.values():
        keep &= brow_distance(brow, xz) > 0.006
    terms, y = poly_terms(xz[keep]), pts[keep, 1]
    if len(y) < 500:
        raise RuntimeError("Too few bare skin vertices to fit the face surface")
    coef = np.linalg.lstsq(terms, y, rcond=None)[0]
    for _ in range(2):  # drop outliers such as stray hair, then refit
        residual = np.abs(terms @ coef - y)
        good = residual <= max(3 * np.median(residual), 0.001)
        coef = np.linalg.lstsq(terms[good], y[good], rcond=None)[0]
    rms = float(np.sqrt(np.mean((terms[good] @ coef - y[good]) ** 2)))
    print(f"[detect] face surface fit: {int(good.sum())} verts, rms {rms * 1000:.2f} mm")
    if rms > 0.004:
        raise RuntimeError(f"Face surface fit is too poor ({rms * 1000:.1f} mm rms)")
    return coef, rms


# --- Deformation -------------------------------------------------------------

def limit_falloffs(co, eyes, brows, args):
    """Set where each falloff ends, so that none reaches a neighbouring feature."""
    for name, eye in eyes.items():
        brow = brows[name]
        cx, cz = abs(eye["center"][0]), eye["center"][1]
        rx, rz = eye["radii"]
        side = min(CORE_SIDE + args.eye_falloff, (cx - EYE_MIN_X) / rx, (EYE_MAX_X - cx) / rx)
        down = min(CORE_VERTICAL + args.eye_falloff_down, (cz - EYE_MIN_Z) / rz)

        # Solve eye_weight's blend end for "up" so every brow vertex stays outside it.
        brow_xz = co[brow["verts"]][:, [0, 2]].astype(np.float64)
        d = eye_distance(eye, brow_xz)
        vertical = ((brow_xz[:, 1] - cz) / rz / d) ** 2
        room = d - BROW_CLEARANCE / rz
        up = min(CORE_VERTICAL + args.eye_falloff,
                 float((side + (room - side) / np.maximum(vertical, 1e-6)).min()))
        eye["reach"] = {"side": float(side), "up": float(up), "down": float(down)}

        t = np.linspace(0, 2 * math.pi, 361)
        core = CORE_SIDE + (CORE_VERTICAL - CORE_SIDE) * np.sin(t) ** 2
        outline = eye["center"] + eye["radii"] * (core * np.stack([np.cos(t), np.sin(t)])).T
        brow["falloff"] = min(args.brow_falloff, 0.95 * float(brow_distance(brow, outline).min()))
        print(f"[detect] {name} falloff ends: eye side {side:.2f}, up {up:.2f}, down {down:.2f} "
              f"x radius, brow {brow['falloff'] * 1000:.1f} mm")
        if (side - CORE_SIDE < 0.1 or up - CORE_VERTICAL < 0.1 or down - CORE_VERTICAL < 0.1
                or brow["falloff"] < 0.004):
            raise RuntimeError(f"No room to blend around the {name} eye and brow")


OUT_REACH_X = 0.188  # the outward blend ends this far from the midline
BROW_OUT_FALLOFF = 0.040  # brow blend width on its outer side, meters


def eye_weight(eye, xz):
    """1 on the whole eye, fading to 0 at a distance that depends on the direction."""
    offset = (xz - eye["center"]) / eye["radii"]
    d = np.linalg.norm(offset, axis=1)
    vertical = (offset[:, 1] / np.maximum(d, 1e-9)) ** 2  # 0 to the side, 1 straight up/down
    reach = eye["reach"]
    core = CORE_SIDE + (CORE_VERTICAL - CORE_SIDE) * vertical
    end = np.where(offset[:, 1] > 0, reach["up"], reach["down"])
    end = reach["side"] + (end - reach["side"]) * vertical
    # Wide variant: spread the outward shift over a longer blend on the outer side
    # only, so the skin beside the eye is compressed gently instead of folding.
    outward = np.clip(offset[:, 0] * eye["side"] / np.maximum(d, 1e-9), 0.0, 1.0)
    far = (OUT_REACH_X - abs(eye["center"][0])) / eye["radii"][0]
    end = end + outward ** 2 * np.maximum(far - end, 0.0)
    return 1 - smooth((d - core) / (end - core))


def eye_field(eye, xz, args):
    """XZ displacement and dome weight of one eye."""
    side = eye["side"]
    weight = eye_weight(eye, xz)

    # Work in (outward, up) coordinates so both eyes share the same math.
    mirror = np.array([side, 1.0])
    a = math.radians(args.eye_tilt_deg)
    rotate = np.array([[math.cos(a), math.sin(a)], [-math.sin(a), math.cos(a)]])
    change = rotate @ np.diag([args.eye_scale_x, args.eye_scale_z]) - np.eye(2)

    move = ((xz - eye["pivot"]) * mirror) @ change.T - np.array([0.0, args.eye_down])

    # The pupil moves with the eye. Different X and Z scales would make it oval, so
    # around its center the X scale is replaced by the Z scale. That only slides
    # points along the eye, which leaves the lid line above the pupil in place.
    # The pupil weight is 1 on the whole pupil, so nothing here can distort it.
    center = eye["pupil_center"]
    radius = eye["pupil_radii"].mean()
    outside = (np.linalg.norm((xz - center) / eye["pupil_radii"], axis=1) - 1) * radius
    pupil = 1 - smooth((outside - PUPIL_MARGIN) / args.pupil_falloff)
    rounding = np.outer((xz[:, 0] - center[0]) * side * (args.eye_scale_z - args.eye_scale_x),
                        rotate[:, 0])
    move += (rounding + np.array([args.pupil_out, args.pupil_up])) * pupil[:, None]
    move[:, 0] += args.eye_out  # outward, in (outward, up) coordinates
    move *= weight[:, None]

    lid_z = np.polyval(eye["lid"], np.clip((xz[:, 0] - eye["pivot"][0]) / eye["radii"][0], -1, 1))
    hood = (1 - smooth(np.abs(xz[:, 1] - lid_z) / args.lid_band)) * weight
    move[:, 1] -= args.lid_drop * hood
    return move * mirror, weight


def brow_field(brow, xz, args):
    # Wide variant: longer blend on the outer side of the brow, same reason.
    # Blend the width smoothly from the inner half to the outer half, so there is
    # no jump in the middle of the brow.
    along = np.clip((xz[:, 0] - brow["center"][0]) * brow["side"] / 0.03, -1.0, 1.0)
    t = smooth((along + 1.0) / 2.0)
    falloff = brow["falloff"] + (max(brow["falloff"], BROW_OUT_FALLOFF) - brow["falloff"]) * t
    weight = 1 - smooth(brow_distance(brow, xz) / falloff)
    mirror = np.array([brow["side"], 1.0])
    d = xz - brow["center"]
    thick = d + np.outer(d @ brow["across"], brow["across"]) * (args.brow_thickness - 1)
    a = math.radians(args.brow_tilt_deg)
    rotate = np.array([[math.cos(a), math.sin(a)], [-math.sin(a), math.cos(a)]])
    turned = ((thick * mirror) @ rotate.T) * mirror
    move = turned - d
    move[:, 1] -= args.brow_drop
    move[:, 0] += brow["side"] * args.eye_out
    return move * weight[:, None], weight


# --- Polish helpers ------------------------------------------------------------

def welded_topology(co, me):
    """Group coincident vertex copies (UV seams) and return the welded edges."""
    _, weld = np.unique(np.round(co.astype(np.float64), 6), axis=0, return_inverse=True)
    weld = weld.reshape(-1)
    nw = int(weld.max()) + 1
    me.calc_loop_triangles()
    tris = read_array(me.loop_triangles, "vertices", 3, np.int32)
    e = np.concatenate([tris[:, [0, 1]], tris[:, [1, 2]], tris[:, [2, 0]]])
    e = weld[e]
    e = e[e[:, 0] != e[:, 1]]
    e = np.unique(np.sort(e, axis=1), axis=0)
    deg = np.bincount(e.ravel(), minlength=nw).astype(np.float64)
    return weld, nw, e, deg


def welded_mean(values, weld, nw):
    total = np.bincount(weld, weights=values, minlength=nw)
    count = np.bincount(weld, minlength=nw)
    return total / np.maximum(count, 1)


def smooth_welded(values, weight, nw, edges, deg, iterations, lam=0.5):
    """Laplacian smooth of a welded scalar; weight is per welded vertex."""
    out = values.copy()
    for _ in range(iterations):
        acc = np.zeros(nw)
        np.add.at(acc, edges[:, 0], out[edges[:, 1]])
        np.add.at(acc, edges[:, 1], out[edges[:, 0]])
        avg = np.where(deg > 0, acc / np.maximum(deg, 1), out)
        out = out + lam * weight * (avg - out)
    return out


def deformed_center(co, new, center):
    """Where a source-space XZ point of the eye ended up after the deformation."""
    near = ((np.abs(co[:, 0] - center[0]) < 0.003) & (np.abs(co[:, 2] - center[1]) < 0.003)
            & (co[:, 1] < FRONT_Y))
    if not near.any():
        return np.array(center, dtype=np.float64)
    shift = np.median((new[near] - co[near])[:, [0, 2]].astype(np.float64), axis=0)
    return np.array(center, dtype=np.float64) + shift


# --- Polish: outer cheek transition --------------------------------------------

CHEEK_SEAT = 0.85        # share of the carried-out bulge removed at the outer rim
CHEEK_LEVEL = 0.0015     # cheek skin height in front of the fitted face, meters
CHEEK_SMOOTH_ITERS = 8
CHEEK_REACH = 0.186      # the smoothing fades out before the side of the head


def polish_outer_cheeks(co, new, eyes, brows, coef, lum, args, topo):
    """Seat the outward-moved outer eye rim back into the head's curve, then smooth
    the skin band beside each eye. The lids, the eye opening and the pupils stay."""
    if args.eye_out <= 0:
        return new
    weld, nw, edges, deg = topo
    out = new.astype(np.float64).copy()
    xz = out[:, [0, 2]]
    base = poly_terms(xz) @ coef
    front = out[:, 1] < FRONT_Y
    height = welded_mean(base - out[:, 1], weld, nw)  # > 0 in front of the face
    src_xz = co[:, [0, 2]].astype(np.float64)

    seat = np.zeros(nw)
    band = np.zeros(nw)
    for name, eye in eyes.items():
        side = eye["side"]
        c_src = eye["center"]
        c = deformed_center(co, new, c_src)
        rx = eye["radii"][0] * args.eye_scale_x

        # Outer rim before the outward move, measured on the source mesh.
        u_src = (src_xz[:, 0] - c_src[0]) * side
        d_src = np.linalg.norm((src_xz - c_src) / eye["radii"], axis=1)
        rim_zone = ((co[:, 1] < FRONT_Y) & (d_src > 0.9) & (d_src < 1.6)
                    & (u_src > 0.6 * eye["radii"][0]))
        u_rim_src = float(np.percentile(u_src[rim_zone], 97))
        # The rim moves out by the outward shift plus its share of the X scale.
        u_rim = u_rim_src * args.eye_scale_x + args.eye_out

        u = (xz[:, 0] - c[0]) * side
        v = xz[:, 1] - c[1]
        ang = np.clip(u / np.maximum(np.hypot(u, v), 1e-9), 0.0, 1.0)
        z_band = smooth((xz[:, 1] - 0.795) / 0.015) * (1 - smooth((xz[:, 1] - 0.925) / 0.02))
        not_brow = smooth((brow_distance(brows[name], xz) - 0.003) / 0.008)

        # Seating: strongest at the outer rim, fading in toward the outer half of the
        # eyeball and out again just past the rim, and only on the outer side.
        start = 0.45 * rx
        t = (u - start) / max(u_rim + 0.004 - start, 1e-6)
        s = CHEEK_SEAT * smooth(t) * (1 - smooth((u - (u_rim + 0.004)) / 0.010))
        s *= smooth((ang - 0.25) / 0.5) * z_band * not_brow * front
        seat[weld] = np.maximum(seat[weld], s)

        # Smoothing band: skin just outside the outer rim, fading toward the side.
        skin = (lum > 0.45) & (lum < 0.78)
        b = smooth((u - (u_rim - 0.004)) / 0.008)
        b *= 1 - smooth((np.abs(xz[:, 0]) - (CHEEK_REACH - 0.012)) / 0.012)
        b *= smooth((ang - 0.05) / 0.45) * z_band * not_brow * front * skin
        band[weld] = np.maximum(band[weld], b)
        print(f"[polish] {name} outer rim about {u_rim * 1000:.1f} mm outside the eye center")

    seated = height - seat * np.maximum(height - CHEEK_LEVEL, 0.0)
    smoothed = smooth_welded(seated, band, nw, edges, deg, CHEEK_SMOOTH_ITERS)
    delta = (smoothed - height)[weld]  # change of height in front of the face
    out[:, 1] -= delta                 # less height = further back (+Y)
    print(f"[polish] outer cheeks: {int((np.abs(delta) > 1e-6).sum())} verts adjusted, "
          f"max {np.abs(delta).max() * 1000:.2f} mm")
    return out.astype(np.float32)


# --- Polish: flush pupils ------------------------------------------------------

PUPIL_RIM = 0.0025       # smooth transition rim outside the pupil edge, meters
PUPIL_SMOOTH_ITERS = 5


def quad_terms(xz, origin):
    x = (xz[:, 0] - origin[0]) / 0.03
    z = (xz[:, 1] - origin[1]) / 0.03
    return np.stack([np.ones_like(x), x, z, x * x, x * z, z * z], axis=1)


def polish_pupils(co, new, eyes, lum, sat, skin, args, topo):
    """Project the dark pupil and a thin rim onto the eyeball surface fitted to the
    white sclera ring, so the pupil sits flush instead of sticking out."""
    weld, nw, edges, deg = topo
    out = new.astype(np.float64).copy()
    xz = out[:, [0, 2]]
    front = out[:, 1] < -0.15
    for name, eye in eyes.items():
        ids = np.flatnonzero(in_window(co, eye["side"], EYE_WINDOW))
        dark = np.percentile(lum[ids], 1)
        pupil_cut = dark + 0.35 * (skin["lum"] - dark)
        pc = deformed_center(co, new, eye["pupil_center"])
        rr = np.linalg.norm(xz - pc, axis=1)

        pupil = front & (lum < pupil_cut) & (rr < float(eye["pupil_radii"].mean()) * 1.6)
        if pupil.sum() < 50:
            raise RuntimeError(f"Polish failed: no dark pupil vertices for the {name} eye")
        pr = float(np.percentile(rr[pupil], 98))

        sclera = (front & (lum > 0.55) & (sat < skin["sat"] + 0.25)
                  & (rr > pr + 0.003) & (rr < pr + 0.014))
        if sclera.sum() < 40:
            raise RuntimeError(f"Polish failed: too few sclera vertices around the {name} pupil")
        terms, y = quad_terms(xz[sclera], pc), out[sclera, 1]
        fit = np.linalg.lstsq(terms, y, rcond=None)[0]
        for _ in range(3):
            res = y - terms @ fit
            good = np.abs(res - np.median(res)) < 2.5 * np.std(res) + 1e-6
            fit = np.linalg.lstsq(terms[good], y[good], rcond=None)[0]
        target = quad_terms(xz, pc) @ fit
        rms = float(np.sqrt(np.mean((terms[good] @ fit - y[good]) ** 2)))

        near = front & (rr < pr + PUPIL_RIM + 0.0015) & (np.abs(out[:, 1] - target) < 0.02)
        weight = (1 - smooth((rr - pr) / PUPIL_RIM)) * near
        yy = welded_mean(out[:, 1], weld, nw)
        ww = np.clip(welded_mean(weight, weld, nw), 0.0, 1.0)
        tt = welded_mean(np.where(near, target, out[:, 1]), weld, nw)
        before = yy.copy()
        yy = yy + ww * (tt - yy)

        # Light smooth across the pupil and its immediate rim, fading out at the rim edge.
        sw = (1 - smooth((rr - (pr + PUPIL_RIM - 0.001)) / 0.0015)) * near
        sw = np.clip(welded_mean(sw, weld, nw), 0.0, 1.0)
        yy = smooth_welded(yy, sw, nw, edges, deg, PUPIL_SMOOTH_ITERS)
        delta = (yy - before)[weld]
        out[:, 1] += delta
        inside = front & (rr < pr * 0.7)
        stick = float(np.percentile(target[inside] - before[weld[inside]], 50)) if inside.any() else 0.0
        print(f"[polish] {name} pupil: radius {pr * 1000:.1f} mm, sclera ring {int(sclera.sum())} "
              f"verts (fit rms {rms * 1000:.2f} mm), pupil was {stick * 1000:.2f} mm in front of it, "
              f"{int((np.abs(delta) > 1e-6).sum())} verts adjusted, max {np.abs(delta).max() * 1000:.2f} mm")
    return out.astype(np.float32)


def deform(co, eyes, brows, coef, args):
    """Return new coordinates, the moved vertex ids and a report per region."""
    local = np.flatnonzero((np.abs(co[:, 0]) < 0.22) & (co[:, 2] > 0.77) & (co[:, 2] < 1.05)
                           & (co[:, 1] < FRONT_Y))
    old = co[local].astype(np.float64)
    xz = old[:, [0, 2]]
    move = np.zeros_like(xz)
    dome = np.zeros(len(local))
    weights = {}
    for name in SIDES:
        step, w = eye_field(eyes[name], xz, args)
        move += step
        dome = np.maximum(dome, w)
        weights[f"{name}_eye"] = w
        step, w = brow_field(brows[name], xz, args)
        move += step
        weights[f"{name}_brow"] = w

    # Slide along the curved face, keeping each vertex's height above it, and
    # reduce that height on the eye domes.
    base_old = poly_terms(xz) @ coef
    base_new = poly_terms(xz + move) @ coef
    protrusion = np.maximum(base_old - old[:, 1], 0.0)
    new = old.copy()
    new[:, [0, 2]] += move
    new[:, 1] += base_new - base_old + args.flatten * dome * protrusion

    active = np.zeros(len(local), dtype=bool)
    for w in weights.values():
        active |= w > 0
    result = co.copy()
    result[local[active]] = new[active].astype(np.float32)
    moved = np.flatnonzero(np.any(result != co, axis=1))
    if not len(moved):
        raise RuntimeError("Nothing moved; check the parameters")

    delta = np.linalg.norm(result[local].astype(np.float64) - old, axis=1)
    report = {}
    for name, w in weights.items():
        inside = w > 0
        report[name] = {"moved_vertices": int(np.count_nonzero(inside & (delta > 0))),
                        "max_displacement_m": float(delta[inside].max())}
    for name, eye in eyes.items():
        core = eye_distance(eye, xz) <= 1
        peak = float(protrusion[core].max())
        report[f"{name}_eye"]["max_dome_protrusion_before_m"] = peak
        if peak < 0.002:
            raise RuntimeError(f"The {name} eye does not bulge from the face; detection is suspect")

    # Moved vertices must stay clear of the mouth, midline, ears and hair.
    p = co[moved]
    if (np.abs(p[:, 0]).min() < 0.005 or np.abs(p[:, 0]).max() > 0.196
            or p[:, 2].min() < 0.785 or p[:, 2].max() > 1.03):
        raise RuntimeError(f"Moved area is larger than the eyes and brows: "
                           f"{p.min(0).tolist()} .. {p.max(0).tolist()}")
    return result, moved, report


# --- Surface check and normals -----------------------------------------------

def triangle_normals(co, tris):
    a, b, c = (co[tris[:, k]].astype(np.float64) for k in range(3))
    return np.cross(b - a, c - a)


def welded_normals(co, tris, weld, count):
    face = triangle_normals(co, tris)
    out = np.zeros((count, 3))
    for k in range(3):
        for axis in range(3):
            out[:, axis] += np.bincount(weld[tris[:, k]], weights=face[:, axis], minlength=count)
    return out / np.maximum(np.linalg.norm(out, axis=1, keepdims=True), 1e-20)


def apply_to_mesh(me, old, new, moved, loop_verts):
    """Write the coordinates, refresh normals and count flipped triangles."""
    lo, hi = old[moved].min(0) - 0.02, old[moved].max(0) + 0.02
    near = np.all((old >= lo) & (old <= hi), axis=1)
    me.calc_loop_triangles()
    tris = read_array(me.loop_triangles, "vertices", 3, np.int32)
    tris = tris[near[tris].all(axis=1)]
    before, after = triangle_normals(old, tris), triangle_normals(new, tris)
    flipped = int(np.count_nonzero(np.einsum("ij,ij->i", before, after) < 0))

    me.vertices.foreach_set("co", new.ravel())

    # Blender's usual custom normals are stored relative to the surface and follow
    # it. Free (absolute) normals do not, so those are adjusted here.
    attribute = me.attributes.get("custom_normal")
    mode = "none" if attribute is None else f"{attribute.data_type}/{attribute.domain}"
    if attribute is not None and attribute.data_type == "FLOAT_VECTOR":
        if attribute.domain not in {"POINT", "CORNER"}:
            raise RuntimeError(f"Unsupported custom normal domain {attribute.domain}")
        ids = np.flatnonzero(near)
        _, inverse = np.unique(old[ids], axis=0, return_inverse=True)
        weld = np.zeros(len(old), dtype=np.int64)
        weld[ids] = inverse.reshape(-1)
        count = int(inverse.max()) + 1
        change = (welded_normals(new, tris, weld, count) - welded_normals(old, tris, weld, count))
        # Vertices on the border of this patch did not move and have zero change.
        owner = np.arange(len(old)) if attribute.domain == "POINT" else loop_verts
        elements = np.flatnonzero(near[owner])
        normals = read_array(attribute.data, "vector", 3, np.float32)
        step = change[weld[owner[elements]]]
        touched = np.any(np.abs(step) > 1e-7, axis=1)
        n = normals[elements[touched]] + step[touched]
        normals[elements[touched]] = n / np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-20)
        attribute.data.foreach_set("vector", normals.ravel())
    me.update()

    check = read_array(me.vertices, "co", 3, np.float32)
    still = np.ones(len(old), dtype=bool)
    still[moved] = False
    if not np.array_equal(check[still], old[still]):
        raise RuntimeError("Vertices outside the eye and brow regions changed")
    return flipped, mode


# --- Studio previews, same setup as import_tripo_v6.py ------------------------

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


def render_previews(co, folder):
    rig, cam = setup_studio()
    width, depth, height = (round(float(v), 4) for v in co.max(0) - co.min(0))
    full = max(height, math.hypot(width, depth)) * 1.08
    mid = HEIGHT / 2
    for name, yaw, elevation, center_z, view in (
            ("front", 0, 0, mid, full), ("three_quarter", 35, 10, mid, full),
            ("side", 90, 0, mid, full), ("back", 180, 0, mid, full),
            ("face", 0, 0, FACE_Z, FACE_SCALE)):
        a, e = math.radians(yaw), math.radians(elevation)
        rig.rotation_euler = (0, 0, a)
        cam.location = Vector((math.sin(a) * math.cos(e) * 5, -math.cos(a) * math.cos(e) * 5,
                               center_z + math.sin(e) * 5))
        cam.data.ortho_scale = view
        aim(cam, (0, 0, center_z))
        bpy.context.scene.render.filepath = str(folder / f"{name}.png")
        bpy.ops.render.render(write_still=True)


# --- Main --------------------------------------------------------------------

def main():
    args = parse_args()
    output = HERE / "CHR_Courier_TripoV6_VarA_Wide.blend"
    previews = HERE / "PreviewsVarAWide"
    protected = [HERE / n for n in ("CHR_Courier_TripoV6.blend", "CHR_Courier_TripoV6_VarA.blend")]
    protected_before = {q.name: file_state(q) for q in protected if q.exists()}
    source_before = file_state(SOURCE)
    print(f"[input] before: {source_before}")

    bpy.ops.wm.open_mainfile(filepath=str(SOURCE))
    ob = get_courier()
    me = ob.data
    co = read_array(me.vertices, "co", 3, np.float32)
    loop_verts = read_array(me.loops, "vertex_index", 1, np.int32)
    rgb, image_name = vertex_colors(ob, loop_verts, len(co))
    lum = rgb @ np.array([0.2126, 0.7152, 0.0722], dtype=np.float32)
    high = rgb.max(1)
    sat = (high - rgb.min(1)) / np.maximum(high, 1e-4)

    # Reference skin color from the bare strip between the eyes and brows.
    strip = ((np.abs(co[:, 0]) < 0.02) & (co[:, 2] > 0.85) & (co[:, 2] < 1.0)
             & (co[:, 1] < FRONT_Y))
    if np.count_nonzero(strip) < 50:
        raise RuntimeError("Detection failed: no skin found between the eyes")
    skin = {"lum": float(np.median(lum[strip])), "sat": float(np.median(sat[strip]))}
    print(f"[detect] base color {image_name}; skin luminance {skin['lum']:.3f}, "
          f"saturation {skin['sat']:.3f}")

    eyes = {n: detect_eye(co, rgb, lum, sat, skin, s, n) for n, s in SIDES.items()}
    brows = {n: detect_brow(co, rgb, lum, s, n) for n, s in SIDES.items()}
    for kind, pair in (("eyes", eyes), ("brows", brows)):
        if abs(pair["left"]["info"]["center"][2] - pair["right"]["info"]["center"][2]) > 0.015:
            raise RuntimeError(f"Detection failed: the {kind} are at different heights")
    coef, rms = fit_face(co, eyes, brows)
    limit_falloffs(co, eyes, brows, args)
    if args.detect_only:
        print("[done] --detect-only: nothing was changed or written")
        return

    new, moved, report = deform(co, eyes, brows, coef, args)
    topo = welded_topology(co, me)
    new = polish_outer_cheeks(co, new, eyes, brows, coef, lum, args, topo)
    new = polish_pupils(co, new, eyes, lum, sat, skin, args, topo)
    moved = np.flatnonzero(np.any(new != co, axis=1))
    flipped, normal_mode = apply_to_mesh(me, co, new, moved, loop_verts)
    max_move = float(np.linalg.norm(new[moved] - co[moved], axis=1).max())
    for name, r in report.items():
        print(f"[deform] {name:10s} moved {r['moved_vertices']:6d}  "
              f"max {r['max_displacement_m'] * 1000:.2f} mm")
    print(f"[deform] total moved {len(moved)}, max {max_move * 1000:.2f} mm, "
          f"custom normals {normal_mode}")
    if flipped:
        print(f"[WARNING] {flipped} triangles turned over by more than 90 degrees; check the skin "
              f"around the eyes in face.png, and lower --eye-down or --eye-scale-x if it is creased")

    # Saved before the studio setup, so the .blend holds only the courier.
    bpy.ops.file.pack_all()
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=str(output), copy=False)
    previews.mkdir(exist_ok=True)
    if not args.skip_render:
        render_previews(new, previews)

    source_after = file_state(SOURCE)
    unchanged = source_after == source_before
    for q in protected:
        if q.exists() and file_state(q) != protected_before.get(q.name):
            raise RuntimeError(f"{q.name} changed on disk")
    print(f"[protected] unchanged: {sorted(protected_before)}")
    print(f"[input] after:  {source_after}  unchanged: {unchanged}")
    summary = {
        "source": SOURCE.name, "output": output.name, "blender": bpy.app.version_string,
        "parameters": vars(args),
        "sides": "left = image left (X < 0), right = image right (X > 0)",
        "skin_reference": skin,
        "face_fit_rms_m": rms,
        "detected": {**{f"{n}_eye": e["info"] for n, e in eyes.items()},
                     **{f"{n}_pupil": e["pupil_info"] for n, e in eyes.items()},
                     **{f"{n}_brow": b["info"] for n, b in brows.items()}},
        "falloff_used": {**{f"{n}_eye_end_x_radius": e["reach"] for n, e in eyes.items()},
                         **{f"{n}_brow_m": float(b["falloff"]) for n, b in brows.items()}},
        "regions": report,
        "total_moved_vertices": int(len(moved)),
        "max_displacement_m": max_move,
        "flipped_triangles": flipped,
        "custom_normals": normal_mode,
        "input_file": {"before": source_before, "after": source_after, "unchanged": unchanged},
    }
    (previews / "varA_params.json").write_text(json.dumps(summary, indent=2), encoding="utf-8")
    if not unchanged:
        raise RuntimeError("The input .blend changed on disk")
    print(f"[done] {output}")


main()
