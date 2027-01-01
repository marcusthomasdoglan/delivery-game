# Turns the light Tripo models (GLB) into the files of the game.
# blender -b --factory-startup -P house_models.py -- <folder with GLBs> <Assets/Game/Art/Environment/Houses> [colour or post...]
# <colour>.fbx holds the house (front towards Unity +Z, metres, pivot on the ground below its middle) and "<colour>_solid", a simple shape to bump into.
# Measures go to houses.json next to this script, in Unity's directions: x right, y up, z ahead. HouseSetup.cs reads them.
import bpy, sys, math, mathutils, os, json
import numpy as np
from mathutils import Vector

# Read off a straight front view of 480 x 480 pixels that shows 1.1 model units: the middle of the door (from the left and top), its height,
# then how high the door is in the game in metres, and how much of the whole height goes into the ground.
HOUSES={
 'Red':('a1-house-red',277,397,70,2.5,.0),
 'Green':('a1-house-green',232,302,98,2.7,.035),
 'Blue':('a1-house-blue',299,247,165,3.0,.01),
 'Yellow':('a1-house-yellow',247,388,112,2.7,.01),
 'White':('a1-house-white',240,345,122,2.7,.01),
 'Black':('m1-house-black',218,393,115,2.8,.02),
 'Orange':('m1-house-orange',241,322,113,2.7,.04),
 'Purple':('a1-house-purple',232,414,76,2.5,.02),
 'Pink':('a1-house-pink',247,394,100,2.6,.03),
 'Brown':('m1-house-brown',217,402,108,2.8,.02),
 'Gray':('m1-house-gray',272,373,108,2.8,.05),
 'Golden':('a1-house-golden',233,317,128,2.9,.01),
 'Turquoise':('a1-house-turquoise',224,372,140,2.9,.03),
 'Silver':('a1-house-silver',192,368,88,2.6,.035),
 'Copper':('a1-house-copper',246,385,145,2.8,.02),
 'Olive':('a1-house-olive',142,372,112,2.6,.02),
}
# Windows that shine at night, in the same pixels: middle x, y, width, height, and how (see shine).
WINDOWS={
 'Red':[(277,123,24,32),(275,222,24,30),(281,306,26,24)], 'Green':[(147,274,24,28),(323,274,24,28)], 'Blue':[(182,211,40,76,'open')], 'Yellow':[(243,233,62,18)],
 'White':[(156,255,50,56),(324,255,54,56)], 'Black':[(212,308,26,24),(258,315,26,20)], 'Purple':[(224,105,15,17),(304,206,15,17),(162,263,15,17)],
 'Pink':[(236,145,14,20),(240,243,28,32)], 'Brown':[(262,160,34,40),(210,158,16,22)], 'Gray':[(281,215,48,44)], 'Golden':[(140,293,10,60),(324,294,18,60)],
 'Turquoise':[(185,242,32,32),(270,242,32,32)], 'Silver':[(207,299,24,24),(246,299,24,24),(284,300,22,26,'behind')], 'Copper':[(241,227,74,74)], 'Olive':[(262,344,40,44)],
}
# What shines in them (see shine).
PANES={'White':'bars','Olive':'bars','Black':'bright'}
# Posts beside the doors, from a view of 640 x 640 pixels: height in metres, middle of the foot, the plank (middle, width, height, tilt in degrees), the lantern glass.
POSTS={
 'signpost-a':('l1-prop-signpost-a',2.35,(250,590),(279,229,250,140,8),(460,182,34,46)),
 'signpost-b':('l1-prop-signpost-b',2.45,(295,590),(294,307,180,92,-5),(424,285,44,50)),
}

args=sys.argv[sys.argv.index('--')+1:]; source,out=args[0],args[1]; only=args[2:]; here=os.path.dirname(os.path.abspath(__file__)); measures=os.path.join(here,'houses.json')

def load(name):
    bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.gltf(filepath=os.path.join(source,'lp-'+name+'.glb'))
    parts=[o for o in bpy.data.objects if o.type=='MESH']; o=parts[0]; bpy.context.view_layer.objects.active=o
    for e in parts: e.select_set(True)
    if len(parts)>1: bpy.ops.object.join()
    o.parent=None; o.data.transform(o.matrix_world); o.matrix_world=mathutils.Matrix.Identity(4)
    for e in list(bpy.data.objects):
        if e!=o: bpy.data.objects.remove(e)
    for s in o.data.polygons: s.use_smooth=True
    return o,np.array([tuple(v.co) for v in o.data.vertices])
def images(o):
    bsdf=[n for n in o.data.materials[0].node_tree.nodes if n.type=='BSDF_PRINCIPLED'][0]
    def find(socket):
        n=bsdf.inputs[socket].links[0].from_node if bsdf.inputs[socket].links else None
        while n is not None and n.type!='TEX_IMAGE': n=next((l.from_node for i in n.inputs for l in i.links if l.from_node.type in ('TEX_IMAGE','NORMAL_MAP','SEPARATE_COLOR','MIX')),None)
        return n.image if n else None
    return find('Base Color'),find('Normal')
def save(image,name,size,quality):
    if image.size[0]!=size: image.scale(size,size)
    image.file_format='JPEG'; image.filepath_raw=os.path.join(out,name); image.save(filepath=os.path.join(out,name),quality=quality)
# Lamp light behind the windows. Every spot of the texture that lies inside a window of the front view gets its own light: bright in the
# middle and low, dim and orange at the edges. Glass is what is darker than its frame there ('dark'), all of it with a cross of bars
# ('bars'), what is brighter than the rest ('bright', the eyes of the black house), or simply all of it ('all').
def shine(o,base,rects,point,kind,name):
    side=1024; lit=np.zeros((side,side),dtype=np.float32); bw,bh=base.size; tex=np.empty(bw*bh*4,dtype=np.float32); base.pixels.foreach_get(tex); tex=tex.reshape(bh,bw,4); tex=tex[...,0]*.3+tex[...,1]*.6+tex[...,2]*.1
    bpy.context.view_layer.update(); o.data.calc_loop_triangles(); tri=o.data.loop_triangles; n=len(tri); vi=np.empty(n*3,int); li=np.empty(n*3,int); tri.foreach_get('vertices',vi); tri.foreach_get('loops',li)
    co=np.empty(len(o.data.vertices)*3); o.data.vertices.foreach_get('co',co); uv=np.empty(len(o.data.loops)*2); o.data.uv_layers.active.data.foreach_get('uv',uv)
    P=co.reshape(-1,3)[vi].reshape(n,3,3); T=uv.reshape(-1,2)[li].reshape(n,3,2)*side
    p0=np.array(point(0,0)); px=np.array(point(1,0))-p0; py=np.array(point(0,1))-p0; X=(P-p0)@px/(px@px); Y=(P-p0)@py/(py@py); facing=np.cross(P[:,1]-P[:,0],P[:,2]-P[:,0])[:,1]
    deep=0
    for x,y,w,h,*how in rects:
        depth=[]
        for a in range(14):
            for b in range(14):
                hit,at,_,_=o.ray_cast(point(x+((a+.5)/14-.5)*w,y+((b+.5)/14-.5)*h),Vector((0,1,0)))
                if hit: depth.append(at.y)
        if not depth: print('WARN no window',name,x,y); continue
        # 'open': no glass, the room behind it shines. 'behind': something hangs in front, so look as deep as the window before.
        depth=deep if 'behind' in how else float(np.median(depth)); deep=depth; room=3. if 'open' in how else .45; near=(X.min(1)<x+w/2)&(X.max(1)>x-w/2)&(Y.min(1)<y+h/2)&(Y.max(1)>y-h/2)&(facing<0)&(P[:,:,1].mean(1)>depth-.45)&(P[:,:,1].mean(1)<depth+room); spots=[]
        for t in np.nonzero(near)[0]:
            A,B,C=T[t]; lo=np.maximum(np.floor(T[t].min(0))-1,0).astype(int); hi=np.minimum(np.ceil(T[t].max(0))+1,side-1).astype(int); d=(B[0]-A[0])*(C[1]-A[1])-(C[0]-A[0])*(B[1]-A[1])
            if abs(d)<1e-6 or (hi<lo).any(): continue
            gx,gy=np.meshgrid(np.arange(lo[0],hi[0]+1),np.arange(lo[1],hi[1]+1)); qx,qy=gx+.5-A[0],gy+.5-A[1]; v=(qx*(C[1]-A[1])-(C[0]-A[0])*qy)/d; c=((B[0]-A[0])*qy-qx*(B[1]-A[1]))/d; rim=.8*np.sqrt(((T[t]-T[t].mean(0))**2).sum(1).max())/abs(d)
            inside=(v>-rim)&(c>-rim)&(v+c<1+rim)
            if not inside.any(): continue
            v,c,gx,gy=v[inside],c[inside],gx[inside],gy[inside]; at=P[t][0]+v[:,None]*(P[t][1]-P[t][0])+c[:,None]*(P[t][2]-P[t][0]); u=((at-p0)@px/(px@px)-x)/(w/2); k=((at-p0)@py/(py@py)-y)/(h/2); ok=(abs(u)<1)&(abs(k)<1)&(at[:,1]>depth-.4)&(at[:,1]<depth+room)
            if ok.any(): spots.append(np.stack([gx[ok],gy[ok],u[ok],k[ok]],1))
        if not spots: print('WARN dark window',name,x,y); continue
        s=np.concatenate(spots); gx,gy=s[:,0].astype(int),s[:,1].astype(int); u,k=s[:,2],s[:,3]; l=tex[np.minimum((gy+.5)*bh/side,bh-1).astype(int),np.minimum((gx+.5)*bw/side,bw-1).astype(int)]
        glass=np.ones(len(l))
        if kind in ('dark','bright'): # The brightness that parts the glass from its frame best (Otsu).
            best,cut=-1,.2
            for q in np.linspace(np.percentile(l,3),np.percentile(l,97),40):
                m=l<q; r=m.mean()
                if .04<r<.96:
                    e=r*(1-r)*(l[m].mean()-l[~m].mean())**2
                    if e>best: best,cut=e,q
            glass=np.clip(.5+(cut-l)/.05,0,1) if kind=='dark' else np.clip(.5+(l-cut)/.05,0,1)
        if kind=='bars': glass=np.clip((abs(u)-.05)/.04,0,1)*np.clip((abs(k+.1)-.045*w/h)/.04,0,1)*np.clip((.97-np.maximum(abs(u),abs(k)))/.05,0,1)
        lamp=.16+.84*np.exp(-1.7*(u*u+(k-.25)**2)); np.maximum.at(lit,(gy,gx),(glass*lamp).astype(np.float32)); print('INFO window',name,x,y,'spots',len(l),'glass',round(float(glass.mean()),2))
    e=bpy.data.images.new('e',side,side); al=np.ones((side,side,4),dtype=np.float32); al[...,:3]=lit[...,None]; e.pixels.foreach_set(al.ravel()); save(e,name,side,92); return float(lit.mean())
def export(objects,name):
    for e in bpy.data.objects: e.select_set(e in objects)
    bpy.ops.export_scene.fbx(filepath=os.path.join(out,name),use_selection=True,object_types={'MESH'},axis_forward='-Z',axis_up='Y',apply_unit_scale=True,apply_scale_options='FBX_SCALE_ALL',bake_space_transform=True,mesh_smooth_type='FACE',add_leaf_bones=False,path_mode='STRIP')
def unity(v): return [round(-v.x,3),round(v.z,3),round(-v.y,3)]
def plain(o): o.data.materials.clear(); o.data.materials.append(bpy.data.materials.new('House'))

def house(colour):
    name,dx,dy,dh,metres,sink=HOUSES[colour]; o,p=load(name); lo,hi=p.min(0),p.max(0); mid=(lo+hi)/2; unit=1.1/480; scale=metres/(dh*unit)
    # In the picture right is +Y and up is +Z; the front is +X.
    y=mid[1]+(dx-240)*unit; z=mid[2]-(dy-240)*unit; bpy.context.view_layer.update(); hits=[]
    for a in (-.2,0,.2):
        for b in (-.25,0,.25):
            ok,at,_,_=o.ray_cast(Vector((4,y+a*dh*unit,z+b*dh*unit)),Vector((-1,0,0)))
            if ok: hits.append(at.x)
    front=float(np.median(hits)); ground=lo[2]+sink*(hi[2]-lo[2])
    # The lowest step or stone in front of the door.
    strip=p[(abs(p[:,1]-y)<dh*unit*.5)&(p[:,0]>front-.02)&(p[:,2]>ground+.012)]; reach=max(front,float(strip[:,0].max()) if len(strip) else front)
    m=mathutils.Matrix.Scale(scale,4)@mathutils.Matrix.Rotation(math.radians(-90),4,'Z')@mathutils.Matrix.Translation((-mid[0],-mid[1],-ground))
    o.data.transform(m); o.data.update(); o.name=o.data.name=colour; door=m@Vector((front,y,z)); step=m@Vector((reach,y,z)); q=np.array([tuple(v.co) for v in o.data.vertices])
    base,normal=images(o); low=colour.lower(); glow=0
    if colour in WINDOWS: glow=shine(o,base,WINDOWS[colour],lambda x,y:m@Vector((4,mid[1]+(x-240)*unit,mid[2]-(y-240)*unit)),PANES.get(colour,'dark'),low+'_e.jpg')
    save(base,low+'.jpg',1024,88); save(normal,low+'_n.jpg',1024,90)
    # What players bump into: closed up, without leaves, and simple.
    c=o.copy(); c.data=o.data.copy(); c.name=colour+'_solid'; bpy.context.scene.collection.objects.link(c); c.data.materials.clear()
    v=c.modifiers.new('v','REMESH'); v.mode='VOXEL'; v.voxel_size=.13; d=c.modifiers.new('d','DECIMATE'); dg=bpy.context.evaluated_depsgraph_get(); d.ratio=min(1,700/max(1,len(c.evaluated_get(dg).data.polygons))); dg=bpy.context.evaluated_depsgraph_get()
    solid=bpy.data.meshes.new_from_object(c.evaluated_get(dg)); solid.name=colour+'_solid'; c.modifiers.clear(); c.data=solid; plain(o); export([o,c],low+'.fbx')
    # A plain block inside the walls: what most of the walls at chest height lie in.
    cv=np.array([tuple(v.co) for v in solid.vertices]); cv=cv[(cv[:,2]>.5)&(cv[:,2]<2.1)]; x0,x1=np.percentile(cv[:,0],[14,86]); y0,y1=np.percentile(cv[:,1],[14,86]); y0=max(y0,door.y+.15)
    size=lambda a: round(float(q[:,a].max()-q[:,a].min()),2)
    return dict(colour=colour,width=size(0),depth=size(1),height=round(float(q[:,2].max()),2),doorHeight=metres,door=unity(door),step=unity(step)[2],core=[round(float(n),2) for n in (-x1,-x0,-y1,-y0)],glow=round(glow,4),
        middle=unity(Vector(q.mean(0).tolist())),triangles=len(o.data.polygons),solidTriangles=len(solid.polygons))
def post(name):
    source_,height,foot,plank,glass=POSTS[name]; o,p=load(source_); lo,hi=p.min(0),p.max(0); mid=(lo+hi)/2; unit=1.1/640; scale=height/(hi[2]-lo[2])
    at=lambda x,y,depth=4: Vector((depth,mid[1]+(x-320)*unit,mid[2]-(y-320)*unit)); foot_=at(*foot)
    m=mathutils.Matrix.Scale(scale,4)@mathutils.Matrix.Rotation(math.radians(-90),4,'Z')@mathutils.Matrix.Translation((-mid[0],-foot_.y,-lo[2]-.02))
    o.data.transform(m); o.data.update(); o.name=o.data.name=name; bpy.context.view_layer.update(); ray=lambda x,y:m@at(x,y)
    def surface(x,y,w,h): # The foremost point of what is there.
        z=[]
        for a in range(7):
            for b in range(7):
                ok,hit,_,_=o.ray_cast(ray(x+(a/6-.5)*w,y+(b/6-.5)*h),Vector((0,1,0)))
                if ok: z.append(hit.y)
        v=ray(x,y); v.y=float(np.percentile(z,12)); return v
    base,normal=images(o); board=surface(plank[0],plank[1],plank[2]*.7,plank[3]*.7); lamp=surface(glass[0],glass[1],glass[2],glass[3])
    shine(o,base,[glass],ray,'all',name+'_e.jpg'); save(base,name+'.jpg',1024,88); save(normal,name+'_n.jpg',1024,90); plain(o); export([o],name+'.fbx'); q=np.array([tuple(v.co) for v in o.data.vertices])
    return dict(name=name,height=height,board=unity(board),boardSize=[round(plank[2]*unit*scale,2),round(plank[3]*unit*scale,2)],tilt=plank[4],lamp=unity(lamp),middle=unity(Vector(q.mean(0).tolist())),triangles=len(o.data.polygons))

known=json.load(open(measures)) if os.path.exists(measures) else dict(houses=[],posts=[])
for key,table,make,name in (('houses',HOUSES,house,'colour'),('posts',POSTS,post,'name')):
    for k in table:
        if only and k not in only: continue
        new=make(k); known[key]=[e for e in known[key] if e[name]!=k]+[new]; print('INFO',json.dumps(new))
    known[key].sort(key=lambda e:list(table).index(e[name]))
with open(measures,'w',newline='\n') as f: f.write('{"houses":[\n'+',\n'.join(json.dumps(e) for e in known['houses'])+'\n],"posts":[\n'+',\n'.join(json.dumps(e) for e in known['posts'])+'\n]}\n')
