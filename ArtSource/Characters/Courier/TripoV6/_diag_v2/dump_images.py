import bpy, sys
from pathlib import Path
out = Path(sys.argv[sys.argv.index("--") + 1])
bpy.ops.wm.open_mainfile(filepath=str(Path(__file__).resolve().parent.parent / "CHR_Courier_TripoV6.blend"))
for img in bpy.data.images:
    print("IMG", img.name, tuple(img.size), img.channels, img.colorspace_settings.name)
    if img.size[0]:
        img.filepath_raw = str(out / (img.name.replace("/", "_") + ".png"))
        img.file_format = "PNG"
        img.save()
for mat in bpy.data.materials:
    if mat.node_tree:
        for node in mat.node_tree.nodes:
            if node.type == "TEX_IMAGE":
                outs = [l.to_socket.name + "@" + l.to_node.name for o in node.outputs for l in o.links]
                print("TEXNODE", node.name, node.image.name if node.image else None, outs)
