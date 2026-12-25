using System.IO;
using UnityEngine;

namespace RoadRage.UnityRemake
{
    public sealed partial class RoadRageBootstrap
    {
        // UV palette from build_response_chassis.wheel_rig. One mesh and
        // material per vehicle, instanced across both sides and all axles.
        private Material WheelFinish()
        {
            const string key="Traffic wheel palette";
            if(materials.TryGetValue(key,out var existing)) return existing;
            var tex=new Texture2D(5,1,TextureFormat.RGB24,false){
                name=key,filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp};
            tex.SetPixels(new[]{
                new Color(.078f,.081f,.086f),new Color(.041f,.047f,.052f),
                new Color(.59f,.612f,.634f),new Color(.89f,.904f,.926f),
                new Color(.225f,.238f,.257f)});
            tex.Apply(false,true);
            stagedMaps[key]=tex;
            var mat=MakeMaterial(key,Color.white,.29f,.37f);
            mat.mainTexture=tex;
            return mat;
        }
    }

    // Optional rolling inspection camera for -shot runs only.
    [DefaultExecutionOrder(26000)]
    internal sealed class WheelInspectionCamera : MonoBehaviour
    {
        internal TrafficCarController Subject;
        private void LateUpdate()
        {
            if(!Subject) return;
            var vehicle=Subject.transform;
            float len=Subject.HalfLength;
            var look=vehicle.TransformPoint(0,.77f,0);
            var eye=vehicle.TransformPoint(len*1.55f,1.22f,len*.92f);
            transform.SetPositionAndRotation(eye,Quaternion.LookRotation(look-eye,vehicle.up));
            GetComponent<Camera>().fieldOfView=43;
        }
    }

    // Root and collision hull remain under TrafficCarController. The tyres
    // follow the road plane, while the body moves on damped springs above them.
    [DefaultExecutionOrder(13000)]
    internal sealed partial class FleetSuspension : MonoBehaviour
    {
        internal Transform Body {get;private set;}
        internal FleetPowertrain Power {get;private set;}
        private TrafficCarController driver;
        private float radius,halfTrack,baseLength,rearCentre;
        private float[] axles,phase,contact;
        private Transform[] wheels;
        private Vector3 lastPosition,lastForward;
        // PlaceOnRoad uses 0.16 m for the hull; the asphalt ribbon is at 0.02.
        // Set the visual contact patch slightly into the surface, including at rest.
        private const float ContactOffset=.02f-.16f-.004f;
        private int trip;
        private float speed,curvature,heave,pitch,roll,heaveRate,pitchRate,rollRate;
        private bool ready,heavy,trace;
        private float metres,rotation,peakSteer,peakRoll,peakPitch,peakTravel;
        private int samples;

        internal void ReadLayout(BinaryReader file,Transform body,bool report)
        {
            Body=body;
            trace=report;
            radius=file.ReadSingle();
            halfTrack=file.ReadSingle();
            int count=file.ReadInt32();
            if(count<2 || count>3 || !(radius>.2f && radius<.8f && halfTrack>.5f && halfTrack<1.5f))
                throw new InvalidDataException(body.name+" invalid tyre dimensions");
            axles=new float[count];
            for(int i=0;i<count;i++)
            {
                axles[i]=file.ReadSingle();
                if(!(Mathf.Abs(axles[i])<9 && (i==0 || axles[i]>axles[i-1])))
                    throw new InvalidDataException(body.name+" invalid axle");
            }
            rearCentre=(axles[0]+axles[count-2])*.5f;
            Power=new FleetPowertrain(body.name,radius,axles);
            baseLength=axles[count-1]-rearCentre;
            heavy=baseLength>3.7f || count==3;
            wheels=new Transform[count*2];
            phase=new float[wheels.Length];
            contact=new float[wheels.Length];
        }

        internal void BuildWheels(Mesh mesh,Material finish)
        {
            for(int i=0;i<wheels.Length;i++)
            {
                bool left=i%2==0;
                var hub=new GameObject((left?"Left":"Right")+" wheel "+(i/2+1)).transform;
                hub.SetParent(transform,false);
                hub.localPosition=new Vector3(left?-halfTrack:halfTrack,radius,axles[i/2]);
                if(left) hub.localRotation=Quaternion.Euler(0,180,0);
                hub.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
                hub.gameObject.AddComponent<MeshRenderer>().sharedMaterial=finish;
                wheels[i]=hub;
            }
        }

        private void Start()
        {
            driver=GetComponent<TrafficCarController>();
            // Static garage and inspection stands use the exact same rig at rest.
            if(!driver) enabled=damage!=null || bench;
            else if(trace && !driver.IsWreck) Debug.Log($"RR_HUBS {Body.name} wheels={wheels.Length}");
        }

        internal void RollTransit(float distance,float yaw)
        {
            for(int i=0;i<wheels.Length;i++)
            {
                phase[i]=Mathf.Repeat(phase[i]+distance/radius*Mathf.Rad2Deg,360);
                float angle=i>=wheels.Length-2?yaw:0;
                wheels[i].localRotation=Quaternion.Euler(0,angle,0)*Quaternion.Euler(phase[i],0,0)*
                    Quaternion.Euler(0,i%2==0?180:0,0);
            }
        }

        private void ResetPose()
        {
            trip=driver.LampTrip;
            speed=driver.SpeedKph/3.6f;
            curvature=heave=pitch=roll=heaveRate=pitchRate=rollRate=0;
            Body.SetLocalPositionAndRotation(Vector3.up*ContactOffset,Quaternion.identity);
            for(int i=0;i<wheels.Length;i++)
            {
                var hub=wheels[i];
                hub.localPosition=new Vector3(i%2==0?-halfTrack:halfTrack,radius+ContactOffset,axles[i/2]);
                hub.localRotation=Quaternion.Euler(phase[i],0,0)*Quaternion.Euler(0,i%2==0?180:0,0);
            }
        }

        // Stable underdamped second-order response, including low frame rates.
        private static void Spring(ref float x,ref float v,float target,float omega,float dt)
        {
            float d=x-target;
            float decay=.72f*omega,wd=.694f*omega;
            float a=Mathf.Exp(-decay*dt),c=Mathf.Cos(wd*dt),s=Mathf.Sin(wd*dt)/wd;
            x=target+a*(d*c+(v+decay*d)*s);
            v=a*(v*c-(decay*v+omega*omega*d)*s);
        }

        private void LateUpdate()
        {
            RunInternals(Time.deltaTime);
            if(damage==null) { AnimateAxles(); return; }
            if(Time.deltaTime<=0) return;
            if(driver && driver.isActiveAndEnabled && !driver.IsWreck) AnimateAxles();
            else
            {
                ready=false;
                RestPose(driver?ContactOffset:0);
            }
            ApplyDamagePose();
        }

        private void AnimateAxles()
        {
            float dt=Time.deltaTime;
            if(dt<=0 || !driver || !driver.isActiveAndEnabled) return;
            if(driver.IsWreck)
            {
                if(ready) ResetPose();
                ready=false;
                return;
            }
            var pos=transform.position;
            var forward=transform.forward;
            Vector3 delta=pos-lastPosition;
            float travel=Vector3.Dot(delta,(lastForward+forward)*.5f);
            float yaw=Vector3.SignedAngle(lastForward,forward,Vector3.up)*Mathf.Deg2Rad;
            lastForward=forward;
            lastPosition=pos;
            if(!ready || trip!=driver.LampTrip || delta.sqrMagnitude>Mathf.Pow(1.5f+dt*90,2))
            {
                ready=true;
                ResetPose();
                return;
            }
            float v=driver.SpeedKph/3.6f;
            float acceleration=Mathf.Clamp((v-speed)/dt,-10,5);
            speed=v;
            float pathSpeed=travel/dt;
            if(Mathf.Abs(pathSpeed)<.05f) travel=0;
            float k=travel!=0 ? yaw/travel : 0;
            float limit=Mathf.Min(.57f/baseLength,10f/Mathf.Max(1,v*v));
            float target=Mathf.Clamp(k,-limit,limit);
            curvature=Mathf.Lerp(curvature,target,1-Mathf.Exp(-dt*9));
            float lateral=Mathf.Clamp(curvature*v*v,-8,8);
            float mid=(axles[axles.Length-1]+axles[0])*.5f;
            float span=axles[axles.Length-1]-axles[0];
            float station=driver.RoadDistance;
            // Sample the residual height after subtracting the road's tangent.
            // Road texture is distance-based so stopped vehicles settle completely.
            bool airborne=driver.IsAirborne;
            float roadY=RoadPath.CenterY(station);
            float lift=0,bank=0,slope=0;
            for(int a=0;a<axles.Length;a++)
            {
                float z=axles[a];
                float along=station+z*driver.Direction;
                float grade=Mathf.Clamp(RoadPath.CenterY(along)-roadY-z*forward.y,-.025f,.025f);
                float ripple=.005f*Mathf.Sin(along*.79f)+.0025f*Mathf.Sin(along*2.37f);
                float split=.0035f*Mathf.Sin(along*1.26f)*driver.Direction;
                float y=grade+ripple;
                if(airborne)
                {
                    contact[a*2]=contact[a*2+1]=-.045f;
                    continue;
                }
                contact[a*2]=y-split;
                contact[a*2+1]=y+split;
                lift+=y;
                bank+=split;
                if(a==0) slope=y;
                if(a==axles.Length-1) slope-=y;
            }
            float frequency=heavy?7.4f:9.5f;
            Spring(ref heave,ref heaveRate,lift/axles.Length,frequency,dt);
            Spring(ref pitch,ref pitchRate,slope/span-acceleration*(heavy?.0023f:.0032f),frequency,dt);
            Spring(ref roll,ref rollRate,bank/(axles.Length*halfTrack)+lateral*(heavy?.005f:.0039f),frequency,dt);
            // Limit combined corner travel so the tyres never pass through the arches.
            float available=heavy?.044f:.032f;
            float demand=Mathf.Abs(pitch)*span*.5f+Mathf.Abs(roll)*halfTrack;
            if(!airborne)
                for(int i=0;i<contact.Length;i++)
                    available=Mathf.Min(available,(heavy?.048f:.039f)-Mathf.Abs(contact[i]-heave));
            float scale=Mathf.Clamp01(available/Mathf.Max(.001f,demand));
            float p=pitch*scale,b=roll*scale;
            var tilt=Quaternion.Euler(p*Mathf.Rad2Deg,0,b*Mathf.Rad2Deg);
            var pivot=new Vector3(0,radius,mid);
            Body.SetLocalPositionAndRotation(pivot-tilt*pivot+Vector3.up*(ContactOffset+heave),tilt);
            for(int i=0;i<wheels.Length;i++)
            {
                bool left=i%2==0;
                float x=left?-halfTrack:halfTrack;
                float z=axles[i/2];
                // Ackermann steering. Tandem rears share the bogie centre.
                float ratio=1-curvature*x;
                bool front=i>=wheels.Length-2;
                float steer=front?Mathf.Atan2(curvature*baseLength,ratio):0;
                float radians=Power.Locked(i)?0:travel*ratio/(radius*Mathf.Cos(steer));
                phase[i]=Mathf.Repeat(phase[i]+radians*Mathf.Rad2Deg,360);
                var rotationLocal=Quaternion.AngleAxis(steer*Mathf.Rad2Deg,Vector3.up)*
                    Quaternion.AngleAxis(phase[i],Vector3.right);
                if(left) rotationLocal*=Quaternion.Euler(0,180,0);
                wheels[i].SetLocalPositionAndRotation(new Vector3(x,radius+ContactOffset+contact[i],z),rotationLocal);
                if(trace)
                {
                    if(i<2) rotation+=radians*.5f;
                    peakSteer=Mathf.Max(peakSteer,Mathf.Abs(steer));
                    peakTravel=Mathf.Max(peakTravel,Mathf.Abs(contact[i]-heave+p*(z-mid)-b*x));
                }
            }
            if(trace)
            {
                samples++;
                metres+=travel;
                peakRoll=Mathf.Max(peakRoll,Mathf.Abs(b));
                peakPitch=Mathf.Max(peakPitch,Mathf.Abs(p));
                if(samples==1 || Time.time>=nextReport)
                {
                    nextReport=Time.time+2f;
                    Report();
                }
            }
        }

        private float nextReport;
        private void OnDisable()=>ready=false;
        private void Report()
        {
            if(trace && samples>0)
                Debug.Log($"RR_WHEELS {Body.name} hubs={wheels.Length} samples={samples} metres={metres:F3} rolling={rotation*radius:F3} steer={peakSteer*Mathf.Rad2Deg:F3} pitch={peakPitch*Mathf.Rad2Deg:F3} roll={peakRoll*Mathf.Rad2Deg:F3} travel={peakTravel:F4}");
        }
    }
}

