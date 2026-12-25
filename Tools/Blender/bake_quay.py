"""Bake waterfront rigs from the project root with Blender 5.2.
blender -b --factory-startup --disable-autoexec -P Tools/Blender/bake_quay.py

Stage the following inputs in Logs/RB. See Assets/StreamingAssets/Quay/Credits.txt.
Microsoft Rocketbox: LICENSE.md, the non-facial Export FBX and Textures/*_color.tga
for each listed avatar and the listed motion FBX files from Assets/Animations.
CMU via Shriinivas/cmubvh: 06_15, 102_27, 13_27, 62_21, 62_19 and 62_02 BVH files.
File layout and joint order match RoadRageBootstrap.QuayActors.cs.
"""
import bpy,os
os.chdir("Logs/RB")
def load(name):
 bpy.ops.wm.read_factory_settings(use_empty=True)
 bpy.ops.import_scene.fbx(filepath=os.path.abspath(name+".fbx"),use_anim=True)
 return next(o for o in bpy.context.scene.objects if o.type=="ARMATURE")
def cmu(f):
 bpy.ops.wm.read_factory_settings(use_empty=True)
 bpy.ops.import_anim.bvh(filepath=os.path.abspath(f+'.bvh'),axis_forward='-Z',axis_up='Y',global_scale=.0564444)
 return bpy.context.object
from mathutils import Vector,Matrix
import struct,shutil
out='../../Assets/StreamingAssets/Quay'
os.makedirs(out,exist_ok=True)
shutil.copyfile('LICENSE.md',out+'/Rocketbox.txt')
names=['Pelvis','Spine','Spine1','Spine2','Neck','Head']+[s+' '+b for s in 'LR' for b in ['Clavicle','UpperArm','Forearm','Hand','Thigh','Calf','Foot','Toe0']]
def wr(fmt,*v):file.write(struct.pack('<'+fmt,*v))
C=Matrix(((-1,0,0),(0,0,1),(0,-1,0)))
def transform(mat):
 q=(C@mat.to_quaternion().to_matrix()@C.transposed()).to_quaternion()
 wr('7f',*(C@mat.translation),q.x,q.y,q.z,q.w)
def model(name):
 global file
 a=load(name)
 o=next(o for o in bpy.context.scene.objects if o.type=='MESH')
 d=o.data;d.calc_loop_triangles()
 file=open(out+'/'+name+'.bin','wb')
 for k in names:transform(a.matrix_world@a.data.bones[a.name+' '+k].matrix_local)
 groups=[]
 for g in o.vertex_groups:
  b=a.data.bones.get(g.name)
  while b and b.name[6:] not in names:b=b.parent
  groups.append(names.index(b.name[6:]) if b else 0)
 lookup={};tris=[[] for m in d.materials];verts=[]
 for face in d.loop_triangles:
  for l in reversed(face.loops):
   i=d.loops[l].vertex_index
   uv=tuple(d.uv_layers.active.data[l].uv)
   if (i,uv) not in lookup:
    lookup[i,uv]=len(verts)
    verts.append((i,uv))
   tris[face.material_index].append(lookup[i,uv])
 wr('i',len(verts))
 for i,uv in verts:
  v=d.vertices[i];weights={}
  for g in v.groups:
   j=groups[g.group];weights[j]=weights.get(j,0)+g.weight
  top=sorted(weights.items(),key=lambda a:-a[1])[:4]
  top+=[(0,0)]*(4-len(top));total=sum(w for j,w in top)
  wr('8f4B4f',*(C@(o.matrix_world@v.co)),*(C@(o.matrix_world.to_quaternion()@v.normal)),*uv,*[j for j,w in top],*[w/total for j,w in top])
 wr('i',len(tris))
 for m,idx in zip(d.materials,tris):
  wr('i',len(idx));wr(str(len(idx))+'i',*idx)
  im=bpy.data.images.load(os.path.abspath(m.name+'_color.tga'))
  n=512 if 'body' not in m.name else 1024
  im.scale(n,n)
  im.file_format='PNG';im.filepath_raw=os.path.abspath(m.name+'.png');im.save()
  data=open(im.filepath_raw,'rb').read()
  wr('i',len(data));file.write(data)
 file.close()
 print('RB',name,len(verts))
def clip(name):
 global file
 a=load(name+'.max')
 file=open(out+'/'+name+'.bin','wb')
 frames=range(1,int(a.animation_data.action.frame_range[1])+1,1 if 'run' in name or 'walk' in name else 2)
 wr('if',len(frames),30/frames.step)
 for f in frames:
  bpy.context.scene.frame_set(f)
  for k in names:
   mat=a.matrix_world@a.pose.bones['Bip01 '+k].matrix
   mat.translation.y-=a.matrix_world.translation.y
   transform(mat)
 file.close()
 print('RB',name,len(frames))
import sys
for name in ['m_wave_01','m_documents_check','f_crouch_gestic','m_crouch_gestic']:
 clip(name)
for name,count in [('13_27',4170),('62_21',3450),('62_19',660),('62_02',1041)]:
 a=cmu(name)
 with open(out+'/'+name+'.bin','wb') as file:
  frames=range(1,count,4)
  wr('i',len(frames))
  for f in frames:
   bpy.context.scene.frame_set(f)
   def point(k):
    v=a.matrix_world@a.pose.bones[k].head
    return Vector((v.x,v.z,v.y))
   origin=point('Hips')
   right=point('RightUpLeg')-point('LeftUpLeg')
   right.y=0
   right.normalize()
   forward=right.cross(Vector((0,1,0)))
   for k in ['Hips','Spine1','Neck','Head']+[s+b for s in ['Left','Right'] for b in ['Arm','ForeArm','Hand','UpLeg','Leg','Foot','ToeBase']]:
    v=point(k)-origin
    wr('3f',v.dot(right),v.y,v.dot(forward))
if '--crew-only' in sys.argv:
 sys.exit(0)
for name in ['Male_Child_01','Female_Child_01','Male_Adult_10','Sports_Male_02','Sports_Male_04','Sports_Female_02','Male_Child_02','Female_Child_02','Male_Adult_01','Female_Adult_01','Male_Adult_09','Female_Adult_15','Construction_Male_01','Construction_Male_03','Male_Adult_08','Female_Adult_08','Male_Adult_13','Female_Adult_14']:
 model(name)
for name in ['m_idle_neutral_01','f_sit_table_gestic_thoughtful','m_sit_table_idle_look_around','f_sit_chair_idle_neutral_01','m_sit_chair_idle_neutral_01','m_run_neutral','f_run_neutral','m_walk_neutral','f_walk_neutral','f_idle_neutral_01']:
 clip(name)
for name,start,end in [('06_15',65,469),('102_27',25,165)]:
 a=cmu(name)
 file=open(out+'/'+name+'.bin','wb')
 frames=range(start,end,4)
 wr('i',len(frames))
 for f in frames:
  bpy.context.scene.frame_set(f)
  for k in ['Hips','Spine1','Neck','Head']+[s+b for s in ['Left','Right'] for b in ['Arm','ForeArm','Hand','UpLeg','Leg','Foot','ToeBase']]:
   v=a.matrix_world@a.pose.bones[k].head
   wr('3f',v.x,v.z,v.y)
 file.close()
 print('RB',name,len(frames))


