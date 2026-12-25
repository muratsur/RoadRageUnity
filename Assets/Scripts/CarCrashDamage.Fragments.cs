using System.Collections.Generic;
using UnityEngine;

namespace RoadRage.UnityRemake
{
    public sealed partial class CarCrashDamage
    {
        private sealed class Piece
        {
            internal readonly List<Vector3> vertices=new();
            internal readonly List<Material> materials=new();
            internal readonly List<List<int>> indices=new();
            internal void Add(Material material,Vector3 a,Vector3 b,Vector3 c)
            {
                int i=materials.IndexOf(material);
                if(i<0){i=materials.Count;materials.Add(material);indices.Add(new List<int>());}
                int first=vertices.Count;
                vertices.Add(a);vertices.Add(b);vertices.Add(c);
                indices[i].Add(first);indices[i].Add(first+1);indices[i].Add(first+2);
            }
        }

        private void Launch(Piece part,bool glass,int seed)
        {
            if(part==null || part.vertices.Count==0 || verifying) return;
            if(debris.Count>=36) return;
            var mesh=new Mesh{name=glass?"Glass shard":"Separated fitting"};
            var bounds=new Bounds(part.vertices[0],Vector3.zero);
            foreach(var v in part.vertices) bounds.Encapsulate(v);
            for(int i=0;i<part.vertices.Count;i++) part.vertices[i]-=bounds.center;
            mesh.SetVertices(part.vertices);
            mesh.subMeshCount=part.indices.Count;
            for(int i=0;i<part.indices.Count;i++) mesh.SetTriangles(part.indices[i],i);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            var go=new GameObject(mesh.name);
            go.transform.SetParent(shell,false);
            go.transform.localPosition=bounds.center;
            go.AddComponent<MeshFilter>().sharedMesh=mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials=part.materials.ToArray();
            var free=go.AddComponent<LooseFleetPart>();
            var driver=GetComponent<TrafficCarController>();
            free.Init(mesh,driver,glass,seed,bounds.center);
            debris.Add(free);
        }

        private void ReleaseMounts(Vector3 hit,float force)
        {
            // IDs in the untextured vertices' UV.y come from the vehicle bakers.
            // Each group can span paint, lamp and chrome meshes.
            int release=0;
            for(int id=1;id<=5;id++)
            {
                if((detached&(1<<id))!=0) continue;
                bool mirror=id==3 || id==4;
                float gap=mirror ? Mathf.Abs(hit.x-(id==3?-1:1)*cage.HalfWidth)
                    +Mathf.Max(0,Mathf.Abs(hit.z-cage.HalfLength*.39f)-1.1f)*.52f
                    : Mathf.Abs(hit.z-(id==2?-1:1)*cage.HalfLength);
                float load=force*Mathf.Clamp01(1.12f-gap/(mirror?1.65f:1.48f));
                mounts[id]+=load*load;
                if(mounts[id]>(mirror?.175f:id==5?.26f:.39f)) release|=1<<id;
            }
            if(release==0) return;
            var pieces=new Piece[6];
            foreach(var s in skins)
            {
                if(s.glass || !s.source) continue;
                var uv=s.mesh.uv;
                if(uv.Length==0) continue;
                var tris=s.mesh.triangles;
                int write=0;
                var mat=s.source.GetComponent<Renderer>().sharedMaterial;
                for(int i=0;i<tris.Length;i+=3)
                {
                    int a=tris[i],b=tris[i+1],c=tris[i+2];
                    int id=Mathf.RoundToInt(-uv[a].y);
                    if(id>0 && id<6 && (release&(1<<id))!=0)
                    {
                        pieces[id]??=new Piece();
                        pieces[id].Add(mat,s.points[a]+s.origin,s.points[b]+s.origin,s.points[c]+s.origin);
                    }
                    else {tris[write++]=a;tris[write++]=b;tris[write++]=c;}
                }
                if(write<tris.Length) s.mesh.SetTriangles(tris,0,write,0);
            }
            for(int i=1;i<pieces.Length;i++) if(pieces[i]!=null)
            {
                detached|=1<<i;
                Launch(pieces[i],false,i);
            }
        }

        private void FractureGlass(Vector3 hit,float force)
        {
            var pane=skins.Find(s=>s.glass);
            if(pane==null || shattered>=3) return;
            var tris=pane.mesh.triangles;
            float best=float.MaxValue;
            Vector3 centre=default;
            for(int j=0;j<tris.Length;j+=3)
            {
                Vector3 v=(pane.points[tris[j]]+pane.points[tris[j+1]]+pane.points[tris[j+2]])/3;
                float d=(v+pane.origin-hit).sqrMagnitude;
                if(d<best){best=d;centre=v;}
            }
            if(best>5.76f) return;
            float transmitted=force*Mathf.Clamp01(1.16f-Mathf.Sqrt(best)*.3f);
            glassLoad+=transmitted*transmitted;
            if(glassLoad<.147f) return;
            glassLoad=0;
            shattered++;
            if(!fracture)
            {
                fracture=new Material(pane.source.GetComponent<Renderer>().sharedMaterial){name="Fractured safety glass"};
                fracture.mainTexture=null;
                fracture.color=new Color(.62f,.784f,.84f);
                fracture.SetFloat("_Smoothness",.83f);
            }
            var detail=new GameObject("Fracture lines").transform;
            detail.SetParent(shell,false);
            detail.localPosition=pane.origin;
            var mesh=new Mesh{name="Stress cracks"};
            var verts=new List<Vector3>();
            var edges=new List<int>();
            var chips=new Piece[9];
            float radius=Mathf.Lerp(.29f,.81f,force);
            int write=0;
            for(int j=0;j<tris.Length;j+=3)
            {
                int ia=tris[j],ib=tris[j+1],ic=tris[j+2];
                var a=pane.rest[ia];var b=pane.rest[ib];var c=pane.rest[ic];
                var p=(pane.points[ia]+pane.points[ib]+pane.points[ic])/3;
                float dist=Vector3.Distance(centre,p)/radius;
                float noise=Mathf.Repeat(Mathf.Sin(j*4.79f)*453.263f,1);
                bool eject=dist<.25f+force*.32f+noise*.185f;
                if(!eject)
                {
                    tris[write++]=ia;tris[write++]=ib;tris[write++]=ic;
                }
                if(dist>1.01f+noise*.17f) continue;
                if(eject)
                {
                    int k=(j/3)%chips.Length;
                    if(chips[k]==null)
                    {
                        var chip=chips[k]=new Piece();
                        var e=Vector3.Lerp(p,pane.points[ia],.55f);
                        var f=Vector3.Lerp(p,pane.points[ib],.55f);
                        var g=Vector3.Lerp(p,pane.points[ic],.55f);
                        chip.Add(fracture,e,f,g);
                        chip.Add(fracture,g,f,e);
                    }
                }
                Vector3 n=Vector3.Cross(b-a,c-a).normalized*.006f;
                void Crack(Vector3 from,Vector3 to)
                {
                    Vector3 side=Vector3.Cross(n.normalized,(to-from).normalized)*(.0018f+noise*.0031f);
                    int v=verts.Count;
                    verts.Add(from+n-side);verts.Add(from+n+side);
                    verts.Add(to+n+side*.53f);verts.Add(to+n-side*.53f);
                    edges.Add(v);edges.Add(v+2);edges.Add(v+1);
                    edges.Add(v);edges.Add(v+3);edges.Add(v+2);
                }
                var junction=Vector3.Lerp((a+b+c)/3,b,noise*.38f);
                Crack(a,junction);Crack(junction,c);
                if(noise>.37f) Crack(junction,b);
            }
            pane.mesh.SetTriangles(tris,0,write,0);
            mesh.SetVertices(verts);
            mesh.SetTriangles(edges,0);
            mesh.RecalculateNormals();
            var filter=detail.gameObject.AddComponent<MeshFilter>();
            filter.sharedMesh=mesh;
            detail.gameObject.AddComponent<MeshRenderer>().sharedMaterial=fracture;
            dentedPanels.Add(mesh);
            smoke.Add(detail.gameObject);
            BindMesh(mesh,filter,false);
            foreach(var chip in chips) Launch(chip,true,write++);
        }
    }

    // The road is a procedural ribbon, without a PhysX ground collider.
    // Integrate tumbling parts against its elevation and their rotated support.
    internal sealed class LooseFleetPart : RoadFragment
    {
        private float mass;
        protected override void Deflect(Vector3 v,float kick)
        {
            asleep=false;
            velocity=v;
            spin=new Vector3(kick*.6f,0,kick)*Mathf.Rad2Deg;
        }
        private Mesh owned;
        private Vector3 velocity,spin,half;
        private float age,life,floor;
        private bool parked,asleep;
        internal void Init(Mesh mesh,TrafficCarController driver,bool glass,int seed,Vector3 centre)
        {
            owned=mesh;
            mass=glass?.035f:seed==6?23:seed<=2?14:seed==5?5:1;
            half=mesh.bounds.extents;
            life=glass?2.3f:11f;
            float a=seed*2.39996f;
            var lateral=Mathf.Sign(centre.x+.001f);
            var kick=glass?new Vector3(3*Mathf.Cos(a),2.4f+Mathf.Sin(a),3*Mathf.Sin(a)):
                new Vector3(lateral*2.1f,2f,Mathf.Sign(centre.z)*3.5f);
            if(driver) kick.z+=driver.SpeedKph/3.6f;
            velocity=kick;
            spin=new Vector3(224*Mathf.Sin(a),127,280*Mathf.Cos(a))*(glass?3:1);
        }
        private void Start()
        {
            velocity=transform.TransformDirection(velocity);
            parked=transform.position.y>2000;
            if(!parked) RegisterPiece(mass);
            if(parked){floor=2500;velocity*=.49f;life=45;}
            transform.SetParent(null,true);
        }
        private void Update()
        {
            float dt=Time.deltaTime;
            age+=dt;
            if(!persistent && age>life){Destroy(gameObject);return;}
            if(asleep || dt<=0) return;
            velocity.y-=9.81f*dt;
            transform.Rotate(spin*dt,Space.Self);
            Vector3 p=transform.position+velocity*dt;
            float ground=parked?floor:RoadPath.CenterY(RoadPath.StationNear(p,TrafficCarController.PlayerDistance))+.02f;
            float support=Mathf.Abs(transform.right.y)*half.x+Mathf.Abs(transform.up.y)*half.y+
                Mathf.Abs(transform.forward.y)*half.z;
            if(p.y<ground+support)
            {
                p.y=ground+support;
                velocity.y=Mathf.Abs(velocity.y)*.23f;
                velocity.x*=.72f;velocity.z*=.72f;
                spin*=.57f;
                asleep=velocity.sqrMagnitude<.04f && spin.sqrMagnitude<9;
            }
            transform.position=p;
        }
        private void OnDestroy(){if(owned) Destroy(owned);}
    }
}

