import bpy as b, math, os, sys
from math import sin,cos,pi,sqrt
from mathutils import Vector
from pathlib import Path
import argparse, shutil
parser=argparse.ArgumentParser()
parser.add_argument('--variant',choices=['LongHead','ShortHead','SimpleBlob'],default='SimpleBlob')
parser.add_argument('--draft',action='store_true')
args=parser.parse_args(sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else [])
blob=args.variant=='SimpleBlob'
short=args.variant=='ShortHead'
root=Path(__file__).resolve().parent
b.ops.wm.read_factory_settings(use_empty=True)
sc=b.context.scene
sc.render.image_settings.file_format='PNG'
b.context.preferences.filepaths.save_version=0
prefix='SK_Char_Courier'
col=b.data.collections.new(prefix)
sc.collection.children.link(col)
mats={}
for name,h in zip('Skin White Eye Ink Tan Trim Mustard Shoe Sole Pearl Thread Glint Brow'.split(),'EAC58F EDE9DF FFFFFF 181526 A78450 87633B D1B56C 73664D 635A48 CFC6B4 EFC687 FFFFFF 49342B'.split()):
    m=b.data.materials.new(name)
    m.diffuse_color=[((int(h[i:i+2],16)/255+.055)/1.055)**2.4 for i in (0,2,4)]+[1]
    m.roughness=.94
    m.use_nodes=True
    bs=m.node_tree.nodes.get('Principled BSDF')
    for key,v in [('Base Color',m.diffuse_color),('Roughness',.94),('Specular IOR Level',.12)]:bs.inputs[key].default_value=v
    mats[name]=m
    if blob:
        m.roughness=bs.inputs["Roughness"].default_value=.72
        continue
    nt=m.node_tree
    def node(kind,x,y):
        a=nt.nodes.new('ShaderNode'+kind)
        a.location=(x,y)
        return a
    def link(out,inp):nt.links.new(out,inp)
    cloth=name in ('White','Mustard')
    hide=name in ('Tan','Shoe','Trim')
    m.roughness=.31 if name in ('Eye','Ink') else .58 if hide else .78 if name=='Skin' else .78
    bs.inputs['Roughness'].default_value=m.roughness
    bs.inputs['Specular IOR Level'].default_value=.19 if hide else .10
    if name=='Thread':
        bs.inputs['Emission Color'].default_value=(1,.62,.27,1)
        bs.inputs['Emission Strength'].default_value=.36
    if name=='Eye':
        bs.inputs['Emission Color'].default_value=(1,1,1,1)
        bs.inputs['Emission Strength'].default_value=.22
    if name=='Glint':
        bs.inputs['Emission Color'].default_value=(1,1,1,1)
        bs.inputs['Emission Strength'].default_value=.85
    if name=='Skin':
        bs.inputs['Subsurface Weight'].default_value=.055
        bs.inputs['Subsurface Scale'].default_value=.018
        attr=node('Attribute',-700,280)
        attr.attribute_name='Fatigue'
        shade=node('MixRGB',-420,280)
        shade.inputs[1].default_value=m.diffuse_color
        shade.inputs[2].default_value=(.24,.143,.076,1)
        link(attr.outputs['Fac'],shade.inputs[0])
        jaw=node('Attribute',-710,580)
        jaw.attribute_name='Shadow'
        blend=node('MixRGB',-180,520)
        blend.inputs[2].default_value=(.16,.14,.13,1)
        link(jaw.outputs['Fac'],blend.inputs[0])
        link(shade.outputs[0],blend.inputs[1])
        link(blend.outputs[0],bs.inputs['Base Color'])
    if cloth or hide or name=='Skin':
        coord=node('TexCoord',-1230,-150)
        bump=node('Bump',-410,-180)
        bump.inputs['Strength'].default_value=.26 if cloth else .42 if hide else .09
        bump.inputs['Distance'].default_value=.00048
        if cloth:
            bs.inputs['Sheen Weight'].default_value=.12
            weave=node('Math',-660,-180)
            weave.operation='MULTIPLY'
            for i in range(2):
                wave=node('TexWave',-950,100-440*i)
                wave.bands_direction='XZ'[i]
                wave.inputs['Scale'].default_value=124 if name=='White' else 84
                wave.inputs['Distortion'].default_value=.55
                link(coord.outputs['Object'],wave.inputs[0])
                link(wave.outputs['Fac'],weave.inputs[i])
            height=weave.outputs[0]
        else:
            grain=node('TexNoise',-800,-180)
            grain.inputs['Scale'].default_value=110 if hide else 340
            link(coord.outputs['Object'],grain.inputs[0])
            height=grain.outputs['Fac']
        if hide or cloth:
            wear=node('Attribute',-1100,530)
            wear.attribute_name='Wear'
            noise=node('TexNoise',-1100,850)
            noise.inputs['Scale'].default_value=72 if hide else 17
            link(coord.outputs['Object'],noise.inputs[0])
            amount=node('Math',-780,610)
            amount.operation='MULTIPLY'
            link(wear.outputs['Fac'],amount.inputs[0])
            link(noise.outputs['Fac'],amount.inputs[1])
            tint=node('MixRGB',-440,590)
            tint.inputs[1].default_value=m.diffuse_color
            tint.inputs[2].default_value=(.13,.075,.036,1)
            link(amount.outputs[0],tint.inputs[0])
            link(tint.outputs[0],bs.inputs['Base Color'])
        link(height,bump.inputs['Height'])
        link(bump.outputs[0],bs.inputs['Normal'])
parts={}
def mesh(group,mat,v,f,sub=0):
    me=b.data.meshes.new(group)
    me.from_pydata(v,[],f)
    me.materials.append(mats[mat])
    o=b.data.objects.new(group,me)
    col.objects.link(o)
    parts.setdefault(group,[]).append(o)
    if sub:
        mod=o.modifiers.new('Tailoring','SUBSURF')
        mod.levels=sub
        deps=b.context.evaluated_depsgraph_get()
        o.data=b.data.meshes.new_from_object(o.evaluated_get(deps))
        o.modifiers.clear()
        b.data.meshes.remove(me)
    return o
def power(x,p):return math.copysign(abs(x)**p,x)
def loft(g,m,rows,n=24,p=1,trans=lambda x,y,z:(x,y,z),sub=0):
    v=[];f=[]
    for j,(z,x,y,w,d) in enumerate(rows):
        for i in range(n):
            a=2*pi*i/n
            v.append(trans(x+w*power(cos(a),p),y+d*power(sin(a),p),z))
            k=j*n+i;l=j*n+(i+1)%n
            if j:f.append((k-n,l-n,l,k))
    f.extend([tuple(reversed(range(n))),tuple(range(len(v)-n,len(v)))])
    return mesh(g,m,v,f,sub)
def oval(g,m,x,y,z,w,d,h,n=20,r=12,turn=0):
    def tr(u,v,t):return x+u*cos(turn)-v*sin(turn),y+v*cos(turn)+u*sin(turn),z+t
    loft(g,m,[(h*sin(a),0,0,w*cos(a),d*cos(a)) for a in [pi*(i/r-.5) for i in range(1,r)]],n,trans=tr)
B='Body';S='Shirt';C='Cap';A='Bag'
def rings(g,m,profile,n=24,p=1,sub=0):
    return loft(g,m,[(z,0,y,w,d) for z,w,d,y in profile],n,p,sub=sub)
from mathutils.bvhtree import BVHTree
def tree(o):
    return BVHTree.FromPolygons([p.co for p in o.data.vertices],[p.vertices[:] for p in o.data.polygons])
if blob:
    # Millimetres. Profiles run from the bottom up.
    arms=[]
    face_profile=[(890,44,48,-27),(895,83,87,-27),(912,129,128,-27),
     (938,166,159,-27),(975,193,183,-27),(1020,210,199,-27),
     (1070,218,206,-27),(1120,220,208,-27),(1170,217,205,-27),
     (1220,202,191,-27),(1260,168,159,-27),(1290,103,98,-27)]
    rings(B,'Skin',face_profile,36)
    head=parts[B][:]
    rings(C,'White',[(1173,212,203,-27),(1176,228,220,-27),(1185,234,225,-27),
     (1206,234,225,-27),(1245,224,215,-27),(1281,201,194,-27),(1311,165,160,-27),
     (1332,119,116,-27),(1345,69,67,-27),(1350,22,22,-27)],36)
    loft(C,'White',[(z,0,-209,w,d) for z,w,d in [(1180,187,132),(1183,201,144),
     (1191,204,147),(1198,199,142),(1201,184,129)]],32,.81,
     lambda x,y,z:(x,y,z-24*(x/204)**2+.055*(y+210)))
    def radius(rows,z):
        for (a,w,d,y),(b1,W,D,Y) in zip(rows,rows[1:]):
            if a<=z<=b1:
                t=(z-a)/(b1-a)
                return w+t*(W-w),d+t*(D-d),y+t*(Y-y)
        raise ValueError(z)
    def front(rows,x,z):
        w,d,y=radius(rows,z)
        return y-d*sqrt(1-(x/w)**2)
    def mark(g,m,x,z,w,h,depth,offset=0,slope=0,lid=False):
        def project(u,v,t):
            X=x+u
            Z=z+u*slope+(t*.11 if lid and t>0 else t)
            return X,front(face_profile,X,Z)+v-offset,Z
        loft(g,m,[(h*sin(a),0,0,w*cos(a),depth*cos(a)) for a in
             [pi*(i/10-.5) for i in range(1,10)]],16,trans=project)
    for s in (-1,1):
        mark('Eyes','Eye',s*81,1089,50,43,10,lid=True)
        mark('Eyes','Ink',s*74,1088,16,29,5,9,lid=True)
        mark('Brows','Brow',s*83,1128,52,8,6,1,-s*.093)
    mark(B,'Ink',0,977,25,7,6)
    head.append(parts[B][-1])
    torso=[(310,308,283,-22),(313,341,315,-22),(324,365,337,-22),
     (355,387,358,-22),(402,401,375,-22),(469,406,383,-22),
     (540,399,378,-21),(606,381,360,-17),(676,352,329,-12),
     (749,316,289,-7),(812,281,246,-2),(851,244,208,0),
     (880,193,165,0),(900,129,112,0),(907,66,60,0)]
    rings(S,'White',torso,40)
    for s in (-1,1):
        # Rounded collar leaves follow the upper chest.
        loft(S,'White',[(z,s*x,0,w,d) for z,x,w,d in
            [(793,86,5,4),(799,86,13,9),(846,78,70,12),(861,76,70,12),
             (886,58,54,11),(893,52,45,6)]],16,.55,
             lambda x,y,z:(x,front(torso,x,z)+y-5,z))
        arms.append(loft(S,'White',[(t,0,0,r,r) for t,r in
            [(204,65),(242,101),(293,111),(345,108),(405,101),(421,97),(425,88)]],
            24,trans=lambda u,v,t:(s*t,v,750+u)))
        arms.append(loft(B,'Skin',[(t,0,0,r,r*.94) for t,r in
            [(368,74),(419,87),(470,88),(521,82),(585,67),(615,62),
             (643,66),(679,69),(710,63),(734,49),(749,29),(754,10)]],
            20,trans=lambda u,v,t:(s*t,v,750+u)))
        oval(B,'Skin',s*646,-58,750,54,31,33,16,10,-s*.56)
        arms.append(parts[B][-1])
        oval(B,'Skin',s*202,0,165,96,104,103,20,12)
        loft('Shorts','Mustard',[(z,s*x,0,w,d) for z,x,w,d in
            [(190,191,147,171),(193,191,166,191),(207,191,175,201),
             (240,187,179,211),(292,177,175,224),(342,169,169,219)]],24,.8)
        loft('Shoes','Shoe',[(z,s*(210-y*.12),y,w,d) for z,y,w,d in
            [(0,-53,108,147),(5,-53,120,159),(21,-53,126,165),(53,-53,125,164),
             (78,-46,118,153),(100,-22,108,129),(114,-6,99,112),(119,-4,82,91)]],24,.78)
    rings('Shorts','Mustard',[(223,102,132,0),(237,189,190,0),(269,288,248,-8),
     (309,342,302,-18),(343,356,325,-20),(365,327,303,-20)],32)
    # Drape the strap across the actual shoulder and sleeve surfaces.
    surfaces=[tree(o) for o in [parts[S][0],arms[3]]]
    def strap_point(angle,u):
        direction=Vector((0,-cos(angle),sin(angle)))
        origin=Vector((247+u+52*max(0,cos(angle))**3,0,502))
        hits=[tr.ray_cast(origin+direction*700,-direction) for tr in surfaces]
        return origin+direction*(700-min(h[3] for h in hits if h[0])+12+26*max(0,-sin(angle)*5)**2)
    path=[]
    for j in range(53):
        angle=-.22+j*(pi+.22)/52
        path.append([strap_point(angle,u) for u in (-32,-29,0,29,32)])
    for j in range(1,29):
        t=j/28
        a=math.acos(247/406)*(1-t)-.64*t
        row=[]
        for u in (-32,-29,0,29,32):
            z=502-69*t+u*sin(t*pi/2)
            w,d,y=radius(torso,z)
            theta=a-u/315*cos(t*pi/2)
            row.append(Vector(((w+12+26*t**12)*cos(theta),y+(d+12+26*t**12)*sin(theta),z)))
        path.append(row)
    # Ease the turn around the ribs, keeping the band on the belly.
    for i in range(5):
        a,bend,c=(path[j][i] for j in (45,52,62))
        for j in range(46,62):
            t=(j-45)/17
            p=a.lerp(bend,t).lerp(bend.lerp(c,t),t)
            w,d,y=radius(torso,p.z)
            scale=math.hypot(p.x/(w+12),(p.y-y)/(d+12))
            path[j][i]=Vector((p.x/scale,y+(p.y-y)/scale,p.z))
    v=[];f=[]
    for j,row in enumerate(path):
        for i,p in enumerate(row):
            along=path[min(j+1,len(path)-1)][i]-path[max(j-1,0)][i]
            normal=along.cross(row[-1]-row[0]).normalized()
            v.extend([p-normal*5,p+normal*5])
            k=len(v)-2
            if i and j:
                for q in (k,k+1):f.append((q-12,q-10,q,q-2))
            if j and i in (0,4):f.append((k-10,k-9,k+1,k))
            if i and j in (0,len(path)-1):f.append((k-2,k-1,k+1,k))
    mesh(A,'Tan',v,f)
    loft(A,'Tan',[(z,0,0,w,d) for z,w,d in [(287,111,38),(293,133,57),
     (310,146,68),(332,149,70),(460,149,70),(484,145,68),(500,132,56),(506,110,36)]],
     24,.42,lambda x,y,z:(372+.65*x-.76*y,-342+.76*x+.65*y,z))
else:
    if short:
        rings(B,'Skin',[(591,34,38,-13),(598,78,74,-11),(614,122,108,-9),(636,156,135,-5),(665,173,151,0),(703,178,157,0),(770,177,155,0),(816,158,142,0),(856,115,104,0),(874,53,50,0)],16,.88,1)

    else:
        rings(B,'Skin',[(591,52,60,-33),(599,99,109,-23),(616,138,135,-13),(643,159,148,-7),(678,168,154,-3),(723,174,157,0),(775,178,157,0),(801,176,155,0),(822,164,146,0),(847,135,119,0),(867,82,73,0),(874,32,29,0)],16,.83,1)

    for s in (-1,1):
        z=693-2*s
        oval('Eyes','Eye',s*65,-147,z,56,29,45,24 if short else 22,12,s*.19)
        # Rolled upper lid follows the sclera with a gently sloped margin.
        def lid(u,v,h):
            return s*65+u*cos(.19)-s*v*sin(.19),-147+v*cos(.19)+s*u*sin(.19),z+h-s*u*.055
        loft('Eyes','Skin',[(h,0,0,58*r,31.5*r) for h,r in
            [(13,.87),(14,.95),(17,.95),(24,.87),(33,.72),(41,.49),(46,.21)]],24,trans=lid)
        x=s*65-21
        y=-173-s*4
        oval('Eyes','Ink',x,y,z-5,17,7,16,16 if short else 12,10 if short else 9,s*.19-.21)
        oval('Eyes','Glint',x-5,y-6,z+1,2.5,1.65,2.5,8,5)
    def piping(group,material,path,n=6):
        v=[];f=[]
        for j,(pt,r) in enumerate(path):
            tangent=(path[min(j+1,len(path)-1)][0]-path[max(0,j-1)][0]).normalized()
            u=tangent.orthogonal().normalized() if not j else axis.cross(tangent).normalized()
            axis=tangent.cross(u)
            for i in range(n):
                a=2*pi*i/n
                v.append(pt+r*(u*cos(a)+axis*sin(a)))
                k=j*n+i;l=j*n+(i+1)%n
                if j:f.append((k-n,l-n,l,k))
        f.extend([tuple(range(n)),tuple(range(len(v)-n,len(v)))])
        mesh(group,material,v,f)
    # A shallow, rolled oval following the original chin surface.
    face_tree=tree(parts[B][0])
    def mouth(x,y,z):
        z+=626 if short else 649
        pt=face_tree.ray_cast(Vector((x,-300,z)),Vector((0,1,0)))[0]
        return x,pt.y+y,z
    loft(B,'Ink',[(z,0,0,(11.25 if short else 13.4)*r,(6.3 if short else 5)*r) for z,r in
                  [(1,.99),(-1.4,1),(-2,.92),(-1.4,.76),(-1.2,.4)]],32,trans=lambda x,y,z:mouth(x,z,y))
    head=parts[B][:]
    if short:
        for o in head[:1]:
            fatigue=o.data.attributes.new('Fatigue','FLOAT','POINT')
            for p,val in zip(o.data.vertices,fatigue.data):
                x,y,z=p.co
                val.value=.52*math.exp(-((abs(x)-64)/47)**2-((z-651)/16)**2-((y+138)/42)**2)
    else:
        for o in head[:1]:
            shadow=o.data.attributes.new('Shadow','FLOAT','POINT')
            for p,val in zip(o.data.vertices,shadow.data):
                x,y,z=p.co
                val.value=.55/(1+math.exp((z-660+16*math.exp(-((abs(x)-52)/34)**2))/6))/(1+math.exp((y+33)/15))
            fatigue=o.data.attributes.new('Fatigue','FLOAT','POINT')
            for p,val in zip(o.data.vertices,fatigue.data):
                x,y,z=p.co
                val.value=.68*math.exp(-((abs(x)-67)/49)**2-((z-709)/13)**2-((y+138)/42)**2)
        for s in (-1,1):
            path=[]
            for i,r in enumerate([1,8,11,12,12,11,10,8,1]):
                t=i/8
                x=s*(18+96*t)
                z=766+4*t+2*sin(pi*t)+s*1.4
                pt=face_tree.ray_cast(Vector((x,-300,z)),Vector((0,1,0)))[0]
                path.append((Vector((x*1.96,pt.y*1.8-3,490+2.54*(z-591))),r))
            piping('Brows','Brow',path,8)
    crown=rings(C,'White',[(767,163,151,0),(768,180,165,0),(779,184,169,0),(818,182,167,0),(851,174,159,2),(885,149,134,4),(910,99,90,4),(921,43,39,1),(922,15,14,0)],18,.96,1)
    shell=tree(crown)
    for i in range(6):
        a=i*pi/3
        path=[]
        for j in range(15):
            t=.07+j*.103
            ray=Vector((cos(a)*cos(t),sin(a)*cos(t),sin(t)))
            pt=shell.ray_cast(Vector((0,0,770))+ray*300,-ray)[0]
            path.append((pt,1.38))
        piping(C,'Pearl',path,4)
    oval(C,'White',0,0,923,14,14,7,16,8)
    rings(C,'White',[(763,167,152,0),(764,180,165,0),(767,183,168,0),(778,184,169,0),(781,182,167,0)],40,.96)
    # Elliptic bill with a rolled perimeter, bowed across its width and down at the tip.
    def bill(x,y,z):
        t=(-y-112)/173
        return x,y,783+z-32*(x/153)**2-11*t-26*t*t
    loft(C,'White',[(z,0,-169,155*r,119*r) for z,r in [(-7,.12),(-7,.42),(-7,.72),(-7,.94),(-6,.985),(-3,1),(3,1),(6,.985),(7,.94),(7,.72),(7,.42),(7,.12)]],36 if short else 24,.85,bill)
    def patch(g,m,grid,sub=1):
        n=len(grid[0]);v=sum(grid,[])
        f=[(k,k+1,k+n+1,k+n) for k in range(len(v)-n) if k%n!=n-1]
        mesh(g,m,v,f,sub)
    # Fit the band around the temples with a lower crown.
    apex=max(v.co.z for o in parts[C] for v in o.data.vertices)
    for o in head+parts['Eyes']+parts[C]:
        for vert in o.data.vertices:
            x,y,z=vert.co
            if short:
                lift=1244.4491-(565+2*(apex-591))
                offset=lift-18*min(1,max(0,(920-z)/115)) if o in parts[C] else 0
                vert.co=(2.34*x,1.85*y,565+2*(z-591)+offset)
            elif o in parts[C]:
                vert.co=(1.97*x,1.81*y,1244.4491+1.34*(z-apex))
            elif o in parts['Eyes']:
                s=1 if x>0 else -1
                vert.co=(s*135+1.8*(x-65*s),-263+1.43*(y+147),852+1.55*(z-693))
            else:
                vert.co=(1.96*x,1.8*y,490+2.54*(z-591))
    # Keep each portrait rigidly proportioned between jaw and button.
    button=1244.4491
    chin=565 if short else 490
    scale=(button-635)/(button-chin)
    for obj in head+parts['Eyes']+parts[C]+parts.get('Brows',[]):
        for v in obj.data.vertices:
            x,y,z=v.co
            v.co=(x*scale,y*scale,button+(z-button)*scale)
    arms=[]
    profile=[(265,185,151,-13),(265,213,174,-13),(269,224,183,-13),(281,234,192,-14),(307,249,202,-15),(341,258,210,-16),(376,259,211,-16),(421,246,202,-13),(472,223,184,-8),(510,211,166,-4),(548,202,149,0),(575,192,130,0),(596,169,105,0),(610,136,77,0),(615,108,46,0),(616,85,12,0)]
    def fold(x,y,z):
        a=math.atan2(y,x)
        f=5.8*sin((z+12*sin(3*a)+x*.04)/10)*math.exp(-((z-309)/36)**2)
        f+=4.2*sin(z/9+4*a)*math.exp(-((z-489)/32)**2)*abs(cos(a))**5
        return x+f*cos(a),y+f*sin(a),z
    rows=[]
    for l,r in zip(profile,profile[1:]):
        for t in (0,.5):
            z,w,d,y=[i+t*(j-i) for i,j in zip(l,r)]
            rows.append((z,0,y,w,d))
    # Relax the profile between control rings to soften the belly.
    for _ in range(2):
        rows=[rows[0]]+[tuple(.23*x+.54*y+.23*z for x,y,z in zip(a,c,d))
                        for a,c,d in zip(rows,rows[1:],rows[2:])]+[rows[-1]]
    loft(S,'White',rows,36,trans=fold)
    def surface(x,z,back=False):
        for a,c in zip(profile,profile[1:]):
            if a[0]<=z<=c[0] and c[0]>a[0]:
                w,d,y=[i+(j-i)*(z-a[0])/(c[0]-a[0]) for i,j in zip(a[1:],c[1:])]
                return y+(1 if back else -1)*d*sqrt(max(0,1-(x/w)**2))
        return 0
    def panel(points,offset,mat='White'):
        v=[];f=[];n=len(points)
        cx,cz=[sum(k)/n for k in zip(*points)]
        for j,(scale,h) in enumerate([(1,-2),(1,offset-2),(.97,offset),(.65,offset),(.3,offset)]):
            for i,(x,z) in enumerate(points):
                x=cx+(x-cx)*scale;z=cz+(z-cz)*scale
                v.append((x,surface(x,z)-h,z))
                k=j*n+i;l=j*n+(i+1)%n
                if j:f.append((k-n,l-n,l,k))
        f.append(tuple(range(4*n,5*n)))
        mesh(S,mat,v,f)
    panel([(-13,536),(-13,450),(12,450),(13,536)],5,'Pearl')
    for z in (465,490):oval(S,'Shoe',0,surface(0,z)-6,z,4,3,4,12,6)
    for s in (-1,1):
        panel([(s*x,z) for x,z in [(4,532),(46,566),(88,572),(98,553),(44,485),(39,486)]],17)
        start=len(parts[B])
        def arm(x,y,z):return (s*z,y,x)
        loft(S,'White',[(91,539,0,43,48),(153,548,0,66,74),(212,553,0,68,79),(248,553,0,63,73),(261,553,0,60,70),(272,553,0,64,74),(284,553,0,61,69),(296,553,0,62,70),(300,553,0,61,69),(300,553,0,52,61)],16,1,arm)
        loft(B,'Skin',[(274,553,0,55,61),(300,553,0,58,65),(321,554,0,58,64),(338,556,0,56,62),(355,558,0,54,59),(389,562,0,49,51),(433,568,0,39,38),(461,570,0,34,27),(476,570,0,30,21)],16,1,arm)
        # Palm and four continuous finger branches
        v=[];f=[]
        for x,w,d in [(445,31,25),(470,37,31),(494,46,25),(521,48,20)]:
            for a in range(10):
                t=min(a,9-a)/4
                v.append((s*x,(1 if a<5 else -1)*d*(1-.48*(2*t-1)**2),570+(2*t-1)*w))
                if x!=445 and not (x==494 and a==4):
                    k=len(v)-1;l=k+1 if a<9 else k-9
                    f.append((k-10,l-10,l,k))
        f.append(tuple(range(10)))
        for i,(length,rise) in enumerate([(68,-10),(89,-4),(96,3),(85,11)]):
            prev=[30+i,31+i,38-i,39-i]
            for t,r in [(.19,.96),(.49,1.03),(.79,1),(.94,.86),(1,.51),(1.02,.24)]:
                ring=[]
                for dz,dy in [(-1,1),(1,1),(1,-1),(-1,-1)]:
                    ring.append(len(v))
                    v.append((s*(521+t*length),dy*16*r-(18+4*i+s*3)*t*t,534+i*24+rise*t*(1.28-.28*t)+dz*15*r))
                for k in range(4):f.append((prev[k-1],prev[k],ring[k],ring[k-1]))
                prev=ring
            f.append(prev)
        previous=[14,24,25,15]
        for z,x,r in [(606,486,22),(625,505,19),(638,525,17),(642,535,10),(643,538,5)]:
            ring=[]
            for dx,dy in [(-1,1),(1,1),(1,-1),(-1,-1)]:
                ring.append(len(v));v.append((s*(x+dx*r),dy*r-8-(z-606)*.24,z-dx*r*.42))
            for j in range(4):f.append((previous[j-1],previous[j],ring[j],ring[j-1]))
            previous=ring
        f.append(previous)
        mesh(B,'Skin',v,f,1)
        arms.extend(parts[B][start:]+parts[S][-1:])
        loft(B,'Skin',[(46,s*151,0,48,53),(70,s*151,0,57,60),(94,s*150,0,69,68),(124,s*148,0,74,72),(151,s*145,0,74,71),(168,s*143,0,71,69),(185,s*140,0,67,66),(204,s*138,0,65,65)],16)
        def shoe(x,y,z):return (s*(151+x*.81-y*.586),y*.81+x*.586,z)
        loft('Shoes','Shoe',[(0,0,-31,62,95),(0,0,-31,73,111),(6,0,-31,80,118),(14,0,-31,81,120),(29,0,-31,80,117),(40,0,-27,77,108),(46,0,-16,74,96),(67,0,-3,70,78),(77,0,0,69,73),(78,0,0,62,67),(71,0,0,54,59)],9,.8,shoe,1)
    # Shared saddle seam
    v=[];f=[]
    for z,w,d in [(322,198,165),(291,217,171),(261,224,165),(243,229,153)]:
        for i in range(32):
            a=i*pi/16
            v.append((w*sin(a),-d*cos(a),z))
            k=len(v)-1;l=k+1 if i<31 else k-31
            if z!=322:f.append((k-32,l-32,l,k))
    bridge=[]
    for j in range(1,8):
        bridge.append(len(v));v.append((0,153-j*38.25,224+19*((j-4)/4)**2))
    for s in (-1,1):
        prev=[96+(s*i)%32 for i in range(17)]+bridge
        for z,x,w,d in [(221,122,114,140),(188,136,106,125),(166,143,97,111),(157,143,99,114),(154,143,95,109),(154,143,81,94)]:
            ring=[]
            for i in range(24):
                a=(i-2)*pi/12
                ring.append(len(v));v.append((s*(x+w*sin(a)), -d*cos(a),z))
            for i in range(24):f.append((prev[i-1],prev[i],ring[i],ring[i-1]))
            prev=ring
    mesh('Shorts','Mustard',v,f)
    # Shoulder webbing
    # Fit the strap against the finished polo and sleeve in tailoring coordinates.
    garment=[]
    for o in parts[S]:
        points=[]
        for v in o.data.vertices:
            x,y,z=v.co
            if o in arms:
                x=math.copysign((332+(abs(x)-180)*1.07)/1.72,x)
                y*=1.33/1.37
                z=535+(z-550)*1.12
            points.append((x,y,z))
        garment.append(BVHTree.FromPolygons(points,[p.vertices[:] for p in o.data.polygons]))
    def support(origin,direction):
        start=Vector(origin)+direction*500
        return max([0]+[500-hit[3] for tr in garment if (hit:=tr.ray_cast(start,-direction))[0] is not None])
    grid=[]
    for j in range(46):
        line=[]
        for u,clear in zip([-1,-1,-.96,-.6,-.3,0,.3,.6,.96,1,1],[3,7,9,9,9,9,9,9,9,7,3]):
            if j<8:
                t=j/8
                x=181+24*u+4*t
                z=356+174*t
                d=Vector((0,-1,0))
                origin=Vector((x,0,z))
            elif j<=29:
                # Arch over the outside of the jaw and onto the shoulder.
                a=pi*(j-8)/21
                x=185+23*sin(a)**2+24*u
                d=Vector((0,-cos(a),sin(a)))
                origin=Vector((x,0,530))
            else:
                t=(j-29)/16
                z=530-155*t-34*sin(pi*t)+u*15*sin(t*pi*.7)
                if t<=.375:
                    d=Vector((0,1,0))
                    origin=Vector((185+24*u+20*t,0,z))
                else:
                    f=(t-.375)/.625
                    a=1.03+.19*u+1.29*f-.07*u*f
                    d=Vector((sin(a),cos(a),0))
                    origin=Vector((0,0,z))
            r=support(origin,d)
            line.append(tuple(origin+d*(r+clear+2)))
        grid.append(line)
    patch(A,'Tan',grid,0)
    def case(x,y,z):
        return (213+.77*x-.638*y,-197+.638*x+.77*y,z+.16*x)
    def pouch(m,rows):loft(A,m,[(z,0,y,w,d) for z,y,w,d in rows],10,.42,case,1)
    pouch('Tan',[(274,0,53,26),(277,0,76,37),(290,0,85,42),(316,0,88,44),(394,0,88,43),(414,0,83,40),(420,0,65,31)])
    pouch('Tan',[(326,-42,49,5),(328,-42,76,9),(339,-42,86,10),(401,-40,89,11),(420,-37,87,14),(428,-19,84,29),(431,-12,75,26)])
    oval(A,'Trim',*case(0,-53,346),8,4,8,16,8,.69)
    # Follow the finished leather surfaces with short thread segments.
    def stitch(g,a,c):
        a,c=Vector(a),Vector(c)
        v=[];f=[]
        d=c-a
        u=d.orthogonal().normalized()*1.55
        w=d.normalized().cross(u)
        for t in (.12,.82):
            for i in range(4):
                v.append(a+t*d+u*cos(i*pi/2)+w*sin(i*pi/2))
                j=(i+1)%4
                f.append((i,j,j+4,i+4))
        mesh(g,'Thread',v,f)
    flap=tree(parts[A][2])
    def seam(g,points):
        for a,c in zip(points,points[1:]):
            if a is not None and c is not None:stitch(g,a,c)
    for path in [[(i,338) for i in range(-70,71,10)]]+ [[(s*74,i) for i in range(340,411,10)] for s in (-1,1)]:
        seam(A,[flap.ray_cast(Vector(case(x,-100,z)),Vector((-.638,.77,0)))[0] for x,z in path])
    for i in (2,8):
        for a,c in zip(grid,grid[1:]):
            p,q=Vector(a[i]),Vector(c[i])
            n=max(1,round((p-q).length/16))
            seam(A,[p.lerp(q,j/n) for j in range(n+1)])
    for s,o in zip((-1,1),parts['Shoes'][:]):
        tr=tree(o)
        seam('Shoes',[tr.ray_cast(Vector((151*s,-31,19)),Vector((cos(i*pi/21),sin(i*pi/21),0)))[0] for i in range(43)])
# Apply metric transform and prepare a single UV atlas
def select(obs):
    b.ops.object.select_all(action='DESELECT')
    for o in obs:o.select_set(True)
    b.context.view_layer.objects.active=obs[0]
# Record membership before joining to isolate the render-only pose.
for g,items in parts.items():
    for obj in items:
        face=obj in head or g in ('Eyes','Brows',C)
        limb=obj in arms
        if face or limb:
            vg=obj.vertex_groups.new(name='Portrait' if face else 'Reach')
            vg.add(list(range(len(obj.data.vertices))),1,'REPLACE')
        if face or blob:continue
        for vert in obj.data.vertices:
            x,y,z=vert.co
            if limb:
                sign=1 if x>0 else -1
                x=sign*(332+(abs(x)-180)*1.07)
                z=535+(z-550)*1.12
                y*=1.33
            else:
                x*=1.72
                y*=1.37
            vert.co=(x,y,z*1.15)
obs=[]
for g,items in parts.items():
    select(items);b.ops.object.join()
    o=items[0];o.name=o.data.name=prefix+'_'+g
    if not blob and g in (S,C,A,'Shorts','Shoes'):
        wear=o.data.attributes.new('Wear','FLOAT','POINT')
        for v,w in zip(o.data.vertices,wear.data):
            x,y,z=v.co
            edge={S:265,C:1020,'Shorts':157,'Shoes':12,A:310}[g]
            w.value=(.37 if g in (A,'Shoes') else .065)+(.21 if g==C else .36)*math.exp(-((z/(1 if g==C else 1.15)-edge)/25)**2)
    obs.append(o)
    print(g,sum(len(p.vertices)-2 for p in o.data.polygons))
verts=[p for o in obs for p in o.data.vertices]
lo=min(p.co.z for p in verts)
unit=1.35/(max(p.co.z for p in verts)-lo)
for p in verts:p.co=(p.co-Vector((0,0,lo)))*unit
dims=[max(p.co[i] for p in verts)-min(p.co[i] for p in verts) for i in range(3)]
print('Dimensions',dims,flush=True)
print('Variant',args.variant,flush=True)
select(obs)
b.ops.object.shade_smooth()
b.ops.object.mode_set(mode='EDIT')
b.ops.mesh.select_all(action='SELECT')
b.ops.mesh.normals_make_consistent(inside=False)
if '--draft' not in sys.argv:
    b.ops.uv.smart_project(angle_limit=.98,island_margin=.002)
    if not blob:
        # Give the continuous webbing its own straight UV strip.
        b.ops.object.mode_set(mode='OBJECT')
        bag=parts[A][0].data
        layer=bag.uv_layers.active.uv
        lengths=[0.]
        for row1,row2 in zip(grid,grid[1:]):
            lengths.append(lengths[-1]+(Vector(row1[5])-Vector(row2[5])).length)
        for loop in bag.loops:
            j,i=divmod(loop.vertex_index,11)
            if j<len(grid):
                layer[loop.index].vector=(2+[0,10,13,25,35,45,55,65,77,80,90][i]/3000,lengths[j]/3000)
        b.ops.object.mode_set(mode='EDIT')
    b.ops.uv.average_islands_scale()
    b.ops.uv.pack_islands(margin=.002,shape_method='CONVEX')
    sc.tool_settings.use_uv_select_sync=True
    b.ops.mesh.select_all(action='DESELECT')
    b.ops.mesh.select_mode(type='FACE')
    b.ops.uv.select_overlap(extend=False)
    if any(o.data.total_face_sel for o in obs):
        b.ops.uv.smart_project(angle_limit=.28,island_margin=.003)
        b.ops.mesh.select_all(action='SELECT')
        b.ops.uv.average_islands_scale()
        b.ops.uv.pack_islands(margin=.002,shape_method='CONVEX')
        b.ops.mesh.select_all(action='DESELECT')
        b.ops.uv.select_overlap(extend=False)
    if any(o.data.total_face_sel for o in obs):
        # Isolate any residual overlaps at tight finger webs.
        b.ops.uv.reset()
        b.ops.mesh.select_all(action='SELECT')
        b.ops.uv.average_islands_scale()
        b.ops.uv.pack_islands(margin=.002,shape_method='CONVEX')
        b.ops.mesh.select_all(action='DESELECT')
        b.ops.uv.select_overlap(extend=False)
    b.ops.object.mode_set(mode='OBJECT')
    for o in obs:print('UV Error check',o.name,sum(x.select for x in o.data.polygons),flush=True)
else:b.ops.object.mode_set(mode='OBJECT')
if not blob:
    ref=b.data.objects.new('Drawing • packed',None)
    sc.collection.objects.link(ref)
    ref.empty_display_type='IMAGE'
    ref.data=b.data.images.load(str(root/'Reference/courier-drawing.png'))
    ref.data.pack()
    ref.empty_display_size=1263*unit
    ref.empty_image_offset=(-.44,-.067)
    ref.rotation_euler.x=pi/2
    ref.hide_render=True
    ref.hide_set(True)
select(obs)
sc.view_settings.view_transform='Standard'
sc.view_settings.exposure=-1.08
if '--draft' not in sys.argv:
    for area in b.context.screen.areas:
        if area.type=='VIEW_3D':
            sp=area.spaces.active
            sp.overlay.show_overlays=False
            sp.shading.color_type='MATERIAL'
            sp.region_3d.view_location=(0,0,.675)
            sp.region_3d.view_distance=1.9
            sp.region_3d.view_rotation=(.707107,.707107,0,0)
            sp.region_3d.view_perspective='ORTHO'
    sc.render.resolution_x=sc.render.resolution_y=1120
    source=root/(prefix+'_'+args.variant+'.blend')
    b.ops.wm.save_as_mainfile(filepath=str(source))
    if blob:shutil.copyfile(source,root/(prefix+'.blend'))
sc.render.engine='CYCLES'
sc.cycles.samples=4 if '--draft' in sys.argv else 16
sc.cycles.use_denoising=True
sc.render.resolution_x=sc.render.resolution_y=420 if '--draft' in sys.argv else 1120
sc.render.resolution_percentage=100
sc.world=b.data.worlds.new('Studio')
sc.world.color=(.55,.58,.65)
sc.render.film_transparent=True
# light grey background via camera rays
sc.render.film_transparent=False
sc.world.use_nodes=True
nt=sc.world.node_tree
bg=nt.nodes.get('Background')
path=nt.nodes.new('ShaderNodeLightPath')
mix=nt.nodes.new('ShaderNodeMixRGB')
mix.inputs[1].default_value=(.23,.26,.34,1)
mix.inputs[2].default_value=(1.55,1.65,1.77,1)
nt.links.new(path.outputs['Is Camera Ray'],mix.inputs[0])
nt.links.new(mix.outputs[0],bg.inputs[0])
def point(o,pos):
    o.location=pos
    o.rotation_euler=(Vector((0,0,.675))-o.location).to_track_quat('-Z','Y').to_euler()
lights=[]
for pos,w,size,color in [((-2,-3,3.5),275,2.3,(1,.84,.66)),((2,-3,1.6),137,2,(.70,.83,1)),((1,2,2.7),195,1.8,(.58,.8,1))]:
    b.ops.object.light_add(type='AREA')
    light=b.context.object;point(light,pos)
    lights.append(light);light.data.color=color;light.data.energy=w;light.data.shape='DISK';light.data.size=size
b.ops.object.camera_add()
cam=sc.camera=b.context.object;cam.data.type='ORTHO'
out=root/'Previews'/(('Draft_' if args.draft else 'Refined_')+('V8' if blob else args.variant))
out.mkdir(exist_ok=True)
for name,pos,scale in [('Front',(0,-5,.675),1.97),('ThreeQuarter',(3,-5,1.02),1.82),('Back',(0,5,.675),1.97),('Side',(-5,0,.675),1.53),('Hero',(2,-6,1.08),1.68)]:
    if '--draft' in sys.argv and name in ('ThreeQuarter','Back'):continue
    if name=='Hero':
        # Disposable deformation after saving the neutral file.
        from mathutils import Matrix
        for g in (B,S,C,'Eyes','Brows'):
            for obj in parts.get(g,[])[:1]:
                for p in obj.data.vertices:
                    v=p.co/unit
                    x,y,z=v
                    if not p.groups:continue
                    if obj.vertex_groups[p.groups[0].group].name=='Portrait':
                        pivot=Vector((0,0,890 if blob else 650))
                        v=pivot+Matrix.Rotation(-.069,3,'Y')@Matrix.Rotation(-.09,3,'Z')@(v-pivot)
                    elif blob:
                        sign=1 if x>0 else -1
                        pivot=Vector((sign*318,0,750))
                        v=pivot+Matrix.Rotation(sign*(.94 if x>0 else 1.12),3,'Y')@(v-pivot)
                        v.y-=max(0,abs(x)-330)*.32
                        if g==S:
                            v.z-=max(0,380-abs(x))*.35
                            v.x-=sign*max(0,375-abs(x))*.23
                    else:
                        sign=1 if x>0 else -1
                        pivot=Vector(((410 if x>0 else -355),0,615))
                        weight=min(1,max(0,(abs(x)-(406 if x>0 else 220))/230))
                        twist=min(1,max(0,(abs(x)-432)/100))
                        wrist=Vector((x,0,635))
                        v=wrist+Matrix.Rotation(.72*twist,3,'X')@(v-wrist)
                        v=pivot+Matrix.Rotation(sign*weight*(.99 if x>0 else 1.13),3,'Y')@(v-pivot)
                        v.y-=max(0,abs(x)-435)*(.67 if x>0 else .66)
                        v.x-=sign*max(0,abs(x)-555)*.17
                    p.co=v*unit
        if blob:
            # Refit the top of the band to the relaxed shoulder.
            posed=tree(parts[S][0])
            band=parts[A][0].data.vertices
            for j in range(12,44):
                angle=-.22+j*(pi+.22)/52
                direction=Vector((0,-cos(angle),sin(angle)))
                for i in range(5):
                    k=10*j+2*i
                    center=(band[k].co+band[k+1].co)*.5
                    start=Vector((center.x-.022*sin(pi*(j-12)/32)**2,0,.502))
                    hit=posed.ray_cast(start+direction,-direction)[0]
                    if hit is not None:
                        delta=hit+direction*.016-center
                        for q in (k,k+1):band[q].co+=delta
        mix.inputs[1].default_value=(.07,.1,.16,1)
        mix.inputs[2].default_value=(.012,.022,.04,1)
        point(lights[0],(-3,-2.4,2.65))
        lights[0].data.color=(1,.68,.41)
        lights[0].data.size=1.55
        lights[0].data.energy=325
        lights[1].data.energy=52
        lights[2].data.color=(.31,.63,1)
        lights[2].data.energy=465
        b.ops.mesh.primitive_plane_add(size=100,location=(0,0,-.0001))
        floor=b.data.materials.new('Stage')
        floor.use_nodes=True
        stage=floor.node_tree.nodes.get('Principled BSDF')
        stage.inputs['Base Color'].default_value=(.024,.054,.078,1)
        stage.inputs['Roughness'].default_value=1
        stage.inputs['Specular IOR Level'].default_value=0
        b.context.object.data.materials.append(floor)
    if name=='Hero':
        for g in (B,S):
            print('Hero bag contacts',g,len(tree(parts[A][0]).overlap(tree(parts[g][0]))),flush=True)
    if blob and name=="Front":
        print(name,"shirt contacts",len(tree(parts[A][0]).overlap(tree(parts[S][0]))),flush=True)
    point(cam,pos);cam.data.ortho_scale=scale
    sc.render.filepath=str(out/(name+'.png'))
    b.ops.render.render(write_still=True)
    if blob and not args.draft:
        (out.parent/'Refined').mkdir(exist_ok=True)
        for directory in (out.parent,out.parent/'Refined'):
            shutil.copy2(sc.render.filepath,directory)
