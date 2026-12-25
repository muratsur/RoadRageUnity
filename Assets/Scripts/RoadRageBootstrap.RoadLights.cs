using System.Collections.Generic;
using UnityEngine;

namespace RoadRage.UnityRemake
{
    public sealed partial class RoadRageBootstrap
    {
        private RoadLampPool roadLamps;
        internal bool LowBeams => (RoadPath.Route!=null && (AfterDark || dayTime==DayTime.Evening)) ||
            activeWeather!=WeatherKind.Clear || (headlightBeam && headlightBeam.enabled);
        internal Transform BeamObserver => car;

        private Material Lens(string name,Color color,float glow)
        {
            string key="Driving lens "+name;
            if(materials.TryGetValue(key,out var found)) return found;
            var m=MakeMaterial(key,color,.16f,.69f);
            if(glow>0)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor",color*glow);
            }
            return m;
        }

        private RoadLampPool RoadLamps
        {
            get
            {
                if(roadLamps) return roadLamps;
                roadLamps=gameObject.AddComponent<RoadLampPool>();
                var ice=new Color(.97f,.968f,.891f);
                var scarlet=new Color(1f,.028f,.006f);
                var amber=new Color(1f,.129f,.004f);
                roadLamps.Setup(this,new[]{
                    Lens("off",new Color(.34f,.38f,.41f),0),
                    Lens("running",ice,.56f),Lens("low",ice,5.8f),
                    Lens("tail off",new Color(.46f,.018f,.016f),0),
                    Lens("tail",scarlet,.64f),Lens("stop",scarlet,6.3f),
                    Lens("tinted amber",new Color(.46f,.136f,.014f),0),Lens("indicator",amber,6.8f)
                },HasCommandLineFlag("-lampcheck"));
                return roadLamps;
            }
        }

        // Patrol models have a textured body without individual lens submeshes.
        private void PatrolLenses(Transform root,Bounds b)
        {
            var groups=new List<Renderer>[4];
            for(int i=0;i<4;i++) groups[i]=new List<Renderer>();
            float l=b.extents.z,x=b.extents.x*.641f,h=b.size.y*.415f;
            for(int s=-1;s<=1;s+=2)
            {
                int turn=s<0?2:3;
                void Strip(int circuit,float y,float z,float width,float height)
                {
                    var renderer=FleetPart(root,RoadLamps.Idle(circuit),new Vector3(s*x,y,z),
                        new Vector3(width,height,.084f));
                    groups[circuit].Add(renderer);
                }
                Strip(0,h,l-.031f,.28f,.078f);
                Strip(1,h*1.14f,-l+.028f,.252f,.089f);
                Strip(turn,h-.069f,l-.031f,.19f,.039f);
                Strip(turn,h*1.14f-.079f,-l+.028f,.185f,.043f);
            }
            RoadLamps.Register(root,groups,new Vector3(0,h,l));
        }
    }

    // A single post-physics pass updates all lenses and shares four unshadowed
    // low beams. Distance to the player, not traffic spawn order, sets priority.
    [DefaultExecutionOrder(14000)]
    internal sealed class RoadLampPool : MonoBehaviour
    {
        private RoadRageBootstrap owner;
        private Material[] lenses;
        private bool trace;
        private readonly List<FleetRoadLights> fleet=new();
        private readonly Light[] beams=new Light[4];
        private readonly FleetRoadLights[] closest=new FleetRoadLights[4];
        private readonly float[] distance=new float[4];
        private int reported;
        internal Material Idle(int circuit)=>lenses[circuit==0?0:circuit==1?3:6];

        internal void Setup(RoadRageBootstrap world,Material[] finishes,bool diagnostic)
        {
            owner=world;
            lenses=finishes;
            trace=diagnostic;
        }

        internal void Register(Transform root,List<Renderer>[] groups,Vector3 front)
        {
            for(int i=0;i<4;i++)
                if(groups[i]==null || groups[i].Count==0)
                    throw new System.IO.InvalidDataException(root.name+" missing lamp circuit "+i);
            fleet.Add(new FleetRoadLights(root,groups,front,lenses));
        }

        private Light NewBeam()
        {
            var spot=new GameObject("Traffic low beam").AddComponent<Light>();
            spot.transform.SetParent(transform,false);
            spot.type=LightType.Spot;
            spot.color=new Color(1,.952f,.834f);
            spot.range=31f;
            spot.spotAngle=47f;
            spot.innerSpotAngle=22f;
            spot.shadows=LightShadows.None;
            return spot;
        }

        private void LateUpdate()
        {
            var observer=owner.BeamObserver;
            bool night=owner.LowBeams;
            for(int k=0;k<beams.Length;k++){distance[k]=75*75;closest[k]=null;}
            int mask=0;
            for(int n=fleet.Count-1;n>=0;n--)
            {
                var vehicle=fleet[n];
                var root=vehicle.Root;
                if(!root){fleet.RemoveAt(n);continue;}
                if(!root.gameObject.activeInHierarchy) continue;
                vehicle.Tick(night,trace);
                mask|=vehicle.State;
                if(!observer || !vehicle.Project) continue;
                float d=(observer.position-root.position).sqrMagnitude;
                if(d>=distance[beams.Length-1]) continue;
                int index=beams.Length-1;
                while(index>0 && distance[index-1]>d)
                {
                    closest[index]=closest[index-1];
                    distance[index]=distance[index-1];
                    index--;
                }
                closest[index]=vehicle;
                distance[index]=d;
            }
            for(int i=0;i<beams.Length;i++)
            {
                var vehicle=closest[i];
                if(vehicle==null){if(beams[i]) beams[i].enabled=false;continue;}
                if(!beams[i]) beams[i]=NewBeam();
                var spot=beams[i];
                var root=vehicle.LampFrame;
                spot.transform.SetPositionAndRotation(root.TransformPoint(vehicle.Front+Vector3.forward*.18f),
                    root.rotation*Quaternion.Euler(7,0,0));
                spot.intensity=8f*Mathf.InverseLerp(75,48,Mathf.Sqrt(distance[i]));
                spot.enabled=true;
                mask|=32;
            }
            if(trace && (mask & ~reported)!=0)
            {
                reported|=mask;
                Debug.Log($"RR_ROAD_LIGHTS count={fleet.Count} seen={reported} low={night} projected={closest[0]!=null}");
            }
        }

        private void OnDisable()
        {
            foreach(var spot in beams) if(spot) spot.enabled=false;
        }
    }

    internal sealed class FleetRoadLights
    {
        internal readonly Transform Root;
        internal readonly Transform LampFrame;
        internal readonly Vector3 Front;
        private readonly List<Renderer>[] groups;
        private readonly Material[] lenses;
        private readonly int[] previous={-1,-1,-1,-1};
        private TrafficCarController driver;
        private LocalTransit bus;
        private PoliceVehicleController police;
        private bool attached;
        private int trip,side,pending;
        private float pendingSince,lastPulse=-1f;
        private float speed,lateral,stopUntil,flashStart,flashUntil;
        internal bool Project {get;private set;}
        internal int State {get;private set;}

        internal FleetRoadLights(Transform root,List<Renderer>[] lamps,Vector3 nose,Material[] finishes)
        {
            Root=root;groups=lamps;Front=nose;lenses=finishes;
            var suspension=root.GetComponent<FleetSuspension>();
            LampFrame=suspension?suspension.Body:root;
        }
        private void Set(int circuit,int finish)
        {
            if(previous[circuit]==finish) return;
            previous[circuit]=finish;
            foreach(var r in groups[circuit]) if(r) r.sharedMaterial=lenses[finish];
        }

        internal void Tick(bool low,bool diagnostic)
        {
            // The mesh is constructed before the controller is added and parented.
            if(!attached)
            {
                driver=Root.GetComponentInParent<TrafficCarController>();
                bus=Root.GetComponentInParent<LocalTransit>();
                police=Root.GetComponentInParent<PoliceVehicleController>();
                if(police) lateral=police.LateralOffset;
                attached=true;
            }
            float now=Time.time,dt=Time.deltaTime;
            bool wreck=driver?driver.IsWreck:police && police.IsWrecked;
            float velocity=driver?driver.SpeedKph:police?police.SpeedKph:0f;
            float steer=driver?driver.LampSteering:0;
            if(police && dt>0)
            {
                steer=(police.LateralOffset-lateral)/dt;
                lateral=police.LateralOffset;
            }
            if(driver && trip!=driver.LampTrip)
            {
                trip=driver.LampTrip;
                speed=velocity;
                side=pending=0;
                lastPulse=-1f;
                stopUntil=flashUntil=0;
            }
            if(!wreck && dt>0)
            {
                if((driver && driver.BrakeApplied) || speed-velocity>3.6f*dt || (driver && velocity<.8f))
                    stopUntil=now+.31f;
                // Reject alternating contact corrections before latching either direction.
                // Complete at least one on/off cycle before accepting a reversal.
                int request=Mathf.Abs(steer)>.48f && velocity>2 ? (steer<0?-1:1) : 0;
                if(request!=pending)
                {
                    pending=request;
                    pendingSince=now;
                }
                if(request!=0 && now-pendingSince>=.115f &&
                   (side==0 || request==side || now-lastPulse>=.66f))
                {
                    if(side!=request || now>=flashUntil) flashStart=now;
                    side=request;
                    // Finish whole pulses so clearing the steering input cannot
                    // leave a one-frame flash at the end of a manoeuvre.
                    float cycles=Mathf.Max(2f,Mathf.Ceil((now-flashStart+.28f)/.67f));
                    flashUntil=flashStart+cycles*.67f;
                }
            }
            speed=velocity;
            if(wreck){side=pending=0;stopUntil=0;}
            bool brake=now<stopUntil;
            bool blink=wreck ? Mathf.Repeat(now,.74f)<.37f :
                now<flashUntil && Mathf.Repeat(now-flashStart,.67f)<.343f;
            if(blink && !wreck) lastPulse=now-Mathf.Repeat(now-flashStart,.67f);
            bool left=blink && (wreck || side<0);
            bool right=blink && (wreck || side>0);
            if(bus)
            {
                brake=bus.Brake;
                left=bus.Signal<0 && Mathf.Repeat(now,.67f)<.34f;
                right=bus.Signal>0 && Mathf.Repeat(now,.67f)<.34f;
            }
            Project=low && !wreck && (driver || police || bus);
            // Only unbound inspection models use posed inputs for still captures.
            if(diagnostic && !driver && !police && Root.position.y>2000)
            {
                brake=Root.localPosition.z<0;
                left=Root.localPosition.x<0;
                right=!left;
            }
            Set(0,wreck?0:low?2:1);
            Set(1,brake?5:low?4:3);
            Set(2,left?7:6);
            Set(3,right?7:6);
            int state=driver || police ? (low?1:0)|(brake?2:0)|(left?4:0)|(right?8:0)|(wreck?16:0) : 0;
            if(diagnostic && driver && !wreck && ((state^State)&14)!=0)
                Debug.Log($"RR_LAMP_EVENT {Root.name} #{trip} t={now:F2} kph={velocity:F1} brake={brake} left={left} right={right} steer={steer:F2}");
            State=state;
        }
    }
}

