using System.Collections.Generic;
using UnityEngine;

namespace RoadRage.UnityRemake
{
    public sealed partial class CarCrashDamage
    {
        private sealed class Skin
        {
            internal Mesh mesh;
            internal MeshFilter source;
            internal Vector3[] rest,points;
            internal Vector3 origin;
            internal FleetLattice.Binding[] bindings;
            internal bool glass;
        }
        private readonly List<Skin> skins=new();
        private readonly List<Mesh> dentedPanels=new();
        private readonly List<LooseFleetPart> debris=new();
        private FleetLattice cage;
        private FleetSuspension suspension;
        private float simulated,bank,glassLoad;
        private int detached,shattered;
        private bool verifying,smoking,venting,bayOpened;
        internal void Extinguish()
        {
            foreach(var plume in smoke) if(plume) Destroy(plume);
            smoke.Clear();
            smoking=venting=true;
        }
        private Transform shell;
        private Material fracture;
        private readonly float[] mounts=new float[6];
        private bool Active=>cage!=null && simulated<.72f;
        internal float NoseLoss {get;private set;}
        internal float TailLoss {get;private set;}

        internal float LeftLoss {get;private set;}
        internal float RightLoss {get;private set;}

        private void OnDestroy()
        {
            foreach(var piece in debris) if(piece && piece.transform.parent) Destroy(piece.gameObject);
            foreach(var mesh in dentedPanels) if(mesh) Destroy(mesh);
            if(fracture) Destroy(fracture);
        }

        private void ResetStructure()
        {
            if(suspension) suspension.RestoreAxles();
            suspension=null;
            foreach(var piece in debris) if(piece && piece.transform.parent) Destroy(piece.gameObject);
            debris.Clear();
            foreach(var item in skins) if(item.source && item.source.name=="Fracture lines") Destroy(item.mesh);
            dentedPanels.Clear();
            skins.Clear();
            cage=null;
            shell=null;
            smoking=venting=bayOpened=false;
            detached=shattered=0;
            simulated=bank=glassLoad=LeftLoss=RightLoss=NoseLoss=TailLoss=0;
            System.Array.Clear(mounts,0,mounts.Length);
        }

        private static Bounds FrameBounds(Transform body)
        {
            var box=new Bounds();
            for(int i=0;i<body.childCount;i++)
            {
                var f=body.GetChild(i).GetComponent<MeshFilter>();
                if(!f || !f.sharedMesh || !f.sharedMesh.isReadable || f.name=="Fracture lines") continue;
                var bounds=f.sharedMesh.bounds;
                bounds.center+=f.transform.localPosition;
                box.Encapsulate(bounds);
            }
            return box;
        }

        private void BuildStructure(Transform body)
        {
            shell=body;
            cage=new FleetLattice(FrameBounds(body));
            suspension=body.parent.GetComponent<FleetSuspension>();
            for(int i=0;i<body.childCount;i++)
            {
                var f=body.GetChild(i).GetComponent<MeshFilter>();
                if(!f || !f.sharedMesh || !f.sharedMesh.isReadable || f.name=="Fracture lines") continue;
                var mesh=Instantiate(f.sharedMesh);
                mesh.MarkDynamic();
                bool glass=f.name=="Response glass";
                RefinePanels(mesh,glass?.037f:.19f);
                crushed.Add((f,f.sharedMesh));
                dentedPanels.Add(mesh);
                f.sharedMesh=mesh;
                BindMesh(mesh,f,glass);
            }
        }

        private void BindMesh(Mesh mesh,MeshFilter filter,bool glass)
        {
            var s=new Skin{mesh=mesh,source=filter,glass=glass,origin=filter.transform.localPosition,
                rest=mesh.vertices,points=new Vector3[mesh.vertexCount],bindings=new FleetLattice.Binding[mesh.vertexCount]};
            for(int j=0;j<s.rest.Length;j++) s.bindings[j]=cage.Bind(s.rest[j]+s.origin);
            skins.Add(s);
        }

        private void Shape()
        {
            LeftLoss=cage.SideLoss(-1);
            RightLoss=cage.SideLoss(1);
            NoseLoss=cage.Crush(1);
            TailLoss=cage.Crush(-1);
            if(suspension) suspension.Power.FrameLoad(cage);
            if(suspension) suspension.ShiftMounts(cage);
            foreach(var s in skins)
            {
                for(int i=0;i<s.points.Length;i++) s.points[i]=s.rest[i]+cage.Sample(s.bindings[i]);
                s.mesh.vertices=s.points;
                s.mesh.RecalculateBounds();
                if(simulated>=.72f || simulated<.04f) s.mesh.RecalculateNormals();
            }
        }

        private void Update()
        {
            if(cage!=null && suspension && !verifying) CheckEngine();
            if(!Active) return;
            bank+=Mathf.Min(Time.deltaTime,.0667f);
            // Independent of render FPS. Quiescent wrecks have no solver cost.
            if(bank<1f/60f) return;
            while(bank>=FleetLattice.Step && Active)
            {
                cage.Advance();
                simulated+=FleetLattice.Step;
                bank-=FleetLattice.Step;
            }
            Shape();
        }

        internal void Impact(Transform body,Vector3 point,float severity,Vector3 impulse=default)
        {
            if(cage==null) BuildStructure(body);
            severity=Mathf.Clamp01(severity);
            Vector3 inward=new Vector3(-point.x,0,-point.z);
            if(Mathf.Abs(point.x)>.83f && Mathf.Abs(point.z)<cage.HalfLength*.77f) inward.z*=.14f;
            if(impulse.sqrMagnitude>.01f && Vector3.Dot(impulse,inward)>0)
                inward=Vector3.Lerp(inward.normalized,impulse.normalized,.7f);
            inward.Normalize();
            simulated=bank=0;
            cage.Strike(point,inward,severity);
            cage.Advance();
            if(suspension)
            {
                suspension.Power.Impact(point,severity,cage.HalfLength);
                suspension.LoadAxles(cage,point,inward,severity,verifying);
                suspension.HitMounts(cage,point,inward,severity,verifying);
            }
            Shape();
            if(severity>.12f)
            {
                ReleaseMounts(point,severity);
                if(suspension && suspension.OpenBay && !bayOpened) OpenEngineBay();
                FractureGlass(point,severity);
            }
            if(!verifying && suspension) CheckEngine();
            if(!verifying && RoadRageBootstrap.HasCommandLineFlag("-crashcheck"))
                Debug.Log($"RR_SOFT {body.name} severity={severity:F2} nodes={cage.Nodes} yielded={cage.Yielded} broken={cage.Broken} parts={detached} glass={shattered}");
        }

        private void OpenEngineBay()
        {
            bayOpened=true;
            var sheet=new Piece();
            foreach(var s in skins)
            {
                if(s.glass || !s.source || s.source.name=="Fracture lines") continue;
                var tris=s.mesh.triangles;
                var mat=s.source.GetComponent<Renderer>().sharedMaterial;
                var kept=new List<int>(tris.Length);
                var rest=new List<Vector3>(s.rest);
                var uv=new List<Vector2>(s.mesh.uv);
                var current=new List<Vector3>(s.points);
                var bindings=new List<FleetLattice.Binding>(s.bindings);
                // Clip against the bay one plane at a time. New panel edges
                // keep their original material IDs and lattice attachment.
                float Distance(int i,int plane)
                {
                    Vector3 p=rest[i]+s.origin;
                    return plane switch {
                        0=>1.02f-cage.HalfLength+p.z*suspension.Power.EngineEnd,
                        1=>.56f+p.x,2=>.56f-p.x,3=>p.y-.27f,_=>1.22f-p.y};
                }
                int Edge(int a,int b,float da,float db)
                {
                    float t=da/(da-db);
                    int i=rest.Count;
                    rest.Add(Vector3.Lerp(rest[a],rest[b],t));
                    current.Add(Vector3.Lerp(current[a],current[b],t));
                    uv.Add(Vector2.Lerp(uv[a],uv[b],t));
                    bindings.Add(cage.Bind(rest[i]+s.origin));
                    return i;
                }
                void Keep(int a,int b,int c){kept.Add(a);kept.Add(b);kept.Add(c);}
                void Cut(int a,int b,int c,int plane)
                {
                    if(plane==5)
                    {
                        sheet.Add(mat,current[a]+s.origin,current[b]+s.origin,current[c]+s.origin);
                        return;
                    }
                    float x=Distance(a,plane),y=Distance(b,plane),z=Distance(c,plane);
                    if(x<=0 && y<=0 && z<=0){Keep(a,b,c);return;}
                    if(x>=0 && y>=0 && z>=0){Cut(a,b,c,plane+1);return;}
                    if((x>0)==(y>0)){(a,b,c)=(c,a,b);(x,y,z)=(z,x,y);}
                    else if((x>0)==(z>0)){(a,b,c)=(b,c,a);(x,y,z)=(y,z,x);}
                    int u=Edge(a,b,x,y),w=Edge(a,c,x,z);
                    if(x>0){Cut(a,u,w,plane+1);Keep(u,b,c);Keep(u,c,w);}
                    else {Keep(a,u,w);Cut(u,b,c,plane+1);Cut(u,c,w,plane+1);}
                }
                for(int i=0;i<tris.Length;i+=3)
                    Cut(tris[i],tris[i+1],tris[i+2],0);
                if(rest.Count==s.rest.Length && kept.Count==tris.Length) continue;
                s.rest=rest.ToArray();s.points=current.ToArray();s.bindings=bindings.ToArray();
                if(rest.Count>=65535) s.mesh.indexFormat=UnityEngine.Rendering.IndexFormat.UInt32;
                s.mesh.SetVertices(current);s.mesh.SetUVs(0,uv);s.mesh.SetTriangles(kept,0);
                s.mesh.RecalculateNormals();
            }
            Launch(sheet,false,6);
        }

        private void CheckEngine()
        {
            var power=suspension.Power;
            if((venting || !power.Leaking) && (smoking || !power.Smoking)) return;
            float z=power.EngineEnd*(cage.HalfLength-.58f);
            var source=shell.TransformPoint(new Vector3(.16f,.86f,z)+cage.Rail(.16f,z));
            if(!venting && power.Leaking)
            {
                venting=true;
                var mat=Resources.Load<Material>("WeatherParticle");
                if(mat) smoke.Add(Plume("Coolant vapour",source,mat,new Color(.84f,.87f,.89f,.38f),9,1.45f,.48f,1.55f));
            }
            if(!smoking && power.Smoking)
            {
                smoking=true;
                AddSmoke(source,power.Ignited?1f:.65f);
            }
        }

        // Runs on disposable inspection vehicles, never in normal traffic.
        internal void VerifyPanels(Transform body,float length,float width)
        {
            verifying=true;
            body.parent.GetComponent<FleetSuspension>().VerifyMechanics(FrameBounds(body));
            body.parent.GetComponent<FleetSuspension>().VerifyInternals(FrameBounds(body));
            body.parent.GetComponent<FleetSuspension>().Power.Verify(body.name,FrameBounds(body).extents.z-.055f);
            int count=0;
            foreach(var point in new[]{new Vector3(.42f,.72f,length-.1f),
                new Vector3(-.43f,.73f,-length+.1f),new Vector3(width-.12f,1.1f,0)})
            {
                Impact(body,point,.28f);
                for(int j=0;j<6;j++) cage.Advance();
                Impact(body,point,.97f);
                for(int j=0;j<44;j++) cage.Advance();
                Shape();
                if(cage.Yielded==0 || cage.MaxSet<.05f || (count<2 && detached==0))
                    throw new System.InvalidOperationException("No yield or breakaway "+body.name+" "+point);
                foreach(var s in skins)
                    for(int i=0;i<s.points.Length;i++)
                        if(!((s.points[i]-s.rest[i]).sqrMagnitude<=.841f*.841f))
                            throw new System.InvalidOperationException(body.name+" excessive panel travel");
                if(count==0 && shattered==0)
                {
                    var pane=skins.Find(s=>s.glass);
                    if(pane==null) throw new System.InvalidOperationException(body.name+" no glass");
                    Impact(body,pane.rest[0]+pane.origin,.99f);
                    if(shattered==0) throw new System.InvalidOperationException(body.name+" intact glass");
                }
                Debug.Log($"RR_STRUCTURE {body.name} axis={count} nodes={cage.Nodes} plastic={cage.Yielded} failed={cage.Broken} parts={detached} glass={shattered} nose={NoseLoss:F3} rear={TailLoss:F3}");
                var saved=crushed.ToArray();
                Repair();
                foreach(var item in saved)
                    if(item.Filter.sharedMesh!=item.Original) throw new System.InvalidOperationException(body.name+" repair");
                count++;
            }
            verifying=false;
            Debug.Log("RR_PANEL_TEST "+body.name+" front rear side restored");
        }

        // Large side panels have no vertices near the centre. Split long edges
        // once, only on the damaged instance, preserving UVs along each seam.
        private static void RefinePanels(Mesh mesh,float edge2)
        {
            var vertices=new List<Vector3>(mesh.vertices);
            var uv=new List<Vector2>(mesh.uv);
            var source=mesh.triangles;
            var indices=new List<int>(source.Length);
            void Split(int a,int b,int c,int depth)
            {
                float ab=(vertices[a]-vertices[b]).sqrMagnitude;
                float bc=(vertices[b]-vertices[c]).sqrMagnitude;
                float ca=(vertices[c]-vertices[a]).sqrMagnitude;
                if(depth>=11 || vertices.Count>=30000 || (ab<edge2 && bc<edge2 && ca<edge2))
                {
                    indices.Add(a);indices.Add(b);indices.Add(c);
                    return;
                }
                if(bc>=ab && bc>=ca) (a,b,c)=(b,c,a);
                else if(ca>=ab) (a,b,c)=(c,a,b);
                int m=vertices.Count;
                vertices.Add((vertices[a]+vertices[b])*.5f);
                uv.Add((uv[a]+uv[b])*.5f);
                Split(a,m,c,depth+1);
                Split(m,b,c,depth+1);
            }
            for(int j=0;j<source.Length;j+=3) Split(source[j],source[j+1],source[j+2],0);
            if(vertices.Count==mesh.vertexCount) return;
            mesh.SetVertices(vertices);
            mesh.SetUVs(0,uv);
            mesh.SetTriangles(indices,0);
            mesh.RecalculateNormals();
        }
    }
}
