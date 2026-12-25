using System.Collections.Generic;
using UnityEngine;

namespace RoadRage.UnityRemake
{
    public sealed partial class RoadRageBootstrap
    {
        // Local cab dimensions from build_response_chassis and build_local_traffic.
        // z is the front jamb, y the roof, x the width to the outer skin.
        Vector3 DoorProfile(int role)
        {
            if(role==1) return (IsCityRun?6:FleetZone) switch {
                0=>new Vector3(1.18f,2.91f,3.4f),6=>new Vector3(1.09f,2.56f,2.16f),
                1=>new Vector3(1.19f,2.71f,4.1f),_=>new Vector3(1.15f,3.11f,3.63f)};
            if(role==2) return (IsCityRun?6:FleetZone) switch {
                0=>new Vector3(1.01f,2.32f,2.06f),6=>new Vector3(1.05f,2.17f,1.98f),
                1=>new Vector3(1.04f,2.47f,2.30f),_=>new Vector3(1.02f,2.39f,1.75f)};
            return (IsCityRun?6:FleetZone) switch {
                0=>new Vector3(1.13f,2.81f,4.17f),6=>new Vector3(1.13f,2.48f,3.32f),
                1=>new Vector3(1.13f,2.54f,3.72f),_=>new Vector3(1.13f,3.08f,4.23f)};
        }

        // Only the four incident vehicles get split panels. The shared traffic
        // mesh and its damage buffers remain untouched when the door shuts.
        sealed class CabDoor
        {
            readonly Transform pivot,insideCab,jamb;
            readonly int role;
            readonly bool trace;
            readonly float side;
            readonly List<(MeshFilter filter,Mesh original,Mesh open)> parts=new();
            bool open;
            public readonly float Centre,Width,Floor;
            readonly Transform inner,outer,rail;
            public Vector3 Rail=>rail.position;
            public Vector3 Handle(bool outside)=>(outside?outer:inner).position;
            public float Sign=>side;

            public CabDoor(RoadRageBootstrap game,TrafficCarController car,int job,float sign)
            {
                side=sign;
                role=job;
                trace=HasCommandLineFlag("-dispatchcheck");
                var suspension=car.GetComponent<FleetSuspension>();
                var body=suspension?suspension.Body:car.transform;
                var spec=job==0?new Vector3(car.HalfWidth*.92f,1.38f,.83f):game.DoorProfile(job);
                float span=job==0?1.08f:job==1?1.14f:1.17f;
                Width=spec.x;
                Centre=spec.z-span*.5f;
                Floor=job==0?.19f:spec.y-1.31f;
                float height=spec.y-Floor-.12f;
                var anchor=new Vector3(side*(Width-.055f),Floor,spec.z);
                var filters=body.GetComponentsInChildren<MeshFilter>();
                pivot=new GameObject("Front door hinge").transform;
                pivot.SetParent(body,false);
                pivot.localPosition=anchor;
                var owner=pivot.gameObject.AddComponent<ResponseGeometry>();
                var trim=game.FleetFinish("Cab interior",new Color(.064f,.075f,.084f),.06f);
                var grip=game.FleetFinish("Door latch",new Color(.31f,.34f,.38f),.62f);
                var cut=new Bounds(new Vector3(side*(Width-.06f),Floor+height*.5f,Centre),new Vector3(.49f,height,span));
                // Keep the raked A-pillar and windshield on the cab.
                float rake=job==0?.39f:job==1?(game.IsCityRun || game.FleetZone==6?.355f:.15f):job==2?.36f:
                    (game.FleetZone==0 || game.FleetZone==15?.14f:.31f);
                foreach(var filter in filters)
                {
                    var mesh=filter.sharedMesh;
                    if(!mesh || !mesh.isReadable || mesh.subMeshCount!=1) continue;
                    var tr=body.worldToLocalMatrix*filter.transform.localToWorldMatrix;
                    var skin=new Panel();
                    var frame=new Panel();
                    Split(mesh,tr,cut,rake,skin,frame);
                    if(skin.Count==0) continue;
                    var leaf=new GameObject("Door skin");
                    leaf.transform.SetParent(pivot,false);
                    leaf.transform.localPosition=-anchor;
                    var panel=skin.Build();
                    var remaining=frame.Build();
                    owner.Parts.Add(panel);
                    owner.Parts.Add(remaining);
                    leaf.AddComponent<MeshFilter>().sharedMesh=panel;
                    leaf.AddComponent<MeshRenderer>().sharedMaterials=filter.GetComponent<Renderer>().sharedMaterials;
                    parts.Add((filter,mesh,remaining));
                }
                float depth=job==0?.115f:.075f;
                float belt=height*.52f;
                var seal=game.FleetFinish("Cab weather seal",new Color(.026f,.033f,.043f),.03f);
                var cap=game.FleetFinish("Hinge alloy",new Color(.43f,.452f,.48f),.68f);
                void Rail(Transform parent,Material mat,Vector3 a,Vector3 b,float width,float thickness)
                {
                    var bar=FleetPart(parent,mat,(a+b)*.5f,new Vector3(width,thickness,Vector3.Distance(a,b)+.024f));
                    bar.transform.localRotation=Quaternion.LookRotation(b-a,Vector3.right);
                }
                FleetPart(pivot,trim,new Vector3(-side*depth,height*.26f,-span*.5f),new Vector3(.085f,height*.52f,span-.018f));
                inner=FleetPart(pivot,grip,new Vector3(-side*(depth+.06f),height*.4f,-.76f),new Vector3(.045f,.045f,.24f)).transform;
                float latch=job==0?height*.51f:Mathf.Min(height*.4f,1.88f-Floor);
                outer=FleetPart(pivot,grip,new Vector3(side*.096f,latch,-.88f),new Vector3(.045f,.044f,.204f)).transform;
                foreach(float z in new[]{-.96f,-.8f})
                    FleetPart(pivot,trim,new Vector3(side*.06f,latch,z),new Vector3(.08f,.05f,.04f));
                // Close the cut edges and give the glass an interior face.
                FleetPart(pivot,seal,new Vector3(-side*.038f,belt*.5f,-.019f),new Vector3(.20f,belt,.053f));
                FleetPart(pivot,trim,new Vector3(-side*.038f,belt*.5f,-span+.019f),new Vector3(.19f,belt,.045f));
                var front=new Vector3(-side*depth,belt,-.018f);
                var crown=new Vector3(-side*depth,height-.014f,-rake-.018f);
                var back=new Vector3(-side*depth,height-.014f,-span+.025f);
                var bottom=new Vector3(-side*depth,belt,-span+.025f);
                Rail(pivot,seal,front,crown,.083f,.058f);
                Rail(pivot,seal,crown,back,.084f,.06f);
                Rail(pivot,seal,back,bottom,.085f,.056f);
                Rail(pivot,trim,bottom,front,.118f,.05f);
                var glass=new Mesh{name="Door inner glass",vertices=new[]{front,crown,back,bottom},
                    uv=new[]{Vector2.zero,Vector2.up,Vector2.one,Vector2.right},
                    triangles=side>0?new[]{0,1,2,0,2,3}:new[]{0,2,1,0,3,2}};
                glass.RecalculateNormals();
                owner.Parts.Add(glass);
                var window=new GameObject("Door quarter glass");
                window.transform.SetParent(pivot,false);
                window.AddComponent<MeshFilter>().sharedMesh=glass;
                window.AddComponent<MeshRenderer>().sharedMaterial=game.CabGlass();
                if(parts.Count==0)
                    FleetPart(pivot,game.FleetFinish("Patrol enamel",new Color(.13f,.19f,.26f)),new Vector3(0,height*.26f,-span*.5f),new Vector3(.06f,height*.5f,span));
                insideCab=new GameObject("Cab lining").transform;
                insideCab.SetParent(body,false);
                insideCab.localPosition=new Vector3(side*.48f,Floor,Centre);
                FleetPart(insideCab,trim,new Vector3(-side*.48f,height*.45f,0),new Vector3(.05f,height*.97f,span));
                FleetPart(insideCab,trim,new Vector3(0,.21f,-.18f),new Vector3(.49f,.13f,.46f));
                FleetPart(insideCab,trim,new Vector3(0,.49f,-.42f),new Vector3(.47f,.6f,.12f));
                FleetPart(insideCab,trim,new Vector3(0,.85f,-.42f),new Vector3(.27f,.18f,.12f));
                FleetPart(insideCab,trim,new Vector3(side*.13f,.012f,0),new Vector3(.86f,.045f,span));
                if(job!=0)
                {
                    FleetPart(insideCab,grip,new Vector3(side*(Width-.38f),-.19f,-.17f),new Vector3(.24f,.05f,.7f));
                    if(Floor>1.18f) FleetPart(insideCab,grip,new Vector3(side*(Width-.29f),-.65f,-.17f),new Vector3(.25f,.05f,.7f));
                }
                rail=FleetPart(insideCab,grip,new Vector3(side*(Width-.49f),.53f,-span*.48f),new Vector3(.032f,.45f,.034f)).transform;
                foreach(float y in new[]{.31f,.75f})
                    FleetPart(insideCab,trim,new Vector3(side*(Width-.514f),y,-span*.50f),new Vector3(.092f,.042f,.041f));
                // A continuous fixed jamb from sill to roof. Both knuckles have
                // the same centreline as the moving leaf, including on body roll.
                jamb=new GameObject("Fixed cab jamb").transform;
                jamb.SetParent(insideCab,false);
                jamb.localPosition=anchor-insideCab.localPosition;
                FleetPart(jamb,trim,new Vector3(-side*.075f,belt*.5f,.068f),new Vector3(.226f,belt+.06f,.15f));
                Rail(jamb,trim,new Vector3(-side*.03f,belt-.046f,.048f),
                    new Vector3(-side*.082f,height+.056f,.048f-rake),.146f,.137f);
                FleetPart(jamb,seal,new Vector3(-side*.12f,height+.025f,-(span+rake)*.5f),
                    new Vector3(.19f,.088f,span-rake+.2f));
                FleetPart(jamb,trim,new Vector3(-side*.092f,-.035f,-span*.5f),new Vector3(.207f,.079f,span+.11f));
                FleetPart(jamb,trim,new Vector3(-side*.106f,height*.5f,-span-.026f),new Vector3(.202f,height,.078f));
                // Return the lining inward from the pillar, clear of the cowl.
                FleetPart(jamb,trim,new Vector3(-side*Width*.54f,belt*.42f,-.034f),
                    new Vector3(Width*.83f,belt*.89f,.117f));
                Rail(jamb,game.CabGlass(),new Vector3(-side*Width*.54f,belt*.83f,-.014f),
                    new Vector3(-side*Width*.54f,height+.008f,-.014f-rake),.029f,Width*.89f);
                foreach(float y in new[]{.107f,belt-.103f})
                {
                    FleetPart(jamb,cap,new Vector3(0,y,.05f),new Vector3(.089f,.127f,.115f));
                    FleetPart(pivot,cap,new Vector3(0,y,-.052f),new Vector3(.081f,.077f,.128f));
                    var pin=GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    var collider=pin.GetComponent<Collider>();
                    collider.enabled=false;Object.Destroy(collider);
                    pin.transform.SetParent(jamb,false);
                    pin.transform.localPosition=Vector3.up*y;
                    pin.transform.localScale=new Vector3(.064f,.081f,.064f);
                    pin.GetComponent<Renderer>().sharedMaterial=grip;
                }
                insideCab.gameObject.SetActive(false);
                pivot.gameObject.SetActive(false);
                if(HasCommandLineFlag("-dispatchcheck")) Debug.Log($"RR_DOOR role={job} panels={parts.Count} centre={Centre:F2}");
            }

            public void Swing(float angle)
            {
                bool active=angle>.001f;
                if(open!=active)
                {
                    open=active;
                    foreach(var entry in parts) if(entry.filter) entry.filter.sharedMesh=open?entry.open:entry.original;
                    pivot.gameObject.SetActive(open);
                    insideCab.gameObject.SetActive(open);
                    if(trace) Debug.Log($"RR_HINGE role={role} open={open}");
                }
                pivot.localRotation=Quaternion.Euler(0,-side*68*angle,0);
                if(trace && active && Vector3.Distance(pivot.TransformPoint(0,.5f,0),jamb.TransformPoint(0,.5f,0))>.001f)
                    Debug.LogError("Door and fixed hinge axes separated");
            }

            struct Vertex
            {
                public Vector3 point,normal;
                public Vector2 uv;
                public static Vertex Mix(Vertex a,Vertex b,float t)=>new Vertex{
                    point=Vector3.Lerp(a.point,b.point,t),normal=Vector3.Lerp(a.normal,b.normal,t).normalized,uv=Vector2.Lerp(a.uv,b.uv,t)};
            }
            sealed class Panel
            {
                readonly List<Vector3> points=new(),normals=new();
                readonly List<Vector2> uv=new();
                readonly List<int> indices=new();
                public int Count=>indices.Count;
                public void Add(List<Vertex> poly,Matrix4x4 space)
                {
                    if(poly.Count<3) return;
                    int start=points.Count;
                    foreach(var v in poly)
                    {
                        points.Add(space.MultiplyPoint3x4(v.point));
                        normals.Add(space.MultiplyVector(v.normal).normalized);
                        uv.Add(v.uv);
                    }
                    for(int k=2;k<poly.Count;k++){indices.Add(start);indices.Add(start+k-1);indices.Add(start+k);}
                }
                public Mesh Build()
                {
                    var m=new Mesh{name="Cab panel"};
                    if(points.Count>65535) m.indexFormat=UnityEngine.Rendering.IndexFormat.UInt32;
                    m.SetVertices(points);m.SetNormals(normals);m.SetUVs(0,uv);m.SetTriangles(indices,0);
                    return m;
                }
            }

            // Clip each crossing triangle against the jamb planes. Carry the UVs
            // through the cut so stripes and lettering follow the moving door.
            static void Split(Mesh mesh,Matrix4x4 tr,Bounds box,float rake,Panel skin,Panel frame)
            {
                float belt=box.min.y+box.size.y*.52f;
                float slope=rake/(box.max.y-belt);
                float Raked(Vector3 p)=>box.max.z-p.z-(p.y-belt)*slope;
                var points=mesh.vertices;var normals=mesh.normals;var uv=mesh.uv;var idx=mesh.triangles;
                var inverse=tr.inverse;
                var poly=new List<Vertex>(10);var inside=new List<Vertex>(10);var outside=new List<Vertex>(10);
                for(int i=0;i<idx.Length;i+=3)
                {
                    poly.Clear();
                    for(int j=i;j<i+3;j++)
                    {
                        int n=idx[j];
                        poly.Add(new Vertex{point=tr.MultiplyPoint3x4(points[n]),normal=n<normals.Length?tr.MultiplyVector(normals[n]):Vector3.up,uv=n<uv.Length?uv[n]:default});
                    }
                    var bounds=new Bounds(poly[0].point,Vector3.zero);
                    bounds.Encapsulate(poly[1].point);bounds.Encapsulate(poly[2].point);
                    if(!box.Intersects(bounds)){frame.Add(poly,inverse);continue;}
                    for(int plane=0;plane<7 && poly.Count>=3;plane++)
                    {
                        int axis=plane==6?2:plane/2;
                        float sign=plane%2==0?1:-1;
                        float edge=sign>0?box.min[axis]:box.max[axis];
                        inside.Clear();outside.Clear();
                        var a=poly[poly.Count-1];
                        float da=plane==6?Raked(a.point):sign*(a.point[axis]-edge);
                        foreach(var b in poly)
                        {
                            float db=plane==6?Raked(b.point):sign*(b.point[axis]-edge);
                            if((da<0)!=(db<0))
                            {
                                var cross=Vertex.Mix(a,b,da/(da-db));
                                inside.Add(cross);outside.Add(cross);
                            }
                            (db>=0?inside:outside).Add(b);
                            a=b;da=db;
                        }
                        frame.Add(outside,inverse);
                        (inside,poly)=(poly,inside);
                    }
                    skin.Add(poly,Matrix4x4.identity);
                }
            }
        }
    }
}
