using UnityEngine;
using System.Collections.Generic;
using Part=RoadRage.UnityRemake.RunningGearKit.Part;

namespace RoadRage.UnityRemake
{
    internal sealed partial class FleetSuspension
    {
        internal RunningGearKit Kit;
        private sealed class Mount
        {
            internal Transform item;
            internal Vector3 at;
            internal Quaternion rotation;
            internal Part kind;
            internal int axle;
            internal float strength,mass,work;
            internal bool gone;
        }
        private readonly List<Mount> mounts=new();
        private Transform assembly;
        private float motorZ;
        internal bool OpenBay {get;private set;}

        // Keep hidden internals out of the draw list until a vehicle takes damage.
        internal void FitInternals(float length)
        {
            if(assembly) {assembly.gameObject.SetActive(true);return;}
            assembly=new GameObject("Powertrain mounts").transform;
            assembly.SetParent(Body,false);
            var end=Power.EngineEnd;
            var facing=Quaternion.Euler(0,end>0?0:180,0);
            float scale=heavy?1.18f:1;
            float y=radius+.16f;
            motorZ=end*(length-.54f);
            void Add(Part kind,Vector3 at,float strength,float mass,Quaternion rot,Vector3 size,int axle=-1)
            {
                var item=new GameObject(kind.ToString()).transform;
                item.SetParent(assembly,false);
                item.SetLocalPositionAndRotation(at,rot);
                item.localScale=size;
                item.gameObject.AddComponent<MeshFilter>().sharedMesh=Kit.Shape(kind);
                item.gameObject.AddComponent<MeshRenderer>().sharedMaterial=Kit.Finish;
                mounts.Add(new Mount{kind=kind,at=at,item=item,rotation=rot,strength=strength,mass=mass,axle=axle});
            }
            void Motor(Part kind,float height,float z,float strength,float mass)
                =>Add(kind,new Vector3(0,y+height*scale,motorZ+end*z*scale),strength,mass,facing,Vector3.one*scale);
            Motor(Power.Electric?Part.Motor:heavy?Part.Diesel:Part.Block,0,0,.87f,heavy?430:153);
            Motor(Power.Electric?Part.Inverter:Part.Cover,Power.Electric?.29f:.24f,0,.58f,9);
            if(!Power.Electric) Motor(Part.Pulley,-.049f,.32f,.51f,4);
            Motor(Part.Radiator,.035f,.398f,.48f,12);
            Motor(Part.Bell,0,-.38f,.78f,19);
            float boxStart=motorZ-end*.47f*scale;
            float boxLength=Mathf.Max(.38f,(boxStart-Power.BoxZ)*end+.24f);
            float output=boxStart-end*boxLength;
            Add(Power.Electric?Part.Reduction:Part.Gearbox,new Vector3(0,y,(boxStart+output)*.5f),
                .81f,58,facing,new Vector3(scale,scale,boxLength/.52f));
            var input=new Vector3(0,y,output);
            void Shaft(Vector3 a,Vector3 b)
            {
                if((b-a).magnitude<.12f) return;
                Add(Part.Prop,(a+b)*.5f,.69f,14,Quaternion.LookRotation(b-a),
                    new Vector3(scale,scale,(b-a).magnitude));
            }
            for(int i=0;i<axles.Length;i++)
            {
                if(!Power.Driven(i)) continue;
                var centre=new Vector3(0,radius,axles[i]);
                Add(Part.Diff,centre,.82f,35,facing,Vector3.one*scale,i);
                if(i<axles.Length-1)
                {
                    if(i==0 && axles.Length==3 && !Power.RearEngine)
                        Shaft(centre,new Vector3(0,radius,axles[1]));
                    else Shaft(centre,input);
                }
                else if(!Power.RearEngine)
                    Add(Part.Half,(centre+input)*.5f,.7f,7,Quaternion.LookRotation(input-centre),
                        new Vector3(1,1,(input-centre).magnitude),i);
                for(int side=-1;side<=1;side+=2)
                    Add(Part.Half,centre+Vector3.right*side*(halfTrack+.12f)*.5f,.63f,6,
                        Quaternion.Euler(0,side*90,0),new Vector3(scale,scale,halfTrack-.12f),i);
            }
        }

        internal void ShiftMounts(FleetLattice cage)
        {
            if(!assembly) return;
            foreach(var m in mounts)
            {
                if(m.gone) continue;
                var shift=cage.Rail(m.at.x,m.at.z);
                m.item.localPosition=m.at+shift*.68f;
                m.item.localRotation=Quaternion.Euler(-shift.z*27,shift.x*26,-shift.y*33)*m.rotation;
            }
        }

        internal void HitMounts(FleetLattice cage,Vector3 at,Vector3 inward,float strength,bool test)
        {
            if(strength<.23f) return;
            FitInternals(cage.HalfLength);
            foreach(var m in mounts)
            {
                if(m.gone) continue;
                Vector3 d=at-m.at;
                if(m.kind==Part.Prop)
                    d.z=Mathf.Sign(d.z)*Mathf.Max(0,Mathf.Abs(d.z)-m.item.localScale.z*.5f);
                d.y*=.76f;
                float load=strength*Mathf.Clamp01(1.09f-d.sqrMagnitude*.46f);
                m.work+=Mathf.Pow(Mathf.Max(0,load-.2f)/(m.strength-.2f),2);
                bool tornHub=m.kind==Part.Half && damage!=null && Mathf.Abs(m.at.x)>.1f &&
                    damage[2*m.axle+(m.at.x>0?1:0)].torn;
                if(m.work<1 && !tornHub) continue;
                m.gone=true;
                Power.Disconnect(m.kind,m.axle);
                if(m.kind==Part.Radiator || m.kind==Part.Block || m.kind==Part.Motor || m.kind==Part.Diesel)
                    OpenBay=true;
                m.item.gameObject.SetActive(false);
                if(test || bench) continue;
                var part=Instantiate(m.item.gameObject,transform,false);
                part.transform.SetPositionAndRotation(m.item.position,m.item.rotation);
                part.GetComponent<MeshRenderer>().enabled=true;
                part.name="Broken "+m.kind;
                part.SetActive(true);
                var motion=part.AddComponent<LooseCasting>();
                motion.Init(m.mass,driver?driver.SpeedKph/3.6f:0,strength,inward,at,m.at,(int)m.kind);
                castings.Add(part);
            }
            ReleaseMotion(at,inward,strength,test);
            assembly.gameObject.SetActive(OpenBay || boxOpen);
        }

        private readonly List<GameObject> castings=new();
        private void ClearInternals()
        {
            foreach(var piece in castings) if(piece && piece.transform.parent) {piece.SetActive(false);Destroy(piece);}
            castings.Clear();
            ResetMotion();
            OpenBay=false;
            if(!assembly) return;
            foreach(var m in mounts)
            {
                m.gone=false;
                m.work=0;
                m.item.gameObject.SetActive(true);
                m.item.SetLocalPositionAndRotation(m.at,m.rotation);
            }
            assembly.gameObject.SetActive(false);
        }

        internal void VerifyInternals(Bounds bounds)
        {
            var cage=new FleetLattice(bounds);
            FitInternals(cage.HalfLength);
            var hit=new Vector3(0,radius+.16f,motorZ);
            HitMounts(cage,hit,Vector3.back,.25f,true);
            if(mounts.Exists(m=>m.gone)) throw new System.Exception("Weak mounts "+Body.name);
            VerifyMotion();
            int broken=0;
            foreach(var m in mounts)
            {
                if(m.item.GetComponent<MeshFilter>().sharedMesh.vertexCount<36 ||
                   Mathf.Abs(m.at.z)>cage.HalfLength || m.at.y<=0) throw new System.Exception("Bad fit "+Body.name+" "+m.kind);
                if(!m.gone) HitMounts(cage,m.at,Vector3.right,1,false);
            }
            foreach(var m in mounts) if(m.gone && !m.item.gameObject.activeSelf) broken++;
            if(!engineBurst || !boxBurst || castings.Count!=broken+rotating.Count || castings.Exists(x=>!x.activeInHierarchy || !x.GetComponent<LooseCasting>()) || broken!=mounts.Count || !Power.Seized || !Power.BoxMissing || !OpenBay)
                throw new System.Exception("Mount failure "+Body.name);
            RestoreAxles();
            if(mounts.Exists(m=>m.gone || !m.item.gameObject.activeSelf) || Power.BoxMissing || Power.Seized)
                throw new System.Exception("Mount repair "+Body.name);
            Debug.Log($"RR_MOTION {Body.name} pistons={pistons?.Length ?? 0} pairs={gears.Length} released={rotating.Count} restored");
            Debug.Log($"RR_CASTINGS {Body.name} separated={broken} restored");
        }
    }

    // Traffic roads are mathematical ribbons. Resolve ground contact against
    // the projected support of each rotating casting at its own road station.
    internal sealed class LooseCasting : RoadFragment
    {
        private float mass;
        protected override void Deflect(Vector3 v,float spin)
        {
            sleep=false;
            velocity=v;
            omega=new Vector3(spin,spin*.48f,-spin*.72f);
        }
        private Vector3 velocity,omega,half,centre;
        private float age,restitution;
        private bool display,sleep;
        internal void Init(float kg,float speed,float strength,Vector3 normal,Vector3 hit,Vector3 at,int id)
        {
            mass=kg;
            var bounds=GetComponent<MeshFilter>().sharedMesh.bounds;
            half=Vector3.Scale(bounds.extents,transform.localScale);
            centre=Vector3.Scale(bounds.center,transform.localScale);
            float kick=strength*Mathf.Clamp(14/Mathf.Sqrt(kg),1.25f,5);
            float side=Mathf.Abs(at.x)>.01f?Mathf.Sign(at.x):((id%2==0)?1:-1);
            velocity=Vector3.forward*speed+kick*(normal*.41f+new Vector3(side,.45f+.06f*(id%4),Mathf.Sign(at.z)*.81f));
            omega=Vector3.ClampMagnitude(Vector3.Cross(hit-at,velocity-Vector3.forward*speed)/Mathf.Max(.05f,half.sqrMagnitude),14)
                +new Vector3(1,side,-1.5f)*kick;
            restitution=Mathf.Clamp(1/Mathf.Sqrt(kg),.12f,.36f);
        }
        internal void Scatter(int index,float rpm)
        {
            float a=index*2.39996f;
            velocity+=new Vector3(Mathf.Cos(a)*2.1f,Mathf.Sin(a*3f),Mathf.Sin(a)*2.1f);
            omega+=Vector3.forward*Mathf.Min(70,rpm*.10472f);
        }
        private void Start()
        {
            display=transform.position.y>2000;
            if(!display) RegisterPiece(mass);
            velocity=transform.parent.TransformDirection(velocity)*(display?.55f:1);
            omega=transform.parent.TransformDirection(omega);
            transform.SetParent(null,true);
        }
        private void Update()
        {
            age+=Time.deltaTime;
            if(!persistent && age>(display?45:13)){Destroy(gameObject);return;}
            if(sleep) return;
            float dt=Mathf.Min(.1f,Time.deltaTime);
            while(dt>0)
            {
                float h=Mathf.Min(dt,1/90f);
                dt-=h;
                var p=transform.position+transform.rotation*centre;
                var q=Quaternion.AngleAxis(omega.magnitude*Mathf.Rad2Deg*h,omega.normalized)*transform.rotation;
                velocity.y-=9.81f*h;
                p+=velocity*h;
                float road=display?2500:RoadPath.CenterY(RoadPath.StationNear(p,TrafficCarController.PlayerDistance))+.02f;
                var up=Quaternion.Inverse(q)*Vector3.up;
                float support=Mathf.Abs(up.x)*half.x+Mathf.Abs(up.y)*half.y+Mathf.Abs(up.z)*half.z;
                if(p.y<=road+support)
                {
                    p.y=road+support;
                    float impact=Mathf.Max(0,-velocity.y);
                    velocity.y=impact*restitution;
                    velocity=Vector3.MoveTowards(velocity,Vector3.up*velocity.y,impact*.54f);
                    omega*=Mathf.Exp(-.43f*impact);
                    sleep=velocity.sqrMagnitude<.008f && omega.sqrMagnitude<.025f;
                }
                transform.SetPositionAndRotation(p-q*centre,q);
            }
        }
    }
}

