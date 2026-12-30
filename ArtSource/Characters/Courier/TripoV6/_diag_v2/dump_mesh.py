import bpy, numpy as np, sys
from pathlib import Path
src = Path(sys.argv[sys.argv.index("--") + 1])
out = Path(sys.argv[sys.argv.index("--") + 2])
bpy.ops.wm.open_mainfile(filepath=str(src))
ob = [o for o in bpy.context.scene.objects if o.type == "MESH"][0]
me = ob.data
n = len(me.vertices)
co = np.empty(n * 3, np.float32); me.vertices.foreach_get("co", co); co = co.reshape(-1, 3)
lv = np.empty(len(me.loops), np.int32); me.loops.foreach_get("vertex_index", lv)
me.calc_loop_triangles()
tris = np.empty(len(me.loop_triangles) * 3, np.int32); me.loop_triangles.foreach_get("vertices", tris); tris = tris.reshape(-1, 3)
uv = np.zeros((n, 2), np.float32)
u = np.empty(len(me.loops) * 2, np.float32); me.uv_layers.active.uv.foreach_get("vector", u)
uv[lv] = u.reshape(-1, 2)
img = None
for mat in me.materials:
    for node in mat.node_tree.nodes:
        if node.type == "TEX_IMAGE" and node.image:
            img = node.image
w, h = img.size
px = np.empty(w * h * img.channels, np.float32); img.pixels.foreach_get(px); px = px.reshape(h, w, img.channels)
col = np.floor(uv[:, 0] * w).astype(np.int64) % w; row = np.floor(uv[:, 1] * h).astype(np.int64) % h
rgb = px[row, col, :3]
attrs = [(a.name, a.data_type, a.domain) for a in me.attributes]
print("attrs", attrs, "verts", n, "tris", len(tris), "matrix", np.array(ob.matrix_world).round(4).tolist())
np.savez_compressed(out, co=co, tris=tris, rgb=rgb, uv=uv)
