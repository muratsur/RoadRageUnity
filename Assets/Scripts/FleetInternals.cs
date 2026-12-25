using UnityEngine;
using System.Collections.Generic;
using Part=RoadRage.UnityRemake.RunningGearKit.Part;

namespace RoadRage.UnityRemake
{
    internal sealed partial class FleetSuspension
    {
        private Mount motorCase,transCase,lid;
        private Transform motorCore,transCore,selector;
        private readonly List<Transform> rotating=new();
        private Transform[] pistons,rods,throws,pinions,gears;
        private float[] gearAngles;
        private float angle,selectorZ,benchTime;
        private bool filmBreak;
        private FleetLattice benchCage;
        private bool bench,engineOpen,boxOpen,engineBurst,boxBurst;
        private static readonly float[] Four={0,180,180,0},Six={0,120,240,240,120,0};
        private float[] Phases=>heavy?Six:Four;
        private static Quaternion Spin(float degrees)=>Quaternion.AngleAxis(degrees,Vector3.forward);
        private float Station(int i)=>.19f-(i+.5f)*.38f/Power.PairCount;

        private void BuildMotion()
        {
            if(motorCore) return;
            motorCase=mounts.Find(m=>m.kind==Part.Block || m.kind==Part.Diesel || m.kind==Part.Motor);
            transCase=mounts.Find(m=>m.kind==Part.Gearbox || m.kind==Part.Reduction);
            lid=mounts.Find(m=>m.kind==Part.Inverter || m.kind==Part.Cover);
            Transform Core(Mount m)
            {
                var t=new GameObject(m.kind+" internals").transform;
                t.SetParent(assembly,false);
                t.localScale=m.item.localScale;
                t.SetLocalPositionAndRotation(m.at,m.rotation);
                return t;
            }
            motorCore=Core(motorCase);
            transCore=Core(transCase);
            Transform Make(Transform root,Part kind,Vector3 p)
            {
                var mesh=Kit.Shape(kind);
                var t=new GameObject(mesh.name).transform;
                t.SetParent(root,false);
                t.localPosition=p;
                t.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
                t.gameObject.AddComponent<MeshRenderer>().sharedMaterial=Kit.Finish;
                rotating.Add(t);
                return t;
            }
            if(Power.Electric)
                Make(motorCore,Part.Rotor,Vector3.zero);
            else
            {
                int n=Phases.Length;
                throws=new Transform[n];pistons=new Transform[n];rods=new Transform[n];
                for(int i=0;i<n;i++)
                {
                    var axis=new Vector3(0,-.049f,((i+.5f)/n-.5f)*.552f);
                    throws[i]=Make(motorCore,Part.Throw,axis);
                    throws[i].localScale=new Vector3(1,1,4f/n);
                    rods[i]=Make(motorCore,Part.Rod,axis);
                    pistons[i]=Make(motorCore,Part.Piston,axis);
                }
                Make(motorCore,Part.Flywheel,new Vector3(0,-.049f,-.293f));
            }
            // Shaft spans the clutch bell between the flywheel and gearbox.
            Vector3 start=new Vector3(0,Power.Electric?0:-.049f,-.28f);
            Vector3 end=motorCore.InverseTransformPoint(transCore.TransformPoint(-.054f,0,.26f));
            var shaft=Make(motorCore,Part.Shaft,(start+end)*.5f);
            shaft.localRotation=Quaternion.LookRotation(end-start);
            shaft.localScale=new Vector3(1.85f,1.85f,(end-start).magnitude);
            int count=Power.PairCount;
            pinions=new Transform[count];gears=new Transform[count];gearAngles=new float[count];
            for(int i=0;i<count;i++)
            {
                int teeth=Power.InputTeeth(i);
                pinions[i]=Make(transCore,(Part)((int)Part.GearBase+teeth),new Vector3(-.054f,0,Station(i)));
                gears[i]=Make(transCore,(Part)((int)Part.GearBase+60-teeth),new Vector3(.054f,0,Station(i)));
            }
            for(int s=-1;s<=1;s+=2)
                Make(transCore,Part.Shaft,new Vector3(.054f*s,0,0)).localScale=new Vector3(1,1,.52f);
            selector=Make(transCore,Part.Collar,new Vector3(.054f,0,0));
            selectorZ=Station(0)+.023f;
            float initial=angle;
            angle=0;
            PoseMotion(initial,0);
        }

        private void PoseMotion(float advance,float dt)
        {
            angle=Mathf.Repeat(angle+advance,360);
            if(!engineBurst)
            {
                if(Power.Electric) rotating[0].localRotation=Spin(angle);
                else
                {
                    for(int i=0;i<throws.Length;i++)
                    {
                        var q=Spin(angle+Phases[i]);
                        throws[i].localRotation=q;
                        Vector3 pin=throws[i].localPosition+q*(Vector3.up*.043f);
                        float rise=Mathf.Sqrt(.142f*.142f-pin.x*pin.x);
                        rods[i].SetLocalPositionAndRotation(pin,Spin(Mathf.Atan2(pin.x,rise)*Mathf.Rad2Deg));
                        pistons[i].localPosition=new Vector3(0,pin.y+rise,pin.z);
                    }
                    rotating[throws.Length*3].localRotation=Spin(angle);
                }
            }
            if(boxBurst || Power.Jammed || Power.BoxMissing) return;
            for(int i=0;i<gears.Length;i++)
            {
                int t=Power.InputTeeth(i);
                gearAngles[i]=Mathf.Repeat(gearAngles[i]-advance*t/(60-t),360);
                pinions[i].localRotation=Spin(angle);
                gears[i].localRotation=Spin(gearAngles[i]+180+180f/(60-t));
            }
            selectorZ=Mathf.MoveTowards(selectorZ,Station(Power.Selected)+.023f,dt*1.1f);
            selector.localPosition=new Vector3(.054f,0,selectorZ);
        }

        private void RunInternals(float dt)
        {
            if(dt<=0) return;
            if(filmBreak && (benchTime+=dt)>10.65f)
            {
                filmBreak=false;
                foreach(var m in new[]{motorCase,transCase})
                {
                    Power.Impact(m.at,1,benchCage.HalfLength);
                    HitMounts(benchCage,m.at,Vector3.right,1,false);
                }
                Debug.Log($"RR_BENCH released={castings.Count} expected={rotating.Count}");
            }
            float rpm=bench?38:driver && !driver.IsWreck?Power.ShaftRpm:0;
            if(!motorCore || (!engineOpen && !boxOpen))
            {
                angle=Mathf.Repeat(angle+rpm*6*dt,360);
                return;
            }
            PoseMotion(rpm*6*dt,dt);
            motorCore.SetLocalPositionAndRotation(motorCase.item.localPosition,motorCase.item.localRotation);
            transCore.SetLocalPositionAndRotation(transCase.item.localPosition,transCase.item.localRotation);
        }

        private void Expose(bool engine,bool transmission)
        {
            BuildMotion();
            engineOpen|=engine;
            boxOpen|=transmission;
            motorCore.gameObject.SetActive(engineOpen && !engineBurst);
            transCore.gameObject.SetActive(boxOpen && !boxBurst);
            if(engineOpen) motorCase.item.GetComponent<MeshFilter>().sharedMesh=Kit.Shape(Part.Cradle);
            if(boxOpen) transCase.item.GetComponent<MeshRenderer>().enabled=false;
        }

        private void ReleaseMotion(Vector3 hit,Vector3 inward,float severity,bool test)
        {
            if(!motorCore && !OpenBay && !Power.Jammed && !Power.BoxMissing && !mounts.Exists(m=>m.gone && (m.kind==Part.Cover || m.kind==Part.Inverter || m.kind==Part.Reduction || m.kind==Part.Gearbox))) return;
            BuildMotion();
            Expose(OpenBay && (lid.gone || motorCase.gone),Power.Jammed || Power.BoxMissing || transCase.gone);
            bool motor=motorCase.gone && !engineBurst;
            bool box=transCase.gone && !boxBurst;
            if(!motor && !box) return;
            int index=0;
            foreach(var t in rotating)
            {
                bool combustion=t.parent==motorCore;
                if(combustion?!motor:!box) continue;
                if(test) continue;
                var piece=Instantiate(t.gameObject,transform,false);
                piece.name="Loose "+t.name;
                piece.transform.SetPositionAndRotation(t.position,t.rotation);
                piece.transform.localScale=Vector3.Scale(t.localScale,t.parent.localScale);
                Vector3 at=Body.InverseTransformPoint(t.position);
                var motion=piece.AddComponent<LooseCasting>();
                motion.Init(combustion?1.4f:.72f,driver?driver.SpeedKph/3.6f:0,severity,inward,hit,at,++index);
                motion.Scatter(index,Power.Rpm);
                castings.Add(piece);
            }
            engineBurst|=motor;boxBurst|=box;
            if(engineBurst) motorCore.gameObject.SetActive(false);
            if(boxBurst) transCore.gameObject.SetActive(false);
        }

        private void ResetMotion()
        {
            angle=0;
            if(!motorCore) return;
            engineOpen=boxOpen=engineBurst=boxBurst=false;
            motorCore.gameObject.SetActive(false);transCore.gameObject.SetActive(false);
            motorCase.item.GetComponent<MeshFilter>().sharedMesh=Kit.Shape(motorCase.kind);
            transCase.item.GetComponent<MeshRenderer>().enabled=true;
            System.Array.Clear(gearAngles,0,gearAngles.Length);
            selectorZ=Station(0)+.023f;
        }

        internal void InspectMotion()
        {
            bench=true;enabled=true;
            filmBreak=RoadRageBootstrap.HasCommandLineFlag("-internalbreak");
            if(filmBreak) benchCage=new FleetLattice(new Bounds(Vector3.up,new Vector3(2,2,(motorZ+.54f)*2+.11f)));
            Expose(true,true);
            foreach(var m in mounts) m.item.gameObject.SetActive(false);
        }

        private void VerifyMotion()
        {
            BuildMotion();
            PoseMotion(0,0);
            Vector3 start=Power.Electric?Vector3.zero:pistons[0].localPosition;
            PoseMotion(180,.1f);
            if(!Power.Electric)
            {
                if(Mathf.Abs(start.y-pistons[0].localPosition.y-.086f)>.0001f) throw new System.Exception("Stroke "+Body.name);
                for(int i=0;i<throws.Length;i++)
                    if(Vector3.Distance(rods[i].localPosition+rods[i].localRotation*Vector3.up*.142f,pistons[i].localPosition)>.0001f)
                        throw new System.Exception("Rod "+Body.name);
            }
            else if(Quaternion.Angle(rotating[0].localRotation,Quaternion.identity)<179) throw new System.Exception("Rotor");
            for(int i=0;i<gears.Length;i++)
            {
                int n=Power.InputTeeth(i);
                if(Mathf.Abs(Mathf.DeltaAngle(gearAngles[i],-180f*n/(60-n)))>.001f)
                    throw new System.Exception("Gear mesh "+Body.name);
            }
        }
    }
}
