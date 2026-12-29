"""Tripo GLB -> game mesh: orient, scale to 1.35 m, decimate, unwrap, bake colour + normal.
blender -b --factory-startup -P 01_optimize.py -- <in.glb> <outdir>"""
import bpy, sys, time, math, numpy as np
from mathutils import Matrix
src, out = sys.argv[sys.argv.index('--')+1:][:2]
T0=time.time(); log=lambda *a: print('[%.0fs]'%(time.time()-T0),*a,flush=True)
HEIGHT, TRIS, TEX = 1.35, 24000, 2048
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=src)
ms=[o for o in bpy.context.scene.objects if o.type=='MESH']
bpy.context.view_layer.objects.active=ms[0]
for o in ms: o.select_set(True)
if len(ms)>1: bpy.ops.object.join()
hi=bpy.context.view_layer.objects.active; hi.name='Courier_High'
M=hi.matrix_world.copy()   # this export already faces Blender's front (-Y)
hi.parent=None; hi.matrix_world=Matrix(); hi.data.transform(M)
n=len(hi.data.vertices); co=np.empty(n*3,'f'); hi.data.vertices.foreach_get('co',co); co=co.reshape(-1,3)
lo,hi_=co.min(0),co.max(0); s=HEIGHT/(hi_[2]-lo[2])
hi.data.transform(Matrix.Scale(s,4)@Matrix.Translation((-(lo[0]+hi_[0])/2,-(lo[1]+hi_[1])/2,-lo[2])))
log('imported verts',n,'size',(hi_-lo)*s,'materials',[m.name for m in hi.data.materials])
low=hi.copy(); low.data=hi.data.copy(); low.name='SK_Courier'; bpy.context.collection.objects.link(low)
def only(o):
    bpy.ops.object.select_all(action='DESELECT'); o.select_set(True); bpy.context.view_layer.objects.active=o
only(low)
bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT'); bpy.ops.mesh.remove_doubles(threshold=1e-5); bpy.ops.object.mode_set(mode='OBJECT')
if low.data.has_custom_normals: bpy.ops.mesh.customdata_custom_splitnormals_clear()
low.data.calc_loop_triangles(); t=len(low.data.loop_triangles)
d=low.modifiers.new('d','DECIMATE'); d.ratio=TRIS/t; d.use_collapse_triangulate=True
bpy.ops.object.modifier_apply(modifier='d')
log('decimated',t,'->',len(low.data.polygons))
for u in list(low.data.uv_layers): low.data.uv_layers.remove(u)
low.data.uv_layers.new(name='UVMap'); low.data.shade_smooth()
bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT')
bpy.ops.uv.smart_project(angle_limit=math.radians(66),island_margin=.004,rotate_method='AXIS_ALIGNED')
bpy.ops.object.mode_set(mode='OBJECT'); log('unwrapped')
sc=bpy.context.scene; sc.render.engine='CYCLES'; sc.cycles.samples=1; sc.cycles.use_denoising=False
# the metallic term would blacken a diffuse-colour bake: bake the raw base colour through emission
mat=hi.data.materials[0]; nt=mat.node_tree
bsdf=next(x for x in nt.nodes if x.type=='BSDF_PRINCIPLED'); outn=next(x for x in nt.nodes if x.type=='OUTPUT_MATERIAL')
em=nt.nodes.new('ShaderNodeEmission'); link=bsdf.inputs['Base Color'].links[0].from_socket
lm=bpy.data.materials.new('M_Char_Courier'); lm.use_nodes=True; low.data.materials.clear(); low.data.materials.append(lm); lt=lm.node_tree
def bake(kind,name,cs):
    img=bpy.data.images.new(name,TEX,TEX,alpha=False); img.colorspace_settings.name=cs
    node=lt.nodes.new('ShaderNodeTexImage'); node.image=img; node.select=True; lt.nodes.active=node
    bpy.ops.object.select_all(action='DESELECT'); hi.select_set(True); low.select_set(True); bpy.context.view_layer.objects.active=low
    bpy.ops.object.bake(type=kind,use_selected_to_active=True,cage_extrusion=.012,max_ray_distance=.03,margin=8,normal_space='TANGENT')
    img.filepath_raw=f'{out}/{name}.png'; img.file_format='PNG'; img.save(); log('baked',name); return node
n_n=bake('NORMAL','T_Char_Courier_Normal','Non-Color')
nt.links.new(link,em.inputs['Color']); nt.links.new(em.outputs[0],outn.inputs['Surface'])
n_c=bake('EMIT','T_Char_Courier_BaseColor','sRGB')
b=next(x for x in lt.nodes if x.type=='BSDF_PRINCIPLED'); b.inputs['Roughness'].default_value=.85
lt.links.new(n_c.outputs['Color'],b.inputs['Base Color'])
nm=lt.nodes.new('ShaderNodeNormalMap'); lt.links.new(n_n.outputs['Color'],nm.inputs['Color']); lt.links.new(nm.outputs[0],b.inputs['Normal'])
bpy.data.objects.remove(hi); bpy.ops.outliner.orphans_purge(do_recursive=True)
bpy.ops.file.pack_all(); bpy.ops.wm.save_as_mainfile(filepath=f'{out}/courier_mesh.blend'); log('saved')
