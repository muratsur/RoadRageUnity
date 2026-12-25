using UnityEngine;

namespace RoadRage.UnityRemake
{
    internal sealed partial class FleetSuspension
    {
        internal float PlatformHeight=>radius*2+.19f;
        internal float LeadingAxle=>axles[axles.Length-1];
        internal float TrailingAxle=>axles[0];
        internal void RollTowed(float metres)
        {
            for(int i=0;i<wheels.Length-2;i++)
            {
                phase[i]=Mathf.Repeat(phase[i]+metres/radius*Mathf.Rad2Deg,360);
                if(damage==null)
                    wheels[i].localRotation=Quaternion.AngleAxis(phase[i],Vector3.right)*Quaternion.Euler(0,i%2==0?180:0,0);
            }
        }
    }

    public sealed partial class TrafficCarController
    {
        internal bool Responding {get;private set;}
        internal bool AtScene {get;private set;}
        internal bool RecoveryAssigned;
        internal bool ReadyToTow=>Ragdolled?ragdollRestTime>.5f:SpeedKph<=6 && !IsAirborne;
        private float parkStation;
        internal float RecoveryLane;
        private bool backing,leaving;

        internal void AssignScene(float target,float side,bool reverse)
        {
            Responding=OnCall=true;
            backing=reverse;
            parkStation=target;
            laneDrift=side*(RoadPath.LaneWidth*.5f+.87f);
            visualPlaced=false;
            PlaceOnRoad();
        }

        internal void LeaveScene()
        {
            leaving=true;
            AtScene=backing=OnCall=false;
        }

        private void DriveToScene()
        {
            float dt=Time.deltaTime;
            float sign=backing?-Direction:Direction;
            float gap=leaving?1000:Mathf.Max(0,(parkStation-RoadDistance)*sign);
            if(backing)
            {
                float lane=RoadPath.LaneLateral(RoadDistance,LaneFraction);
                float shoulder=Mathf.Sign(LaneFraction)*(RoadPath.LaneWidth*.5f+.87f);
                float blend=Mathf.SmoothStep(0,1,Mathf.InverseLerp(31,3,gap));
                laneDrift=Mathf.MoveTowards(laneDrift,Mathf.Lerp(shoulder,RecoveryLane-lane,blend),dt*3);
            }
            else if(leaving) laneDrift=Mathf.MoveTowards(laneDrift,0,dt*1.3f);
            float desired=Mathf.Min(leaving?18:backing?6:23,Mathf.Sqrt(2*4.5f*gap));
            // The emergency shoulder is also an escape lane. Do not drive
            // through a queued car, another responder or the player.
            var bodies=VehicleContacts.Vehicles;
            for(int i=0;i<bodies.Count;i++)
            {
                var v=bodies[i];
                if(!Relevant(v) || Mathf.Abs(v.ContactLateral-LaneOffset)>HalfWidth+v.ContactHalfWidth+.15f) continue;
                float dz=(v.ContactDistance-RoadDistance)*sign;
                if(dz<=0 || dz>85) continue;
                float available=Mathf.Max(0,dz-HalfLength-v.ContactHalfLength-1.3f);
                desired=Mathf.Min(desired,Mathf.Sqrt(2*5f*available));
            }
            BrakeApplied=desired*3.6f<currentSpeedKph || desired<.5f;
            currentSpeedKph=Mathf.MoveTowards(currentSpeedKph,desired*3.6f,(BrakeApplied?25:14)*dt);
            RoadDistance+=sign*Mathf.Min(gap,currentSpeedKph/3.6f*dt);
            separation=Mathf.MoveTowards(separation,0,dt);
            LampSteering=backing?-Mathf.Sign(LaneOffset)*Direction:0;
            AtScene=!leaving && gap<.45f && currentSpeedKph<2;
        }

        internal void Hook()
        {
            if(Ragdolled)
            {
                var rb=GetComponent<Rigidbody>();
                if(rb) rb.isKinematic=true;
                Ragdolled=false;
            }
            if(hitch) hitch.Straighten();
            ActiveCars.Remove(this);
            enabled=false;
        }

        internal void Recover()
        {
            RecoveryAssigned=false;
            if(!IsWreck) return;
            RoadDistance=PlayerDistance-200;
            Recycle();
            wreckAge=verticalVelocity=verticalOffset=0;
            if(!ActiveCars.Contains(this)) ActiveCars.Add(this);
            PlaceOnRoad();
            enabled=true;
        }
    }

    public sealed partial class RoadRageBootstrap
    {
        internal TrafficCarController Dispatch(Transform parent,int type,float target,float side,float dir)
        {
            bool tow=type==3;
            var root=new GameObject(new[]{"Incident patrol","Incident fire","Incident ambulance","Wheel lift recovery"}[type]);
            root.transform.SetParent(parent,false);
            Renderer[] lamps=null;
            if(type==0)
            {
                if(!FitPolice(root.transform,out _,true))
                {
                    BuildCivilian(root.transform,PassengerKey(1),PolicePaint);
                    if(TryGetCombinedBounds(root,out var b)) EquipPatrol(root.transform,b,true);
                }
                else root.transform.GetChild(0).localPosition=Vector3.down*.16f;
                var flash=root.GetComponentInChildren<CheckpointFlash>();
                if(flash) flash.enabled=false;
                lamps=System.Array.FindAll(root.GetComponentsInChildren<Renderer>(),r=>r.name=="Patrol blue" || r.name=="Patrol red");
            }
            else if(tow)
            {
                BuildCivilian(root.transform,LocalModel("carrier"));
                var rig=root.GetComponent<FleetSuspension>();
                var steel=FleetFinish("Recovery steel",new Color(.19f,.21f,.22f),.76f);
                var paint=FleetFinish("Recovery yellow",new Color(.95f,.51f,.035f),.31f);
                var amber=FleetFinish("Recovery beacon",new Color(1,.42f,.02f));
                amber.EnableKeyword("_EMISSION");
                amber.SetColor("_EmissionColor",new Color(4,1.2f,.02f));
                TryGetLocalFootprint(root,out float length,out _);
                for(int i=-1;i<=1;i+=2)
                {
                    FleetPart(rig.Body,steel,new Vector3(.8f*i,1.38f,-length+.83f),new Vector3(.14f,.47f,1.72f));
                    FleetPart(rig.Body,paint,new Vector3(.81f*i,1.64f,-length+.78f),new Vector3(.17f,.12f,1.8f));
                }
                var a=FleetPart(rig.Body,amber,new Vector3(-.74f,1.8f,-length+.4f),new Vector3(.3f,.18f,.19f));
                var b=FleetPart(rig.Body,amber,new Vector3(.74f,1.8f,-length+.4f),new Vector3(.3f,.18f,.19f));
                root.AddComponent<RecoveryFlash>().Bind(a,b);
                FleetPart(rig.Body,steel,new Vector3(0,1.34f,-length+.38f),new Vector3(1.65f,.18f,.23f));
                FleetPart(rig.Body,paint,new Vector3(0,.51f,-length-.38f),new Vector3(.26f,.21f,1.19f));
                FleetPart(rig.Body,steel,new Vector3(0,.51f,-length-.9f),new Vector3(2,.15f,.24f));
            }
            else lamps=BuildResponse(root.transform,type==1?2:1);
            var car=root.AddComponent<TrafficCarController>();
            if(type==1) car.Role=TrafficCarController.VehicleRole.FireTruck;
            if(type==2) car.Role=TrafficCarController.VehicleRole.Ambulance;
            if(TryGetLocalFootprint(root,out var l,out var w)) car.SetFootprint(l,w);
            if(lamps!=null && lamps.Length>=2) root.AddComponent<EmergencyVehicle>().Bind(car,lamps,AmericanLights,type==1);
            float spawn=target+dir*(tow?32:-85);
            car.Initialize(spawn,-side*RoadPath.DriveSide,tow?16:74,dir);
            car.AssignScene(target,side,tow);
            return car;
        }

        internal Transform LiftFork(Transform parent,out Transform arm)
        {
            var steel=FleetFinish("Recovery steel",new Color(.19f,.21f,.22f),.76f);
            var yellow=FleetFinish("Recovery yellow",new Color(.95f,.51f,.035f),.31f);
            arm=FleetPart(parent,steel,Vector3.zero,new Vector3(.35f,.19f,1)).transform;
            var fork=new GameObject("Axle cradle").transform;
            fork.SetParent(parent,false);
            FleetPart(fork,steel,Vector3.zero,new Vector3(2.46f,.13f,.3f));
            for(int s=-1;s<=1;s+=2)
            {
                FleetPart(fork,yellow,new Vector3(s*.99f,.057f,0),new Vector3(.58f,.102f,.84f));
                for(int t=-1;t<=1;t+=2)
                    FleetPart(fork,steel,new Vector3(s*.99f,.148f,t*.38f),new Vector3(.58f,.16f,.1f));
            }
            return fork;
        }

        internal Transform DeployRamps(TrafficCarController carrier,float rear,float height)
        {
            var hinge=new GameObject("Recovery ramps").transform;
            hinge.SetParent(carrier.transform,false);
            hinge.localPosition=new Vector3(0,height-.18f,-rear);
            hinge.localRotation=Quaternion.Euler(-Mathf.Atan2(height,4.65f)*Mathf.Rad2Deg,0,0);
            var steel=FleetFinish("Ramp treads",new Color(.34f,.36f,.38f),.65f);
            var edge=FleetFinish("Recovery yellow",new Color(.95f,.51f,.035f),.31f);
            float length=Mathf.Sqrt(4.65f*4.65f+height*height);
            for(int sign=-1;sign<=1;sign+=2)
            {
                FleetPart(hinge,steel,new Vector3(.78f*sign,0,-length*.5f),new Vector3(.57f,.085f,length));
                FleetPart(hinge,edge,new Vector3(1.044f*sign,.05f,-length*.5f),new Vector3(.04f,.054f,length));
                for(int j=1;j<17;j++)
                    FleetPart(hinge,steel,new Vector3(.78f*sign,.048f,-length*j/17),new Vector3(.49f,.025f,.046f));
            }
            return hinge;
        }

        internal void ConeLine(Transform holder,float start,float side,float dir)
        {
            Material orange=FleetFinish("Rescue orange",new Color(.98f,.18f,.012f));
            Material tape=FleetFinish("Reflective tape",new Color(.94f,.96f,.92f));
            var rubber=FleetFinish("Recovery rubber",new Color(.07f,.073f,.073f));
            for(int i=0;i<7;i++)
            {
                if(i==2 || i==5) continue; // Keep both cab steps and door sweeps clear.
                float z=start-dir*i*3.35f;
                float x=side*(RoadPath.HalfWidthAt(z)-1.58f+i*.056f);
                var t=new GameObject("Safety cone").transform;
                t.SetParent(holder,false);
                t.SetPositionAndRotation(RoadPath.Point(z,x,.033f),RoadPath.Rotation(z));
                FleetPart(t,rubber,new Vector3(0,.027f,0),new Vector3(.42f,.055f,.42f));
                for(int j=0;j<8;j++)
                {
                    var ring=GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    ring.transform.SetParent(t,false);
                    ring.transform.localPosition=new Vector3(0,.09f+j*.075f,0);
                    float w=.34f-.035f*j;
                    ring.transform.localScale=new Vector3(w,.038f,w);
                    ring.GetComponent<Collider>().enabled=false;
                    ring.GetComponent<Renderer>().sharedMaterial=j==3 || j==5?tape:orange;
                }
            }
        }

        internal TrafficCarController StageRecovery(Transform group)
        {
            var root=new GameObject("Recovery test wreck");
            root.transform.SetParent(group,false);
            BuildCivilian(root.transform,HasCommandLineFlag("-towheavy")?LocalModel("delivery"):PassengerKey(1));
            var car=root.AddComponent<TrafficCarController>();
            TryGetLocalFootprint(root,out float l,out float w);
            car.SetFootprint(l,w);
            car.Initialize(TrafficCarController.PlayerDistance+62,-.55f,0,1,true,15);
            root.GetComponent<CarCrashDamage>().Impact(root.GetComponent<FleetSuspension>().Body,new Vector3(.2f,.61f,l-.36f),.87f);
            return car;
        }
    }

    internal sealed class RecoveryFlash : MonoBehaviour
    {
        private Renderer a,b;
        internal void Bind(Renderer left,Renderer right){a=left;b=right;}
        private void Update(){a.enabled=Mathf.Repeat(Time.time*2.4f,1)<.5f;b.enabled=!a.enabled;}
    }

    internal sealed class CrashResponse : MonoBehaviour
    {
        private RoadRageBootstrap world;
        private readonly TrafficCarController[] team=new TrafficCarController[4];
        private TrafficCarController wreck;
        private PoliceVehicleController police;
        private Transform load,scene;
        private Vector3 origin;
        private Quaternion pose;
        private LineRenderer cable;
        private Transform cones,ramps,fork,boom;
        private FleetSuspension cargo;
        private float lastTow;
        private float bedHeight,bedRear;
        private bool suppressed;
        private float station,side,dir,elapsed,work,loading,departure,scan;
        private int removed;
        private bool test,reported,hauling;
        private int trip;
        private float half,x;
        private readonly RoadRageBootstrap.SceneWorker[] workers=new RoadRageBootstrap.SceneWorker[4];
        private static CrashResponse active;
        internal static bool Closure(out Vector2 at,out Vector2 size)
        {
            at=size=default;
            var r=active;
            if(!r || !r.isActiveAndEnabled || !r.scene || r.departure>0) return false;
            float outer=RoadPath.HalfWidthAt(r.station)+RoadPath.ShoulderWidth;
            float inner=Mathf.Max(0,Mathf.Abs(r.x)-2);
            at=new Vector2(r.side*(inner+outer)*.5f,r.station-r.dir*7);
            size=new Vector2((outer-inner)*.5f,r.half+27);
            return true;
        }
        private static float Player=>TrafficCarController.PlayerDistance;
        internal void Setup(RoadRageBootstrap game)
        {
            world=game;
            test=RoadRageBootstrap.HasCommandLineFlag("-dispatchcheck") && !string.IsNullOrEmpty(RoadRageBootstrap.CommandLineValue("-shot="));
        }

        private void Start()
        {
            if(test)
            {
                if(RoadRageBootstrap.HasCommandLineFlag("-responsefast")) Time.timeScale=2;
                // The parked test player cannot reach a checkpoint during a full response.
                var timer=world.GetComponent<RoadRageB500Stages>();
                if(timer) timer.enabled=false;
                world.StageRecovery(transform);
                Camera.main.gameObject.AddComponent<RecoveryCamera>().response=this;
            }
        }

        private void FindCrash()
        {
            float best=510;
            foreach(var car in TrafficCarController.All)
            {
                if(!car || !car.isActiveAndEnabled || !car.IsWreck || car.Responding || car.RecoveryAssigned || !car.ReadyToTow) continue;
                float gap=car.RoadDistance-Player;
                if(gap< -10 || gap>=best) continue;
                best=gap;
                wreck=car;
            }
            foreach(var cop in PoliceVehicleController.OnRoad)
            {
                if(!cop || !cop.IsWrecked || cop.SpeedKph>6 || cop.RecoveryAssigned) continue;
                float gap=cop.RoadDistance-Player;
                if(gap< -10 || gap>=best) continue;
                best=gap;
                wreck=null;
                police=cop;
            }
            if(wreck)
            {
                station=wreck.RoadDistance;
                side=Mathf.Sign(wreck.LaneOffset);
                half=wreck.HalfLength;
                load=wreck.transform;
                trip=wreck.LampTrip;
                wreck.RecoveryAssigned=true;
            }
            else if(police)
            {
                station=police.RoadDistance;
                side=Mathf.Sign(police.LateralOffset);
                half=2.6f;
                load=police.transform;
                police.RecoveryAssigned=true;
            }
            else
            {
                if(!RoadFragment.Spill(out station)) return;
                half=2;
                side=RoadPath.DriveSide;
            }
            dir=side*RoadPath.DriveSide;
            x=wreck?wreck.LaneOffset:police?police.LateralOffset:side*(RoadPath.HalfWidthAt(station)-1.9f);
            active=this;
            scene=new GameObject("Road rescue").transform;
            scene.SetParent(transform,false);
            if(test) Debug.Log($"RR_DISPATCH call zone={world.FleetZone} target={(load?load.name:"spill")} station={station:F1}");
        }

        private void Update()
        {
            float dt=Time.deltaTime;
            if(dt<=0 || GameState.RunOver) return;
            if(!scene)
            {
                scan-=dt;
                if(scan<=0 && (!test || !reported)){scan=.7f;FindCrash();}
                return;
            }
            elapsed+=dt;
            if(test && elapsed>13 && Time.timeScale==2 && RoadRageBootstrap.HasCommandLineFlag("-responsefast")) Time.timeScale=4;
            if(station<Player-125 || station>Player+720 || elapsed>78 ||
                (wreck && (trip!=wreck.LampTrip || !wreck.IsWreck || wreck.Ragdolled && !wreck.ReadyToTow)) ||
                (!hauling && load && Mathf.Abs((wreck?wreck.RoadDistance:police.RoadDistance)-station)>9))
            {Finish(false);return;}
            int parked=0;
            bool ready=true,clear=true,boarded=true;
            if(!hauling && workers[3]==null && load) x=wreck?wreck.LaneOffset:police.LateralOffset;
            for(int i=0;i<4;i++)
            {
                if(elapsed<.2f+i*.85f) continue;
                if(!team[i])
                {
                    float offset=i==3?half+(half<3.05f?10.35f:7.2f):-half-7-i*13;
                    team[i]=world.Dispatch(scene,i,station+dir*offset,side,dir);
                    if(test) Debug.Log($"RR_DISPATCH sent={team[i].name}");
                }
                if(team[i].IsWreck){Finish(false);return;}
                if(i==3) team[i].RecoveryLane=x;
                if(team[i].AtScene)
                {
                    parked++;
                    if(workers[i]==null)
                    {
                        workers[i]=new RoadRageBootstrap.SceneWorker(world,scene,team[i],i,station,dir,side,x,half,wreck?wreck.HalfWidth:1.1f,load);
                        if(test) Debug.Log($"RR_CREW exit={i} elapsed={elapsed:F2} lane={team[i].LaneOffset:F2} wreck={x:F2}");
                    }
                }
                if(workers[i]!=null)
                {
                    workers[i].Tick(dt,work>=5);
                    ready&=workers[i].Ready;
                    clear&=workers[i].Clear;
                    boarded&=workers[i].Boarded;
                }
            }
            if(team[0] && team[0].AtScene && !cones && departure==0)
            {
                cones=new GameObject("Scene perimeter").transform;
                cones.SetParent(scene,false);
                world.ConeLine(cones,station-dir*half,side,dir);
            }
            if(workers[1]!=null && workers[1].Ready && !suppressed && load)
            {
                foreach(var damage in load.GetComponentsInChildren<CarCrashDamage>()) damage.Extinguish();
                suppressed=true;
            }
            if(parked<4 && departure==0) return;
            if(work<5 && !ready) return;
            if(work==0)
            {
                if(test) Debug.Log($"RR_DISPATCH secured elapsed={elapsed:F2}");
            }
            work+=dt;
            if(work<5)
            {
                removed+=RoadFragment.Sweep(station,work*5);
                return;
            }
            if(!clear) return;
            if(!hauling)
            {
                removed+=RoadFragment.Sweep(station,35);
                FallenLog.ClearSpill(station,35);
                hauling=true;
                if(load)
                {
                    bedRear=team[3].HalfLength-.5f;
                    bedHeight=team[3].GetComponent<FleetSuspension>().PlatformHeight;
                    if(half<3.05f) ramps=world.DeployRamps(team[3],bedRear,bedHeight);
                    else fork=world.LiftFork(scene,out boom);
                    cargo=load.GetComponent<FleetSuspension>();
                    lastTow=team[3].RoadDistance;
                    origin=load.position;
                    pose=load.rotation;
                    if(wreck) wreck.Hook();
                    else police.enabled=false;
                    cable=scene.gameObject.AddComponent<LineRenderer>();
                    cable.positionCount=2;
                    cable.widthMultiplier=.038f;
                    cable.sharedMaterial=team[3].GetComponentInChildren<Renderer>().sharedMaterial;
                }
                if(test) Debug.Log($"RR_DISPATCH loading recoveredParts={removed} wreck={load!=null}");
            }
            loading+=dt;
            if(ramps)
            {
                float extent=Mathf.Min(Mathf.Clamp01(loading/.65f),Mathf.Clamp01((6-loading)/.65f));
                ramps.localScale=new Vector3(1,1,Mathf.Max(.001f,extent));
            }
            if(!boarded || loading<6 && load) return;
            if(departure==0)
            {
                if(cable) cable.enabled=false;
                if(ramps) ramps.gameObject.SetActive(false);
                if(cones) cones.gameObject.SetActive(false);
                if(test) Debug.Log($"RR_DISPATCH departing boarded={boarded} elapsed={elapsed:F2}");
            }
            departure+=dt;
            for(int i=0;i<4;i++) if(i==3 || departure>i+1) team[i].LeaveScene();
            if(departure>12 || Mathf.Abs(team[3].RoadDistance-Player)>550) Finish(true);
        }

        private void LateUpdate()
        {
            if(!hauling || !load || !team[3]) return;
            var tow=team[3].transform;
            // Winch into line on the pavement before the front axle climbs.
            float align=Mathf.SmoothStep(0,1,Mathf.Clamp01(loading/1.8f));
            float pull=Mathf.SmoothStep(0,1,Mathf.Clamp01((loading-1.8f)/3.55f));
            bool flatbed=half<3.05f;
            float startZ=-bedRear-half-(flatbed?4.85f:1.75f);
            float z=Mathf.Lerp(startZ,flatbed?-1.52f:-bedRear-half-.63f,pull);
            float axle=cargo?cargo.LeadingAxle:half*.62f;
            float backAxle=cargo?cargo.TrailingAxle:-half*.62f;
            float front=flatbed?bedHeight*Mathf.Clamp01((z+axle+bedRear+4.65f)/4.65f):.64f*pull;
            float rear=flatbed?bedHeight*Mathf.Clamp01((z+backAxle+bedRear+4.65f)/4.65f):0;
            float rise=Mathf.Lerp(rear,front,-backAxle/(axle-backAxle));
            var end=flatbed?tow.TransformPoint(0,rise,z):
                RoadPath.Point(team[3].RoadDistance+dir*z,team[3].LaneOffset,.16f+rise);
            if(align<1)
            {
                end=Vector3.Lerp(origin,end,align);
                end.y=RoadPath.CenterY(RoadPath.StationNear(end,station))+.16f;
            }
            var aligned=flatbed?tow.rotation:RoadPath.Rotation(team[3].RoadDistance+dir*z)*Quaternion.Euler(0,dir<0?180:0,0);
            var rot=aligned*Quaternion.Euler(-Mathf.Atan2(front-rear,axle-backAxle)*Mathf.Rad2Deg,0,0);
            load.SetPositionAndRotation(end,Quaternion.Slerp(pose,rot,align));
            if(fork)
            {
                if(cargo) cargo.RollTowed((team[3].RoadDistance-lastTow)*dir);
                lastTow=team[3].RoadDistance;
                var pivot=tow.TransformPoint(0,.42f,-bedRear-.7f);
                var axleBase=load.TransformPoint(0,-.24f,axle);
                var tip=Vector3.Lerp(pivot,axleBase,Mathf.SmoothStep(0,1,loading/1.85f));
                fork.SetPositionAndRotation(tip,aligned);
                var reach=tip-pivot;
                if(reach.sqrMagnitude>.0001f)
                    boom.SetPositionAndRotation((pivot+tip)*.5f,Quaternion.LookRotation(reach));
                boom.localScale=new Vector3(.35f,.18f,reach.magnitude);
            }
            if(cable && cable.enabled)
            {
                cable.SetPosition(0,tow.TransformPoint(0,1.49f,-2.55f));
                cable.SetPosition(1,load.TransformPoint(0,.6f,half-.1f));
            }
        }

        internal void Inspect(Camera camera)
        {
            if(!scene) return;
            float focus=hauling?team[3].RoadDistance-(fork?6:2)*dir:station-10*dir;
            float offset=hauling?12:24;
            var eye=RoadPath.Point(focus-dir*offset,side*(RoadPath.HalfWidthAt(focus)-(hauling?10:16)),hauling?6:11);
            var aim=RoadPath.Point(focus,side*(RoadPath.HalfWidthAt(focus)-1),1);
            if(hauling && loading<6)
            {
                aim=RoadPath.Point(station+dir*(half+3),x,1);
                eye=aim+RoadPath.Rotation(station)*new Vector3(side*13,4,-dir*6);
            }
            if(!hauling && workers[0]!=null && elapsed>7)
            {
                int index=work>0?2:elapsed<10?0:elapsed<13?2:elapsed<17?1:3;
                if(workers[index]!=null && work<5)
                {
                    aim=workers[index].Position+Vector3.up;
                    eye=aim+RoadPath.Rotation(station)*new Vector3(side*(work>0?6:4),1.55f,dir*(index==0?-3:1.5f));
                }
            }
            int view=world.FleetZone switch {0=>0,6=>1,1=>2,_=>3};
            if(workers[view]!=null && workers[view].Passing)
            {
                aim=workers[view].Position+Vector3.up*.93f;
                eye=aim+RoadPath.Rotation(station)*new Vector3((view==3?side:-side)*4,1.05f,dir*(work>=5?2.5f:-2.5f));
            }
            camera.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(aim-eye));
            camera.fieldOfView=hauling?46:55;
        }

        private void Finish(bool cleared)
        {

            reported=true;
            if(wreck)
            {
                wreck.RecoveryAssigned=false;
                if(hauling) wreck.Recover();
            }
            if(police)
            {
                police.RecoveryAssigned=false;
                if(hauling) Destroy(police.gameObject);
            }
            if(test) Debug.Log($"RR_DISPATCH finish cleared={cleared} elapsed={elapsed:F1} removed={removed} restored={(wreck && wreck.enabled && !wreck.IsWreck)} flatbed={half<3.05f}");
            if(scene){scene.gameObject.SetActive(false);Destroy(scene.gameObject);}
            if(active==this) active=null;
            System.Array.Clear(workers,0,workers.Length);
            System.Array.Clear(team,0,team.Length);
            scene=load=cones=ramps=fork=boom=null;cargo=null;wreck=null;police=null;cable=null;
            suppressed=false;
            elapsed=work=loading=departure=0;
            hauling=false;
            removed=0;
            scan=1;
        }
    }
    [DefaultExecutionOrder(25000)]
    internal sealed class RecoveryCamera : MonoBehaviour
    {
        internal CrashResponse response;
        private void LateUpdate()
        {
            if(response) response.Inspect(GetComponent<Camera>());
        }
    }
}

