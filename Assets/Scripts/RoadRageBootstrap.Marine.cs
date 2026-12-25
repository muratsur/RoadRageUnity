using System.Collections.Generic;
using UnityEngine;

namespace RoadRage.UnityRemake
{
    public sealed partial class RoadRageBootstrap
    {
        private sealed class Vessel
        {
            public Transform Body;
            public GameObject Foam;
            public void SetActive(bool on)
            {
                if (Body.gameObject.activeSelf==on) return;
                Body.gameObject.SetActive(on);
                if (Foam) Foam.SetActive(on);
            }
            public Mesh Wake;
            public readonly Vector3[] Points=new Vector3[2*(WakeSteps+1)];
            public float Length, Beam, LastWake;
        }
        private const int WakeSteps=32;
        private Transform marineRoot;
        private readonly List<Vessel>[] fleet={new(),new(),new(),new()};
        private readonly int[] inUse=new int[4];

        // Control points in the Park Avenue survey, every 500 m of driving
        // distance. Round The Battery out in the channel, away from the road.
        private static readonly Vector2[] Channel={
            new(1290,6390),new(1410,5740),new(1220,5280),new(1180,4840),new(1100,4380),
            new(1130,3980),new(1470,3650),new(1510,3030),new(1430,2510),new(1390,2040),
            new(1340,1510),new(1250,1040),new(1190,540),new(1140,40),new(1120,-450),
            new(1100,-940),new(1220,-1340),new(1320,-1770),new(1640,-2070),new(2010,-2500),
            new(2080,-3030),new(2250,-3490),new(2330,-4100),new(2130,-4630),new(1670,-4970),
            new(1330,-5250),new(990,-5560),new(800,-5980),new(630,-6460),new(240,-7030),
            new(-510,-6890),new(-660,-6140),new(-790,-5670),new(-940,-5180),new(-1110,-4720),
            new(-1290,-4260),new(-1510,-3820),new(-1700,-3350),new(-1920,-2920),new(-2050,-2430),
            new(-2250,-1970),new(-2470,-1510),new(-2490,-970),new(-2480,-450),new(-2450,50),
            new(-2440,550),new(-2430,1050)
        };

        private static Vector3 ChannelPoint(float s,int lane,float sea)
        {
            float offset=(lane-1)*85;
            if (!CircuitActive)
            {
                // Both legs of the FDR map have water at negative world X.
                float x=(RoadPath.CenterX(s-100)+2*RoadPath.CenterX(s)+RoadPath.CenterX(s+100))*.25f;
                return new Vector3(x-215-offset,sea,s);
            }
            float f=Mathf.Clamp((s-8000)/500,0,Channel.Length-1.001f);
            int i=(int)f;
            float u=f-i;
            Vector2 a=Channel[Mathf.Max(0,i-1)], b=Channel[i], c=Channel[i+1], e=Channel[Mathf.Min(i+2,Channel.Length-1)];
            Vector2 v=c-a, w=2*a-5*b+4*c-e, q=-a+3*b-3*c+e;
            var point=b+.5f*u*(v+u*(w+u*q));
            var tangent=(v+u*(2*w+3*u*q)).normalized;
            point+=new Vector2(-tangent.y,tangent.x)*offset;
            return new Vector3(point.x,sea,point.y);
        }

        // A moving patch of low swells above the existing river sheet.
        // Sample phase in world coordinates so the waves don't follow the car.
        private Mesh swell;
        private MeshRenderer swellRenderer;
        private readonly float[] swellLevels=new float[101];
        private float swellStation=float.NaN;
        private Vector3[] swellPoints;
        private float nextSwell;
        private void RiverSwell(float player,float sea)
        {
            const int across=55,rows=101;
            if(!swell)
            {
                var obj=new GameObject("East River swell");
                obj.transform.SetParent(marineRoot,false);
                swell=new Mesh{name="Near water ripples"};
                swell.MarkDynamic();
                obj.AddComponent<MeshFilter>().sharedMesh=swell;
                obj.AddComponent<OwnedMesh>().Mesh=swell;
                var r=swellRenderer=obj.AddComponent<MeshRenderer>();
                swellStation=float.NaN;
                r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                r.sharedMaterial=materials["Harbor Water"];
                swellPoints=new Vector3[across*rows];
                var indices=new int[6*(across-1)*(rows-1)];
                int k=0;
                for(int j=0;j<rows-1;j++)
                for(int i=0;i<across-1;i++)
                {
                    int v=j*across+i;
                    indices[k++]=v;indices[k++]=v+1;indices[k++]=v+across;
                    indices[k++]=v+1;indices[k++]=v+across+1;indices[k++]=v+across;
                }
                swell.vertices=swellPoints;swell.triangles=indices;
            }
            swellRenderer.enabled=true;
            if(Time.time<nextSwell) return;
            nextSwell=Time.time+.04f;
            float now=Time.time;
            float origin=2*Mathf.Floor(player*.5f)-32;
            if(origin!=swellStation)
            {
                swellStation=origin;
                long last=long.MinValue;
                for(int j=0;j<rows;j++)
                {
                    long row=(long)Mathf.Round((origin+2*j-GridRowOffset)/GridRowStep);
                    swellLevels[j]=row==last?swellLevels[j-1]:RiverLevel(row);
                    last=row;
                }
            }
            for(int j=0;j<rows;j++)
            {
                float z=origin+2*j;
                float x=RoadPath.CenterX(z);
                float level=swellLevels[j];
                if(float.IsNaN(level)) level=sea-3;
                for(int i=0;i<across;i++)
                {
                    float u=x-26-i*2;
                    float wave=Mathf.Sin(u*.42f+z*.19f+now*1.7f)*.104f+
                        Mathf.Sin(u*.26f-z*.54f+now*2.16f)*.07f;
                    float fade=Mathf.Clamp01(Mathf.Min(Mathf.Min(i,across-1-i),Mathf.Min(j,rows-1-j))*.15f);
                    swellPoints[j*across+i]=new Vector3(u,level-.04f+fade*(wave+.072f),z);
                }
            }
            swell.vertices=swellPoints;
            swell.RecalculateBounds();
        }

        private void UpdateMarineTraffic(float player)
        {
            if (!marineRoot)
            {
                marineRoot=new GameObject("Harbor traffic").transform;
                marineRoot.SetParent(transform,false);
            }
            float here=CircuitActive ? Mathf.Repeat(player,circuit.Length) : player;
            float sea=CircuitActive ? 0 : RiverLevel((long)Mathf.Round((player-GridRowOffset)/GridRowStep));
            if(!CircuitActive && RichDetailBudget && !float.IsNaN(sea)) RiverSwell(player,sea);
            else if(swellRenderer) swellRenderer.enabled=false;
            System.Array.Clear(inUse,0,inUse.Length);
            // Slot numbers live in map space. Streaming a new chunk never resets
            // a crossing boat, and scaled time freezes all motion on pause.
            for (int lane=0;lane<(RichDetailBudget?3:2);lane++)
            {
                float speed=lane==0 ? -13.2f : lane==1 ? 9.4f : -5.8f;
                float spacing=lane==0 ? 495 : lane==1 ? 650 : 880;
                float slide=speed*Time.time+lane*190;
                int first=Mathf.FloorToInt((here-slide-1100)/spacing);
                for (int slot=first; ;slot++)
                {
                    int seed=BlockHash(slot,311+lane);
                    float s=slot*spacing+slide+(seed%131)-65;
                    if (s>here+1850) break;
                    if (s<here-950 || s>here+1700 || CircuitActive && (s<8180 || s>30800)) continue;
                    var pos=ChannelPoint(s,lane,sea);
                    if (!CircuitActive && (GridGroundY(pos)>sea-.15f ||
                        GridGroundY(ChannelPoint(s+22,lane,sea))>sea || GridGroundY(ChannelPoint(s-22,lane,sea))>sea)) continue;
                    int type=lane==2 && !CircuitActive && seed%2==0?3:lane;
                    if(type==3 && (GridGroundY(ChannelPoint(s-38,lane,sea))>sea ||
                        GridGroundY(ChannelPoint(s+38,lane,sea))>sea)) continue;
                    int index=inUse[type]++;
                    if (index>=fleet[type].Count) fleet[type].Add(CreateVessel(type));
                    var ship=fleet[type][index];
                    ship.SetActive(true);
                    var velocity=(ChannelPoint(s+4,lane,sea)-ChannelPoint(s-4,lane,sea))*(speed/8);
                    float phase=1.25f*Time.time+seed%37;
                    float heave=Mathf.Sin(phase)*.11f;
                    var rotation=Quaternion.LookRotation(velocity)*Quaternion.Euler(
                        Mathf.Cos(phase)*.65f,0,Mathf.Sin(phase*.71f)*1.45f);
                    bool moved=(ship.Body.position-pos).sqrMagnitude>25;
                    ship.Body.SetPositionAndRotation(pos+Vector3.up*(heave-.48f),rotation);
                    if (ship.Wake && (moved || Time.time>=ship.LastWake+.05f))
                    {
                        ship.LastWake=Time.time;
                        Trail(ship,s,lane,sea,velocity.magnitude,speed);
                    }
                }
            }
            for (int k=0;k<fleet.Length;k++)
                for (int j=inUse[k];j<fleet[k].Count;j++)
                    fleet[k][j].SetActive(false);
        }

        // Sample past positions in the same channel so the wake curves around bends.
        private static void Trail(Vessel ship,float s,int lane,float sea,float speed,float rate)
        {
            float run=Mathf.Clamp(speed*12+ship.Length*.8f,65,205);
            float scale=rate/Mathf.Max(1,speed);
            for (int i=0;i<=WakeSteps;i++)
            {
                float t=i/(float)WakeSteps;
                float p=s-(ship.Length*.22f+t*run)*scale;
                Vector3 centre=ChannelPoint(p,lane,sea+.14f);
                var right=Vector3.Cross(Vector3.up,ChannelPoint(p+3,lane,sea)-ChannelPoint(p-3,lane,sea)).normalized;
                float width=ship.Beam*.57f+t*run*.205f+
                    Mathf.Sin(t*28+Time.time*2.1f)*(.15f+t*.7f);
                centre+=Vector3.up*(.075f*Mathf.Sin(t*45-Time.time*3));
                ship.Points[2*i]=centre-right*width;
                ship.Points[2*i+1]=centre+right*width;
            }
            ship.Wake.vertices=ship.Points;
            ship.Wake.RecalculateBounds();
        }

        private static void FreightBox(VillageMesh m,Vector3 p,Vector3 t,Vector3 n,int h)
        {
            string colour=(h%4) switch {0=>"Bridge Oxide",1=>"Bridge Blue",2=>"Park Teal",_=>"Bridge Tan"};
            m.Box(colour,p,t*5.94f,n*1.21f,2.55f);
            for(int j=-5;j<=5;j++)
                m.Box(colour,p+t*j,t*.08f,n*1.27f,2.49f);
            for(int s=-1;s<=1;s+=2)
                m.Box("CS Brushed Steel",p+n*(s*.64f),t*5.99f,n*.043f,2.5f);
        }

        private static void DrawFreighter(VillageMesh m)
        {
            var t=Vector3.forward;var n=Vector3.right;var up=Vector3.up;
            Vector3[] Hull(float y,float w)=>new[]{new Vector3(-w,y,-34),new Vector3(w,y,-34),
                new Vector3(w,y,22),new Vector3(.62f*w,y,31),new Vector3(0,y,35),
                new Vector3(-.62f*w,y,31),new Vector3(-w,y,22)};
            m.Building("Bridge Oxide","Bridge Deck",Hull(-1,7.2f),2.45f,4,0);
            m.Building("CS Cruiser Black","Bridge Deck",Hull(1.45f,7.4f),3.42f,4,0);
            for(int i=0;i<3;i++)
            for(int j=-2;j<=2;j++)
            for(int k=0;k<(i+j+3)%3+1;k++)
                FreightBox(m,up*(4.88f+k*2.58f)+t*(i*12.3f-13)+n*(j*2.66f),t,n,20+i*3+j+k);
            var aft=up*4.87f-t*26;
            m.Box("CS Bus White",aft,n*5.3f,t*4.9f,8.2f);
            for(int i=0;i<3;i++)
                m.Box("Bridge Blue",aft+up*(1.3f+2.6f*i),n*5.34f,t*4.96f,.91f);
            m.Box("CS Bus White",aft+up*8.2f,n*6.82f,t*5.3f,.66f);
            m.Box("Bridge Oxide",aft-t*5.8f,n*1.75f,t*1.38f,10);
            m.Beam("CS Bus White",aft,aft+up*13,.19f);
            m.Box("Park Lamp",aft+up*13,n*.25f,t*.25f,.33f);
            for(int s=-1;s<=1;s+=2) Railing(m,up*4.9f+n*(s*7)-t*32,up*4.9f+n*(s*7)+t*22);
        }

        private Vessel CreateVessel(int type)
        {
            var ship=new Vessel { Length=type==3?69:type==0?17:type==1?42:29, Beam=type==3?15:type==0?5:type==1?11:9 };
            var body=new GameObject(type==3?"Container feeder":type==0?"Harbor motor yacht":type==1?"Commuter ferry":"Harbor tug").transform;
            ship.Body=body;
            body.SetParent(marineRoot,false);
            var mesh=new VillageMesh();
            if (type==3) DrawFreighter(mesh);
            else if (type==1) DrawFerry(mesh,Vector3.zero,Vector3.forward,Vector3.right);
            else DrawWorkBoat(mesh,type==2,ship.Length*.5f,ship.Beam*.5f);
            BuildMarineMesh(body,mesh);
            if (materials.TryGetValue("Harbor Foam",out var foam))
            {
                var obj=new GameObject("Prop wash and bow waves");
                obj.transform.SetParent(marineRoot,false);
                var wake=ship.Wake=new Mesh { name="Harbor wake" };
                wake.MarkDynamic();
                var uv=new Vector2[ship.Points.Length];
                var tris=new int[WakeSteps*6];
                for (int j=0;j<=WakeSteps;j++)
                {
                    int k=2*j;
                    uv[k]=new Vector2(-1,j/(float)WakeSteps);
                    uv[k+1]=new Vector2(1,j/(float)WakeSteps);
                    if (j==WakeSteps) break;
                    int t=j*6;
                    tris[t]=k; tris[t+1]=k+1; tris[t+2]=k+2;
                    tris[t+3]=k+2; tris[t+4]=k+1; tris[t+5]=k+3;
                }
                wake.vertices=ship.Points;
                wake.uv=uv;
                wake.triangles=tris;
                obj.AddComponent<MeshFilter>().sharedMesh=wake;
                obj.AddComponent<OwnedMesh>().Mesh=wake;
                var renderer=obj.AddComponent<MeshRenderer>();
                renderer.sharedMaterial=foam;
                renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                ship.Foam=obj;
            }
            return ship;
        }

        private void BuildMarineMesh(Transform parent,VillageMesh mesh)
        {
            var previous=chunkRoot;
            try { chunkRoot=parent; mesh.Build(this); ReflectHarbor(parent.gameObject); }
            finally { chunkRoot=previous; }
        }

        private static void Railing(VillageMesh mesh,Vector3 a,Vector3 b,float height=.94f)
        {
            const string trim="CS Bus White";
            var up=Vector3.up*height;
            mesh.Beam(trim,a+up,b+up,.058f);
            mesh.Beam("CS Brushed Steel",a+up*.5f,b+up*.5f,.042f);
            int posts=Mathf.CeilToInt(Vector3.Distance(a,b)/2.2f);
            for (int i=0;i<posts;i++)
            {
                var p=Vector3.Lerp(a,b,i/(float)posts);
                mesh.Beam(trim,p,p+up,.051f);
            }
        }

        private static void LifeRing(VillageMesh mesh,Vector3 p,Vector3 axis)
        {
            Vector3 Rim(int k) => p+.48f*(axis*Mathf.Cos(k*Mathf.PI/8)+Vector3.up*Mathf.Sin(k*Mathf.PI/8));
            for (int k=0;k<16;k++)
                mesh.Beam(k%4==0?"CS Bus White":"CS Safety Orange",Rim(k),Rim(k+1),.118f);
        }

        private static void DrawWorkBoat(VillageMesh m,bool tug,float l,float w)
        {
            var x=Vector3.right;
            var z=Vector3.forward;
            var up=Vector3.up;
            Vector3[] line={-x*w-z*l,x*w-z*l,x*w+z*l*.48f,x*w*.68f+z*l*.82f,z*l,-x*w*.68f+z*l*.82f,-x*w+z*l*.48f};
            float deck=tug?2.8f:1.6f;
            m.Building(tug?"CS Black Iron":"CS Bus White","NY Roof",line,deck,4,0);
            for (int j=0;j<line.Length;j++)
                m.Beam(tug?"CS Safety Orange":"Bridge Blue",line[j]+up*(deck-.28f),line[(j+1)%line.Length]+up*(deck-.28f),.18f);
            var cabin=z*l*.14f+up*deck;
            m.Box(tug?"CS Sedan Red":"CS Bus White",cabin,x*w*.72f,z*l*.39f,tug?3:1);
            cabin+=up*(tug?3:1);
            m.Box("CS Black Iron",cabin,x*w*.69f,z*l*.32f,1.25f);
            m.Box("CS Bus White",cabin+up*1.25f,x*w*.8f,z*l*.4f,.28f);
            m.Beam("CS Brushed Steel",cabin,cabin+up*4,.09f);
            m.Beam("CS Bus White",cabin+up*3-x,cabin+up*3+x,.12f);
            if (!tug)
            {
                for (int j=0;j<line.Length;j++)
                    Railing(m,line[j]+up*deck,line[(j+1)%line.Length]+up*deck,.72f);
                for (int side=-1;side<=1;side+=2)
                {
                    m.Box("CS Bus White",up*deck+z*(-5)+x*side*1.6f,x*.46f,z*1.52f,.54f);
                    m.Box("Bridge Blue",up*(deck+.54f)-z*5+x*side*1.86f,x*.18f,z*1.52f,.4f);
                    for (int k=-1;k<=1;k++)
                        m.Box("CS Bus White",cabin+x*side*w*.7f+z*1.8f*k,x*.08f,z*.06f,1.3f);
                    m.Beam("CS Brushed Steel",cabin+x*side*1.3f-z*2,cabin+up*3-z,.085f);
                }
                LifeRing(m,cabin-z*2.87f,x);
                return;
            }
            for (int side=-1;side<=1;side+=2)
            {
                var stack=up*deck-z*5+x*side*2;
                m.Box("CS Safety Orange",stack,x*.8f,z,4);
                m.Box("CS Black Iron",stack+up*4,x*.82f,z*1.02f,1);
                for (int j=-3;j<=2;j++)
                    m.Box("CS Black Iron",x*side*w+z*j*3+up*.8f,x*.4f,z*.74f,1.65f);
            }
        }

        private void ResetMarineTraffic()
        {
            if (marineRoot) Destroy(marineRoot.gameObject);
            marineRoot=null;
            swell=null;swellRenderer=null;swellPoints=null;nextSwell=0;
            foreach (var pool in fleet) pool.Clear();
        }

        private void BuildCrane(Transform root,VillageMesh foundation,Vector3 p,Vector3 inland,int seed)
        {
            var mast=p+inland*5;
            var axis=Vector3.Cross(inland,Vector3.up);
            var pivot=mast+Vector3.up*(25+seed%14);
            const string steel="CS Safety Orange";
            for (int side=-1;side<=1;side+=2)
            {
                foundation.Beam(steel,mast+axis*side*7,pivot,1.05f);
                foundation.Beam(steel,mast+inland*side*6,pivot,1.05f);
            }
            var arm=new GameObject("Quay crane").transform;
            arm.SetParent(root,false);
            var boom=new VillageMesh();
            var x=Vector3.right;
            var z=Vector3.forward;
            var up=Vector3.up;
            // Triangular truss jib with parallel rails for the hoist trolley.
            for (int sign=-1;sign<=1;sign+=2)
            {
                var rail=x*sign*1.35f;
                boom.Beam(steel,rail-z*13,rail+z*44,.34f);
                for (int k=-12;k<44;k+=4)
                {
                    var top=z*(k+2)+up*2.5f;
                    boom.Beam(steel,rail+z*k,top,.19f);
                    boom.Beam(steel,rail+z*(k+4),top,.19f);
                }
                for (int k=0;k<5;k++)
                {
                    float f=k/5f;
                    foundation.Beam(steel,Vector3.Lerp(mast+axis*sign*7,pivot,f),
                        Vector3.Lerp(mast+inland*sign*6,pivot,f+.2f),.29f);
                    foundation.Beam(steel,Vector3.Lerp(mast+inland*sign*6,pivot,f),
                        Vector3.Lerp(mast-axis*sign*7,pivot,f+.2f),.29f);
                }
            }
            boom.Beam(steel,up*2.5f-z*13,up*2.5f+z*44,.35f);
            boom.Box("CS Black Iron",-up*.55f,x*3,z*3,.8f);
            boom.Beam(steel,Vector3.zero,up*11,1);
            boom.Beam("CS Black Iron",up*11,z*43,.38f);
            boom.Beam("CS Black Iron",up*11,-z*13,.38f);
            boom.Box("Bridge Stone",-z*11,x*3,z*4,4);
            boom.Box("CS Bus White",z*6-up*3,x*2,z*2,3);
            boom.Box("CS Black Iron",z*6-up*2.52f,x*2.1f,z*2.1f,1.67f);
            BuildMarineMesh(arm,boom);
            var wire=new GameObject("Twin hoist cables").transform;
            wire.SetParent(arm,false);
            var cables=new VillageMesh();
            for (int side=-1;side<=1;side+=2)
                cables.Box("CS Black Iron",x*side*2-up,x*.115f,z*.115f,1);
            BuildMarineMesh(wire,cables);
            var hook=new GameObject("Container spreader").transform;
            hook.SetParent(arm,false);
            var load=new VillageMesh();
            load.Box(steel,Vector3.zero,x*4,z*1.5f,1.1f);
            load.Box(seed%2==0?"Bridge Blue":"CS Sedan Red",-up*2.6f,x*5.8f,z*1.4f,2.6f);
            for (int k=-5;k<=5;k++)
                load.Box("CS Brushed Steel",x*k-up*2.56f,x*.052f,z*1.48f,2.52f);
            BuildMarineMesh(hook,load);
            arm.position=pivot;
            var motor=arm.gameObject.AddComponent<QuayHoist>();
            motor.Face=Quaternion.LookRotation(-inland);
            motor.Wire=wire;
            motor.Load=hook;
            motor.Offset=seed%79;
            motor.Duration=34+seed%11;
            motor.Pose();
        }
    }

    internal sealed class QuayHoist : MonoBehaviour
    {
        internal Transform Wire, Load;
        internal Quaternion Face;
        internal float Offset, Duration;
        private void Update() => Pose();

        internal void Pose()
        {
            float cycle=Mathf.Repeat((Time.time+Offset)/Duration,1);
            float t=1-Mathf.Abs(cycle*2-1);
            // Lift clear before traversing the jib, lower at either end.
            float travel=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.22f,.78f,t));
            float drop=Mathf.SmoothStep(6,19,Mathf.Clamp01((Mathf.Abs(t-.5f)-.28f)/.22f));
            transform.rotation=Face*Quaternion.Euler(0,Mathf.Lerp(-44,49,travel),0);
            Wire.localPosition=Vector3.forward*Mathf.Lerp(14,41,travel);
            Wire.localScale=new Vector3(1,drop,1);
            Load.localPosition=Wire.localPosition-Vector3.up*drop;
        }
    }
}
