"""courier_mesh.blend -> Humanoid skeleton, weights, Idle/Walk/Run/Carry clips, FBX.
blender -b --factory-startup -P 02_rig_animate.py -- <courier_mesh.blend> <out.blend> <out.fbx>"""
import bpy, sys, math, numpy as np
from mathutils import Vector as V, Matrix, Quaternion as Q
src,outb,outf=sys.argv[sys.argv.index('--')+1:][:3]
bpy.ops.wm.open_mainfile(filepath=src)
sc=bpy.context.scene; sc.render.fps=30; body=bpy.data.objects['SK_Courier']; me=body.data
co=np.empty(len(me.vertices)*3,'f'); me.vertices.foreach_get('co',co); co=co.reshape(-1,3)
def arm_at(x):
    s=co[(abs(co[:,0]-x)<.015)&(co[:,2]>.5)&(co[:,2]<.8)]; return (s.min(0)+s.max(0))/2
Y=.065
def side(s):
    e,w,t=arm_at(s*.40),arm_at(s*.53),arm_at(s*.63)
    sh=V((s*.215,Y,.685))
    return {'Shoulder':(V((s*.06,Y,.70)),sh),'UpperArm':(sh,V((s*.40,e[1],e[2]))),'LowerArm':(V((s*.40,e[1],e[2])),V((s*.53,w[1],w[2]))),'Hand':(V((s*.53,w[1],w[2])),V((s*.63,t[1],t[2]))),
            'UpperLeg':(V((s*.115,Y,.30)),V((s*.115,Y-.008,.18))),'LowerLeg':(V((s*.115,Y-.008,.18)),V((s*.115,Y+.01,.075))),'Foot':(V((s*.115,Y+.01,.075)),V((s*.125,-.06,.02)))}
B={'Hips':(V((0,Y,.31)),V((0,Y,.42)),None),'Spine':(V((0,Y,.42)),V((0,Y,.56)),'Hips'),'Chest':(V((0,Y,.56)),V((0,Y,.73)),'Spine'),
   'Neck':(V((0,Y,.73)),V((0,Y-.01,.79)),'Chest'),'Head':(V((0,Y-.01,.79)),V((0,Y-.01,1.34)),'Neck')}
par={'Shoulder':'Chest','UpperArm':'Shoulder','LowerArm':'UpperArm','Hand':'LowerArm','UpperLeg':'Hips','LowerLeg':'UpperLeg','Foot':'LowerLeg'}
for n,s in (('Left',1),('Right',-1)):
    for k,(h,t) in side(s).items(): B[n+k]=(h,t,par[k] if par[k] in B else n+par[k])
ad=bpy.data.armatures.new('Courier_Rig'); rig=bpy.data.objects.new('Courier_Rig',ad); sc.collection.objects.link(rig)
bpy.context.view_layer.objects.active=rig; rig.select_set(True); bpy.ops.object.mode_set(mode='EDIT')
for n,(h,t,p) in B.items():
    b=ad.edit_bones.new(n); b.head,b.tail=h,t
    if p: b.parent=ad.edit_bones[p]
bpy.ops.object.mode_set(mode='OBJECT')
bpy.ops.object.select_all(action='DESELECT'); body.select_set(True); rig.select_set(True); bpy.context.view_layer.objects.active=rig
bpy.ops.object.parent_set(type='ARMATURE_AUTO')
# --- weights: start from bone heat, then make the parts that must stay solid solid
names=list(B); G={g.index:names.index(g.name) for g in body.vertex_groups}
Wt=np.zeros((len(co),len(names)),'f')
for v in me.vertices:
    for g in v.groups: Wt[v.index,G[g.group]]=g.weight
empty=Wt.sum(1)<1e-4; print('RIG vertices without heat weight:',int(empty.sum()),'of',len(co))
if empty.any():                                   # nearest weighted vertex
    from mathutils.kdtree import KDTree
    ok=np.where(~empty)[0]; kd=KDTree(len(ok)); [kd.insert(co[i],int(i)) for i in ok]; kd.balance()
    for i in np.where(empty)[0]: Wt[i]=Wt[kd.find(co[i])[1]]
def ss(a,b,x): t=np.clip((x-a)/(b-a),0,1); return t*t*(3-2*t)
ix=names.index
def push(mask,bone):
    global Wt; one=np.zeros(len(names),'f'); one[ix(bone)]=1; m=mask[:,None]; Wt=Wt/np.maximum(Wt.sum(1,keepdims=True),1e-6); Wt=Wt*(1-m)+one*m
x,y,z=co.T; ax=abs(x)
for s,n in ((1,'Left'),(-1,'Right')):             # nothing on the belly follows an arm
    inner=1-ss(.20,.27,x*s)
    for k in ('UpperArm','LowerArm','Hand'): Wt[:,ix(n+k)]*=1-inner*1.0 if k!='UpperArm' else 1-inner
    low=(1-ss(.50,.58,z))
    for k in ('Shoulder','UpperArm','LowerArm','Hand'): Wt[:,ix(n+k)]*=1-low
Wt[Wt.sum(1)<1e-4,ix('Spine')]=1
legs=[ix(n+k) for n in ('Left','Right') for k in ('UpperLeg','LowerLeg','Foot')]
keep=(1-ss(.215,.315,z))*(1-ss(.225,.25,-x)*ss(.17,.2,z))      # legs move the shorts, never the shirt or the bag
lost=(Wt[:,legs]*(1-keep)[:,None]).sum(1); Wt[:,legs]*=keep[:,None]; Wt[:,ix('Hips')]+=lost
push(ss(.80,.86,z),'Head')
push(ss(.255,.285,-x)*(1-ss(.48,.54,z))*ss(.17,.19,z),'Hips')   # the bag hangs from the hips
nb=np.array([e.vertices[:] for e in me.edges]); 
for _ in range(3):                                # soften the borders
    a=Wt.copy(); c=np.ones(len(co))
    np.add.at(a,nb[:,0],Wt[nb[:,1]]); np.add.at(a,nb[:,1],Wt[nb[:,0]]); np.add.at(c,nb[:,0],1); np.add.at(c,nb[:,1],1); Wt=a/c[:,None]
top=np.sort(Wt,1)[:,-4][:,None]; Wt=np.where(Wt>=top,Wt,0); Wt/=Wt.sum(1,keepdims=True)
body.vertex_groups.clear()
for j,n in enumerate(names):
    g=body.vertex_groups.new(name=n)
    for i in np.where(Wt[:,j]>.002)[0]: g.add([int(i)],float(Wt[i,j]),'REPLACE')
# --- animation. Rotations are given around the body's axes: X+ = lean/kick back, Y+ = left arm down, Z = turn
R=lambda a,d: Q({'x':(1,0,0),'y':(0,1,0),'z':(0,0,1)}[a],math.radians(d))
rest={n:ad.bones[n].matrix_local.to_quaternion() for n in names}
def put(n,q): rig.pose.bones[n].rotation_mode='QUATERNION'; rig.pose.bones[n].rotation_quaternion=rest[n].inverted()@q@rest[n]
def aim(n,d): put(n,(B[n][1]-B[n][0]).normalized().rotation_difference(V(d).normalized()))
def reset():
    for n in names: put(n,Q())
    rig.pose.bones['Hips'].location=(0,0,0)
def arms(down,swing=0,bend=12):
    for n,s in (('Left',1),('Right',-1)):
        put(n+'Shoulder',R('y',s*8)); put(n+'UpperArm',R('x',-s*swing)@R('y',s*(down-8))); put(n+'LowerArm',R('z',-s*bend))
def gait(p,leg,knee,swing,down,bend,lean,waddle,hop):
    a=2*math.pi*p
    for n,s in (('Left',1),('Right',-1)):
        f=s*math.sin(a); lift=max(0,s*math.cos(a))       # f: forward, lift: the foot travelling forward
        put(n+'UpperLeg',R('x',-leg*f-leg*.35*lift)); put(n+'LowerLeg',R('x',knee*lift+6)); put(n+'Foot',R('x',-leg*.35*f))
    put('Hips',R('z',7*math.sin(a))@R('y',-waddle*math.cos(a))@R('x',lean*.4)); put('Spine',R('z',-5*math.sin(a))@R('x',lean*.6)); put('Chest',R('z',-6*math.sin(a))@R('y',waddle*.7*math.cos(a)))
    put('Head',R('z',4*math.sin(a))@R('x',-lean*.8)@R('y',waddle*.4*math.cos(a)))
    arms(down,-swing*math.sin(a),bend); return hop*abs(math.cos(a))
def idle(p,*_):
    a=2*math.pi*p; b=math.sin(a)
    put('Spine',R('x',1.2*b)); put('Chest',R('x',-1.0*b)); put('Head',R('x',2+1.2*math.sin(a-.6))@R('y',1.5*math.sin(a))); arms(55+1.6*b,0,14); return 0
def carry(p,*_):
    for n,s in (('Left',1),('Right',-1)): aim(n+'UpperArm',(s*.42,-.80,-.42)); 
    for n,s in (('Left',1),('Right',-1)): put(n+'LowerArm',R('z',-s*38))
    return 0
def ground():                                             # keep the lower foot on the floor
    bpy.context.view_layer.update(); e=body.evaluated_get(bpy.context.evaluated_depsgraph_get()); m=e.to_mesh()
    c=np.empty(len(m.vertices)*3,'f'); m.vertices.foreach_get('co',c); e.to_mesh_clear(); return float(c[2::3].min())
rig.animation_data_create()
# Unity takes the model's own pose from the first clip by name, so a T-pose comes first
for name,frames,fn,args in (('0_TPose',1,lambda p:0,()),('Idle',60,idle,()),('Walk',14,gait,(34,46,24,54,22,4,5,.012)),('Run',10,gait,(48,70,42,50,62,13,5,.05)),('Carry',10,carry,())):
    act=bpy.data.actions.new(name); act.use_fake_user=True; rig.animation_data.action=act
    for f in range(frames+1):
        reset(); hop=fn(f/frames,*args); lz=0
        if name not in ('Carry','0_TPose'): lz=hop-ground()
        rig.pose.bones['Hips'].location=rest['Hips'].inverted()@V((0,0,lz))
        for n in names:
            pb=rig.pose.bones[n]; pb.keyframe_insert('rotation_quaternion',frame=f)
        rig.pose.bones['Hips'].keyframe_insert('location',frame=f)
    act.use_frame_range=True; act.frame_start=0; act.frame_end=frames
rig.animation_data_clear(); reset(); sc.frame_set(0); bpy.context.view_layer.update()   # the file's own pose must be the T-pose
print('RIG rest hand',tuple(round(v,3) for v in rig.pose.bones['LeftHand'].head))
rig.animation_data_create()
bpy.ops.wm.save_as_mainfile(filepath=outb)
bpy.ops.object.select_all(action='DESELECT'); body.select_set(True); rig.select_set(True)
bpy.ops.export_scene.fbx(filepath=outf,use_selection=True,object_types={'ARMATURE','MESH'},apply_scale_options='FBX_SCALE_UNITS',axis_forward='-Z',axis_up='Y',
    use_mesh_modifiers=False,mesh_smooth_type='OFF',add_leaf_bones=False,primary_bone_axis='Y',secondary_bone_axis='X',armature_nodetype='NULL',
    bake_anim=True,bake_anim_use_all_actions=True,bake_anim_use_nla_strips=False,bake_anim_force_startend_keying=True,bake_anim_simplify_factor=0,path_mode='STRIP')
print('RIG done')
