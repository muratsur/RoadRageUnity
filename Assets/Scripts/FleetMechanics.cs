using UnityEngine;

namespace RoadRage.UnityRemake
{
    internal sealed partial class FleetSuspension
    {
        private struct Corner
        {
            internal float load,toe,compression,rate;
            internal Vector3 bend;
            internal bool torn;
            internal GameObject loose;
        }
        private Corner[] damage;
        private FleetLattice frame;
        internal float Pull {get;private set;}
        internal float Resistance {get;private set;}

        private Vector3 Hub(int i)=>new Vector3(i%2==0?-halfTrack:halfTrack,radius,axles[i/2]);

        internal void LoadAxles(FleetLattice structure,Vector3 hit,Vector3 inward,float strength,bool test)
        {
            if(strength<.15f) return;
            frame=structure;
            float drag=0,bias=0;
            for(int i=0;i<wheels.Length;i++)
            {
                var centre=Hub(i);
                var distance=centre-hit;
                // Load propagates farther along the frame than across it.
                distance.z*=.73f;
                distance.y*=.85f;
                float reach=1.55f+radius;
                float force=strength*Mathf.Clamp01(1-distance.sqrMagnitude/(reach*reach));
                if(force<=.15f && damage==null) continue;
                damage??=new Corner[wheels.Length];
                ref Corner c=ref damage[i];
                float side=Mathf.Sign(centre.x);
                if(!c.torn && force>.15f)
                {
                    float stress=(force-.15f)/(heavy?.68f:.61f);
                    c.load=Mathf.Min(1.2f,c.load+stress*stress);
                    c.toe=Mathf.Clamp(c.toe+(inward.z*side-inward.x)*stress*12,-24,24);
                    c.bend=Vector3.ClampMagnitude(c.bend+inward*(stress*.12f),radius*.48f);
                    if(c.load>=1)
                    {
                        c.torn=true;
                        Power.BreakAxle(i);
                        if(!test)
                        {
                            var loose=Instantiate(wheels[i].gameObject,transform,false);
                            loose.name="Separated wheel";
                            loose.AddComponent<FreeWheel>().Launch(radius,side,driver?driver.SpeedKph/3.6f:0,inward);
                            c.loose=loose;
                        }
                        wheels[i].gameObject.SetActive(false);
                    }
                }
                float resistance=c.torn?1:Mathf.Min(1,c.load)*.52f;
                drag+=resistance;
                bias+=side*resistance*(i>=wheels.Length-2?1:.55f);
            }
            Resistance=Mathf.Clamp01(drag*(heavy?.52f:.88f));
            Pull=Mathf.Clamp(bias,-.85f,.85f);
            if(damage!=null) enabled=true;
        }

        private void RestPose(float offset)
        {
            Body.SetLocalPositionAndRotation(Vector3.up*offset,Quaternion.identity);
            for(int i=0;i<wheels.Length;i++)
                wheels[i].SetLocalPositionAndRotation(Hub(i)+Vector3.up*offset,
                    Quaternion.AngleAxis(phase[i],Vector3.right)*Quaternion.Euler(0,i%2==0?180:0,0));
        }

        private void ApplyDamagePose()
        {
            float front=0,rear=0,lean=0;
            for(int i=0;i<wheels.Length;i++)
            {
                var hub=Hub(i);
                ref Corner c=ref damage[i];
                float side=Mathf.Sign(hub.x);
                Vector3 rail=frame.Rail(hub.x*.68f,hub.z);
                float sag=(c.torn?.73f:.38f*c.load)*radius;
                sag=Mathf.Clamp(sag+rail.y,-.035f,.26f);
                // A bent strut loses preload and responds more slowly to road travel.
                if(driver && !driver.IsWreck && c.load>0)
                {
                    float travel=contact[i]-heave;
                    float target=sag-Mathf.Clamp(travel,-.04f,.04f)*c.load;
                    Spring(ref c.compression,ref c.rate,target,(heavy?10:14)/(1+c.load),Time.deltaTime);
                    sag=Mathf.Clamp(c.compression,-.04f,.28f);
                }
                if(i>=wheels.Length-2) front+=sag*.5f;
                else rear+=sag/(wheels.Length-2);
                lean+=side*sag/wheels.Length;
                if(c.torn) continue;
                var wheel=wheels[i];
                Vector3 shift=Vector3.ClampMagnitude(rail*.63f+c.bend,radius*.62f);
                float camber=-side*c.load*29;
                shift.y=-radius*(1-Mathf.Cos(camber*Mathf.Deg2Rad));
                wheel.localPosition+=shift;
                wheel.localRotation=Quaternion.Euler(0,c.toe,camber)*wheel.localRotation;
            }
            // Fit the sprung body to the surviving supports.
            var tilt=Quaternion.Euler(Mathf.Atan2(front-rear,baseLength)*Mathf.Rad2Deg,0,
                -Mathf.Atan2(lean,halfTrack)*Mathf.Rad2Deg);
            var pivot=new Vector3(0,radius,(rearCentre+axles[axles.Length-1])*.5f);
            Body.localPosition+=pivot-tilt*pivot-Vector3.up*((front+rear)*.5f);
            Body.localRotation=tilt*Body.localRotation;
        }

        private void OnDestroy()
        {
            foreach(var piece in castings) if(piece && piece.transform.parent) Destroy(piece);
            if(damage!=null) foreach(var c in damage) if(c.loose && c.loose.transform.parent) Destroy(c.loose);
        }

        internal void RestoreAxles()
        {
            ClearInternals();
            Power.Reset();
            frame=null;
            Resistance=Pull=0;
            if(damage==null) return;
            for(int i=0;i<damage.Length;i++)
            {
                if(damage[i].loose && damage[i].loose.transform.parent) Destroy(damage[i].loose);
                wheels[i].gameObject.SetActive(true);
            }
            damage=null;
            RestPose(driver?ContactOffset:0);
            ready=false;
        }

        internal void VerifyMechanics(Bounds bounds)
        {
            float peak=0;
            for(int i=0;i<wheels.Length;i++)
            {
                var hit=Hub(i);
                var direction=Vector3.left*Mathf.Sign(hit.x);
                var cage=new FleetLattice(bounds);
                LoadAxles(cage,hit,direction,.1f,true);
                if(damage!=null) throw new System.Exception("Light tap damaged axle");
                LoadAxles(cage,hit,direction,.52f,true);
                RestPose(0);
                ApplyDamagePose();
                if(damage[i].torn || Resistance<=0 || Pull*hit.x<=0 || Body.localPosition.y>=0)
                    throw new System.Exception(Body.name+" spring failure "+i);
                cage.Strike(hit,direction,.96f);
                for(int j=0;j<25;j++) cage.Advance();
                float bend=cage.Rail(hit.x*.68f,hit.z).magnitude;
                peak=Mathf.Max(peak,bend);
                LoadAxles(cage,hit,direction,.96f,false);
                if(!damage[i].loose || !damage[i].loose.GetComponent<FreeWheel>() || wheels[i].gameObject.activeSelf || !damage[i].torn || !(bend>.01f))
                    throw new System.Exception(Body.name+" hub failure "+i+" bend="+bend);
                RestoreAxles();
                if(!wheels[i].gameObject.activeSelf || Resistance!=0 || Pull!=0)
                    throw new System.Exception(Body.name+" axle reset");
            }
            Debug.Log($"RR_MECHANICS {Body.name} hubs={wheels.Length} rail={peak:F3} restored");
        }
    }

    // Free tyre on the same sampled road surface used by crash fragments.
    // Use the support of a tilted cylinder so it can settle on its side.
    internal sealed class FreeWheel : RoadFragment
    {
        private bool resting;
        private Mesh tyreMesh;
        private void OnDestroy(){if(tyreMesh) Destroy(tyreMesh);}
        protected override void Deflect(Vector3 v,float kick)
        {
            resting=false;
            velocity=v;
            spin=Vector3.Cross(Vector3.up,v)/radius+Vector3.forward*kick;
        }
        private Vector3 velocity,spin;
        private float radius,age;
        private bool display;
        internal void Launch(float r,float side,float speed,Vector3 inward)
        {
            radius=r;
            velocity=new Vector3(side*3.4f,3.3f,speed)+inward*1.6f;
            spin=new Vector3(speed/r,side*1.6f,-side*4.8f);
        }
        private void Start()
        {
            var root=transform.parent;
            display=transform.position.y>2000;
            if(!display) RegisterPiece(Mathf.Clamp(29*Mathf.Pow(radius/.35f,3),19,124),true);
            if(persistent)
            {
                var filter=GetComponent<MeshFilter>();
                tyreMesh=Instantiate(filter.sharedMesh);
                filter.sharedMesh=tyreMesh;
            }
            velocity=root.TransformDirection(velocity)*(display?.53f:1);
            spin=root.TransformDirection(spin);
            transform.SetParent(null,true);
        }
        private void Update()
        {
            age+=Time.deltaTime;
            if(!persistent && age>(display?45:12)){Destroy(gameObject);return;}
            if(resting) return;
            float remaining=Mathf.Min(.1f,Time.deltaTime);
            while(remaining>0)
            {
                float dt=Mathf.Min(remaining,1f/90);
                remaining-=dt;
                velocity.y-=9.81f*dt;
                transform.rotation=Quaternion.AngleAxis(spin.magnitude*dt*Mathf.Rad2Deg,spin.normalized)*transform.rotation;
                Vector3 p=transform.position+velocity*dt;
                float ground=display?2500:RoadPath.CenterY(RoadPath.StationNear(p,TrafficCarController.PlayerDistance))+.02f;
                float a=Mathf.Abs(transform.right.y);
                float support=radius*(Mathf.Sqrt(Mathf.Max(0,1-a*a))+.34f*a);
                if(p.y<=ground+support)
                {
                    p.y=ground+support;
                    if(velocity.y<0) velocity.y=-velocity.y*.41f;
                    Vector3 flat=new Vector3(velocity.x,0,velocity.z);
                    var slip=flat+Vector3.Cross(spin,Vector3.down*support);
                    var friction=Vector3.ClampMagnitude(-slip*.42f,7*dt);
                    velocity+=friction;
                    spin+=Vector3.Cross(Vector3.down,friction)/radius;
                    velocity-=Vector3.ClampMagnitude(flat,(.65f+4*a)*dt);
                    spin*=Mathf.Exp(-dt*(.6f+3*a));
                    resting=velocity.sqrMagnitude<.01f && spin.sqrMagnitude<.04f;
                }
                transform.position=p;
            }
        }
    }
}
