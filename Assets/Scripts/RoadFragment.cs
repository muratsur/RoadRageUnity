using UnityEngine;
using System.Collections.Generic;

namespace RoadRage.UnityRemake
{
    // Detached hardware lives in road space independently of the traffic pool.
    internal abstract class RoadFragment : MonoBehaviour
    {
        private const int Capacity=256;
        private static readonly List<RoadFragment> pieces=new(Capacity);
        private static readonly Dictionary<IRoadVehicle,Vector2> previous=new();
        private static readonly Dictionary<IRoadVehicle,(float until,float peak)> recovery=new();
        private TrafficCarController source;
        private IRoadVehicle last;
        private float kg,station,lane,bottom,top,width,length;
        private bool tyre,isolated;
        private Vector2 prior,current;
        private Vector2 travel;
        internal static int Count=>pieces.Count;
        internal static int Sweep(float station,float radius)
        {
            int total=0;
            for(int i=pieces.Count-1;i>=0;i--)
            {
                var piece=pieces[i];
                if(!piece || piece.isolated || Mathf.Abs(piece.current.y-station)>radius) continue;
                Retire(i);
                total++;
            }
            return total;
        }
        internal static bool Spill(out float station)
        {
            foreach(var p in pieces)
            {
                if(!p || p.isolated || p.kg<4 || p.travel.sqrMagnitude>1) continue;
                float gap=p.current.y-TrafficCarController.PlayerDistance;
                if(gap< -12 || gap>300) continue;
                station=p.current.y;
                return true;
            }
            station=0;
            return false;
        }
        internal static bool Hazard(int i,TrafficCarController viewer,out Vector2 at,out Vector2 half,out Vector2 speed)
        {
            var part=pieces[i];
            at=part.current;
            half=new Vector2(part.width,part.length);
            speed=part.travel;
            return !part.isolated && part.source!=viewer && part.bottom<1.8f &&
                   (part.tyre || part.kg>=4 && part.top>.065f);
        }
        private Bounds shape;
        private Vector3 position;
        private Quaternion rotation;
        private float grace;
        protected bool persistent;
        internal void StageObstacle(bool wheel)=>RegisterPiece(wheel?32:153,wheel);
        protected abstract void Deflect(Vector3 velocity,float spin);

        protected void RegisterPiece(float mass,bool wheel=false,float? origin=null)
        {
            source=GetComponentInParent<TrafficCarController>();
            if(!source && !origin.HasValue) return; // garage and inspection stands
            kg=mass;
            tyre=wheel;
            shape=GetComponent<MeshFilter>().sharedMesh.bounds;
            station=origin ?? source.RoadDistance;
            Sample();
            prior=current;
            if(pieces.Count>=Capacity)
            {
                int victim=0;
                for(int i=1;i<pieces.Count;i++)
                    if(pieces[i].kg<pieces[victim].kg) victim=i;
                if(kg<pieces[victim].kg){Destroy(gameObject);return;}
                Retire(victim);
            }
            isolated=source && source.name=="Debris test car";
            pieces.Add(this);
            persistent=true;
        }

        protected virtual void OnDisable()
        {
            if(!persistent) return;
            pieces.Remove(this);
            persistent=false;
        }

        private static void Retire(int i)
        {
            var part=pieces[i];
            pieces.RemoveAt(i);
            if(!part) return;
            part.persistent=false;
            Destroy(part.gameObject);
        }

        internal static void ClearRoad()
        {
            for(int i=pieces.Count-1;i>=0;i--) Retire(i);
            previous.Clear();
            recovery.Clear();
        }

        internal static void Forget(IRoadVehicle car)
        {
            previous.Remove(car);
            recovery.Remove(car);
        }

        private void Sample()
        {
            var tr=transform;
            if(persistent && position==tr.position && rotation==tr.rotation) return;
            position=tr.position;
            rotation=tr.rotation;
            Vector3 p=tr.TransformPoint(shape.center);
            station=RoadPath.StationNear(p,station);
            var side=RoadPath.Right(station);
            var fwd=RoadPath.Forward(station);
            var centre=RoadPath.Center(station);
            lane=Vector3.Dot(p-centre,side);
            current=new Vector2(lane,station+Vector3.Dot(p-centre,fwd));
            Vector3 r=tr.right,u=tr.up,f=tr.forward,e=Vector3.Scale(shape.extents,tr.lossyScale);
            float Extent(Vector3 axis)=>Mathf.Abs(Vector3.Dot(axis,r)*e.x)+
                Mathf.Abs(Vector3.Dot(axis,u)*e.y)+Mathf.Abs(Vector3.Dot(axis,f)*e.z);
            width=Extent(side);length=Extent(fwd);
            float h=Extent(Vector3.up);
            bottom=p.y-centre.y-.02f-h;top=bottom+2*h;
        }

        // Segment / expanded box in the moving vehicle frame. Retain both
        // end positions so even an oncoming car at low FPS can't skip a tyre.
        private static bool Slab(float a,float d,float extent,ref float first,ref float end)
        {
            if(Mathf.Abs(d)<.00001f) return Mathf.Abs(a)<=extent;
            float lo=(-extent-a)/d,hi=(extent-a)/d;
            first=Mathf.Max(first,Mathf.Min(lo,hi));
            end=Mathf.Min(end,Mathf.Max(lo,hi));
            return first<=end;
        }
        internal static void Resolve(List<IRoadVehicle> cars)
        {
            float dt=Time.deltaTime;
            if(dt<=0 || pieces.Count==0) return;
            for(int i=pieces.Count-1;i>=0;i--)
            {
                var p=pieces[i];
                if(!p){Retire(i);continue;}
                p.Sample();
                p.travel=Vector2.ClampMagnitude((p.current-p.prior)/dt,90);
                float gap=p.station-TrafficCarController.PlayerDistance;
                if(gap< -155 || gap>1050 || Mathf.Abs(p.lane)>RoadPath.HalfWidthAt(p.station)+8)
                    Retire(i);
            }
            for(int i=cars.Count-1;i>=0;i--)
            {
                var car=cars[i];
                if(!car.ContactActive || car is TrailerHitch) { Forget(car); continue; }
                var now=new Vector2(car.ContactLateral,car.ContactDistance);
                if(!previous.TryGetValue(car,out var before) || (now-before).sqrMagnitude>Mathf.Pow(2+dt*115,2))
                    before=now;
                previous[car]=now;
                float w=car.ContactHalfWidth,l=car.ContactHalfLength;
                for(int j=0;j<pieces.Count;j++)
                {
                    var p=pieces[j];
                    if(p.isolated || Mathf.Abs(now.y-p.current.y)>l+p.length+3+dt*220) continue;
                    p.Contact(car,before,now,w,l,dt);
                }
            }
            foreach(var p in pieces) p.prior=p.current;
            if(pieces.Count==0) previous.Clear();
        }

        // Isolated screenshot-mode checks use real spawned meshes and the
        // same moving-box contact code as the live traffic pass.
        internal static RoadFragment Find(TrafficCarController donor,int kind)
        {
            return pieces.Find(p=>p.source==donor && (kind==0?p.tyre:kind==1?p.kg>=150:p is LooseFleetPart && p.kg>=14));
        }
        internal void Probe(TrafficCarController victim,bool severe)
        {
            Sample();
            prior=current;
            if(!persistent || !GetComponent<MeshFilter>().sharedMesh || transform.parent)
                throw new System.Exception("Debris was not retained");
            float w=victim.ContactHalfWidth,l=victim.ContactHalfLength;
            var offset=new Vector2(-.78f*w,0);
            var step=new Vector2(0,l+length+1)*victim.Direction;
            var from=current+offset-step;
            var to=current+offset+step;
            var miss=Vector2.right*(width+w+4);
            float speed=victim.SpeedKph;
            Contact(victim,from+miss,to+miss,w,l,.15f);
            if(victim.SpeedKph!=speed) throw new System.Exception("False debris contact");
            Contact(victim,from,to,w,l,.15f);
            float after=victim.SpeedKph;
            Contact(victim,from,to,w,l,.15f);
            if(after>=speed || victim.SpeedKph!=after || severe!=victim.IsWreck)
                throw new System.Exception($"Contact failure {name} {speed} -> {after} wreck={victim.IsWreck} height {bottom} to {top}");
            Debug.Log($"RR_PROBE {name} persisted kg={kg:F1} kph={speed:F1}->{after:F1} wreck={victim.IsWreck} repeat=blocked miss=clear");
        }

        private void Contact(IRoadVehicle car,Vector2 before,Vector2 now,float w,float l,float dt)
        {
            if(kg<.08f || top<car.ContactHeight+.015f || bottom>car.ContactHeight+1.65f) return;
            Vector2 start=prior-before,finish=current-now,delta=finish-start;
            float enter=0,exit=1;
            bool touch=Slab(start.y,delta.y,l+length,ref enter,ref exit) &&
                       Slab(start.x,delta.x,w+width,ref enter,ref exit);
            if(ReferenceEquals(source,car))
            {
                if(!touch) source=null;
                return;
            }
            if(ReferenceEquals(last,car))
            {
                if(!touch) last=null;
                return;
            }
            if(!touch || Time.time<grace) return;
            Vector2 contact=start+delta*enter;
            // Flat hardware between the tyre tracks passes below the sump.
            float track=Mathf.Abs(contact.x)-w*.78f;
            bool underWheel=Mathf.Abs(track)<=width+.165f;
            if(!underWheel && top<car.ContactHeight+.16f) return;
            var traffic=car as TrafficCarController;
            var player=car as ArcadeCarController;
            var cop=car as PoliceVehicleController;
            if(!traffic && !player && !cop) return;
            float direction=traffic?traffic.Direction:1;
            float speed=(traffic?traffic.SpeedKph:player?player.SpeedKph:cop.SpeedKph)/3.6f;
            Vector2 partSpeed=(current-prior)/dt;
            var relative=new Vector2(Mathf.Clamp((now.x-before.x)/dt,-12,12),speed*direction)-partSpeed;
            float closing=relative.magnitude;
            if(closing<1.6f) return;
            float side=Mathf.Sign(contact.x);
            float mass=traffic?traffic.DebrisMass:player?Mathf.Clamp(l*w*840,1100,3600):1950;
            float gain=mass/(mass+kg);
            float lift=underWheel?Mathf.Clamp01((top-bottom)/.42f):0;
            float bias=side*Mathf.Clamp01(Mathf.Abs(contact.x)/w);
            Vector2 throwSpeed=partSpeed+relative*(gain*.78f)+Vector2.right*bias*Mathf.Min(7,closing*.19f);
            Vector3 launch=RoadPath.Forward(station)*throwSpeed.y+RoadPath.Right(station)*throwSpeed.x;
            launch+=Vector3.up*Mathf.Clamp(closing*(tyre?.155f:.092f),.65f,6);
            Deflect(launch,side*Mathf.Min(35,closing*.87f));
            last=car;
            grace=Time.time+.075f;
            // A cluster of gears causes a single handling upset, but every
            // piece can be swept away and become a hazard for a following car.
            if(kg<2) return;
            float impulse=closing*(1-gain)*1.16f;
            float climb=lift*Mathf.Clamp01(kg/26f)*Mathf.Min(5.5f,closing*.14f)*Mathf.Clamp01(1900/mass);
            float severity=Mathf.Clamp01((impulse+climb*(tyre?1.35f:.81f))/9f);
            if(severity<.035f) return;
            if(recovery.TryGetValue(car,out var recent) && recent.until>Time.time && recent.peak>=severity*.74f) return;
            recovery[car]=(Time.time+.23f,severity);
            var kick=-relative.normalized*impulse;
            kick.x-=bias*(climb*.83f+impulse*.5f);
            kick.y-=direction*climb*.32f;
            if(traffic) traffic.HitRoadPart(kick,contact,severity,climb);
            else if(player)
            {
                player.FleetRecoil(kick);
                if(climb>1.4f) player.LaunchAirtime(climb*.77f);
            }
            else if(cop && !cop.IsWrecked)
            {
                cop.SpeedKph=Mathf.Max(0,cop.SpeedKph+kick.y*3.6f);
                cop.ApplyContactPush(0,kick.x*.12f);
                if(severity>.7f) cop.WreckCop(false);
            }
            if(severity>.26f) CrashEffects.Active?.PlayAt(transform.position);
            if(RoadRageBootstrap.HasCommandLineFlag("-debrischeck"))
                Debug.Log($"RR_SECONDARY {name} kg={kg:F1} closing={closing:F1} severity={severity:F2} victim={car.GetType().Name}");
        }
    }

    internal sealed class PassRock : RoadFragment
    {
        float d,x,h,vx,vy,vz,spin,radius;
        Vector3 pivot;
        bool falling;
        internal void Set(float station,int side,Bounds bounds)
        {
            d=station;
            x=side*(RoadPath.HalfWidthAt(d)+2.45f);
            float scale=.58f/Mathf.Max(.01f,bounds.size.magnitude);
            pivot=bounds.center*scale;
            radius=bounds.extents.y*scale;
            transform.localScale=Vector3.one*scale;
            h=2.75f;
            GetComponent<Renderer>().enabled=false;
            vx=-side*3.65f;
            spin=side*470;
            Pose();
        }
        private void Pose()
        {
            transform.position=RoadPath.Point(d,x,h+radius)-transform.rotation*pivot;
        }
        private void Update()
        {
            float dt=Time.deltaTime;
            if(!falling)
            {
                float gap=d-TrafficCarController.PlayerDistance;
                if(gap>91 || gap<12) return;
                falling=true;
                GetComponent<Renderer>().enabled=true;
                RegisterPiece(94,false,d);
                Debug.Log($"RR_US550 rockfall station={d} side={Mathf.Sign(x)}");
            }
            if(dt<=0) return;
            if(h<=0 && Mathf.Abs(vx)+Mathf.Abs(vz)<.02f && vy==0) return;
            d+=vz*dt;
            x+=vx*dt;
            h+=(vy-4.905f*dt)*dt;
            vy-=9.81f*dt;
            if(h<=0)
            {
                h=0;
                vy=vy< -1.3f?-vy*.29f:0;
                vx=Mathf.MoveTowards(vx,0,dt*3.8f);
                vz=Mathf.MoveTowards(vz,0,dt*4.1f);
                spin=Mathf.MoveTowards(spin,0,dt*500);
            }
            transform.Rotate(RoadPath.Forward(d),spin*dt,Space.World);
            Pose();
        }
        protected override void Deflect(Vector3 velocity,float angular)
        {
            vx=Vector3.Dot(velocity,RoadPath.Right(d));
            vz=Vector3.Dot(velocity,RoadPath.Forward(d));
            vy=velocity.y;
            spin=angular*Mathf.Rad2Deg;
        }
    }

    internal sealed partial class FleetSuspension
    {
        internal Vector3 FrontHub=>Hub(wheels.Length-1);
        internal Vector3 MotorMount=>new Vector3(0,radius+.16f,motorZ);
    }
    public sealed partial class RoadRageBootstrap
    {
        private System.Collections.IEnumerator DebrisTrial()
        {
            yield return new WaitForSeconds(1);
            float station=TrafficCarController.PlayerDistance+360;
            TrafficCarController Create(float speed,float direction)
            {
                var root=new GameObject("Debris test car");
                BuildCivilian(root.transform,PassengerKey(0));
                var car=root.AddComponent<TrafficCarController>();
                car.Initialize(station,.32f,speed,direction);
                car.enabled=false;
                return car;
            }
            var donor=Create(0,1);
            var rig=donor.GetComponent<FleetSuspension>();

            var damage=donor.gameObject.AddComponent<CarCrashDamage>();
            damage.Impact(rig.Body,rig.FrontHub,1);
            damage.Impact(rig.Body,rig.MotorMount,1);
            yield return null;
            yield return null;
            var wheel=RoadFragment.Find(donor,0);
            var block=RoadFragment.Find(donor,1);
            var panel=RoadFragment.Find(donor,2);
            Debug.Log($"RR_DONOR wheel={wheel!=null} block={block!=null} panel={panel!=null}");
            damage.Repair();
            Destroy(donor.gameObject);
            yield return new WaitForSeconds(15);
            void Check(RoadFragment part,float speed,float direction,bool severe)
            {
                if(!part){Debug.LogError("RR_PROBE missing fragment");return;}
                var victim=Create(speed,direction);
                try {part.Probe(victim,severe);}
                catch(System.Exception e){Debug.LogError(e);}
                victim.gameObject.SetActive(false);
                Destroy(victim.gameObject);
            }
            Check(wheel,160,1,true);
            Check(block,165,-1,true);
            Check(panel,36,1,false);
            yield return new WaitForSeconds(.45f);
            Debug.Log("RR_DEBRIS_TEST complete");
        }
    }

    public sealed partial class TrafficCarController
    {
        internal float DebrisMass=>FleetMass*1000;
        internal void HitRoadPart(Vector2 kick,Vector2 contact,float severity,float climb)
        {
            if(Ragdolled || HasDetonated) return;
            if(!fleetRig)
            {
                currentSpeedKph=Mathf.Max(0,currentSpeedKph+kick.y*Direction*3.6f);
                separation=Mathf.Clamp(separation+kick.x*.2f,-MaxSeparation,MaxSeparation);
                return;
            }
            var p=new Vector3(Mathf.Clamp(contact.x*Direction,-HalfWidth,HalfWidth),.35f,
                Mathf.Clamp(contact.y*Direction,-HalfLength,HalfLength));
            ApplyFleetHit(new FleetHit{Point=p,Change=kick,Severity=severity},severity>.57f);
            if(!IsWreck && climb>1.4f) LaunchAirtime(climb*.65f);
        }
    }
}

