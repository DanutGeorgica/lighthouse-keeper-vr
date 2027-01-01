import bpy, bmesh, math, os, sys, numpy as np
from mathutils import Vector, Matrix, noise, kdtree

# ---------------------------------------------------------------
# Keeper's work gloves (the player's hands) for Lighthouse Keeper.
# Sculpts a detailed LEFT glove from finger chains + palm sections, bakes its
# colour + normals onto a light mesh, rigs it (16 bones), adds 4 poses as clips
# (Open, Point, Fist, Trigger) and exports a left and a mirrored right glove.
# Modelled x10 (K) for the remesher; exported in meters. Fingers +Y, palm -Z.
#
# Rebuild (from the project folder):
#   blender -b --factory-startup --python Assets/Blender/scripts/build_gloves.py -- \
#     "Assets/Blender/gloves.blend" "Assets/Models/Objects/keeper_gloves" preview.png
# ---------------------------------------------------------------

BLEND_OUT, OUT_DIR, PREVIEW_OUT = [os.path.abspath(a) for a in sys.argv[sys.argv.index("--")+1:]][:3]
TRIS, TEX = 4000, 2048
os.makedirs(OUT_DIR,exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True); sc=bpy.context.scene; K=10.0
V=lambda *a: Vector(a)*K
def chain(b,ang,lens):
    d=Vector((math.sin(math.radians(ang)),math.cos(math.radians(ang)),0)); p=[V(*b)]
    for l in lens: p.append(p[-1]+d*l*K)
    return p
F={'index':([V(.018,.020,0)]+chain((.0345,.0850,.0010),8,(.0290,.0190,.0150)),(.0120,.0121,.0118,.0115,.0104)),
 'middle':([V(.006,.020,0)]+chain((.0110,.0890,.0022),1.5,(.0320,.0210,.0160)),(.0120,.0125,.0122,.0118,.0107)),
 'ring':([V(-.006,.020,0)]+chain((-.0128,.0855,.0016),-5,(.0295,.0195,.0150)),(.0120,.0120,.0117,.0114,.0103)),
 'pinky':([V(-.018,.020,0)]+chain((-.0352,.0765,-.0005),-13,(.0235,.0155,.0135)),(.0115,.0108,.0106,.0102,.0093)),
 'thumb':([V(.010,.014,-.003),V(.0365,.0390,-.0090),V(.0590,.0580,-.0130),V(.0745,.0725,-.0145),V(.0860,.0850,-.0150)],(.0160,.0162,.0138,.0127,.0110))}
for n_ in F: F[n_]=(F[n_][0],tuple(q*(1.0 if i==0 else 1.06) for i,q in enumerate(F[n_][1])))
names=list(F); bm=bmesh.new()
def ball(p,r,s=(1,1,1)): bmesh.ops.create_icosphere(bm,subdivisions=3,radius=1,matrix=Matrix.Translation(p)@Matrix.Diagonal((r*s[0],r*s[1],r*s[2],1)))
def cone(a,b,ra,rb,s=Matrix.Identity(4)):
    d=b-a; bmesh.ops.create_cone(bm,cap_ends=True,segments=40,radius1=ra,radius2=rb,depth=d.length,matrix=s@Matrix.Translation((a+b)/2)@d.to_track_quat('Z','Y').to_matrix().to_4x4())
for n,(p,r) in F.items():
    for i in range(0 if n=='thumb' else 1,4): ball(p[i],r[i]*K); ball(p[i+1],r[i+1]*K); cone(p[i],p[i+1],r[i]*K,r[i+1]*K)
# one continuous palm: flat rounded cross-sections lofted from the cuff to the knuckles (y, centre x, half width, half thickness, z)
secs=[(-.030,0,.0345,.0255,0),(-.016,0,.0318,.0230,0),(-.002,.0005,.0305,.0208,0),(.012,.0015,.0335,.0198,-.001),(.028,.002,.0390,.0188,-.0015),(.046,.0012,.0430,.0175,-.0010),(.062,.0005,.0452,.0158,0),(.076,.0000,.0448,.0140,.0006),(.087,.0015,.0385,.0118,.0012)]
rs=[]
for yy,cx,hw,ht,zz in secs:
    e=2.0+.7*min(max((yy+.0)/.06,0),1); ring=[]
    for i in range(64):
        a=2*math.pi*i/64; c,q=math.cos(a),math.sin(a)
        ring.append(bm.verts.new(V(cx+math.copysign(abs(c)**(2/e),c)*hw,yy,zz+math.copysign(abs(q)**(2/e),q)*ht)))
    rs.append(ring)
for p,q in zip(rs,rs[1:]):
    for i in range(64): bm.faces.new((p[i],p[(i+1)%64],q[(i+1)%64],q[i]))
bm.faces.new(rs[0]); bm.faces.new(rs[-1])
# web of skin between thumb and index
for t in (.15,.35,.55,.75): ball(V(.034,.060,-.004).lerp(V(.052,.053,-.010),t),.0108*K,(1.1,1.5,.75))
me=bpy.data.meshes.new("g"); bm.to_mesh(me); bm.free(); ob=bpy.data.objects.new("g",me); sc.collection.objects.link(ob); bpy.context.view_layer.objects.active=ob; ob.select_set(True)
m=ob.modifiers.new("r","REMESH"); m.mode='VOXEL'; m.voxel_size=.00125*K; m=ob.modifiers.new("s","SMOOTH"); m.factor=.5; m.iterations=14
for x in list(ob.modifiers): bpy.ops.object.modifier_apply(modifier=x.name)
N=len(ob.data.vertices); E=np.array([e.vertices[:] for e in ob.data.edges]); deg=np.bincount(E.ravel(),minlength=N)[:,None]
co=np.array([v.co[:] for v in ob.data.vertices]); no=np.array([v.normal[:] for v in ob.data.vertices])
def smooth(A,n):
    for _ in range(n):
        B=np.zeros_like(A); np.add.at(B,E[:,0],A[E[:,1]]); np.add.at(B,E[:,1],A[E[:,0]]); A=.5*A+.5*B/deg
    return A
# melt everything below the finger roots into one surface
yk=.0795-.17*np.maximum(np.abs(co[:,0]/K-.010)-.014,0); isf=np.clip((co[:,1]/K-yk)/.012,0,1); ist=np.clip((co[:,0]/K-.054)/.010,0,1)
mk=smooth((1-np.maximum(isf,ist))[:,None],20); co=co*(1-mk)+smooth(co,110)*mk
ob.data.vertices.foreach_set("co",co.ravel()); ob.data.update(); no=np.array([v.normal[:] for v in ob.data.vertices])
best=np.full(N,1e9); own=np.zeros(N,int); par=np.zeros(N)
for k,n in enumerate(names):
    P=np.array([q[:] for q in F[n][0]])
    for i in range(4):
        a,b=P[i],P[i+1]; ab=b-a; t=(co-a)@ab/(ab@ab); tc=np.clip(t,0,1); d=np.linalg.norm(co-(a+tc[:,None]*ab),axis=1)-F[n][1][i]*K*.6
        u=d<best; best[u]=d[u]; own[u]=k; par[u]=i+tc[u]
W=np.zeros((N,21))
for k in range(5):
    idx=np.where(own==k)[0]; p=par[idx]; s=[np.clip((p-j)/.5+.5,0,1) for j in (1,2,3)]; s=[x*x*(3-2*x) for x in s]
    W[idx,0]+=1-s[0]; W[idx,2+4*k]=s[0]*(1-s[1]); W[idx,3+4*k]=s[1]*(1-s[2]); W[idx,4+4*k]=s[2]
E=np.array([e.vertices[:] for e in ob.data.edges]); deg=np.bincount(E.ravel(),minlength=N)[:,None]
def smooth(A,n):
    for _ in range(n):
        B=np.zeros_like(A); np.add.at(B,E[:,0],A[E[:,1]]); np.add.at(B,E[:,1],A[E[:,0]]); A=.5*A+.5*B/deg
    return A
W=smooth(W,14); W/=W.sum(1,keepdims=True)
# --- panels, as signed distances (metres) in the flat x/y plane -------------
x,y,z=(co/K).T; nz=no[:,2]
def rbox(px,py,cx,cy,hx,hy,r,sh=0):
    qx=np.abs(px-cx-sh*(py-cy))-hx+r; qy=np.abs(py-cy)-hy+r
    return np.hypot(np.maximum(qx,0),np.maximum(qy,0))+np.minimum(np.maximum(qx,qy),0)-r
palmS=lambda px,py: rbox(px,py,.0005,.0455,.0335,.0300,.016,.08)
backS=lambda px,py: rbox(px,py,.000,.050,.0300,.0255,.013,.10)
pal=palmS(x,y); bak=backS(x,y); dn=np.clip((-nz-.15)/.25,0,1); upw=np.clip((nz-.15)/.25,0,1)
g=lambda d,w: np.exp(-(d/w)**2)
fing=np.clip((par-1.15)/.15,0,1)
disp=dn*(-.0006*g(pal,.0010)) + 0
disp+=fing*.0004*g(nz-.05,.12)                                   # side seam along the fingers
for j in (2,3): disp-=.0004*fing*dn*g(par-j,.06)                  # one soft crease per joint
disp-=.0011*g(y-.0015,.0042)                                     # elastic gathers the wrist
ang=np.arctan2(z/.8,x); disp+=.0005*g(y-.0015,.007)*np.sin(ang*26)
disp+=.0013*g(y+.0265,.0045)                                     # rolled trim
# soft folds: ridged noise, stretched across the hand; strongest on the palm, thumb root and knuckles
def fold(p,sx,sy,seed):
    q=Vector((p[0]*sx+seed,p[1]*sy+.35*math.sin(p[0]*2.2+seed),p[2]*1.2)); return max(0,1-abs(noise.noise(q))*5.5)**2
base=co.copy()
f1=np.array([fold(p,1.1,5.2,3.1) for p in base]); f2=np.array([fold((p[0]*.75-p[1]*.66,p[0]*.66+p[1]*.75,p[2]),1.2,5.5,9.4) for p in base])
area=np.clip((y-.006)/.012,0,1)*(1-.65*fing)
thumbroot=g(np.hypot(x-.040,y-.045),.020); knuck=g(y-.082,.010)*upw
folds=area*(dn*.00042*f1+upw*.00020*f1)+(thumbroot*.00040+knuck*.00030)*f2
for j in (2,3): folds+=fing*.00022*(g(par-j-.16,.035)+g(par-j+.16,.035))*(.5+.5*f2)
disp-=folds
co+=no*(smooth(disp[:,None],1))*K
ob.data.vertices.foreach_set("co",co.ravel()); ob.data.update()
edge=lambda q: np.clip((-q-y)/.0012+.5,0,1)
black=edge(.0080)  # charcoal cuff
seam=dn*g(pal-.0004,.0010)
cav=np.clip(smooth((folds/.0004)[:,None],1)[:,0],0,1)
for nm,a in (("black",black),("seam",np.maximum(seam,cav*.38))): ob.data.attributes.new(nm,"FLOAT","POINT").data.foreach_set("value",a.astype(np.float32))
kd=kdtree.KDTree(N)
for i,c in enumerate(co): kd.insert(c,i)
kd.balance()
def outline(f,cx,cy,off,n=400):
    pts=[]
    for i in range(n):
        a=2*math.pi*i/n; lo,hi=0,.09
        for _ in range(24):
            mid=(lo+hi)/2
            if f(np.array([cx+math.cos(a)*mid]),np.array([cy+math.sin(a)*mid]))[0]<off: lo=mid
            else: hi=mid
        pts.append((cx+math.cos(a)*lo,cy+math.sin(a)*lo))
    return pts
def dashes(pts,dirz,dash,gap,closed=True):
    res=[]; acc=0; cur=[]
    P=[]
    for px,py in pts+([pts[0]] if closed else []):
        ok,l,nn,fi=ob.ray_cast(V(px,py,-.09*dirz),Vector((0,0,dirz)))
        P.append(l+nn*.0002*K if ok and abs(nn.z)>.25 else None)
    on=True
    for a,b in zip(P,P[1:]):
        if a is None or b is None: cur=[]; continue
        L=(b-a).length/K; acc+=L
        if on:
            cur=cur or [a]; cur.append(b)
            if acc>dash: res.append(cur); cur=[]; on=False; acc=0
        elif acc>gap: on=True; acc=0
    return res
stitch=dashes(outline(palmS,-.001,.047,-.0026),1,.0026,.0017)
bstitch=[]
for x0,x1 in ((.0120,.0215),(.0005,.0000),(-.0110,-.0205)):
    bstitch+=dashes([(x0+(x1-x0)*t/60,.020+.050*t/60) for t in range(61)],-1,.0026,.0017,False)
zig=[]
for i in range(97):
    a=2*math.pi*i/96; yy=.0015+(.0030 if i%2 else -.0026); d=Vector((math.cos(a),0,math.sin(a)*.8)).normalized(); ok,l,nn,fi=ob.ray_cast(V(0,yy,0)+d*.08*K,-d); zig.append(l+nn*.0002*K)
def mat(name,c,rough): 
    m=bpy.data.materials.new(name); m.use_nodes=True; b=m.node_tree.nodes["Principled BSDF"]; b.inputs["Base Color"].default_value=(*c,1); b.inputs["Roughness"].default_value=rough; return m
lea=mat("lea",(0,0,0),.48); nt=lea.node_tree; L=nt.links; b=nt.nodes["Principled BSDF"]
def nd(t): return nt.nodes.new(t)
tc=nd("ShaderNodeTexCoord"); nn=nd("ShaderNodeTexNoise"); nn.inputs["Scale"].default_value=2.2; nn.inputs["Detail"].default_value=2; L.new(tc.outputs["Object"],nn.inputs["Vector"])
r=nd("ShaderNodeValToRGB"); r.color_ramp.elements[0].position=.35; r.color_ramp.elements[0].color=(.37,.165,.022,1); r.color_ramp.elements[1].position=.68; r.color_ramp.elements[1].color=(.56,.275,.042,1); L.new(nn.outputs["Fac"],r.inputs[0])
ab=nd("ShaderNodeAttribute"); ab.attribute_name="black"; ase=nd("ShaderNodeAttribute"); ase.attribute_name="seam"
m1=nd("ShaderNodeMix"); m1.data_type='RGBA'; L.new(ase.outputs["Fac"],m1.inputs[0]); L.new(r.outputs[0],m1.inputs[6]); m1.inputs[7].default_value=(.11,.045,.008,1)
m2=nd("ShaderNodeMix"); m2.data_type='RGBA'; L.new(ab.outputs["Fac"],m2.inputs[0]); L.new(m1.outputs[2],m2.inputs[6]); m2.inputs[7].default_value=(.042,.043,.047,1); L.new(m2.outputs[2],b.inputs["Base Color"])
ml=nd("ShaderNodeMath"); ml.operation='MULTIPLY_ADD'; L.new(ab.outputs["Fac"],ml.inputs[0]); ml.inputs[1].default_value=.35; ml.inputs[2].default_value=.48; L.new(ml.outputs[0],b.inputs["Roughness"])
gr=nd("ShaderNodeTexVoronoi"); gr.feature='DISTANCE_TO_EDGE'; gr.inputs["Scale"].default_value=62; gn=nd("ShaderNodeTexNoise"); gn.inputs["Scale"].default_value=26; gn.inputs["Detail"].default_value=3
L.new(tc.outputs["Object"],gr.inputs["Vector"]); L.new(tc.outputs["Object"],gn.inputs["Vector"])
cl=nd("ShaderNodeMapRange"); cl.inputs[2].default_value=.22; L.new(gr.outputs["Distance"],cl.inputs[0])
ad=nd("ShaderNodeMath"); ad.operation='MULTIPLY_ADD'; L.new(gn.outputs["Fac"],ad.inputs[0]); ad.inputs[1].default_value=1.3; L.new(cl.outputs[0],ad.inputs[2])
bp=nd("ShaderNodeBump"); bp.inputs["Strength"].default_value=.34; bp.inputs["Distance"].default_value=.0022; L.new(ad.outputs[0],bp.inputs["Height"]); L.new(bp.outputs["Normal"],b.inputs["Normal"])
thread=mat("th",(.055,.022,.006),.8); ob.data.materials.append(lea)
for f in ob.data.polygons: f.use_smooth=True
about=lambda p,R,q: Matrix.Translation(q)@R.to_4x4()@Matrix.Translation(-p)
def xf(curl,thumb):
    X=[Matrix.Identity(4) for _ in range(21)]
    for k,n in enumerate(names):
        P=F[n][0]
        if n=='thumb':
            if thumb is None: continue
            q=P[1].copy()
            for i in (1,2,3):
                d=P[i+1]-P[i]; t=Vector(thumb[i-1]).normalized(); X[1+4*k+i]=about(P[i],d.normalized().rotation_difference(t).to_matrix(),q); q=q+t*d.length
        else:
            acc=Matrix.Identity(4)
            for i in (1,2,3):
                ax=(P[i+1]-P[i]).normalized().cross(Vector((0,0,-1))).normalized(); acc=acc@about(P[i],Matrix.Rotation(math.radians(curl[n][i-1]),3,ax),P[i]); X[1+4*k+i]=acc
    return X
fi=(80,94,50); th=[(.16,.38,-.91),(-.66,.26,-.70),(-1,.08,.04)]
rest=dict(index=(6,10,6),middle=(9,13,8),ring=(12,16,9),pinky=(14,18,10)); bent=dict(index=fi,middle=fi,ring=fi,pinky=fi)
# relaxed thumb for Open/Trigger = None (as modelled)
poses={'Open':(rest,None),'Point':({**bent,'index':(3,6,5)},th),'Fist':(bent,th),'Trigger':({**rest,'index':(50,60,30)},None)}

# ---------- light mesh ----------
curve=bpy.data.curves.new("s","CURVE"); curve.dimensions='3D'; curve.bevel_depth=.00062*K; curve.bevel_resolution=1
for pts in stitch+bstitch+[zig]:
    sp=curve.splines.new('POLY'); sp.points.add(len(pts)-1)
    for q,pt in zip(sp.points,pts): q.co=(*pt,1)
curve.materials.append(thread); thr=bpy.data.objects.new("thread",curve); sc.collection.objects.link(thr)
def only(*obs):
    bpy.ops.object.select_all(action='DESELECT')
    for o in obs: o.select_set(True)
    bpy.context.view_layer.objects.active=obs[-1]
only(thr); bpy.ops.object.convert(target='MESH'); thr=bpy.context.object
low=bpy.data.objects.new("low",ob.data.copy()); sc.collection.objects.link(low); low.data.materials.clear(); only(low)
m=low.modifiers.new("d","DECIMATE"); m.ratio=TRIS/(2*len(ob.data.polygons)); m.use_collapse_triangulate=True; bpy.ops.object.modifier_apply(modifier="d")
bm=bmesh.new(); bm.from_mesh(low.data); bmesh.ops.triangulate(bm,faces=bm.faces); bm.to_mesh(low.data); bm.free()
for p in low.data.polygons: p.use_smooth=True
for a in ("black","seam"): low.data.attributes.remove(low.data.attributes[a])
bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT'); bpy.ops.uv.smart_project(angle_limit=math.radians(70),island_margin=.006); bpy.ops.object.mode_set(mode='OBJECT')

# ---------- bake colour + normals ----------
glove=bpy.data.materials.new("M_KeeperGlove"); glove.use_nodes=True; gt=glove.node_tree; low.data.materials.append(glove)
sc.render.engine='CYCLES'; sc.cycles.device='CPU'; sc.cycles.samples=4; sc.render.bake.use_selected_to_active=True
sc.render.bake.cage_extrusion=.0012*K; sc.render.bake.max_ray_distance=.0035*K; sc.render.bake.margin=16
sc.render.bake.use_pass_direct=False; sc.render.bake.use_pass_indirect=False; sc.render.bake.use_pass_color=True
tex={}
for nm,typ in (("color","DIFFUSE"),("normal","NORMAL")):
    im=bpy.data.images.new("keeper_glove_"+nm,TEX,TEX); im.colorspace_settings.name='sRGB' if nm=="color" else 'Non-Color'
    t=gt.nodes.new("ShaderNodeTexImage"); t.image=im; gt.nodes.active=t; tex[nm]=t
    only(ob,thr,low); bpy.ops.object.bake(type=typ)
    im.filepath_raw=OUT_DIR+"/keeper_glove_"+nm+".png"; im.file_format='PNG'; im.save()
bsdf=gt.nodes["Principled BSDF"]; bsdf.inputs["Roughness"].default_value=.55
nm=gt.nodes.new("ShaderNodeNormalMap"); gt.links.new(tex["color"].outputs[0],bsdf.inputs["Base Color"]); gt.links.new(tex["normal"].outputs[0],nm.inputs["Color"]); gt.links.new(nm.outputs[0],bsdf.inputs["Normal"])

# ---------- weights from the sculpt: max 4 bones per vertex ----------
LW=np.array([np.mean([W[i] for _,i,_ in kd.find_n(v.co,4)],axis=0) for v in low.data.vertices])
LW[LW<np.sort(LW,axis=1)[:,-4][:,None]]=0; LW[LW<.01]=0; LW/=LW.sum(1,keepdims=True)
bones=[(f"{n}_{i}",2+4*k+i-1,n,i) for k,n in enumerate(names) for i in (1,2,3)]
S=Matrix.Diagonal((1/K,1/K,1/K,1))
def rig(side):
    M=Matrix.Diagonal((-1 if side=="Right" else 1,1,1,1))
    arm=bpy.data.armatures.new(f"Glove_{side}_Rig"); ao=bpy.data.objects.new(f"Glove_{side}_Rig",arm); sc.collection.objects.link(ao); only(ao); bpy.ops.object.mode_set(mode='EDIT')
    h=arm.edit_bones.new("hand"); h.head=(0,0,0); h.tail=(0,.06,0)
    for bn,_,n,i in bones:
        e=arm.edit_bones.new(bn); e.head=M@S@F[n][0][i]; e.tail=M@S@F[n][0][i+1]; e.align_roll(Vector((0,0,1))); e.parent=h if i==1 else arm.edit_bones[f"{n}_{i-1}"]
    # empty bone at the index fingertip, for the poke point
    p=F['index'][0][4]; d=(p-F['index'][0][3]).normalized(); tip=arm.edit_bones.new("index_tip"); tip.head=M@S@(p+d*.0095*K); tip.tail=tip.head+(M@d)*.01; tip.parent=arm.edit_bones["index_3"]
    bpy.ops.object.mode_set(mode='OBJECT')
    me=low.data.copy(); me.name=f"Glove_{side}"; me.transform(M@S)
    if side=="Right": me.flip_normals()
    o=bpy.data.objects.new(f"Glove_{side}",me); sc.collection.objects.link(o); o.parent=ao; o.modifiers.new("a","ARMATURE").object=ao
    for bn,c,_,_ in [("hand",0,0,0)]+bones:
        vg=o.vertex_groups.new(name=bn)
        for v in np.nonzero(LW[:,c])[0]: vg.add([int(v)],float(LW[v,c]),'REPLACE')
    ao.animation_data_create()
    for pn,(curl,thumb) in poses.items():
        X=xf(curl,thumb); act=bpy.data.actions.new(f"{side}_{pn}"); act.use_fake_user=True; ao.animation_data.action=act
        for bn,c,_,_ in bones:
            pb=ao.pose.bones[bn]; pb.rotation_mode='QUATERNION'; pb.matrix=(M@S@X[c]@S.inverted()@M)@arm.bones[bn].matrix_local; bpy.context.view_layer.update()
        for fr in (1,2):
            for bn,_,_,_ in bones: ao.pose.bones[bn].keyframe_insert("rotation_quaternion",frame=fr)
    return ao,o
sc.frame_start,sc.frame_end=1,2
rigs={}
for side in ("Left","Right"):
    ao,o=rigs[side]=rig(side); ao.animation_data.action=None
    for act in list(bpy.data.actions): 
        if act.name.startswith(side+"_"): t=ao.animation_data.nla_tracks.new(); t.name=act.name; s=t.strips.new(act.name,1,act); s.name=act.name; t.mute=False
    for pb in ao.pose.bones: pb.matrix_basis.identity()
    only(o,ao)
    bpy.ops.export_scene.fbx(filepath=f"{OUT_DIR}/keeper_glove_{side.lower()}.fbx",use_selection=True,object_types={'ARMATURE','MESH'},apply_scale_options='FBX_SCALE_ALL',add_leaf_bones=False,mesh_smooth_type='FACE',
        bake_anim=True,bake_anim_use_nla_strips=True,bake_anim_use_all_actions=False,bake_anim_force_startend_keying=True,bake_anim_simplify_factor=0,path_mode='STRIP')
print("TRIS",len(low.data.polygons),"VERTS",len(low.data.vertices),"ACTIONS",[a.name for a in bpy.data.actions])
for o in (ob,thr,low): bpy.data.objects.remove(o)
bpy.ops.file.pack_all(); bpy.ops.wm.save_as_mainfile(filepath=BLEND_OUT)

# ---------- preview: both rigs, every pose, back then palm ----------
sc.render.engine='BLENDER_EEVEE'; sc.view_settings.view_transform='Standard'
w=bpy.data.worlds.new("w"); sc.world=w; w.use_nodes=True; bg=w.node_tree.nodes["Background"]; bg.inputs[0].default_value=(.2,.2,.21,1)
dg=bpy.context.evaluated_depsgraph_get()
for side,(ao,o) in rigs.items():
    for t in ao.animation_data.nla_tracks: t.mute=True
    for c,pn in enumerate(poses):
        act=bpy.data.actions[f"{side}_{pn}"]; ao.animation_data.action=act; sc.frame_set(1); bpy.context.view_layer.update()
        me=bpy.data.meshes.new_from_object(o.evaluated_get(bpy.context.evaluated_depsgraph_get()))
        for r in (0,1):
            q=bpy.data.objects.new("p",me); sc.collection.objects.link(q); q.location=(c*.24+(0 if side=="Left" else 1.0),0,-.26*r); q.rotation_euler=(math.radians(68),0,math.pi*r) if r==0 else (math.radians(-68)+math.pi,0,math.pi)
            if r: q.rotation_euler=(Matrix.Rotation(math.radians(76),3,'X')@Matrix.Rotation(math.pi,3,'Y')).to_euler()
    ao.hide_render=o.hide_render=True
for loc,en in (((-.5,-1.5,1.4),22),((2.2,-1.2,.5),12),((.8,1,1.3),14)):
    l=bpy.data.lights.new("l","AREA"); l.energy=en; l.size=.6; lo=bpy.data.objects.new("l",l); sc.collection.objects.link(lo); lo.location=loc; lo.rotation_euler=(Vector((.85,0,-.05))-Vector(loc)).to_track_quat('-Z','Y').to_euler()
c=bpy.data.cameras.new("c"); cam=bpy.data.objects.new("c",c); sc.collection.objects.link(cam); sc.camera=cam; cam.location=(.86,-5,-.06); cam.rotation_euler=(math.pi/2,0,0); c.type='ORTHO'; c.ortho_scale=2.0
sc.render.resolution_x,sc.render.resolution_y=2000,620; sc.render.filepath=PREVIEW_OUT; bpy.ops.render.render(write_still=True)
print("DONE")
