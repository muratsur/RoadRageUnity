using UnityEngine;

namespace RoadRage.UnityRemake
{
    public sealed partial class RoadRageBootstrap
    {
        internal interface IResponder
        {
            Vector3 Joint(int index);
            void Respond(int role,float dt,float speed,float seated,float act,Vector3 handle,float grip,Vector3 rail,float brace,float hand,Vector3 lead,Vector3 trail,float plant);
        }

        // A reversible route from the cab step, around the parked vehicles, to the job.
        internal sealed class SceneWorker
        {
            readonly IResponder rig;
            readonly CabDoor hinge;
            float passage;
            readonly Transform root,vest,tool,hat;
            readonly Vector3[] path;
            readonly Vector3 localSeat,localStep,focus;
            readonly Transform vehicle;
            readonly Quaternion facing;
            readonly int role;
            readonly LineRenderer hose,jet,tether;
            readonly Transform wrench,lid;
            readonly Vector3 hook;
            readonly Vector3 pump;
            int next;
            float exit,clock,action,spray;
            float maxError;
            int samples;
            readonly bool check=HasCommandLineFlag("-dispatchcheck");
            bool returning;
            internal bool Ready=>next==path.Length && action>.9f;
            internal bool Passing=>!Boarded && passage<1;
            internal bool Boarded {get;private set;}
            internal bool Clear=>returning && (role!=3 || next<path.Length-2);
            internal Vector3 Position=>root.position;
            static readonly Material[] uniform=new Material[4];

            static Transform Oval(Transform parent,Material mat,Vector3 p,Vector3 size)
            {
                var go=GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                var c=go.GetComponent<Collider>();
                c.enabled=false;
                Object.Destroy(c);
                go.GetComponent<Renderer>().sharedMaterial=mat;
                go.transform.SetParent(parent,false);
                go.transform.localPosition=p;
                go.transform.localScale=size;
                return go.transform;
            }
            static LineRenderer Line(Transform parent,Material mat,float width,int count)
            {
                var l=new GameObject(mat.name).AddComponent<LineRenderer>();
                l.transform.SetParent(parent,false);
                l.sharedMaterial=mat;
                l.widthMultiplier=width;
                l.positionCount=count;
                return l;
            }

            internal SceneWorker(RoadRageBootstrap game,Transform scene,TrafficCarController car,int job,
                float station,float dir,float side,float x,float half,float width,bool hasWreck)
            {
                role=job;
                root=new GameObject(new[]{"Patrol officer","Firefighter","Paramedic","Recovery operator"}[job]).transform;
                root.SetParent(scene,false);
                rig=RiverCrowd.NewResponder(job,root,game.FleetFinish("Crew fabric",Color.white,0));
                var skin=root.GetComponentInChildren<SkinnedMeshRenderer>();
                var surfaces=skin.sharedMaterials;
                if(!uniform[job])
                {
                    var tint=job switch {0=>new Color(.13f,.23f,.42f),1=>new Color(.34f,.32f,.28f),
                        2=>new Color(.14f,.48f,.55f),_=>new Color(.96f,.65f,.36f)};
                    uniform[job]=new Material(surfaces[0]){color=tint};
                }
                surfaces[0]=uniform[job];
                skin.sharedMaterials=surfaces;
                Material Finish(string key,Color color)=>game.FleetFinish(key,color,.05f);
                var navy=Finish("Duty navy",new Color(.035f,.057f,.095f));
                var red=Finish("Trauma kit",new Color(.78f,.035f,.018f));
                var tape=Finish("Silver tape",new Color(.88f,.92f,.83f));
                var lime=Finish("Safety lime",new Color(.85f,.98f,.05f));
                var cloth=job switch {0=>navy,1=>Finish("Turnout",new Color(.36f,.25f,.105f)),
                    2=>Finish("Medic green",new Color(.015f,.24f,.24f)),_=>Finish("Hi vis",new Color(1,.26f,.015f))};
                vest=new GameObject("Work vest").transform;
                vest.SetParent(root,false);
                float w=job==2?.385f:.465f;
                Oval(vest,cloth,Vector3.zero,new Vector3(w,.215f,.32f));
                Oval(vest,navy,Vector3.down*.21f,new Vector3(w+.01f,.04f,.33f));
                if(job!=0)
                {
                    foreach(float h in new[]{-.10f,.095f})
                    {
                        Oval(vest,lime,Vector3.up*h,new Vector3(w+.008f,.037f,.331f));
                        Oval(vest,tape,Vector3.up*h,new Vector3(w+.014f,.018f,.337f));
                    }
                }
                else
                {
                    hat=Oval(root,navy,Vector3.zero,new Vector3(.205f,.053f,.23f));
                    FleetPart(hat,navy,new Vector3(0,-.65f,.45f),new Vector3(.82f,.17f,.63f));
                    FleetPart(vest,Finish("Badge",new Color(.94f,.68f,.19f)),new Vector3(-.09f,.09f,.15f),new Vector3(.05f,.07f,.02f));
                }
                FleetPart(vest,navy,new Vector3(.165f,-.18f,.115f),new Vector3(.09f,.15f,.072f));
                tool=new GameObject("Hand equipment").transform;
                tool.SetParent(root,false);
                if(job==0)
                {
                    var wand=Finish("Traffic wand",Color.red);
                    wand.EnableKeyword("_EMISSION");
                    wand.SetColor("_EmissionColor",new Color(4,.22f,.01f));
                    Oval(tool,navy,Vector3.zero,new Vector3(.04f,.08f,.04f));
                    Oval(tool,wand,Vector3.up*.235f,new Vector3(.043f,.16f,.043f));
                }
                if(job==1)
                {
                    Oval(vest,navy,Vector3.back*.21f,new Vector3(.18f,.25f,.18f));
                    Oval(vest,lime,Vector3.back*.21f,new Vector3(.186f,.044f,.186f));
                    FleetPart(tool,navy,Vector3.forward*.09f,new Vector3(.07f,.08f,.31f));
                    FleetPart(tool,red,new Vector3(0,-.055f,.152f),new Vector3(.036f,.119f,.039f));
                    Oval(tool,tape,Vector3.forward*.241f,new Vector3(.085f,.024f,.085f)).localRotation=Quaternion.Euler(90,0,0);
                    hose=Line(root,Finish("Fire line",new Color(.88f,.49f,.1f)),.046f,5);
                    if(hasWreck) jet=Line(root,tape,.034f,3);
                }
                if(job==2)
                {
                    FleetPart(tool,red,Vector3.down*.234f,new Vector3(.21f,.192f,.38f));
                    FleetPart(tool,navy,Vector3.down*.139f,new Vector3(.19f,.01f,.353f));
                    for(int k=-1;k<=1;k++)
                        FleetPart(tool,tape,new Vector3(0,-.126f,.1f*k),new Vector3(.13f,.026f,.067f));
                    lid=new GameObject("Medical case lid").transform;
                    lid.SetParent(tool,false);
                    lid.localPosition=new Vector3(-.105f,-.136f,0);
                    FleetPart(lid,red,new Vector3(.105f,.026f,0),new Vector3(.21f,.052f,.38f));
                    foreach(int k in new[]{-1,1})
                        FleetPart(lid,navy,new Vector3(.105f,.09f,.081f*k),new Vector3(.025f,.092f,.024f));
                    FleetPart(lid,navy,new Vector3(.105f,.136f,0),new Vector3(.032f,.028f,.187f));
                    FleetPart(tool,tape,Vector3.down*.21f,new Vector3(.22f,.045f,.15f));
                    FleetPart(tool,tape,Vector3.down*.21f,new Vector3(.22f,.15f,.045f));
                }
                if(job==3)
                {
                    wrench=FleetPart(tool,navy,new Vector3(0,0,.105f),new Vector3(.039f,.04f,.29f)).transform;
                    Oval(tool,tape,Vector3.forward*.26f,new Vector3(.083f,.035f,.083f));
                    if(hasWreck) tether=Line(root,navy,.025f,3);
                }
                Vector3 At(float along,float across,float up=.025f)=>RoadPath.Point(station+along*dir,across,up);
                hook=At(half,x,.5f);
                float edge=RoadPath.HalfWidthAt(station);
                float flank=Mathf.Abs(x)+width+1.2f<edge+RoadPath.ShoulderWidth?side:-side;
                float door=job==3?flank:-side;
                hinge=new CabDoor(game,car,job,door*dir);
                float cab=(car.RoadDistance-station)*dir+hinge.Centre;
                float step=car.LaneOffset+door*(hinge.Width+.51f);
                vehicle=car.transform;
                localSeat=new Vector3(door*dir*.49f,hinge.Floor-(job==0?.45f:.48f),hinge.Centre-.18f);
                var seat=vehicle.TransformPoint(localSeat);
                pump=At(cab-3,car.LaneOffset+door*car.HalfWidth,.82f);
                localStep=new Vector3(door*dir*(hinge.Width+.47f),-.135f,hinge.Centre-.32f);
                var start=vehicle.TransformPoint(localStep);
                facing=RoadPath.Rotation(car.RoadDistance)*Quaternion.Euler(0,dir<0?180:0,0);
                float aisle=x+flank*(width+.58f);
                var corner=At(-half-1.35f,aisle);
                focus=job==0?At(-half-18,x):At(job==1?half-.55f:job==2?.35f:half,x,.83f);
                path=job switch {
                    0=>new[]{start,At(-half-3.7f,side*(edge-1.35f))},
                    1=>new[]{start,At(-half-4,step),corner,At(-half+.27f,aisle)},
                    2=>new[]{start,At(-half-4,step),At(-half-1.8f,aisle+flank*1.15f),At(.35f,aisle+flank*1.15f),At(.35f,aisle)},
                    _=>new[]{start,At(half+.72f,step),At(half+.59f,x+flank*.24f)}};
                root.SetPositionAndRotation(seat,facing);
            }

            internal static float CaseAngle(float progress)=>98*Ease(.62f,1,progress);
            static float Ease(float from,float to,float t)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(from,to,t));

            // Ankle targets are in cab space until the boot is planted.
            Vector3 Foot(bool first)
            {
                float t=passage-(first?0:.095f);
                float s=hinge.Sign;
                float z=hinge.Centre-(first?.32f:.5f);
                var inside=new Vector3(s*(first?.63f:.37f),hinge.Floor-.025f,hinge.Centre+.23f);
                var sill=new Vector3(s*(hinge.Width+.12f),role==0?.062f:hinge.Floor-.20f,z);
                var low=new Vector3(s*(hinge.Width+.19f),hinge.Floor-.66f,z);
                var ground=localStep+new Vector3(s*(first?.121f:-.121f),.102f,first?.068f:-.065f);
                Vector3 Step(Vector3 a,Vector3 b,float f)=>Vector3.Lerp(a,b,f)+Vector3.up*(.11f*Mathf.Sin(f*Mathf.PI));
                var p=Step(inside,sill,Ease(.21f,.43f,t));
                if(t>.43f && hinge.Floor>1.18f) p=Step(sill,low,Ease(.43f,.573f,t));
                if(t>.573f || hinge.Floor<=1.18f && t>.43f)
                    p=Step(hinge.Floor>1.18f?low:sill,ground,Ease(hinge.Floor>1.18f?.573f:.43f,.72f,t));
                return root.InverseTransformPoint(vehicle.TransformPoint(p));
            }

            internal void Tick(float dt,bool withdraw)
            {
                if(Boarded) return;
                clock+=dt;
                if(withdraw && !returning){returning=true;next=path.Length-2;}
                float pace=0,grip=0,plant=0,brace=0;
                bool outside=false;
                // Traffic can nudge a parked responder. Track the actual cab
                // for the final approach and the entire boarding transition.
                if(next<=0) path[0]=vehicle.TransformPoint(localStep);
                var look=vehicle.rotation;
                if(next<=0 && (next<0 || !returning))
                {
                    passage=Mathf.MoveTowards(passage,returning?0:1,dt/(role==0?2.68f:3.28f));
                    float angle=Ease(.066f,.32f,passage)*(1-Ease(.77f,.946f,passage));
                    hinge.Swing(angle);
                    exit=Ease(.27f,.77f,passage);
                    var seat=vehicle.TransformPoint(localSeat);
                    var at=Vector3.Lerp(seat,path[0],Ease(.19f,.663f,passage));
                    at.y=Mathf.Lerp(seat.y,path[0].y,Ease(.49f,.78f,passage));
                    // Keep the head under the jamb while shifting weight onto the running board.
                    at.y-=Mathf.Sin(exit*Mathf.PI)*(role==0?.018f:.067f);
                    at-=vehicle.forward*(.084f*Mathf.Sin(exit*Mathf.PI));
                    root.position=at;
                    float direction=Mathf.Sign(Vector3.Dot(path[0]-seat,vehicle.right));
                    look=vehicle.rotation*Quaternion.Euler(0,direction*(81*Ease(.16f,.47f,passage)-129*Ease(.51f,.78f,passage)),0);
                    outside=passage>.5f;
                    grip=outside?Ease(.63f,.763f,passage)*(1-Ease(.942f,1,passage)):
                        Ease(0,.072f,passage)*(1-Ease(.164f,.29f,passage));
                    brace=Ease(.25f,.37f,passage)*(1-Ease(.52f,.66f,passage));
                    if(outside)
                    {
                        var reach=hinge.Handle(true)-root.position;
                        reach.y=0;
                        if(reach.sqrMagnitude>.002f)
                            look=Quaternion.Slerp(look,Quaternion.LookRotation(reach)*Quaternion.Euler(0,direction*16,0),grip);
                    }
                    plant=1-Ease(.82f,.99f,passage);
                    if(passage>=1) next=1;
                    if(passage<=0)
                    {
                        if(check) Debug.Log($"RR_CONTACT role={role} samples={samples} maxPalmGap={maxError:F3}");
                        Boarded=true;root.gameObject.SetActive(false);return;
                    }
                }
                else
                {
                    bool working=next==path.Length;
                    var delta=(working?focus:path[next])-root.position;
                    delta.y=0;
                    if(delta.sqrMagnitude>.001f) look=Quaternion.LookRotation(delta);
                    if(!working)
                    {
                        pace=(role==1 || role==2) && delta.magnitude>2?3.8f:1.65f;
                        root.position=Vector3.MoveTowards(root.position,path[next],dt*pace);
                        if(root.position==path[next]) next+=returning?-1:1;
                    }
                }
                root.rotation=Quaternion.RotateTowards(root.rotation,look,dt*285);
                action=Mathf.MoveTowards(action,next==path.Length?1:0,dt*2);
                rig.Respond(role,dt,pace,1-exit,action,root.InverseTransformPoint(hinge.Handle(outside)),grip,root.InverseTransformPoint(hinge.Rail),brace,
                    outside?-hinge.Sign:hinge.Sign,plant>0?Foot(true):default,plant>0?Foot(false):default,plant*hinge.Sign);
                if(check && grip>.99f)
                {
                    var wrist=rig.Joint((outside?-hinge.Sign:hinge.Sign)<0?9:17);
                    maxError=Mathf.Max(maxError,Vector3.Distance(root.TransformPoint(wrist),hinge.Handle(outside))-.056f);
                    samples++;
                }
                if(passage>=.99f && !tool.gameObject.activeSelf) tool.localRotation=Quaternion.identity;
                tool.gameObject.SetActive(passage>=.99f);
                vest.localPosition=Vector3.Lerp(rig.Joint(0),rig.Joint(3),.62f);
                vest.localRotation=Quaternion.FromToRotation(Vector3.up,rig.Joint(3)-rig.Joint(0));
                if(hat) hat.localPosition=rig.Joint(5)+Vector3.up*.165f;
                tool.localPosition=rig.Joint(role==2?9:17);
                if(role==2)
                {
                    // Put the bag on the road and lift it again before walking.
                    tool.localPosition=Vector3.Lerp(tool.localPosition,new Vector3(-.36f,.334f,.23f),Ease(0,.68f,action));
                    lid.localRotation=Quaternion.Euler(0,0,CaseAngle(action));
                    var bag=tool.position;
                    bag.y=Mathf.Max(root.position.y+.334f,bag.y);
                    tool.position=bag;
                }
                if(wrench)
                {
                    tool.localRotation=Quaternion.identity;
                    if(tether)
                    {
                        tether.enabled=action>.36f;
                        if(tether.enabled)
                        {
                            tool.rotation=Quaternion.LookRotation(hook-tool.position);
                            var drum=vehicle.TransformPoint(0,.83f,-4.32f);
                            var tip=Vector3.Lerp(tool.TransformPoint(0,0,.26f),hook,action);
                            tether.SetPosition(0,drum);
                            tether.SetPosition(1,(drum+tip)*.5f-Vector3.up*.15f);
                            tether.SetPosition(2,tip);
                        }
                    }
                }
                if(hose)
                {
                    hose.enabled=passage>=.99f;
                    tool.localRotation=Quaternion.identity;
                    if(action>.01f) tool.rotation=Quaternion.Slerp(root.rotation,Quaternion.LookRotation(focus-tool.position),action);
                    var foot=root.position-root.forward*.45f;
                    hose.SetPosition(0,pump);
                    hose.SetPosition(1,new Vector3(pump.x,pump.y-.75f,pump.z));
                    hose.SetPosition(2,Vector3.Lerp(hose.GetPosition(1),foot,.7f));
                    hose.SetPosition(3,foot);
                    hose.SetPosition(4,tool.TransformPoint(0,0,-.065f));
                    if(Ready) spray+=dt;
                    if(jet && (jet.enabled=Ready && spray<3.1f))
                    {
                        tool.rotation=Quaternion.LookRotation(focus-tool.position);
                        jet.SetPosition(0,tool.position);
                        jet.SetPosition(1,Vector3.Lerp(tool.position,focus,.5f)+Vector3.up*.14f);
                        jet.SetPosition(2,focus+Vector3.right*Mathf.Sin(clock*5)*.23f);
                    }
                }
            }
        }
    }
}
