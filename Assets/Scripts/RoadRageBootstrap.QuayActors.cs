using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace RoadRage.UnityRemake
{
    public sealed partial class RoadRageBootstrap
    {
        internal interface IStreetFigure
        {
            void Step(float seconds,float pace,bool riding,float phase);
            void StreetStep(float seconds,float pace,float glance);
        }

        internal static IStreetFigure CreateStreetFigure(int index,Transform parent,Material template,bool riding)
            => RiverCrowd.NewStreetFigure(index,parent,template,riding);

        private sealed partial class RiverCrowd
        {
            // The rig files hold world-space joint frames in Unity coordinates.
            // Shared bind poses and clips, independent skeleton per visible actor.
            private const int Joints=22;
            private static readonly string[] Bodies={"Male_Adult_10","Sports_Male_02","Sports_Male_04","Sports_Female_02",
                "Male_Child_01","Female_Child_01","Male_Adult_09","Female_Adult_15","Male_Child_02","Female_Child_02","Male_Adult_01","Female_Adult_01","Construction_Male_01","Construction_Male_03",
                "Male_Adult_08","Female_Adult_08","Male_Adult_13","Female_Adult_14"};
            private static readonly string[] Motions={"m_idle_neutral_01","m_sit_table_idle_look_around","f_sit_table_gestic_thoughtful",
                "m_run_neutral","f_run_neutral","m_walk_neutral","f_walk_neutral","m_sit_chair_idle_neutral_01","f_sit_chair_idle_neutral_01","f_idle_neutral_01",
                "m_wave_01","m_documents_check","f_crouch_gestic","m_crouch_gestic"};
            private static string RigPath(string name)=>Path.Combine(Application.streamingAssetsPath,"Quay",name+".bin");
            private static Vector3 ReadPoint(BinaryReader b)=>new Vector3(b.ReadSingle(),b.ReadSingle(),b.ReadSingle());
            private static Quaternion ReadRotation(BinaryReader b)=>new Quaternion(b.ReadSingle(),b.ReadSingle(),b.ReadSingle(),b.ReadSingle());

            private sealed class QuayBody
            {
                public readonly Mesh Mesh;
                public readonly Material[] Surfaces;
                public QuayBody(string name,Material template)
                {
                    using var b=new BinaryReader(File.OpenRead(RigPath(name)));
                    var bind=new Matrix4x4[Joints];
                    for(int i=0;i<Joints;i++) bind[i]=Matrix4x4.TRS(ReadPoint(b),ReadRotation(b),Vector3.one).inverse;
                    int n=b.ReadInt32();
                    var points=new Vector3[n];var normals=new Vector3[n];var uv=new Vector2[n];var weights=new BoneWeight[n];
                    for(int i=0;i<n;i++)
                    {
                        points[i]=ReadPoint(b);normals[i]=ReadPoint(b);uv[i]=new Vector2(b.ReadSingle(),b.ReadSingle());
                        weights[i]=new BoneWeight {boneIndex0=b.ReadByte(),boneIndex1=b.ReadByte(),boneIndex2=b.ReadByte(),boneIndex3=b.ReadByte(),
                            weight0=b.ReadSingle(),weight1=b.ReadSingle(),weight2=b.ReadSingle(),weight3=b.ReadSingle()};
                    }
                    Surfaces=new Material[b.ReadInt32()];
                    Mesh=new Mesh{name=name,vertices=points,normals=normals,uv=uv,bindposes=bind,boneWeights=weights,subMeshCount=Surfaces.Length};
                    for(int j=0;j<Surfaces.Length;j++)
                    {
                        var indices=new int[b.ReadInt32()];
                        for(int i=0;i<indices.Length;i++) indices[i]=b.ReadInt32();
                        Mesh.SetTriangles(indices,j);
                        var tex=new Texture2D(2,2,TextureFormat.RGBA32,true){name=name+j};
                        if(!ImageConversion.LoadImage(tex,b.ReadBytes(b.ReadInt32()),true)) throw new InvalidDataException(name);
                        var m=Surfaces[j]=new Material(template){name=name+j,color=Color.white,mainTexture=tex};
                        m.SetColor("_BaseColor",Color.white);m.SetTexture("_BaseMap",tex);m.SetFloat("_Smoothness",.19f);
                        if(j==2)
                        {
                            m.SetFloat("_AlphaClip",1);m.SetFloat("_Cutoff",.45f);
                            m.EnableKeyword("_ALPHATEST_ON");m.SetFloat("_Cull",0);m.renderQueue=2450;
                        }
                    }
                    Mesh.UploadMeshData(false);
                }
            }

            private sealed class Capture
            {
                public readonly Vector3[] P;
                public readonly Quaternion[] Q;
                public readonly int Frames;
                public readonly float Fps;
                public Capture(string name,bool targets=false)
                {
                    using var b=new BinaryReader(File.OpenRead(RigPath(name)));
                    Frames=b.ReadInt32(); Fps=targets?30:b.ReadSingle();
                    P=new Vector3[Frames*(targets?18:Joints)];
                    if(!targets) Q=new Quaternion[P.Length];
                    for(int i=0;i<P.Length;i++)
                    {
                        P[i]=ReadPoint(b);
                        if(!targets) Q[i]=ReadRotation(b);
                    }
                }
            }
            private static readonly QuayBody[] Costumes=new QuayBody[Bodies.Length];
            private static readonly Capture[] Clips=new Capture[Motions.Length];
            private static Capture shot,guard;
            private static readonly string[] RescueTakes={"13_27","62_21","62_19","62_02"};
            private static readonly Capture[] RescueMarkers=new Capture[4];

            private static readonly int[] StreetBodies={6,15,17,10,14,7,11,16,0,3};
            internal static IStreetFigure NewStreetFigure(int index,Transform parent,Material template,bool riding,bool mechanic=false)
            {
                int body=mechanic?12+index%2:riding?(index==0?0:index==1?3:2):StreetBodies[(index+3*(index/StreetBodies.Length))%StreetBodies.Length];
                int gender=mechanic?0:body%2;
                if(!File.Exists(RigPath(Bodies[body])) || !File.Exists(RigPath(Motions[gender==0?0:9])) ||
                   !File.Exists(RigPath(Motions[(riding?7:5)+gender]))) return null;
                var asset=Costumes[body]??=new QuayBody(Bodies[body],template);
                return new PlayerRig(asset,parent,gender,index);
            }

            internal static IResponder NewResponder(int role,Transform root,Material template)
            {
                int index=role switch {0=>14,1=>12,2=>15,_=>13};
                var body=Costumes[index]??=new QuayBody(Bodies[index],template);
                return new PlayerRig(body,root,role==2?1:0,role+6);
            }

            internal static void SeatOccupant(Transform cabin,int model,Vector3 hip,Material cloth,bool driver,bool bus)
            {
                int sex=model==15 || model==17 || model==11?1:0;
                if(!File.Exists(RigPath(Bodies[model])) || !File.Exists(RigPath(Motions[7+sex]))) return;
                var body=Costumes[model]??=new QuayBody(Bodies[model],cloth);
                var rig=new PlayerRig(body,cabin,sex,model);
                rig.Seat(hip,driver,bus,0,0,0);
                var motion=cabin.GetComponent<CityCabin>() ?? cabin.gameObject.AddComponent<CityCabin>();
                motion.Pose+=(dt,steer,brake)=>{
                    if(rig.Root) rig.Seat(hip,driver,bus,dt,steer,brake);
                };
            }

            private sealed class PlayerRig : IStreetFigure,IResponder
            {
                public readonly Transform Root;
                private readonly Transform[] bones=new Transform[Joints];
                private readonly Vector3[] p=new Vector3[Joints];
                private readonly Quaternion[] q=new Quaternion[Joints];
                private readonly int sex;
                private float strideTime, idleTime, walkWeight=-1;
                public PlayerRig(QuayBody body,Transform parent,int gender=-1,int seed=0)
                {
                    Root=new GameObject(body.Mesh.name).transform;
                    Root.SetParent(parent,false);
                    sex=gender;
                    strideTime=Mathf.Repeat(seed*.617f,1);
                    idleTime=seed*.83f;
                    Root.gameObject.layer=gender<0?HarborLayer:parent.gameObject.layer;
                    for(int i=0;i<Joints;i++)
                    {
                        bones[i]=new GameObject("Joint "+i).transform;
                        bones[i].SetParent(Root,false);
                    }
                    var skin=Root.gameObject.AddComponent<SkinnedMeshRenderer>();
                    skin.sharedMesh=body.Mesh;skin.bones=bones;skin.rootBone=Root;
                    skin.sharedMaterials=body.Surfaces;
                    skin.localBounds=new Bounds(Vector3.up,new Vector3(3,3.5f,3));
                }
                private float look,runTime;
                public void StreetStep(float seconds,float pace,float glance)
                {
                    float run=Mathf.SmoothStep(0,1,Mathf.InverseLerp(1.85f,2.45f,pace));
                    idleTime+=seconds;
                    // Median toe speed while planted in the four neutral clips.
                    strideTime+=seconds*pace/(sex==0?1.44f:1.17f);
                    runTime+=seconds*pace/(sex==0?3.17f:2.98f);
                    float target=Mathf.Clamp01(pace*1.5f);
                    walkWeight=walkWeight<0?target:Mathf.MoveTowards(walkWeight,target,seconds*5);
                    if(walkWeight<1) Sample(sex==0?0:9,idleTime,1,0);
                    if(walkWeight>0 && run<1) Sample(5+sex,strideTime,1,0,walkWeight);
                    if(run>0) Sample(3+sex,runTime,1,0,run);
                    look=Mathf.MoveTowards(look,glance,seconds*87);
                    q[4]=Quaternion.Euler(0,look*.36f,0)*q[4];
                    q[5]=Quaternion.Euler(1.6f*Mathf.Sin(idleTime*1.3f),look,0)*q[5];
                    ApplyPose();
                }
                public void Step(float seconds,float pace,bool riding,float phase)
                {
                    idleTime+=seconds;
                    if(riding)
                    {
                        Sample(7+sex,idleTime,1,0);
                        Ride(phase);
                    }
                    else
                    {
                        // Match the distance travelled in each original walk cycle.
                        strideTime+=seconds*pace/(sex==0?1.40237f:1.29456f);
                        float target=pace>.01f?1:0;
                        walkWeight=walkWeight<0?target:Mathf.MoveTowards(walkWeight,target,seconds*5);
                        if(walkWeight<1) Sample(sex==0?0:9,idleTime,1,0);
                        if(walkWeight>0) Sample(5+sex,strideTime,1,0,walkWeight);
                    }
                    ApplyPose();
                }

                public Vector3 Joint(int index)=>p[index];
                private float taskTime;
                public void Respond(int role,float dt,float speed,float seated,float act,Vector3 handle,float grip,
                    Vector3 rail,float brace,float hand,Vector3 lead,Vector3 trail,float plant)
                {
                    if(speed>2.25f)
                    {
                        strideTime+=dt*speed/3.65f;
                        Sample(3+sex,strideTime,1,0);
                        walkWeight=1;
                    }
                    else Step(dt,speed,false,0);
                    if(seated>0) Sample(7+sex,idleTime,1,0,seated);
                    if(act>0)
                    {
                        // Match CMU hands and elbow poles to the Rocketbox stance.
                        // Ping-pong the takes to avoid a discontinuity on long calls.
                        taskTime+=dt;
                        Sample(10+role,taskTime,1,0,act);
                        var take=RescueMarkers[role]??=new Capture(RescueTakes[role],true);
                        float frame=Mathf.PingPong((taskTime+.3f)*take.Fps,take.Frames-1.001f);
                        int row=(int)frame*18;
                        Vector3 Marker(int j)=>Vector3.Lerp(take.P[row+j],take.P[row+j+18],frame-(int)frame);
                        var lean=Quaternion.Slerp(Quaternion.identity,Quaternion.FromToRotation(Vector3.up,Marker(2)),act*.42f);
                        for(int i=1;i<18;i++)
                        {
                            if(i>=10 && i<14) continue;
                            p[i]=p[0]+lean*(p[i]-p[0]);
                            q[i]=lean*q[i];
                        }
                        for(int k=0;k<2;k++)
                        {
                            int j=7+8*k,h=4+7*k;
                            Vector3 fore=Marker(h+2)-Marker(h+1),upper=Marker(h+1)-Marker(h);
                            float scale=((p[j+1]-p[j]).magnitude+(p[j+2]-p[j+1]).magnitude)/Mathf.Max(.01f,fore.magnitude+upper.magnitude);
                            var target=p[j]+(upper+fore)*scale;
                            Chain(j,target,upper,act*(role==0?.95f:.8f));
                        }
                        if(role>0)
                        {
                            var right=role switch {
                                1=>new Vector3(.18f,1.17f,.38f),
                                2=>new Vector3(.16f,.69f,.51f),
                                _=>new Vector3(.19f,.48f,.54f)};
                            var left=role==1?new Vector3(-.1f,1.19f,.48f):new Vector3(-.14f,right.y,.46f);
                            float pin=act*(role==1?.84f:.59f);
                            Chain(7,left,new Vector3(-.4f,-.36f,-.16f),pin);
                            Chain(15,right,new Vector3(.42f,-.39f,-.14f),pin);
                            if(role==1)
                                Chain(7,p[17]+new Vector3(-.04f,0,.165f),new Vector3(-.35f,-.36f,0),act);
                            if(role==2)
                            {
                                var latch=new Vector3(-.465f,.198f,.23f)+
                                    Quaternion.Euler(0,0,SceneWorker.CaseAngle(act))*new Vector3(.105f,.136f,0);
                                Chain(7,latch,new Vector3(-.32f,-.4f,.05f),Mathf.Clamp01(act*1.6f));
                            }
                            if(role==3)
                            {
                                var socket=new Vector3(.045f,.483f,.371f);
                                Chain(15,socket,new Vector3(.42f,-.18f,.04f),act*.92f);
                                Chain(7,p[17]+new Vector3(-.052f,0,.135f),new Vector3(-.3f,-.21f,.05f),act*.92f);
                            }
                        }
                    }
                    if(plant!=0)
                    {
                        var knee=Vector3.forward+Vector3.right*Mathf.Sign(plant)*.22f;
                        Chain(10,plant<0?lead:trail,knee,Mathf.Abs(plant),true);
                        Chain(18,plant>0?lead:trail,knee,Mathf.Abs(plant),true);
                    }
                    if(brace>0)
                    {
                        var side=Mathf.Sign(plant);
                        Chain(side<0?7:15,rail,new Vector3(side*.29f,-.3f,-.13f),brace);
                    }
                    if(grip>0)
                    {
                        int j=hand<0?7:15;
                        var reach=handle-p[j];
                        float length=(p[j+1]-p[j]).magnitude+(p[j+2]-p[j+1]).magnitude;
                        // Transfer weight before extending the arm. Keep both ankle
                        // targets in place while bending down to low car handles.
                        var shift=reach.normalized*(grip*Mathf.Clamp(reach.magnitude-length-.047f,0,.42f));
                        if(shift.sqrMagnitude>.000001f)
                        {
                            var pivot=p[0];
                            var radius=p[j]-pivot;
                            var lean=Quaternion.RotateTowards(Quaternion.identity,
                                Quaternion.FromToRotation(radius,radius+shift*.75f),27);
                            for(int i=1;i<18;i++)
                            {
                                if(i>=10 && i<14) continue;
                                p[i]=pivot+lean*(p[i]-pivot);
                                q[i]=lean*q[i];
                            }
                            var residual=radius+shift-(p[j]-pivot);
                            var hips=Vector3.ClampMagnitude(residual,.245f);
                            hips.y=Mathf.Min(hips.y,.028f);
                            var leftAnkle=p[12];
                            var rightAnkle=p[20];
                            for(int i=0;i<Joints;i++) p[i]+=hips;
                            Chain(10,leftAnkle,Vector3.forward,1,true);
                            Chain(18,rightAnkle,Vector3.forward,1,true);
                            var shoulder=Vector3.ClampMagnitude(residual-hips,.072f);
                            for(int k=j-1;k<=j+2;k++) p[k]+=shoulder;
                        }
                        var wrist=handle-(handle-p[j]).normalized*.056f;
                        Chain(j,wrist,new Vector3(hand*.3f,-.42f,-.1f),grip);
                    }
                    ApplyPose();
                }

                public void Sample(int motion,float time,float scale,float offset,float blend=1)
                {
                    var c=Clips[motion]??=new Capture(Motions[motion]);
                    float frame=Mathf.Repeat(time*c.Fps,c.Frames-1);
                    int a=(int)frame;
                    float u=frame-a;
                    for(int i=0;i<Joints;i++)
                    {
                        int j=a*Joints+i;
                        var point=Vector3.Lerp(c.P[j],c.P[j+Joints],u)*scale+Vector3.up*offset;
                        var rotation=Quaternion.Slerp(c.Q[j],c.Q[j+Joints],u);
                        p[i]=blend>=1?point:Vector3.Lerp(p[i],point,blend);
                        q[i]=blend>=1?rotation:Quaternion.Slerp(q[i],rotation,blend);
                    }
                }
                public void Apply(Vector3 at,Vector3 facing)
                {
                    Root.SetPositionAndRotation(at,Quaternion.LookRotation(facing,Vector3.up));
                    ApplyPose();
                }

                private void ApplyPose()
                {
                    for(int i=0;i<Joints;i++)
                    {
                        bones[i].localPosition=p[i];bones[i].localRotation=q[i];
                    }
                }
                public void Seat(Vector3 hip,bool driver,bool bus,float dt,float steer,float brake)
                {
                    idleTime+=dt;
                    Sample(7+sex,idleTime,1,0);
                    Root.localPosition=hip-p[0];
                    float glance=Mathf.Sin(idleTime*1.14f)*Mathf.Pow(Mathf.Max(0,Mathf.Sin(idleTime*.72f)),3);
                    var lean=Quaternion.Euler(brake*(driver?5:8),0,-steer*3);
                    for(int j=1;j<Joints;j++)
                    {
                        if((j>=10 && j<=13) || j>=18) continue;
                        p[j]=p[0]+lean*(p[j]-p[0]);
                        q[j]=lean*q[j];
                    }
                    q[5]=Quaternion.Euler(-brake*4,(driver?17:28)*glance+steer*16,0)*q[5];
                    if(driver)
                    {
                        for(int k=0;k<2;k++)
                        {
                            float s=k==0?-1:1;
                            var axis=bus?new Vector3(0,.86f,-.5f):new Vector3(0,.4f,-.92f);
                            var rim=Quaternion.AngleAxis(steer*48,axis)*new Vector3(s*.138f,0,0);
                            var target=p[0]+new Vector3(0,bus?.288f:.436f,bus?.411f:.474f)+rim;
                            Chain(7+k*8,target,new Vector3(s*.21f,-.46f,-.066f),1);
                        }
                    }
                    ApplyPose();
                    if(dt>0) return;
                    var skin=Root.GetComponent<SkinnedMeshRenderer>();
                    skin.localBounds=new Bounds(Vector3.up*.8f,new Vector3(.78f,1.4f,1.2f));
                    skin.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                }
                private void Chain(int j,Vector3 tip,Vector3 pole,float weight,bool leg=false)
                {
                    var a=p[j];var b=p[j+1];var c=p[j+2];
                    var reach=Vector3.Lerp(c,tip,weight)-a;
                    float length=((b-a).magnitude+(c-b).magnitude)*.5f;
                    var end=a+Vector3.ClampMagnitude(reach,2*length-.002f);
                    var mid=Bend(a,end,Vector3.Lerp(b-a,pole,weight),length);
                    q[j]=Quaternion.FromToRotation(b-a,mid-a)*q[j];
                    var rot=Quaternion.FromToRotation(c-b,end-mid);
                    q[j+1]=rot*q[j+1];
                    if(leg) p[j+3]+=end-c;
                    else q[j+2]=rot*q[j+2];
                    p[j+1]=mid;p[j+2]=end;
                }
                public Vector3 Drink(float sip)
                {
                    var cup=Vector3.Lerp(new Vector3(.145f,.378f,.465f),p[5]+new Vector3(.02f,.012f,.143f),sip);
                    Chain(15,cup+new Vector3(.064f,0,-.068f),new Vector3(.25f,-.39f,-.21f),Mathf.SmoothStep(0,1,sip*3));
                    return cup;
                }

                public Vector3 Ride(float crank)
                {
                    // Rotate the seated capture about the saddle, keeping the
                    // wrists on the grips and the balls of the feet on the pedals.
                    var hip=new Vector3(.015f*Mathf.Cos(crank),1.018f,-.205f);
                    var lean=Quaternion.Euler(28,0,0);
                    var basePoint=p[0];
                    for(int i=0;i<Joints;i++)
                    {
                        bool leg=i>=10 && i<14 || i>=18;
                        var tilt=leg?Quaternion.identity:lean;
                        p[i]=hip+tilt*(p[i]-basePoint);
                        q[i]=tilt*q[i];
                    }
                    q[5]=Quaternion.Euler(-23,0,0)*q[5];
                    for(int k=0;k<2;k++)
                    {
                        int s=k*2-1;
                        Chain(7+k*8,new Vector3(s*.243f,1.085f,.327f),new Vector3(s*.19f,-.24f,-.15f),1);
                        var pedal=new Vector3(s*.126f,.35f+s*.17f*Mathf.Sin(crank),s*.17f*Mathf.Cos(crank));
                        Chain(10+k*8,pedal+new Vector3(0,.097f,-.078f),new Vector3(s*.037f,0,1),1,true);
                    }
                    return p[5]+new Vector3(0,.172f,.036f);
                }

                public void Swing(float angle)
                {
                    var tilt=Quaternion.Euler(angle*18,0,0);
                    for(int i=0;i<Joints;i++)
                    {
                        p[i]=tilt*p[i];q[i]=tilt*q[i];
                    }
                    for(int k=0;k<2;k++)
                    {
                        int s=k*2-1;
                        Chain(7+k*8,new Vector3(s*.324f,.435f,-.435f*Mathf.Tan(angle*.5f)),new Vector3(s*.21f,-.25f,0),1);
                        Chain(10+k*8,new Vector3(s*.089f,-.24f+.18f*angle,.405f+.171f*angle),Vector3.forward,1,true);
                    }
                }

                // CMU 06_15 and 102_27. Retarget marker directions onto the
                // Rocketbox limb lengths, then constrain wrists to the live ball.
                public void Play(int id,float time,Vector3? ball,float reach,float dribble,float jump,float dip,float look)
                {
                    float phase=Mathf.Repeat(time,6);
                    bool shooting=id==2;
                    var clip=shooting?(shot??=new Capture("06_15",true)):(guard??=new Capture("102_27",true));
                    float frame=shooting?Mathf.Clamp(68+(phase-2)*30,0,clip.Frames-1):
                        Mathf.PingPong(time*24,clip.Frames-1);
                    Vector3 Marker(int index)
                    {
                        int i=(int)frame;
                        return Vector3.Lerp(clip.P[i*18+index],clip.P[Mathf.Min(clip.Frames-1,i+1)*18+index],frame-i);
                    }
                    float mix=shooting?1-Mathf.SmoothStep(0,1,(phase-2.7f)/.7f):id==3?1:.32f;
                    var shift=Vector3.up*(jump-dip);
                    for(int i=0;i<Joints;i++) p[i]+=shift;
                    var axis=Marker(2)-Marker(0);
                    var lean=Quaternion.Slerp(Quaternion.identity,Quaternion.FromToRotation(Vector3.up,axis),mix*.64f);
                    for(int i=1;i<Joints;i++)
                    {
                        if(i>=10 && i<14 || i>=18) continue;
                        p[i]=p[0]+lean*(p[i]-p[0]);q[i]=lean*q[i];
                    }
                    q[5]=Quaternion.Euler(-look*24,0,0)*q[5];
                    for(int k=0;k<2;k++)
                    {
                        int s=k*2-1,j=7+8*k,h=4+7*k;
                        var foot=Marker(h+5)-Marker(0);
                        var step=new Vector3(Mathf.Clamp(foot.x,-.38f,.38f),0,Mathf.Clamp(foot.z,-.36f,.36f));
                        step.y=.104f+jump+Mathf.Clamp(Marker(h+5).y-.09f,0,.082f)*(1-reach);
                        Chain(j+3,step,Marker(h+4)-Marker(h+3)+Vector3.forward*.38f,Mathf.Max(mix,.45f),true);
                        var goal=p[j]+Marker(h+2)-Marker(h);
                        var elbow=Marker(h+1)-Marker(h);
                        goal=Vector3.Lerp(p[j+2],goal,mix);
                        if(ball.HasValue)
                        {
                            goal=ball.Value+new Vector3(s*.15f,0,-.08f);
                            if(dribble>0) goal=Vector3.Lerp(goal,k==0?p[j]+new Vector3(-.19f,-.31f,.31f):ball.Value+new Vector3(0,.14f,-.08f),dribble);
                        }
                        else if(reach>0) goal=Vector3.Lerp(goal,p[j]+new Vector3(0,.47f,.29f),reach);
                        Chain(j,goal,elbow+Vector3.back*.14f,1);
                    }
                }
            }

            private readonly Dictionary<int,List<PlayerRig>> actors=new();
            private readonly int[] occupied=new int[Bodies.Length];
            private static bool unavailable;
            private PlayerRig Actor(int body,Vector3 at)
            {
                if(!closeWalk || unavailable || (at-eye).sqrMagnitude>110*110) return null;
                if(!actors.TryGetValue(body,out var list)) actors[body]=list=new List<PlayerRig>();
                int slot=occupied[body];
                if(slot==list.Count)
                {
                    if(!File.Exists(RigPath(Bodies[body]))) { unavailable=true;return null; }
                    var asset=Costumes[body]??=new QuayBody(Bodies[body],owner.materials["Quay linen"]);
                    list.Add(new PlayerRig(asset,renderer.transform));
                }
                occupied[body]++;
                var rig=list[slot];
                if(!rig.Root.gameObject.activeSelf) rig.Root.gameObject.SetActive(true);
                return rig;
            }
            private void StreetActor(int id,float time,float pace)
            {
                int gender=id%2;
                var rig=Actor(((id>>3)%2==0?6:10)+gender,origin);
                if(rig==null) return;
                rig.Sample(pace>0?5+gender:0,time*(pace>0?pace/1.4f:1)+id%7,1,0);
                rig.Apply(origin,z);
                x=y=z=Vector3.zero;
            }
            private void RetireActors()
            {
                foreach(var pair in actors)
                    for(int j=occupied[pair.Key];j<pair.Value.Count;j++)
                        if(pair.Value[j].Root.gameObject.activeSelf) pair.Value[j].Root.gameObject.SetActive(false);
            }
        }
    }
}

