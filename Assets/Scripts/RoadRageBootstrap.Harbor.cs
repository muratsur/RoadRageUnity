using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace RoadRage.UnityRemake
{
    public sealed partial class RoadRageBootstrap
    {
        // Shared shoreline survey. The circuit uses Park Avenue coordinates.
        // Standalone FDR has a flattened northbound Hudson leg, so map those
        // sections into its longitudinal frame while keeping buildings rigid.
        private sealed class HarborTile
        {
            public int Side, Z;
            public readonly float[] Bank = new float[21];
            public readonly List<(int Id,float Height,Vector2[] Ring)> Parcels = new();
        }

        private static HarborTile[] harbor;
        private static readonly HashSet<int> harborIds = new();

        private static void LoadHarbor()
        {
            if (harbor != null) return;
            var file = Resources.Load<TextAsset>("Biomes/Routes/ny_harbor");
            if (!file) { harbor = System.Array.Empty<HarborTile>(); return; }
            using var reader = new BinaryReader(new MemoryStream(file.bytes));
            if (new string(reader.ReadChars(4)) != "NYH1") throw new InvalidDataException("Harbor map version");
            harbor = new HarborTile[reader.ReadInt32()];
            for (int i=0; i<harbor.Length; i++)
            {
                var tile = harbor[i] = new HarborTile { Side=reader.ReadInt32(), Z=reader.ReadInt32() };
                int count=reader.ReadInt32();
                for (int k=0;k<tile.Bank.Length;k++) tile.Bank[k]=reader.ReadSingle();
                for (int j=0;j<count;j++)
                {
                    int id=reader.ReadInt32();
                    float height=reader.ReadSingle();
                    var ring=new Vector2[reader.ReadUInt16()];
                    for (int k=0;k<ring.Length;k++) ring[k]=new Vector2(reader.ReadSingle(),reader.ReadSingle());
                    tile.Parcels.Add((id,height,ring));
                    if (id>0) harborIds.Add(id);
                }
            }
            Debug.Log($"RR_HARBOR {harbor.Length} waterfront sections");
        }

        internal static bool TryHarborLevel(float d,out float level)
        {
            level=0;
            if (CircuitActive) return circuit.Waterfront(d) || circuit.Promenade(Mathf.Repeat(d,circuit.Length));
            if (RoadPath.Route==null || RoadPath.Route!=fdrRoute) return false;
            level=RiverLevel((long)Mathf.Round((d-GridRowOffset)/GridRowStep));
            return !float.IsNaN(level);
        }

        private float HarborFog(float density,float player)
        {
            if (!CircuitActive)
            {
                if(RoadPath.Route==null || RoadPath.Route!=fdrRoute) return density;
                // Keep weather haze, but let the second bank read on clear days.
                return Mathf.Min(density,Mathf.Lerp(.00024f,.00037f,cityNight));
            }
            float d=Mathf.Repeat(player,circuit.Length);
            float weight=Mathf.SmoothStep(0,1,Mathf.Clamp01(Mathf.Min(d-7400,30500-d)/600));
            return Mathf.Lerp(density,Mathf.Min(density,ManhattanNight ? .00045f : .00028f),weight);
        }

        private void StreamHarbor(float player)
        {
            var pos=RoadPath.Center(player);
            float range=RichDetailBudget ? 4900 : 3700;
            for (int i=0;i<harbor.Length;i++)
            {
                var tile=harbor[i];
                if (CircuitActive)
                {
                    float dx=pos.x-tile.Bank[10], dz=pos.z-tile.Z-250;
                    if (dx*dx+dz*dz>range*range) continue;
                    DrawHarborTile(i,long.MinValue+i,0,false,0);
                }
                else if (tile.Side<0)
                {
                    // The East River on standalone FDR already has its own projection.
                    float station=tile.Z+21750;
                    if (station<13700 || station>=RoadPath.Route.Length) continue;
                    foreach (var (d,back) in FdrCity.Passes(station,RoadPath.Route.Length,player-1800,player+range))
                    {
                        long key=(long)Mathf.Round(d)*64+(back?61:60);
                        float sea=RiverLevel((long)Mathf.Round((d-GridRowOffset)/GridRowStep));
                        if (float.IsNaN(sea)) sea=RoadPath.CenterY(d)-6;
                        DrawHarborTile(i,key,d,back,sea);
                    }
                }
            }
        }

        private void DrawHarborTile(int index,long key,float station,bool back,float sea)
        {
            fdrBridgeWanted.Add(key);
            if (fdrBridgeRoots.ContainsKey(key)) return;
            var tile=harbor[index];
            var root=new GameObject($"Harbor {(tile.Side<0?"Hudson":"East River")} {tile.Z}");
            var mesh=new VillageMesh();
            float baseY=sea+2.3f;
            float Z(float z) => station+(back?-1:1)*(z-tile.Z-250);
            float Offset(float z) => RoadPath.CenterX(Z(z))-1330-Mathf.Lerp(tile.Bank[0],tile.Bank[20],(z-tile.Z)/500);
            Vector3 Point(float x,float z) => CircuitActive ? new Vector3(x,baseY,z)
                : new Vector3(x+Offset(z),baseY,Z(z));
            Vector3 inland=Vector3.right*tile.Side;
            Vector3 down=Vector3.down*4;
            for (int k=0;k<20;k++)
            {
                float z=tile.Z+25*k;
                var a=Point(tile.Bank[k],z);
                var b=Point(tile.Bank[k+1],z+25);
                mesh.Face("Jersey Concrete",a,b,b+down,a+down);
                mesh.Face("NY Sidewalk",a,b,b+inland*16,a+inland*16);
                mesh.Face("NY Roof",a+inland*16,b+inland*16,b+inland*3000,a+inland*3000);
                var p=a+Vector3.down*2.65f;
                var q=b+Vector3.down*2.65f;
                mesh.Face("Harbor Water",p,q,q-inland*2500,p-inland*2500);
                DressQuay(root.transform,mesh,a,b,inland,k+tile.Z/25);
            }

            foreach (var (id,height,outline) in tile.Parcels)
            {
                if (!RichDetailBudget && height>0 && height<20) continue;
                var ring=new Vector3[outline.Length];
                float offset=CircuitActive?0:Offset(outline[0].y);
                for (int k=0;k<ring.Length;k++)
                {
                    var p=outline[k];
                    ring[k]=new Vector3(p.x+offset,sea-1,CircuitActive?p.y:Z(p.y));
                }
                if (height==0)
                {
                    mesh.Building("Bridge Stone","NY Sidewalk",ring,3.25f,5,0);
                    continue;
                }
                int seed=BlockHash(id,57);
                bool tower=height>=66;
                string style=tower ? (seed%3==0?"office":"glass")
                    : height<30 && seed%3!=0 ? "brick" : seed%2==0 ? "concrete" : "browntower";
                var panes=style=="office" ? new Vector2(14,8) : tower ? new Vector2(16,10) : new Vector2(6,6);
                Vector3 centre=Vector3.zero;
                foreach (var point in ring) centre+=point;
                centre/=ring.Length;
                void Tier(float bottom,float rise,float scale)
                {
                    var level=new Vector3[ring.Length];
                    for (int k=0;k<ring.Length;k++) level[k]=centre+(ring[k]-centre)*scale+Vector3.up*bottom;
                    mesh.Building("NY "+style,"NY Roof",level,rise,1,seed%97,panes,tower?1.7f:2.6f,tower?3.85f:3.15f);
                }
                float top=height+3.3f;
                if (tower && seed%3!=1)
                {
                    Tier(0,top*.76f,1);
                    Tier(top*.76f,top*.24f,.83f);
                }
                else Tier(0,top,1);
                if (height>38)
                {
                    var roof=centre+Vector3.up*top;
                    mesh.Box("NY Roof",roof,Vector3.right*4,Vector3.forward*5,tower?6:3);
                    if (height>125 && seed%3==0)
                        mesh.Beam("CS Brushed Steel",roof,roof+Vector3.up*20,.48f);
                }
            }

            fdrBridgeRoots.Add(key,root);
            var previous=chunkRoot;
            try { chunkRoot=root.transform; mesh.Build(this); ReflectHarbor(root); }
            finally { chunkRoot=previous; }
        }

        // The reflection camera sits underneath the highway. Only shoreline and
        // bridge renderers belong in its view, otherwise the deck obscures the river.
        internal const int HarborLayer=4; // Unity's Water layer
        private static void ReflectHarbor(GameObject root)
        {
            foreach (var renderer in root.GetComponentsInChildren<Renderer>())
                if (!renderer.name.EndsWith("Harbor Water"))
                    renderer.gameObject.layer=HarborLayer;
        }
        private void DressHarborEdge(float station,float d)
        {
            Vector3 At(float lateral,float y)
            {
                var point=RoadPath.Point(station,lateral);
                point.y=y;
                return point;
            }
            var hash=BlockHash((int)d/18,642);
            if (d%18<2 && hash%5!=2)
            {
                var spot=At(18+hash%3,.76f);
                var tree=BiomeModel("Buildings","NYC/tree",materials["Broadleaf Canopy"]);
                if (tree)
                {
                    tree.name="CitySample Waterfront Tree";
                    tree.transform.SetPositionAndRotation(spot,Quaternion.Euler(0,hash%360,0));
                    if (TryGetCombinedBounds(tree,out var bounds) && bounds.size.y>.01f)
                    {
                        tree.transform.localScale*=(7+hash%6)/bounds.size.y;
                        if (TryGetCombinedBounds(tree,out bounds))
                            tree.transform.position+=spot-new Vector3(bounds.center.x,bounds.min.y,bounds.center.z);
                    }
                }
            }
        }

        private static void DrawFerry(VillageMesh mesh,Vector3 boat,Vector3 along,Vector3 across)
        {
            Vector3 At(float x,float y,float z) => boat+across*x+Vector3.up*y+along*z;
            Vector3[] Hull(float w,float y,float length) => new[] {
                At(-w,y,-length),At(w,y,-length),At(w,y,length*.57f),
                At(w*.6f,y,length*.86f),At(0,y,length),At(-w*.6f,y,length*.86f),At(-w,y,length*.57f) };
            mesh.Building("CS Black Iron","NY Roof",Hull(5.6f,0,21),2.2f,4,0);
            mesh.Building("CS Safety Orange","CS Bus White",Hull(5.7f,2.2f,21),.42f,4,0);
            void Deck(float y,float half,float z)
            {
                mesh.Box("CS Bus White",At(0,y,z),across*4.9f,along*half,2.9f);
                mesh.Box("CS Black Iron",At(0,y+.9f,z),across*5,along*(half+.04f),1.55f);
                for (float k=-half;k<=half;k+=2.5f)
                    mesh.Box("CS Bus White",At(0,y+.85f,z+k),across*5.03f,along*.078f,1.7f);
                mesh.Box("CS Bus White",At(0,y+2.9f,z),across*5.45f,along*(half+.6f),.28f);
            }
            Deck(2.62f,14,-2);
            Deck(5.8f,8,1);
            var edge=Hull(5.43f,2.63f,20.7f);
            for (int i=0;i<edge.Length;i++) Railing(mesh,edge[i],edge[(i+1)%edge.Length]);
            Railing(mesh,At(-5.23f,5.8f,-16.5f),At(5.23f,5.8f,-16.5f));
            for (int side=-1;side<=1;side+=2)
            {
                Railing(mesh,At(side*5.23f,5.8f,-16.5f),At(side*5.23f,5.8f,-7));
                LifeRing(mesh,At(side*5.1f,3.72f,-14),along);
                LifeRing(mesh,At(side*3.7f,3.72f,-16.2f),across);
                mesh.Box("Bridge Blue",At(side*3.55f,5.8f,-11.5f),across*.65f,along*3,.74f);
                mesh.Box("CS Bus White",At(side*3.55f,6.54f,-11.5f),across*.67f,along*3,.2f);
                mesh.Beam("CS Black Iron",At(side*4.7f,1.85f,-21),At(side*4.7f,2.82f,-21),.18f);
                for (int k=0;k<3;k++)
                    mesh.Box("CS Black Iron",At(side*1.46f,7.6f+k*.45f,-11),across*.06f,along*1.25f,.18f);
            }
            mesh.Box("CS Bus White",At(0,9,5),across*2.4f,along*1.6f,1.2f);
            mesh.Box("CS Black Iron",At(0,10.2f,5),across*2.52f,along*1.7f,1.1f);
            mesh.Box("CS Bus White",At(0,11.3f,5),across*2.75f,along*1.9f,.25f);
            mesh.Box("CS Safety Orange",At(0,5.8f,-11),across*1.45f,along*1.6f,4);
            mesh.Box("CS Black Iron",At(0,9.8f,-11),across*1.5f,along*1.65f,.8f);
            mesh.Beam("CS Brushed Steel",At(0,9,1),At(0,14,1),.14f);
            mesh.Beam("CS Bus White",At(-1.8f,12,1),At(1.8f,12,1),.17f);
        }

        // One dynamic mesh per crossing or kilometre of promenade. The number
        // and clothing/paint of the actors stay fixed, so only vertices move.
        private readonly Dictionary<long, RiverCrowd> riverCrowds=new();

        // Optional close-up for -shot runs. Never take over the player's camera.
        private static readonly string RiverShot=string.IsNullOrEmpty(CommandLineValue("-shot="))
            ? null : CommandLineValue("-riverview=");

        internal bool PreviewRiver(Transform camera,float distance)
        {
            if(RiverShot==null) return false;
            if(RiverShot=="sidewalk" || RiverShot=="crossing")
                return streetLife && streetLife.Preview(camera,RiverShot=="crossing");
            foreach(var crowd in riverCrowds.Values)
                if(crowd.Preview(camera,distance,RiverShot=="walk" || RiverShot=="shops" || RiverShot=="park" || RiverShot=="play" || RiverShot=="cafe" || RiverShot=="bike" || RiverShot=="dock")) return true;
            return false;
        }

        // Access streets fitted to clear space between the East River survey
        // and the mapped shop walls. Coordinates are (station, X) in metres.
        private static readonly (float From,float X,float To,float EndX)[] ShopStreets={
            (8212,-1470,8360,-1452),
            (9155,-1102,9238,-1080),
            (9335,-995,9423,-980),
            (9608,-922,9785,-900),
            (9807,-884,9868,-874),
            (9907,-888,9984,-877),
            (10045,-850,10185,-854),
            (10267,-851,10352,-855),
            (10416,-848,10456,-850),
            (10514,-855,10598,-874),
            (11053,-868,11117,-878),
            (11555,-677,11630,-673),
            (12165,-582,12285,-591),
            (12736,-558,12786,-569),
            (12880,-616,12931,-641),
            (13012,-692,13058,-706),
            (13606,-997,13684,-1017),
        };

        private sealed class ShopBlock
        {
            public readonly List<AccessStreet> Streets=new();
            public readonly List<(Vector3 Point,Vector3 Along)> Docks=new();
            public readonly List<(Vector3 C,Vector3 T,Vector3 N,bool Court)> Parks=new();
            public readonly List<(Vector3 At,Vector3 Facing,int Id)> Seats=new();
            public readonly List<(Vector3 Mid,Vector3 T,Vector3 N,float Width,int Seed,bool Patio)> Shops=new();
            public bool Clear(Vector3 p,float radius)
            {
                foreach(var road in Streets)
                {
                    float u=Vector3.Dot(p-road.A,road.T);
                    float v=Vector3.Dot(p-road.A,road.N);
                    if(u>-7-radius && u<road.Length+7+radius && v>-10.6f-radius && v<5.8f+radius) return false;
                }
                return true;
            }
        }

        private sealed class AccessStreet
        {
            public readonly Vector3 A,T,N;
            public readonly float Length;
            public readonly int Seed;
            public readonly List<float> Bays=new();
            public const float Radius=3.8f;
            public AccessStreet(VillageMesh mesh,Vector3 a,Vector3 b,int seed)
            {
                if(a.z>b.z) (a,b)=(b,a);
                A=a;T=(b-a).normalized;
                N=Vector3.Cross(Vector3.up,T);
                Length=Vector3.Distance(a,b);
                Seed=seed;
                var up=Vector3.up;
                Vector3 P(float u,float v,float y=0)=>A+T*u+N*v+up*y;
                void Pad(string mat,float u,float end,float v,float edge,float h)
                    =>mesh.ParkGround(mat,P(u,v,h),P(end,v,h),P(end,edge,h),P(u,edge,h));
                Pad("Bridge Deck",0,Length,-8.35f,5.65f,0);
                Pad("NY Sidewalk",-1,Length+1,-10.65f,-8.35f,.12f);
                mesh.Box("Bridge Stone",P(Length*.5f,-8.35f,-.05f),T*(Length*.5f),N*.09f,.21f);
                mesh.Box("Bridge Stone",P(Length*.5f,5.64f,-.09f),T*(Length*.5f),N*.1f,.24f);
                for(int end=0;end<2;end++)
                {
                    float u=end*Length, sign=end==0?-1:1;
                    var centre=P(u,0);
                    Vector3 Rim(int k)=>centre+(N*Mathf.Cos(k*Mathf.PI/16)+T*(sign*Mathf.Sin(k*Mathf.PI/16)))*5.65f;
                    for(int j=0;j<16;j++)
                    {
                        var p=Rim(j);var q=Rim(j+1);
                        mesh.ParkGround("Bridge Deck",centre,p,q,centre);
                        mesh.Beam("Bridge Stone",p,q,.115f);
                    }
                    float start=end==0?1:Length-3.3f;
                    int group=SignalGroup(seed);
                    float stop=u-sign*4.25f;
                    Pad("White Paint",stop-.15f,stop+.15f,sign>0?1.9f:-5.5f,sign>0?5.5f:-1.9f,.03f);
                    for(int side=-1;side<=1;side+=2)
                    {
                        var pole=P(u-sign*.5f,side*5.96f);
                        mesh.Beam(Iron,pole,pole+up*4.9f,.095f);
                        mesh.Box(Iron,pole+up*1.7f,T*.24f,N*.15f,.86f);
                        for(int j=0;j<2;j++)
                            mesh.Box((j==0?"Local Walk ":"Local Wait ")+group,pole+up*(1.78f+j*.38f)-N*(side*.16f),T*.16f,N*.03f,.29f);
                        if(side!=sign) continue;
                        var face=pole-N*(side*2.1f);
                        mesh.Beam(Iron,pole+up*4.9f,face+up*4.9f,.09f);
                        mesh.Box("Local Signal Case",face+up*3.41f,T*.18f,N*.29f,1.53f);
                        mesh.Box(Iron,face+up*3.45f-T*sign*.19f,T*.045f,N*.24f,1.45f);
                        for(int j=0;j<3;j++)
                            mesh.Box((j==0?"Local Red ":j==1?"Local Amber ":"Local Green ")+group,
                                face+up*(4.48f-.46f*j)-T*sign*.25f,T*.035f,N*.15f,.31f);
                    }
                    for(int j=0;j<12;j++)
                        Pad("White Paint",start,start+2.3f,-5.45f+j*.91f,-5.04f+j*.91f,.022f);
                }
                // Low planted divider, with open ends for the turning circle.
                var mid=P(Length*.5f,0);
                mesh.Box("Bridge Stone",mid,T*(Length*.5f-5),N*1.62f,.21f);
                mesh.Box("Quay turf",mid+up*.21f,T*(Length*.5f-5.2f),N*1.45f,.055f);
                for(float u=6;u<Length-5;u+=2.4f)
                    mesh.ShoreLeaves(P(u,0,.25f),.84f,.8f,u,false);
                for(float u=8;u<Length-6;u+=28)
                {
                    var foot=P(u,0,.25f);
                    mesh.Beam("CS Black Iron",foot,foot+up*5.8f,.095f);
                    mesh.Beam("CS Black Iron",foot+up*5.8f-N*1.52f,foot+up*5.8f+N*1.52f,.09f);
                    for(int sign=-1;sign<=1;sign+=2)
                        mesh.Box("Park Lamp",foot+up*5.57f+N*(sign*1.3f),T*.24f,N*.38f,.18f);
                }
                Pad("Yellow Paint",4,Length-4,-1.94f,-1.81f,.021f);
                Pad("Yellow Paint",4,Length-4,1.81f,1.94f,.021f);
                int count=Mathf.FloorToInt((Length-9)/7.5f);
                for(int i=0;i<count;i++)
                {
                    float u=(Length-count*7.5f)*.5f+7.5f*i;
                    Pad("White Paint",u,u+.1f,-8.2f,-5.64f,.02f);
                    Pad("White Paint",u,u+7.5f,-5.75f,-5.63f,.02f);
                    if(i==count-1) Pad("White Paint",u+7.4f,u+7.5f,-8.2f,-5.64f,.02f);
                    if(i==0 || (i!=count/2 && BlockHash(seed,i)%6!=0)) Bays.Add(u+3.75f);
                }
            }
        }

        private sealed partial class RiverCrowd
        {
            private readonly Mesh mesh;
            private readonly MeshRenderer renderer;
            private readonly ShopBlock shops;
            private readonly RiverCrowd streetCars;
            private readonly bool street;
            private readonly Vector3[] path, right;
            private readonly float[] station;
            private readonly float centre, half;
            private readonly int seed;
            private readonly List<Vector3> vertices=new();
            private readonly List<int>[] faces=new List<int>[17];
            private static readonly int[] Cube={0,2,3,0,3,1,4,5,7,4,7,6,0,4,6,0,6,2,
                1,3,7,1,7,5,0,1,5,0,5,4,2,6,7,2,7,3};
            private bool built,closeWalk;
            private readonly Bounds walkBounds;
            private float next;
            private Vector3 origin,x,y,z;

            public RiverCrowd(RoadRageBootstrap owner,Transform parent,float d,Vector3[] points,
                Vector3[] across=null,float width=0,int index=0,ShopBlock block=null,bool traffic=false)
            {
                this.owner=owner;
                shops=block;
                street=traffic;
                if(!street && shops!=null && shops.Streets.Count>0)
                    streetCars=new RiverCrowd(owner,parent,d,points,block:shops,traffic:true);
                var bounds=new Bounds(points[0],Vector3.zero);
                foreach(var p in points) bounds.Encapsulate(p);
                walkBounds=bounds;
                path=points;
                right=across;
                centre=d;
                half=width;
                seed=index;
                station=new float[path.Length];
                for(int i=1;i<path.Length;i++)
                    station[i]=station[i-1]+(right==null?25:Vector3.Distance(path[i-1],path[i]));
                var go=new GameObject(street?"Shop access traffic":right==null?"Brooklyn promenade walkers":"Crossing traffic");
                go.transform.SetParent(parent,false);
                go.layer=HarborLayer;
                mesh=new Mesh {name=go.name,indexFormat=UnityEngine.Rendering.IndexFormat.UInt32};
                mesh.MarkDynamic();
                go.AddComponent<MeshFilter>().sharedMesh=mesh;
                go.AddComponent<OwnedMesh>().Mesh=mesh;
                renderer=go.AddComponent<MeshRenderer>();
                renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.enabled=false;
                string[] names={"CS Cruiser Black","CS Bus White","CS Sedan Blue","CS Sedan Red",
                    "CS Taxi Yellow","CS Cafe Stone","CS Tire Rubber","City headlamp","Local brake lamps",
                    "Driver Skin","City timber","Driver Hair","Driver Jacket","Local amber lamps","CS Safety Orange","Quay umber","Quay sand"};
                if(!street && right==null)
                {
                    names[0]="Quay charcoal"; names[1]="Quay linen"; names[2]="Quay denim";
                    names[3]="Quay claret"; names[4]="Quay ochre"; names[5]="Quay olive";
                }
                var palette=new Material[faces.Length];
                for(int i=0;i<palette.Length;i++)
                {
                    faces[i]=new List<int>();
                    palette[i]=owner.materials[names[i]];
                }
                renderer.sharedMaterials=palette;
            }

            private void Box(int mat,float u,float v,float w,float rx,float ry,float rz)
            {
                var c=origin+x*u+y*v+z*w;
                var a=x*rx; var b=y*ry; var f=z*rz;
                if(!built)
                {
                    int first=vertices.Count;
                    foreach(int k in Cube) faces[mat].Add(first+k);
                }
                vertices.Add(c-a-b-f); vertices.Add(c+a-b-f);
                vertices.Add(c-a+b-f); vertices.Add(c+a+b-f);
                vertices.Add(c-a-b+f); vertices.Add(c+a-b+f);
                vertices.Add(c-a+b+f); vertices.Add(c+a+b+f);
            }

            private void Pose(float distance,int sign,float offset)
            {
                float s=Mathf.Repeat(distance,station[station.Length-1]);
                int hi=station.Length-1,lo=0;
                while(hi-lo>1)
                {
                    int mid=(hi+lo)/2;
                    if(station[mid]<=s) lo=mid; else hi=mid;
                }
                float t=Mathf.InverseLerp(station[lo],station[hi],s);
                origin=Vector3.Lerp(path[lo],path[hi],t);
                z=(path[hi]-path[lo]).normalized*sign;
                if(right!=null)
                {
                    x=Vector3.Lerp(right[lo],right[hi],t).normalized*sign;
                    // Use the same lateral vectors as the two edges of the deck.
                    origin+=x*offset;
                    z=(z-x*Vector3.Dot(x,z)).normalized;
                    y=Vector3.Cross(z,x);
                }
                else
                {
                    origin+=Vector3.right*offset;
                    x=Vector3.Cross(Vector3.up,z);
                    y=Vector3.up;
                }
            }

            // Share detailed service-road visuals by body type, only around the
            // camera. Cars beyond that radius stay in the single bridge mesh.
            private readonly RoadRageBootstrap owner;
            private static readonly string[] Models={"car_suv","car_hatch_us","car_sedan","car_convertible",
                "car_sedan","car_pickup","car_van","special_bus"};
            private static readonly int[] Paint={9,6,4,2,11,7,6,6};
            private readonly List<Transform>[] fleet=new List<Transform>[Models.Length*2];
            private readonly int[] used=new int[Models.Length*2];
            private Vector3 eye;

            private readonly Dictionary<Transform,(Renderer Head,Renderer Brake,Renderer Left)> lenses=new();
            private bool braking,blinking;
            private bool DetailedCar(int kind,bool parked)
            {
                float range=RichDetailBudget?166:90;
                if((origin-eye).sqrMagnitude>range*range) return false;
                int id=parked?kind+Models.Length:kind;
                var pool=fleet[id]??=new List<Transform>();
                int slot=used[id];
                if(slot==pool.Count)
                {
                    if(slot==0)
                    {
                        int index=owner.RodinCars.FindIndex(c=>c.Name.StartsWith(Models[kind]));
                        if(index<0) return false;
                        var body=new GameObject("Bridge "+Models[kind]).transform;
                        body.SetParent(renderer.transform,false);
                        owner.BuildRodinVisual(body,body.name,RodinModelPrefix+index,Paint[kind]);
                        foreach(var c in body.GetComponentsInChildren<Collider>(true)) DestroyImmediate(c);
                        foreach(var rb in body.GetComponentsInChildren<Rigidbody>(true)) DestroyImmediate(rb);
                        if(TryGetCombinedBounds(body.gameObject,out var bounds))
                        {
                            var size=bounds.size;
                            body.localScale=Vector3.one*Mathf.Min(1,(street?2.09f:2.55f)/size.x,(street?5.2f:11.6f)/size.z);
                            if(!parked) owner.FitServiceLamps(body,owner.RodinCars[index].Name,renderer.gameObject);
                            if(kind==4)
                            {
                                var sign=GameObject.CreatePrimitive(PrimitiveType.Cube);
                                DestroyImmediate(sign.GetComponent<Collider>());
                                sign.transform.SetParent(body,false);
                                sign.transform.localPosition=new Vector3(0,size.y+.065f,-.13f);
                                sign.transform.localScale=new Vector3(.72f,.19f,.27f);
                                sign.GetComponent<Renderer>().sharedMaterial=owner.materials["Taxi Sign"];
                            }
                        }
                        ReflectHarbor(body.gameObject);
                        pool.Add(body);
                    }
                    else pool.Add(Instantiate(pool[0],renderer.transform));
                }
                var model=pool[used[id]++];
                if(!model.gameObject.activeSelf) model.gameObject.SetActive(true);
                model.SetPositionAndRotation(origin+y*.04f,Quaternion.LookRotation(z,y));
                if(!parked)
                {
                    if(!lenses.TryGetValue(model,out var lights))
                    {
                        Renderer Lens(string name)=>model.Find(name)?.GetComponent<Renderer>();
                        lights=(Lens("Low beams"),Lens("Stop lenses"),Lens("Left indicators"));
                        lenses.Add(model,lights);
                    }
                    bool dark=owner.cityNight>.18f || owner.cityRain;
                    if(lights.Head) lights.Head.enabled=dark;
                    if(lights.Brake) lights.Brake.enabled=braking || (!street && dark);
                    if(lights.Left) lights.Left.enabled=blinking;
                }
                return true;
            }

            private void RetireCars()
            {
                for(int i=0;i<fleet.Length;i++)
                    if(fleet[i]!=null)
                        for(int j=used[i];j<fleet[i].Count;j++)
                            if(fleet[i][j].gameObject.activeSelf) fleet[i][j].gameObject.SetActive(false);
            }

            // Consecutive elliptical cross-sections form a smooth, tapered surface.
            private static readonly float[] Cos={1,.7071f,0,-.7071f,-1,-.7071f,0,.7071f};
            private static readonly float[] Sin={0,.7071f,1,.7071f,0,-.7071f,-1,-.7071f};
            private void Ring(int mat,Vector3 c,float width,float depth)
            {
                int start=vertices.Count;
                var a=x*width;
                var b=z*depth;
                for(int i=0;i<8;i++)
                {
                    vertices.Add(c+a*Cos[i]+b*Sin[i]);
                    if(built || mat<0) continue;
                    int u=start+i,v=start+(i+1)%8;
                    var f=faces[mat];
                    f.Add(u-8);f.Add(u);f.Add(v);
                    f.Add(u-8);f.Add(v);f.Add(v-8);
                }
            }

            private void Oval(int mat,Vector3 c,float w,float h,float depth)
            {
                Ring(-1,c-y*h,0,0);
                Ring(mat,c-y*(h*.43f),w*.9f,depth*.9f);
                Ring(mat,c+y*(h*.36f),w,depth);
                Ring(mat,c+y*h,0,0);
            }

            private void Cars(float time)
            {
                float length=station[station.Length-1];
                int lanes=RichDetailBudget?2:1;
                for(int sign=-1;sign<=1;sign+=2)
                for(int lane=0;lane<lanes;lane++)
                {
                    int salt=BlockHash(seed*9+sign,lane+42);
                    int count=Mathf.Max(1,(int)(length/(lane==0?44:56)));
                    float gap=length/count;
                    float travel=sign*time*((lane==0?12:17)+salt%4)+salt%113;
                    for(int i=0;i<count;i++)
                    {
                        int h=BlockHash(i,salt)%100000;
                        Pose(i*gap+travel+(h%19)-9,sign,lane==0?half-3.25f:1.85f);
                        bool coach=lane==0 && h%11==0;
                        bool van=lane==0 && !coach && h%5==1;
                        int paint=coach?1:(h>>6)%6;
                        Vehicle(paint,coach,van,false);
                    }
                }
                RetireCars();
            }

            private void Vehicle(int paint,bool coach,bool van,bool parked)
            {
                float l=coach?5.6f:van?3.25f:2.25f;
                float w=coach?1.26f:van?1.1f:.94f;
                int kind=coach?7:van?6:paint;
                bool close=DetailedCar(kind,parked);
                // Keep the index buffer fixed across LOD changes. Collapse
                // the distant silhouette inside the textured replacement.
                if(close) {x=Vector3.zero;y=Vector3.zero;z=Vector3.zero;}
                float roof=coach?3.38f:van?2.6f:paint==0?1.78f:1.5f;
                float belt=coach?1.55f:1.02f;
                float cabin=coach?l-.1f:van?l-.3f:l-.55f;
                Ring(-1,origin+y*.26f,w*.9f,l*.92f);
                Ring(paint,origin+y*.47f,w,l);
                Ring(paint,origin+y*belt,w,l*.97f);
                Ring(paint,origin+y*(belt+.035f)-z*.13f,w*.95f,cabin);
                Ring(0,origin+y*(roof-.09f)-z*.19f,w*.84f,cabin*(coach||van?.96f:.72f));
                Ring(paint,origin+y*roof-z*.19f,w*.8f,cabin*(coach||van?.93f:.68f));
                Ring(paint,origin+y*(roof+.04f),0,0);
                if(paint==4) Box(1,0,roof+.12f,0,.38f,.13f,.18f);
                // Slide inactive lenses inside the body to preserve the shared index buffer.
                bool lamps=!parked && (owner.cityNight>.18f || owner.cityRain);
                float rear=braking && !parked ? .15f : .075f;
                if(street && !parked)
                    Box(13,-w*.71f,.81f,blinking?-l*.98f:0,.105f,.105f,.065f);
                for(int side=-1;side<=1;side+=2)
                {
                    Box(6,0,.32f,side*l*.62f,w*.91f,.32f,.32f);
                    Box(parked?5:7,side*w*.52f,.77f,lamps?l*.98f:0,.24f,.135f,.08f);
                    Box(parked?3:8,side*w*.49f,.83f,lamps || (!parked && braking)?-l*.98f:0,.18f,rear,.08f);
                }
            }

            private void ShopCars(float time)
            {
                foreach(var road in shops.Streets)
                {
                    var t=road.T;
                    var n=road.N;
                    const float r=AccessStreet.Radius;
                    void Place(Vector3 p,Vector3 forward,int paint,bool parked)
                    {
                        origin=p;
                        z=forward;y=Vector3.up;x=Vector3.Cross(y,z);
                        Vehicle(paint,false,false,parked);
                    }
                    for(int i=0;i<road.Bays.Count;i++)
                    {
                        int h=BlockHash(road.Seed,i+73);
                        Place(road.A+t*(road.Bays[i]+(h%7-3)*.1f)-n*7,-t,(road.Seed/7+i*5)%6,true);
                    }
                    // Advance in seconds around both lanes, using a slower
                    // angular speed at each end. Each green advances an integer
                    // number of headways. Both zebra crossings are clear on red.
                    float speed=5.3f+road.Seed%3*.48f;
                    float straight=road.Length/speed;
                    const float turn=4.9f;
                    float lap=2*(straight+turn);
                    int count=2*Mathf.Max(1,Mathf.FloorToInt((straight+turn)/8f));
                    float gap=lap/count;
                    float phase=LocalPhase(road.Seed);
                    float cycle=Mathf.Floor((SignalClock-Delay(road.Seed))/CycleSeconds);
                    float elapsed=Mathf.Min(phase,RedAt);
                    const float ramp=RedAt-AmberAt;
                    float remaining=RedAt-elapsed;
                    float motion=elapsed<ramp?elapsed*elapsed/(2*ramp):
                        remaining<ramp?AmberAt-remaining*remaining/(2*ramp):elapsed-.5f*ramp;
                    float advance=Mathf.Max(1,Mathf.Round(AmberAt/gap))*gap;
                    float lead=straight-7.5f/speed+advance*(cycle+motion/AmberAt);
                    braking=phase>=AmberAt;
                    for(int i=0;i<count;i++)
                    {
                        int h=BlockHash(road.Seed,i+411);
                        float s=Mathf.Repeat(lead+i*gap,lap);
                        bool returning=s>=straight+turn;
                        if(returning) s-=straight+turn;
                        var f=returning?-t:t;
                        var offset=returning?-n:n;
                        var start=returning?road.A+t*road.Length:road.A;
                        blinking=s>straight-2.4f && Mathf.Repeat(time*1.48f+h%7*.12f,1)<.5f;
                        if(s<straight)
                            Place(start+offset*r+f*(road.Length*s/straight),f,h%6,false);
                        else
                        {
                            float a=Mathf.PI*(s-straight)/turn;
                            float c=Mathf.Cos(a),sn=Mathf.Sin(a);
                            Place(start+f*road.Length+(offset*c+f*sn)*r,f*c-offset*sn,h%6,false);
                        }
                    }
                }
                RetireCars();
            }

            private void Shoppers(float time)
            {
                // Walk the frontage and turn toward the display before returning.
                void Browse(Vector3 mid,Vector3 axis,Vector3 outward,float width,int h,float pace)
                {
                    float leg=width/pace;
                    float s=Mathf.Repeat(time+h%53,2*(leg+2));
                    int sign=s<leg+2?1:-1;
                    if(sign<0) s-=leg+2;
                    float pause=Mathf.Clamp01((s-leg)*.5f);
                    float look=Mathf.Sin(pause*Mathf.PI);
                    origin=mid+axis*(sign*(Mathf.Min(s,leg)*pace-width*.5f));
                    foreach(var street in shops.Streets)
                    {
                        var rel=origin-street.A;
                        float u=Vector3.Dot(rel,street.T),v=Vector3.Dot(rel,street.N);
                        if(u>=-1 && u<=street.Length+1 && v>=-10.65f && v<=-8.35f)
                            origin.y=street.A.y+.12f;
                    }
                    y=Vector3.up;
                    z=Vector3.Slerp(axis*sign,-outward,look);
                    x=Vector3.Cross(y,z);
                    StreetActor(h,time,s<leg?pace:0);
                    Person(h,false,time,s<leg?1:0);
                }
                foreach(var shop in shops.Shops)
                {
                    Browse(shop.Mid+shop.N*3.13f,shop.T,shop.N,shop.Width-1.6f,shop.Seed,1.2f);
                    if(!shop.Patio && shop.Width>10)
                        Browse(shop.Mid+shop.N*2.05f,shop.T,shop.N,shop.Width-5.7f,shop.Seed+7,1.05f);
                }
                foreach(var road in shops.Streets)
                {
                    float phase=LocalPhase(road.Seed);
                    int cycle=Mathf.FloorToInt((SignalClock-Delay(road.Seed))/CycleSeconds);
                    for(int end=0;end<2;end++)
                    {
                        int sign=(cycle+end)%2==0?1:-1;
                        float u=Mathf.Clamp01((phase-WalkAt)/(WalkEnd-WalkAt-2));
                        float v=Mathf.Lerp(-8.95f,6.62f,sign==1?u:1-u);
                        origin=road.A+road.T*(end==0?2.2f:road.Length-2.2f)+road.N*v;
                        if(v< -8.35f) origin+=Vector3.up*.12f;
                        y=Vector3.up;z=road.N*sign;x=Vector3.Cross(y,z);
                        StreetActor(road.Seed+end,time,u>0 && u<1?1.2f:0);
                        Person(road.Seed+end,false,time,u>0 && u<1?1:0);
                    }
                }
                foreach(var road in shops.Streets)
                    for(int i=0;i<road.Length/20;i++)
                    {
                        float u=Mathf.Min(road.Length-7,9+i*20);
                        var mid=road.A+road.T*u-road.N*9.5f+Vector3.up*.12f;
                        Browse(mid,road.T,road.N,12,BlockHash(road.Seed,i)%9000,1.32f);
                    }
            }

            private void Person(int h,bool run,float time,float motion=1,bool worker=false)
            {
                int coat=worker?4:h%6, skin=9+(h>>3)%2;
                int pants=(h>>5)%2==0?0:6;
                float phase=time*(run?10:6)+h%31;
                float stride=Mathf.Sin(phase)*motion;
                float sway=Mathf.Cos(phase)*motion;
                float scale=.91f+((h>>2)%17)*.01f;
                x*=scale;
                y*=scale;
                z*=scale;
                var hip=origin+y*(.87f-.032f*stride*stride)+x*(.027f*sway);
                float lean=run?.115f:.025f;
                var shoulder=hip+y*.53f+z*lean;
                float w=.18f+.012f*(h%5);
                if(!closeWalk)
                {
                    // At river-crossing distances a person covers only a few
                    // pixels. Retain the stride and tapered outline.
                    Ring(-1,hip-y*.1f,w,.13f);
                    Ring(coat,shoulder-y*.075f,w+.05f,.14f);
                    Ring(coat,shoulder+y*.06f,.08f,.085f);
                    Ring(skin,shoulder+y*.21f,.108f,.11f);
                    Ring(11,shoulder+y*.36f,0,0);
                    for(int side=-1;side<=1;side+=2)
                    {
                        Ring(-1,origin+x*(side*.105f)+z*(side*stride*.28f),.067f,.098f);
                        Ring(pants,hip+x*(side*.1f),.102f,.11f);
                        var elbow=shoulder+x*(side*.23f)-y*.29f-z*(side*stride*.17f);
                        Ring(-1,elbow-y*.25f-z*(side*stride*.08f),.047f,.06f);
                        Ring(coat,elbow,.065f,.075f);
                        Ring(coat,shoulder+x*(side*.18f),.077f,.083f);
                    }
                    return;
                }
                Ring(-1,hip-y*.105f,0,0);
                Ring(coat,hip-y*.09f,w*.94f,.134f);
                Ring(coat,hip+y*.16f+z*(lean*.3f),w*.84f,.119f);
                Ring(coat,shoulder-y*.08f,w,.143f);
                Ring(coat,shoulder,w*.94f,.115f);
                Ring(coat,shoulder+y*.065f,.067f,.078f);
                var head=shoulder+y*.216f+z*.04f;
                Ring(skin,head-y*.106f,.07f,.085f);
                Ring(skin,head-y*.022f,.096f,.122f);
                Ring(skin,head+y*.05f,.098f,.119f);
                Ring(11,head+y*.094f-z*.01f,.109f,.128f);
                Ring(11,head+y*.15f,.073f,.083f);
                Ring(11,head+y*.165f,0,0);
                if(worker) Oval(1,head+y*.12f,.145f,.075f,.16f);
                if(h%4==1) Oval(11,head-z*.109f-y*.051f,.095f,.164f,.066f);
                if(h%5==0) Oval(12,shoulder-y*.15f-z*.174f,.166f,.242f,.104f);
                for(int side=-1;side<=1;side+=2)
                {
                    float s=stride*side;
                    // Lift the recovering foot and solve the knee forward
                    // between the moving ankle and hip.
                    var thigh=hip+x*(side*.102f);
                    var ankle=origin+x*(side*.112f)+z*(s*(run?.425f:.29f))+
                        y*(.087f+Mathf.Max(0,sway*side)*(run?.29f:.126f));
                    var leg=thigh-ankle;
                    var knee=(thigh+ankle)*.5f+Vector3.Cross(x,leg).normalized*
                        Mathf.Sqrt(Mathf.Max(.002f,.404f*.404f-leg.sqrMagnitude*.25f));
                    Oval(6,ankle+z*.052f-y*.026f,.079f,.072f,.151f);
                    Ring(-1,ankle,.062f,.071f);
                    Ring(pants,Vector3.Lerp(ankle,knee,.64f),.077f,.079f);
                    Ring(pants,knee,.072f,.076f);
                    Ring(pants,thigh,.096f,.115f);
                    var arm=shoulder+x*(side*w)-z*(s*.045f);
                    var elbow=arm+x*(side*.046f)-y*(.272f-.043f*s*s)-z*(s*.154f+.041f);
                    var wrist=elbow-y*(run?.075f:.236f)+z*((run?.21f:.072f)-s*.105f);
                    Oval(skin,wrist-y*.046f,.048f,.084f,.054f);
                    Ring(-1,wrist,.049f,.058f);
                    Ring(coat,elbow,.064f,.071f);
                    Ring(coat,arm-y*.07f,.078f,.09f);
                    Ring(coat,arm+y*.012f,.047f,.048f);
                    Ring(coat,arm+y*.04f,0,0);
                }
            }

            // Park actors share the promenade batch. Each pose emits the same
            // vertices throughout a cycle so its triangle indices remain valid.
            private void Limb(int mat,Vector3 a,Vector3 b,float radius)
            {
                var axis=(b-a).normalized;
                var u=Vector3.Cross(axis,Mathf.Abs(axis.y)>.9f?Vector3.forward:Vector3.up).normalized*radius;
                var v=Vector3.Cross(axis,u);
                int first=vertices.Count;
                if(!built) foreach(int k in Cube) faces[mat].Add(first+k);
                vertices.Add(a-u-v);vertices.Add(a+u-v);vertices.Add(a-u+v);vertices.Add(a+u+v);
                vertices.Add(b-u-v);vertices.Add(b+u-v);vertices.Add(b-u+v);vertices.Add(b+u+v);
            }

            // Orient the cross sections around the bone, rather than around
            // world up. A moving elbow can now bend without flattening a sleeve.
            private void Bone(int mat,Vector3 a,Vector3 b,float upper,float lower)
            {
                var axis=(b-a).normalized;
                var oldX=x;var oldZ=z;
                x=Vector3.Cross(axis,Mathf.Abs(Vector3.Dot(axis,oldX.normalized))<.94f?oldX:oldZ).normalized;
                z=Vector3.Cross(x,axis);
                Ring(-1,a-axis*upper*.63f,0,0);
                Ring(mat,a,upper*.91f,upper*.96f);
                Ring(mat,Vector3.Lerp(a,b,.31f),upper,upper);
                Ring(mat,b,lower,lower);
                Ring(mat,b+axis*lower*.65f,0,0);
                x=oldX;z=oldZ;
            }

            private static Vector3 Bend(Vector3 root,Vector3 end,Vector3 pole,float length)
            {
                var d=end-root;
                var bend=Vector3.ProjectOnPlane(pole,d).normalized;
                return (root+end)*.5f+bend*Mathf.Sqrt(Mathf.Max(0,length*length-d.sqrMagnitude*.25f));
            }

            private void ParkHead(Vector3 neck,int id,int skin,float yaw,float pitch,bool child)
            {
                var r=x;var u=y;var f=z;
                float scale=child?1.15f:1;
                var rotation=Quaternion.AngleAxis(yaw,Vector3.up)*Quaternion.AngleAxis(pitch,x.normalized);
                x=rotation*r*scale;y=rotation*u*scale;z=rotation*f*scale;
                int hair=id%4==0?10:11;
                var c=neck+y*.129f;
                Ring(-1,c-y*.117f+z*.044f,0,0);
                Ring(skin,c-y*.098f+z*.029f,.051f,.065f);
                Ring(skin,c-y*.057f+z*.014f,.079f,.088f);
                Ring(skin,c+y*.009f,.089f,.102f);
                Ring(skin,c+y*.057f,.088f,.1f);
                Ring(hair,c+y*.082f-z*.006f,.095f,.111f);
                Ring(hair,c+y*.123f-z*.015f,.074f,.082f);
                Ring(hair,c+y*.144f-z*.017f,0,0);
                Oval(hair,c-z*.058f+y*.023f,.097f,.108f,.069f);
                if(id%3==1)
                {
                    Oval(hair,c-z*.125f+y*.083f,.068f,.066f,.065f);
                    Oval(hair,c-z*.154f-y*.038f,.047f,.126f,.044f);
                }
                Oval(skin,c+z*.1f-y*.018f,.015f,.026f,.021f);
                Oval(10,c+z*.1f-y*.056f,.025f,.005f,.005f);
                for(int side=-1;side<=1;side+=2)
                {
                    Oval(skin,c+x*(side*.087f)-y*.016f,.014f,.031f,.019f);
                    Oval(11,c+x*(side*.036f)+z*.094f+y*.008f,.012f,.006f,.005f);
                    Oval(hair,c+x*(side*.036f)+z*.094f+y*.028f,.022f,.005f,.006f);
                }
                x=r;y=u;z=f;
            }

            private void PoseActor(Vector3 seatOrFeet,Vector3 forward,int id,float time,
                bool seated=false,bool swing=false,float reach=0,float stride=0,float lift=0,Vector3? possession=null,
                bool running=false,float crouch=0,float dribble=0,float lookUp=0)
            {
                bool child=swing || running, sport=!child && !seated, cafe=seated && !swing;
                int gender=id%2;
                int model=child?(swing?(id==2?4:5):8+gender):sport?id==4?3:id==2?0:id==3?1:2:6+(id/2)%2;
                var actor=Actor(model,seatOrFeet);
                float drink=cafe?Mathf.SmoothStep(0,1,Mathf.Clamp01((1.44f-Mathf.Abs(Mathf.Repeat(time+id*1.73f,9)-4))/.96f)):0;
                var drinkPoint=Vector3.zero;
                if(actor!=null)
                {
                    if(child)
                    {
                        actor.Sample((swing?7:3)+model%2,time+id*.351f,.79f,swing?-.376f:0);
                        if(swing) actor.Swing(stride);
                    }
                    else if(cafe)
                    {
                        actor.Sample(1+model%2,time+id*.513f,1,model%2==0?-.46f:-.49f);
                        drinkPoint=seatOrFeet+Quaternion.LookRotation(forward)*actor.Drink(drink);
                    }
                    else
                    {
                        actor.Sample(0,time+id,1,0);
                        Vector3? local=possession.HasValue?Quaternion.Inverse(Quaternion.LookRotation(forward))*(possession.Value-seatOrFeet):(Vector3?)null;
                        actor.Play(id,time,local,reach,dribble,lift,crouch,lookUp);
                    }
                    actor.Apply(seatOrFeet,forward);
                }
                float size=child?.676f+id%3*.036f:sport?1:.956f+id%4*.023f;
                y=Vector3.up*size;
                z=forward.normalized*size;
                x=Vector3.Cross(Vector3.up,z);
                if(actor!=null)
                {
                    // Collapse the distant proxy while preserving its index layout.
                    x=y=z=Vector3.zero;
                    possession=null;
                }
                float beat=Mathf.Sin(time*1.79f+id*2.3f);
                float breath=Mathf.Sin(time*2.8f+id);
                float runPhase=time*10.9f+id;
                if(running) stride=Mathf.Sin(runPhase);
                float sway=running?.048f*Mathf.Abs(stride):0;
                float sip=drink;
                float lean=swing?-.19f*stride:cafe?.063f+.024f*beat:running?.13f:.048f+crouch*.45f+.056f*dribble;
                var hip=seatOrFeet+y*(seated?.096f:.883f+lift-crouch+sway-.04f*stride*stride);
                var shoulder=hip+y*(.532f-lean*lean+.008f*breath)+z*lean;
                int shirt=id%6,skin=id%3==0?15:id%3==1?16:9;
                int trim=shirt==1?2:1;
                float w=(child?.172f:.195f)+(id%3)*.009f;
                var neck=shoulder+y*.095f+z*.025f;
                var cup=Vector3.Lerp(seatOrFeet+y*.38f+z*.465f+x*.128f,neck+y*.038f+z*.159f+x*.016f,sip);
                if(actor!=null && cafe) cup=drinkPoint;
                Ring(-1,hip-y*.098f,0,0);
                Ring(0,hip-y*.041f,.175f,.119f);
                Ring(0,hip+y*.031f,.167f,.119f);
                if(closeWalk)
                {
                    Ring(shirt,hip+y*.045f,.181f,.132f);
                    Ring(shirt,Vector3.Lerp(hip,shoulder,.34f),w*.76f,.106f);
                    Ring(shirt,Vector3.Lerp(hip,shoulder,.73f),w*.963f,.133f);
                }
                Ring(shirt,shoulder-y*.046f,w,.122f);
                Ring(shirt,shoulder+y*.012f,w*.83f,.091f);
                Ring(shirt,shoulder+y*.047f,.088f,.08f);
                Ring(sport?trim:shirt,shoulder+y*.061f,.071f,.067f);
                Ring(skin,neck+y*.035f,.058f,.055f);
                if(closeWalk)
                {
                    ParkHead(neck,id,skin,(cafe?12:7)*beat*(1-sip),3*breath-lookUp*32+dribble*14-sip*9,child);
                    if(sport)
                    {
                        // Contrast piping and a small chest panel.
                        var chest=shoulder-y*.108f+z*.119f-x*.076f;
                        Oval(trim,chest,.034f,.039f,.012f);
                    }
                    if(cafe)
                    {
                        var savedX=x;var savedY=y;var savedZ=z;
                        if(actor!=null) { x=Vector3.Cross(Vector3.up,forward); y=Vector3.up; z=forward; }
                        Ring(-1,cup-y*.062f,0,0);
                        Ring(1,cup-y*.06f,.038f,.038f);
                        Ring(1,cup+y*.057f+z*(sip*.024f),.052f,.052f);
                        Ring(10,cup+y*.057f+z*(sip*.024f),0,0);
                        x=savedX;y=savedY;z=savedZ;
                    }
                }
                else
                {
                    Ring(skin,neck+y*.13f,.093f,.106f);
                    Ring(11,neck+y*.215f,.089f,.095f);
                    Ring(11,neck+y*.28f,0,0);
                }
                for(int s=-1;s<=1;s+=2)
                {
                    var thigh=hip+x*(s*.096f);
                    float step=stride*s;
                    float recovery=running?Mathf.Max(0,s*Mathf.Cos(runPhase)):0;
                    var knee=thigh+z*.399f-y*.04f;
                    var ankle=knee-y*.438f+z*.037f;
                    if(swing)
                    {
                        knee+=y*(.097f*stride);
                        float a=.46f+stride*.72f;
                        ankle=knee+y*(-.413f*Mathf.Cos(a))+z*(.413f*Mathf.Sin(a));
                    }
                    if(!seated)
                    {
                        ankle=seatOrFeet+x*(s*(running?.088f:.149f)+stride*.042f)+
                            y*(.081f+lift+recovery*.364f+(running?0:.078f*Mathf.Abs(step)))+
                            z*(step*(running?.44f:.29f)-recovery*.262f-.038f);
                        knee=Bend(thigh,ankle,z+x*(s*.11f),.412f*size);
                    }
                    var arm=shoulder+x*(s*w)-y*.042f;
                    var hand=arm-y*.57f+z*.085f+x*(s*.053f);
                    if(cafe) hand=s==1?cup+x*.068f:seatOrFeet+y*(.371f+.042f*(1+beat))+z*.455f-x*.17f;
                    else if(swing) hand=seatOrFeet+x*(s*.36f/size)+y*.672f-z*(.672f*Mathf.Tan(stride*.5f));
                    else if(running) hand=arm-y*(.244f+step*.095f)+z*(.187f-step*.343f);
                    else
                    {
                        hand=Vector3.Lerp(hand+z*(.159f-step*.2f),shoulder+y*.517f+z*.29f+x*(s*.11f),reach);
                        if(possession.HasValue)
                        {
                            var hold=possession.Value+x*(s*.138f);
                            if(dribble>0) hold=Vector3.Lerp(hold,s==1?possession.Value+y*.126f:arm+z*.37f-y*.21f,dribble);
                            hand=hold;
                        }
                    }
                    var elbow=Bend(arm,hand,-z+x*(s*.32f)-y*.96f,.302f*size);
                    if(!closeWalk)
                    {
                        Limb(0,thigh,knee,.078f*size);
                        Limb(seated?0:skin,knee,ankle,.052f*size);
                        Limb(shirt,arm,elbow,.059f*size);
                        Limb(skin,elbow,hand,.042f*size);
                        continue;
                    }
                    var hem=Vector3.Lerp(thigh,knee,.74f);
                    Bone(0,thigh,hem,.102f*size,.086f*size);
                    if(sport) Bone(shirt,hem,Vector3.Lerp(hem,knee,.28f),.086f*size,.085f*size);
                    Bone(cafe?0:skin,hem,knee,.069f*size,.063f*size);
                    Bone(cafe?0:skin,knee,ankle,.067f*size,.041f*size);
                    if(!cafe) Bone(1,Vector3.Lerp(knee,ankle,.64f),ankle,.051f*size,.046f*size);
                    Oval(cafe?6:1,ankle+z*.052f-y*.031f,.069f,.057f,.146f);
                    Oval(0,ankle+z*.055f-y*.067f,.071f,.02f,.148f);
                    var cuff=Vector3.Lerp(arm,elbow,sport?.19f:.62f);
                    Bone(shirt,arm+y*.007f,cuff,.078f*size,.068f*size);
                    Bone(skin,cuff,elbow,.063f*size,.049f*size);
                    Bone(skin,elbow,hand,.051f*size,.032f*size);
                    Oval(skin,hand,.043f,.062f,.048f);
                    Oval(skin,hand-x*(s*.032f)+z*.027f,.023f,.032f,.023f);
                }
            }

            private void Basketball(Vector3 center)
            {
                x=Vector3.right;y=Vector3.up;z=Vector3.forward;
                if(!closeWalk) { Oval(14,center,.133f,.133f,.133f); return; }
                const int slices=16;
                for(int row=0;row<=10;row++)
                {
                    float angle=(row-5)*Mathf.PI/10;
                    float radius=.133f*Mathf.Cos(angle);
                    int start=vertices.Count;
                    for(int j=0;j<slices;j++)
                    {
                        float a=j*Mathf.PI/8;
                        vertices.Add(center+new Vector3(radius*Mathf.Cos(a),.133f*Mathf.Sin(angle),radius*Mathf.Sin(a)));
                        if(built || row==0) continue;
                        var f=faces[14];
                        int u=start+j,v=start+(j+1)%slices;
                        f.Add(u-slices);f.Add(u);f.Add(v);
                        f.Add(u-slices);f.Add(v);f.Add(v-slices);
                    }
                }
            }

            private void PickupGame(Vector3 c,Vector3 t,Vector3 n,float time)
            {
                Vector3 P(float a,float b,float h=0)=>c+t*a+n*b+Vector3.up*(.123f+h);
                float phase=Mathf.Repeat(time,6);
                float raise=Mathf.SmoothStep(0,1,(phase-1.55f)/.45f)*(1-Mathf.SmoothStep(0,1,(phase-2.35f)/.6f));
                float dip=.149f*Mathf.Max(0,1-Mathf.Pow((phase-1.52f)/.29f,2))+.111f*Mathf.Max(0,1-Mathf.Pow((phase-2.49f)/.19f,2));
                float track=Mathf.SmoothStep(0,1,(phase-1.83f)/.32f)*(1-Mathf.SmoothStep(0,1,(phase-3.1f)/.57f));
                float jump=Mathf.Max(0,1-Mathf.Pow((phase-2.04f)/.31f,2))*.32f;
                var shooter=P(3.1f,0);
                var facing=t;
                float shuffle=Mathf.Sin(phase*Mathf.PI*2/3);
                PoseActor(P(4.45f,.82f+shuffle*.68f),-t,3,time,reach:raise*.92f,stride:shuffle,crouch:.135f*(1-raise),lookUp:track);
                var receiver=P(7.59f,-.54f);
                float pivot=Mathf.SmoothStep(0,1,(phase-3.86f)/.74f);
                float gather=Mathf.SmoothStep(0,1,(phase-2.54f)/.77f)*(1-pivot);
                var receiveFacing=Vector3.Slerp(-t,(n+t*.39f).normalized,gather);
                PoseActor(P(5.4f+shuffle,2.37f),-t,4,time,stride:Mathf.Cos(phase*Mathf.PI*4/3));
                var ready=P(3.46f,Vector3.Dot(Vector3.Cross(Vector3.up,t),n)*.24f,1.07f);
                var release=P(3.45f,0,2.29f);
                var rim=P(7.811f,0,3.047f);
                var caught=P(7.78f,-.062f,1.265f);
                var pass=receiver-t*.51f+Vector3.up*1.3f;
                Vector3 Arc(Vector3 a,Vector3 b,float u,float peak)=>
                    Vector3.Lerp(a,b,u)+Vector3.up*(4*peak*u*(1-u));
                Vector3 ball;
                if(phase<1.55f)
                {
                    float u=Mathf.Repeat(phase/1.55f*2+.5f,1);
                    ball=ready-Vector3.up*(.94f*Mathf.Pow(2*u-1,2));
                }
                else if(phase<2) ball=Vector3.Lerp(ready,release,raise);
                else if(phase<3.15f) ball=Arc(release,rim,(phase-2)/1.15f,1.59f);
                else if(phase<3.56f) ball=Vector3.Lerp(rim,caught,(phase-3.15f)/.41f);
                else if(phase<4.6f) ball=receiver+receiveFacing*.51f+Vector3.up*Mathf.Lerp(1.265f,1.3f,pivot);
                else ball=Arc(pass,ready,(phase-4.6f)/1.4f,.69f);
                float dribbling=1-Mathf.SmoothStep(0,1,(phase-1.53f)/.31f);
                var grip=phase<1.55f?Vector3.Lerp(ready,ball,.267f):ball;
                float incoming=Mathf.SmoothStep(0,1,(phase-5.42f)/.58f);
                if(phase>5.42f) grip=Vector3.Lerp(shooter+t*.33f+Vector3.up*.99f,ready,incoming);
                PoseActor(shooter,facing,2,time,reach:raise,lift:jump,possession:phase<2 || incoming>0?(Vector3?)grip:null,
                    crouch:dip,dribble:phase>5.42f?incoming:dribbling,lookUp:track);
                float catchLift=Mathf.Max(0,1-Mathf.Abs(phase-3.38f)*5.56f);
                var hands=receiver+receiveFacing*.51f+Vector3.up*(1.3f-.035f*gather+.5f*catchLift);
                PoseActor(receiver,receiveFacing,1,time, possession:hands,lookUp:track,crouch:.073f*gather);
                Basketball(ball);
            }

            private void Playground(Vector3 c,Vector3 t,Vector3 n,float time)
            {
                for(int side=-1;side<=1;side+=2)
                {
                    var pivot=c+t*(4+side)+Vector3.up*3.23f;
                    float swing=Mathf.Sin(time*(1.96f+side*.039f)+side)*.48f;
                    var seat=pivot+(n*Mathf.Sin(swing)-Vector3.up*Mathf.Cos(swing))*2.54f;
                    for(int k=-1;k<=1;k+=2)
                        Limb(0,pivot+t*(k*.36f),seat+t*(k*.36f),.017f);
                    x=t;y=Vector3.up*Mathf.Cos(swing)-n*Mathf.Sin(swing);
                    z=n*Mathf.Cos(swing)+Vector3.up*Mathf.Sin(swing);
                    origin=seat-y*.041f;
                    Box(4,0,0,0,.43f,.041f,.24f);
                    PoseActor(seat,n,side+3,time,true,true,stride:swing*2);
                }
                // Chase around the climbing tower, clear of the slide exit.
                for(int k=0;k<2;k++)
                {
                    float a=time*.69f+k*1.33f;
                    origin=c+t*(-3.08f+4.46f*Mathf.Cos(a))+n*(3.46f*Mathf.Sin(a))+Vector3.up*.12f;
                    z=(-t*(4.46f*Mathf.Sin(a))+n*(3.46f*Mathf.Cos(a))).normalized*.69f;
                    x=Vector3.Cross(Vector3.up,z);y=Vector3.up*.69f;
                    PoseActor(origin,z,9+k,time,running:true);
                }
            }

            private void ParkLife(float time)
            {
                foreach(var site in shops.Parks)
                {
                    float local=time+Mathf.Abs(site.C.z%13);
                    if(site.Court) PickupGame(site.C,site.T,site.N,local);
                    else Playground(site.C,site.T,site.N,local);
                }
                foreach(var seat in shops.Seats)
                    PoseActor(seat.At,seat.Facing,seat.Id,time,true);
            }

            private void Cyclist(float time,int h)
            {
                var rider=Actor(h%8==0?0:3,origin);
                var helmet=origin;
                if(rider!=null)
                {
                    rider.Sample(h%8==0?7:8,time,1,0);
                    helmet=origin+Quaternion.LookRotation(z)*rider.Ride(time*5);
                    rider.Apply(origin,z);
                }
                // Orient each wheel in the vertical plane and drive both feet
                // from opposite crank angles.
                void Tube(int mat,Vector3 a,Vector3 b,float radius)
                {
                    var axis=(b-a).normalized;
                    var side=Vector3.Cross(axis,x).normalized*radius;
                    int start=vertices.Count;
                    if(!built) foreach(int k in Cube) faces[mat].Add(start+k);
                    var w=x*radius;
                    vertices.Add(a-w-side);vertices.Add(a+w-side);vertices.Add(a-w+side);vertices.Add(a+w+side);
                    vertices.Add(b-w-side);vertices.Add(b+w-side);vertices.Add(b-w+side);vertices.Add(b+w+side);
                }
                Vector3 P(float d,float a)=>origin+z*d+y*a;
                for(int s=-1;s<=1;s+=2)
                {
                    var hub=P(.56f*s,.345f);
                    Vector3 Wheel(int k)=>hub+.336f*(z*Mathf.Cos(k*Mathf.PI/8)+y*Mathf.Sin(k*Mathf.PI/8));
                    for(int j=0;j<16;j++) Tube(6,Wheel(j),Wheel(j+1),.026f);
                    var top=P(s*.32f,.93f);
                    Tube(3,hub,top,.035f);
                    Tube(3,top,P(0,.35f),.04f);
                    Tube(3,hub,P(0,.35f),.025f);
                    var leg=x*(s*.126f);
                    var foot=P(.17f*Mathf.Cos(time*5)*s,.35f+.17f*Mathf.Sin(time*5)*s)+leg;
                    var knee=P(.14f,.66f+.105f*s*Mathf.Sin(time*5))+leg;
                    Tube(6,P(0,.35f)+leg,foot,.019f);
                    Limb(6,foot-x*.052f,foot+x*.052f,.023f);
                    int first=vertices.Count;
                    Tube(0,P(-.25f,1)+leg,knee,.092f);Tube(0,knee,foot,.07f);
                    Tube(h%5+1,P(.04f,1.48f)+leg,P(.38f,1.04f)+leg,.073f);
                    if(rider!=null) for(int i=first;i<vertices.Count;i++) vertices[i]=origin;
                }
                Tube(3,P(-.32f,.93f),P(.32f,.93f),.036f);
                Tube(6,P(.32f,.93f),P(.38f,1.04f),.032f);
                Box(6,0,1.04f,.38f,.29f,.023f,.03f);
                Oval(6,P(-.223f,.916f),.103f,.051f,.154f);
                int torso=vertices.Count;
                Ring(-1,P(-.25f,.9f),.17f,.14f);
                Ring(h%5+1,P(-.18f,1.19f),.18f,.15f);
                Ring(h%5+1,P(.04f,1.51f),.215f,.13f);
                Ring(h%5+1,P(.09f,1.57f),.082f,.08f);
                Oval(9,P(.15f,1.66f),.1f,.15f,.115f);
                if(rider!=null) for(int i=torso;i<vertices.Count;i++) vertices[i]=origin;
                Oval(1,rider!=null?helmet:P(.14f,1.75f),.132f,.083f,.151f);
            }

            private void Walkers(float time)
            {
                if(RichDetailBudget)
                {
                    for(int j=0;j<path.Length-1;j+=4)
                    {
                        Pose(j*25+4.85f*time,1,5.67f);
                        Cyclist(time,j);
                    }
                    if(shops!=null) foreach(var dock in shops.Docks)
                    {
                        for(int k=0;k<2;k++)
                        {
                            float phase=Mathf.Repeat(time*1.1f+k*9,18);
                            var across=Vector3.Cross(Vector3.up,dock.Along);
                            origin=dock.Point+dock.Along*(Mathf.PingPong(phase,9)-4.5f)+across*(k==0?-.37f:.37f);
                            float turn=Mathf.SmoothStep(0,180,Mathf.Clamp01((phase-8.6f)/.8f))
                                +Mathf.SmoothStep(0,180,Mathf.Clamp01((phase-17.2f)/.8f));
                            y=Vector3.up;z=Quaternion.AngleAxis(turn,y)*dock.Along;x=Vector3.Cross(y,z);
                            var worker=Actor(12+k,origin);
                            if(worker!=null)
                            {
                                worker.Sample(5,time*.8f+k*.43f,1,0);
                                worker.Apply(origin,z);
                                x=y=z=Vector3.zero;
                            }
                            Person(46+k*6,false,time,1,true);
                        }
                    }
                }
                // Fixed 25 m survey intervals and repeating groups let walkers
                // pass seamlessly from one streamed tile to the next.
                for(int lane=0;lane<(RichDetailBudget?3:2);lane++)
                {
                    int sign=lane==1?-1:1;
                    bool run=lane==2;
                    float speed=run?2.9f:lane==1?1.48f:1.24f;
                    for(int i=0;i<path.Length-1;i++)
                    {
                        int h=BlockHash(i%4,lane+95)%100000;
                        if(run && i%2==1) continue;
                        float s=i*25+(h%13)+time*speed*sign;
                        int group=run?1:1+(h>>4)%3;
                        for(int j=0;j<group;j++)
                        {
                            Pose(s-j*sign*1.48f,sign,1.25f+lane*1.72f+j%2*.63f);
                            int gender=(h+j)%2;
                            var actor=Actor((run?2:((h+j*7)%3==0?6:10))+gender,origin);
                            if(actor!=null)
                            {
                                actor.Sample((run?3:5)+gender,time*(speed/(run?3.1f:1.4f))+j*.43f,1,0);
                                actor.Apply(origin,z);
                                x=y=z=Vector3.zero;
                            }
                            Person(h+j*179,run,time);
                        }
                    }
                }
            }

            public bool Preview(Transform camera,float player,bool walk)
            {
                if(walk!=(right==null) || !renderer.enabled || Mathf.Abs(centre-player)>490) return false;
                if(RiverShot=="bike" || RiverShot=="dock")
                {
                    Vector3 point;
                    if(RiverShot=="dock")
                    {
                        if(shops==null || shops.Docks.Count==0) return false;
                        point=shops.Docks[0].Point+Vector3.up;
                    }
                    else
                    {
                        float gap=float.MaxValue;point=Vector3.zero;
                        for(int j=0;j<path.Length-1;j+=4)
                        {
                            Pose(j*25+4.85f*Time.time,1,5.67f);
                            float d=Mathf.Abs(origin.z-player);
                            if(d>=gap) continue;
                            point=origin+Vector3.up;gap=d;
                        }
                        if(gap>65) return false;
                    }
                    var view=point+(RiverShot=="bike"?new Vector3(2.63f,1.36f,2.02f):new Vector3(5,2.4f,2.4f));
                    camera.SetPositionAndRotation(view,Quaternion.LookRotation(point-view));
                    return true;
                }
                if(RiverShot=="park" || RiverShot=="play" || RiverShot=="cafe")
                {
                    if(shops==null) return false;
                    if(RiverShot=="cafe")
                    {
                        if(shops.Seats.Count==0) return false;
                        var guest=shops.Seats[0];
                        var targetSeat=guest.At+guest.Facing*.8f+Vector3.up*.45f;
                        var position=targetSeat+Vector3.right*3.6f+Vector3.up*.62f+Vector3.forward*.96f;
                        camera.SetPositionAndRotation(position,Quaternion.LookRotation(targetSeat-position));
                        return true;
                    }
                    foreach(var site in shops.Parks)
                    {
                        if(site.Court!=(RiverShot=="park")) continue;
                        var aim=site.C+site.T*(site.Court?5:0)+Vector3.up*1.15f;
                        if(!site.Court) aim+=site.T*3.35f;
                        var position=aim+site.N*(site.Court?7:6)-site.T*2+Vector3.up*(site.Court?2.7f:1.14f);
                        camera.SetPositionAndRotation(position,Quaternion.LookRotation(aim-position));
                        return true;
                    }
                    return false;
                }
                if(RiverShot=="shops" && shops!=null)
                {
                    foreach(var road in shops.Streets)
                    {
                        float u=(player-road.A.z)/road.T.z;
                        if(u<0 || u>road.Length) continue;
                        var focus=road.A+road.T*u-road.N*6+Vector3.up*1.25f;
                        var position=focus+road.N*14-road.T*12+Vector3.up*4;
                        camera.SetPositionAndRotation(position,Quaternion.LookRotation(focus-position));
                        return true;
                    }
                }
                int i=path.Length/2;
                if(!walk && seed==1) i=path.Length*3/4;
                if(walk)
                {
                    for(int k=0;k<path.Length;k++)
                        if(Mathf.Abs(path[k].z-player)<Mathf.Abs(path[i].z-player)) i=k;
                }
                var target=path[i]+Vector3.up*1.6f;
                var eye=walk?target+new Vector3(16,3,-7):target+right[i]*31+Vector3.up*15+(path[i+1]-path[i]).normalized*12;
                camera.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye));
                return true;
            }

            public void Tick(float player,bool walkersOn)
            {
                streetCars?.Tick(player,walkersOn);
                bool walking=right==null && !street;
                float delta=centre-player;
                bool show=walking || street ? (street || walkersOn) && delta>-760 && delta<1850 : delta>-500 && delta<2600;
                renderer.enabled=show && built;
                if(!show)
                {
                    if(walking && actors.Count>0){ System.Array.Clear(occupied,0,occupied.Length); RetireActors(); }
                    if(!walking && built)
                    {
                        System.Array.Clear(used,0,used.Length);
                        RetireCars();
                    }
                    return;
                }
                if(Time.time<next) return;
                var cam=Camera.main;
                eye=cam!=null?cam.transform.position:RoadPath.Point(player,0);
                if(!walking) System.Array.Clear(used,0,used.Length);
                else
                {
                    float threshold=closeWalk?225:190;
                    bool near=walkBounds.SqrDistance(eye)<threshold*threshold;
                    if(near!=closeWalk)
                    {
                        closeWalk=near;
                        renderer.shadowCastingMode=near?UnityEngine.Rendering.ShadowCastingMode.On:
                            UnityEngine.Rendering.ShadowCastingMode.Off;
                        mesh.Clear();
                        foreach(var f in faces) f.Clear();
                        built=false;
                    }
                }
                next=Time.time+(walking?(closeWalk?.025f:.1f):delta>1100?.05f:.016f);
                vertices.Clear();
                if(street) ShopCars(Time.time);
                else if(walking)
                {
                    System.Array.Clear(occupied,0,occupied.Length);
                    Walkers(Time.time);
                    if(shops!=null) { Shoppers(Time.time); ParkLife(Time.time); }
                    RetireActors();
                }
                else Cars(Time.time);
                mesh.SetVertices(vertices);
                if(!built)
                {
                    mesh.subMeshCount=faces.Length;
                    for(int k=0;k<faces.Length;k++) mesh.SetTriangles(faces[k],k,false);
                    built=true;
                }
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                renderer.enabled=true;
            }
        }

        // Only the East River uses these quays. Keep every extension outside
        // the swept bridge decks and the outermost moving boat lane.
        private static void EastRiverPier(VillageMesh mesh,Vector3 a,Vector3 b,int index,
            List<(Vector3 A,Vector3 B,float Half)> decks,ShopBlock block=null)
        {
            var up=Vector3.up;
            var p=(a+b)*.5f;
            var t=(b-a).normalized;
            var outwards=Vector3.Cross(up,t)*Mathf.Sign(t.z);
            mesh.Beam("Bridge Stone",a,b,.48f);
            mesh.Beam("Bridge Cable",a+up*1.42f,b+up*1.42f,.11f);
            int h=BlockHash(index,732);
            for(int k=0;k<4;k++)
            {
                var post=Vector3.Lerp(a,b,k*.25f);
                mesh.Beam("Bridge Cable",post-up*2,post+up*1.45f,.22f);
            }
            var lamp=p-outwards*.45f;
            mesh.Beam("CS Black Iron",lamp,lamp+up*6,.16f);
            mesh.Box("Park Lamp",lamp+up*6,t*.48f,outwards*.48f,.85f);
            if(index%6!=2 || outwards.x<.68f) return;
            float length=48+h%29;
            float width=10+(h>>5)%6;
            Vector3 P(float x,float y,float z)=>p+t*x+up*y+outwards*z;
            var centre=P(0,0,length*.5f);
            var size=new Vector3(Mathf.Abs(outwards.x)*length+2*width,35,Mathf.Abs(outwards.z)*length+2*width);
            if(FdrCity.HitsDeck(new Bounds(centre,size),decks)) return;
            for(int k=-1;k<=1;k++)
            {
                var tip=P(k*width,0,length);
                if(tip.x>ChannelPoint(tip.z,2,tip.y).x-45) return;
            }
            mesh.Box("Jersey Concrete",centre-up*1.16f,t*width,outwards*(length*.5f+1),1.34f);
            for(int sign=-1;sign<=1;sign+=2)
            {
                float edge=sign*width;
                for(float z=3;z<length;z+=7)
                    mesh.Beam("Bridge Cable",P(edge,-3,z),P(edge,1,z),.68f);
                mesh.Beam("Bridge Cable",P(edge,-.58f,0),P(edge,-.58f,length),.38f);
                mesh.Beam("CS Brushed Steel",P(edge,1.32f,0),P(edge,1.32f,length),.12f);
                mesh.Beam("Bridge Cable",P(edge,-3,length),P(edge,3,length),.85f);
                mesh.Box("CS Bus White",P(edge,3,length),t*.87f,outwards*.87f,.55f);
            }
            if(h%3==0)
            {
                // Open recreation pier with a raised lawn and shade pergola.
                mesh.Box("Low Leaf",centre+up*.18f,t*(width-3),outwards*(length*.5f-6),.52f);
                for(int k=0;k<7;k++)
                {
                    float z=length-6-k*3;
                    for(int sign=-1;sign<=1;sign+=2)
                        mesh.Beam("Bridge Tan",P(sign*7,0,z),P(sign*7,6,z),.29f);
                    mesh.Beam("Bridge Tan",P(-9,6,z),P(9,6,z),.63f);
                }
                return;
            }
            if(h%3==2)
            {
                // Passenger pontoon, paired landing dolphins and covered gangway.
                mesh.Box("Bridge Cable",P(0,-1.65f,length+4),t*9,outwards*3.65f,1.2f);
                for(int side=-1;side<=1;side+=2)
                {
                    mesh.Beam(Iron,P(side*8,-3,length+7),P(side*8,3,length+7),.37f);
                    mesh.Beam("CS Bus White",P(side*8,3,length+7),P(side*8,3.7f,length+7),.38f);
                    mesh.Beam("Bridge Blue",P(side*4,-.44f,length+5),P(side*4,4,length+5),.2f);
                    Railing(mesh,P(side*2,.22f,length-3),P(side*2,-.37f,length+4));
                }
                mesh.Face("CS Cafe Stone",P(-2,.22f,length-3),P(2,.22f,length-3),P(2,-.37f,length+4),P(-2,-.37f,length+4));
                mesh.Box("Bridge Blue",P(0,4,length),t*5,outwards*5.4f,.34f);
                mesh.Box("Park Lamp",P(0,3.8f,length+2),t*3,outwards*.2f,.2f);
            }
            else block?.Docks.Add((P(width-1,.19f,length*.5f),outwards));
            // Gabled freight shed or glazed ferry pavilion with exposed frames.
            float span=width-2;
            float eave=h%3==1?14:7;
            float end=length-6;
            var skin=h%3==1?"Bridge Oxide":"Bridge Blue";
            mesh.Box(skin,P(0,.19f,(end+5)*.5f),t*span,outwards*((end-5)*.5f),eave-.19f);
            for(int sign=-1;sign<=1;sign+=2)
            {
                float edge=sign*span;
                mesh.Face("Bridge Deck",P(edge*1.1f,eave,4),P(edge*1.1f,eave,end+1),P(0,eave+4,end+1),P(0,eave+4,4));
                mesh.Box("CS Black Iron",P(edge,eave*.45f,(end+5)*.5f),t*.15f,outwards*((end-5)*.5f),eave*.4f);
                for(float z=5;z<=end;z+=6)
                    mesh.Beam("Bridge Tan",P(edge,0,z),P(edge,eave,z),.36f);
                mesh.Beam("Bridge Stone",P(edge,eave,end+.1f),P(0,eave+4,end+.1f),.28f);
            }
            if(h%3==1)
            {
                // Raised roof monitor and a stepped chimney at the land end.
                mesh.Box("CS Black Iron",P(0,eave+2,end*.5f),t*3,outwards*(end*.32f),4.2f);
                mesh.Box("Bridge Tan",P(0,eave+6.2f,end*.5f),t*3.6f,outwards*(end*.33f),.54f);
                var stack=P(span*.66f,eave,10);
                mesh.Box("Bridge Oxide",stack,t*1.86f,outwards*1.86f,14);
                mesh.Box("Bridge Tan",stack+up*13,t*2.23f,outwards*2.23f,1.4f);
                mesh.Box("Bridge Cable",stack+up*14.4f,t*1.76f,outwards*1.76f,1.4f);
            }
            mesh.Face(skin,P(-span,eave,end),P(span,eave,end),P(0,eave+4,end),P(0,eave+4,end));
            mesh.Box("CS Black Iron",P(0,.2f,end),t*(span-1),outwards*.2f,eave*.78f);
            for(int k=-2;k<=2;k++)
                mesh.Beam("Bridge Stone",P(k*span*.42f,0,end+.3f),P(k*span*.42f,eave,end+.3f),.3f);
        }

        private static void ParkSeat(VillageMesh mesh,Vector3 foot,Vector3 along,Vector3 outward)
        {
            var up=Vector3.up;
            for(int sign=-1;sign<=1;sign+=2)
            {
                var end=foot+along*(sign*.89f);
                mesh.Box("CS Black Iron",end,along*.054f,outward*.24f,.42f);
                mesh.Beam("CS Black Iron",end-outward*.2f,end+up*.97f-outward*.39f,.05f);
                mesh.Beam("CS Black Iron",end+up*.66f-outward*.28f,end+up*.66f+outward*.23f,.035f);
                mesh.Beam("CS Black Iron",end+up*.41f+outward*.21f,end+up*.66f+outward*.21f,.035f);
            }
            for(int i=0;i<5;i++)
                mesh.Box("City timber",foot+up*.411f+outward*((i-2)*.114f),along*1.1f,outward*.05f,.06f);
            for(int i=0;i<3;i++)
                mesh.Box("City timber",foot+up*(.59f+i*.14f)-outward*(.26f+i*.024f),along*1.1f,outward*.046f,.118f);
        }

        // The OTI footprints provide the envelope. Choose finishes per parcel,
        // then reserve the most exposed east-facing wall for public entrances.
        private void BrooklynBuilding(VillageMesh mesh,Vector3[] ring,float height,float inland,int seed,ShopBlock block)
        {
            bool near=inland<125 && RichDetailBudget;
            bool warehouse=inland<145 && height<32 && height>=11 && (seed%4!=0 || seed%7==0);
            bool loft=warehouse || height<36 && seed%3!=0;
            bool glass=!loft && height>42 && (seed>>6)%3==0;
            var photos=glass?parkGlass:parkStone;
            var photo=photos[(seed>>9)%photos.Count];
            var up=Vector3.up;
            float lobby=loft?4.5f:glass?5.25f:4.15f;
            string stone=loft?"NY Cornice":glass?"CS Black Iron":"Bridge Stone";
            string trim=glass?"CS Brushed Steel":seed%2==0?"CS Cafe Stone":"NY Cornice";
            bool ccw=VillageMesh.SignedArea(ring)>0;
            int front=-1;
            float best=0;
            var centre=Vector3.zero;
            bool convex=true;
            for(int i=0;i<ring.Length;i++)
            {
                var a=ring[i];var b=ring[(i+1)%ring.Length];
                centre+=a;
                var edge=b-a;
                var next=ring[(i+2)%ring.Length]-b;
                if(Vector3.Cross(edge,next).y*(ccw?1:-1)>.01f) convex=false;
                var facing=Vector3.Cross(edge.normalized,up)*(ccw?-1:1);
                float score=edge.magnitude*facing.x;
                if(facing.x>.36f && edge.magnitude>7 && score>best) { best=score;front=i; }
            }
            centre/=ring.Length;
            Vector3[] Level(float h,float scale)
            {
                var shape=new Vector3[ring.Length];
                for(int k=0;k<shape.Length;k++)
                    shape[k]=centre+(ring[k]-centre)*scale+up*(h+.15f);
                return shape;
            }
            void Wall(Vector3[] shape,float rise)
            {
                if(loft)
                {
                    var (key,tile)=FdrFacades[warehouse?0:(seed>>5)%2];
                    mesh.Building("NY "+key,"NY Roof",shape,rise,tile,seed%17/17f);
                }
                else mesh.Building(photo.Material,"NY Roof",shape,rise,1,seed%91,
                    photo.Grid,photo.Bay,glass?3.85f:3.24f);
            }
            // Preserve the roofline. A concave lot cannot safely be inset by scaling.
            float step=height>45 && convex && seed%3!=0 ? height-3.5f*(3+seed%4):height;
            mesh.Building(stone,"NY Roof",ring,lobby+.15f,5,0);
            Wall(Level(lobby,1),step-lobby);
            if(step<height) Wall(Level(step,.81f),height-step);
            if(near && convex && height>14 && height<45 && Mathf.Abs(VillageMesh.SignedArea(ring))>320)
                RoofPlant(mesh,centre+up*(height+.15f),Vector3.right,Vector3.forward,seed-seed%3);
            int cornerShops=0;
            for(int i=0;i<ring.Length;i++)
            {
                var a=ring[i];var b=ring[(i+1)%ring.Length];
                float length=Vector3.Distance(a,b);
                if(length<1.2f) continue;
                var t=(b-a)/length;
                var n=Vector3.Cross(t,up)*(ccw?-1:1);
                if(n.x<-.25f) continue;
                var mid=(a+b)*.5f+up*.15f;
                float half=length*.5f;
                void Band(string material,float y,float depth,float rise)
                    =>mesh.Box(material,mid+up*y,t*half,n*depth,rise);
                Band(trim,lobby-.2f,.35f,.26f);
                Band(trim,step-.54f,.29f,.54f);
                if(!near || length<4)
                {
                    Band("NY Shop",.41f,.08f,lobby-1.07f);
                    continue;
                }
                int bays=Mathf.Clamp(Mathf.RoundToInt(length/4.8f),1,22);
                float bay=length/bays;
                bool corner=cornerShops<2 && (n.x>.72f && length>=7.4f || n.x>.18f && length>17);
                if((i==front || corner) && inland>4 && inland<90)
                {
                    if(i!=front) cornerShops++;
                    int count=Mathf.Clamp(Mathf.RoundToInt(length/13),1,4);
                    float span=length/count;
                    for(int k=0;k<count;k++)
                    {
                        int h=BlockHash(seed,i*17+11)+k;
                        var kind=i==front && k==0 && height>45 ? (glass?Business.Office:Business.Residence):
                            (h%4==0?Business.Dining:h%4==1?Business.Cafe:h%4==2?Business.Retail:Business.Office);
                        var door=mid+t*((k+.5f)*span-half);
                        bool patio=kind==Business.Cafe || kind==Business.Dining;
                        block.Shops.Add((door+up*.04f,t,n,span,h%8000,patio));
                        Store(mesh,door,t,n,span-.25f,lobby-.22f,1.25f,kind,((seed%3)+i+k)%3,waterfront:true,patrons:block);
                        if(!patio && span>9 && inland>10)
                        {
                            // Keep the centre clear for the glazed entry.
                            for(int side=-1;side<=1;side+=2)
                            {
                                var pot=door+t*(side*(span*.5f-1.5f))+n*2.26f;
                                mesh.Box(stone,pot,t*.88f,n*.39f,.53f);
                                mesh.Box(trim,pot+up*.53f,t*.93f,n*.43f,.085f);
                                for(int s=-1;s<=1;s++)
                                    mesh.ShoreLeaves(pot+t*(s*.5f)+up*.58f,.56f,.95f,h%17+s,false);
                            }
                        }
                    }
                    // A paved threshold connects the doors to the park.
                    mesh.ParkGround("NY Sidewalk",mid-t*half+up*.035f,mid+t*half+up*.035f,
                        mid+t*half+n*3.4f+up*.035f,mid-t*half+n*3.4f+up*.035f);
                }
                else
                {
                    Band("NY Shop",.27f,.083f,lobby-.81f);
                    Band(Iron,2.53f,.14f,.12f);
                    for(int j=0;j<=bays;j++)
                        mesh.Box(stone,mid+t*(j*bay-half),t*.18f,n*.23f,lobby);
                    if(length>6)
                    {
                        var entry=mid+n*.21f;
                        mesh.Box(Iron,entry,t*1.28f,n*.13f,2.62f);
                        mesh.Box("NY Shop",entry+up*.27f+n*.14f,t*1.1f,n*.025f,2.08f);
                        mesh.Box(Iron,entry+n*.18f,t*.052f,n*.03f,2.55f);
                        mesh.Box(AwningPalette[seed%AwningPalette.Length],entry+up*2.83f+n*.68f,t*2.18f,n*.86f,.21f);
                        mesh.Box("Park Lamp",entry+up*2.74f+n*.84f,t*.78f,n*.14f,.085f);
                    }
                }
                if(length<7 || n.x<.18f) continue;
                if(warehouse && i==front && length>=12)
                {
                    var top=mid+up*(height-.35f);
                    mesh.Box("Bridge Oxide",top,t*half,n*.53f,1.38f);
                    mesh.Box("Bridge Stone",top+up*1.36f,t*(half+.15f),n*.63f,.24f);
                    mesh.Box("Bridge Oxide",top+up*1.6f,t*4.7f,n*.5f,1.24f);
                    mesh.Box("Bridge Stone",top+up*2.84f,t*4.81f,n*.54f,.19f);
                    Lettering(seed%2==0?"FULTON STORES":"EAST RIVER WORKS",top+up*2.23f+n*.55f,n,.77f,8.87f);
                    for(int j=0;j<bays;j++)
                    {
                        var p=mid+t*((j+.5f)*bay-half)+up*(height-2.42f);
                        var frame=p+n*.12f;
                        mesh.Box("Bridge Cable",frame-up*1.79f,t*(bay*.38f),n*.08f,1.89f);
                        mesh.Box((seed+j*7)%5<2?"City interior":"CS Brushed Steel",frame-up*1.68f+n*.09f,t*(bay*.35f),n*.02f,1.68f);
                        mesh.Box("Bridge Cable",frame-up*1.7f+n*.135f,t*.052f,n*.03f,1.77f);
                        mesh.Box("Bridge Cable",frame-up*.62f+n*.135f,t*(bay*.36f),n*.03f,.09f);
                        mesh.Box("Bridge Stone",frame-up*1.9f,t*(bay*.41f),n*.22f,.16f);
                        for(int k=0;k<8;k++)
                        {
                            Vector3 Arch(int a)=>p+t*(Mathf.Cos(a*Mathf.PI/8)*bay*.4f)+up*Mathf.Sin(a*Mathf.PI/8);
                            mesh.Beam("Bridge Stone",Arch(k),Arch(k+1),.136f);
                        }
                    }
                }
                if(loft || glass)
                {
                    for(int j=0;j<=bays;j++)
                        mesh.Box(trim,mid+t*(j*bay-half)+up*lobby,t*(loft?.23f:.094f),n*.24f,step-lobby);
                    if(loft && i==front && height>11)
                        BuildFacadeIronwork(mesh,mid+up*(lobby-4),t,n,half,step-lobby+4,seed);
                }
                else if(i==front && height>18)
                {
                    int floors=Mathf.Max(1,Mathf.RoundToInt((step-lobby)/3.24f));
                    for(int j=1;j<floors;j++)
                    {
                        float level=lobby+j*(step-lobby)/floors;
                        var deck=mid+up*level;
                        if(j%4==0) Band(trim,level-.16f,.23f,.22f);
                        for(int side=-1;side<=1;side+=2)
                        {
                            var p=deck+t*(side*half*.57f);
                            float w=Mathf.Min(half*.32f,3.3f);
                            mesh.Box(trim,p+n*.68f,t*w,n*.78f,.18f);
                            var rail=p+n*1.4f;
                            mesh.Box(Iron,rail+up*1.18f,t*w,n*.053f,.085f);
                            for(int r=-2;r<=2;r++)
                                mesh.Box(Iron,rail+t*(r*w*.5f),t*.036f,n*.043f,1.19f);
                            for(int r=-1;r<=1;r+=2)
                                mesh.Beam(Iron,rail+t*(r*w)+up*1.2f,p+t*(r*w)+up*1.2f,.05f);
                        }
                    }
                }
            }
        }

        private static void PlayArea(VillageMesh m,Vector3 c,Vector3 t,Vector3 n,bool court)
        {
            Vector3 P(float a,float b,float y=0)=>c+t*a+n*b+Vector3.up*y;
            void Line(Vector3 a,Vector3 b)=>m.Beam("White Paint",a,b,.055f);
            void Circle(Vector3 p,float radius,string mat)
            {
                Vector3 V(int k)=>p+radius*(t*Mathf.Cos(k*Mathf.PI/12)+n*Mathf.Sin(k*Mathf.PI/12));
                for(int k=0;k<24;k++) m.Beam(mat,V(k),V(k+1),.055f);
            }
            m.Box("Bridge Stone",c,t*9.8f,n*5.7f,.075f);
            m.Box(court?"Park Teal":"Bridge Oxide",P(0,0,.075f),t*9.6f,n*5.5f,.045f);
            if(court)
            {
                Circle(P(0,0,.14f),1.52f,"White Paint");
                Line(P(0,-5,.14f),P(0,5,.14f));
                for(int side=-1;side<=1;side+=2)
                {
                    float a=side*8.65f;
                    Line(P(a,-5,.14f),P(a,5,.14f));
                    Line(P(-8.65f,side*5,.14f),P(8.65f,side*5,.14f));
                    m.Box("Bridge Blue",P(a*.8f,0,.123f),t*1.68f,n*1.62f,.01f);
                    Circle(P(a*.6f,0,.15f),1.37f,"White Paint");
                    m.Beam(Iron,P(a*1.06f,0),P(a*1.06f,0,3.7f),.108f);
                    m.Beam(Iron,P(a*1.06f,0,3.7f),P(a*.94f,0,3.7f),.097f);
                    m.Box("CS Bus White",P(a*.94f,0,3.08f),t*.07f,n*.92f,1.2f);
                    // Beam ignores spans shorter than 10 cm. Twelve sides keep
                    // this small hoop visible, with a tapered, laced net below.
                    var rim=P(a*.94f-side*.32f,0,3.17f);
                    Vector3 Loop(int j)=>t*Mathf.Cos(j*Mathf.PI/6)+n*Mathf.Sin(j*Mathf.PI/6);
                    for(int j=0;j<12;j++)
                    {
                        var edge=rim+Loop(j)*.26f;
                        m.Beam("CS Safety Orange",edge,rim+Loop(j+1)*.26f,.029f);
                        for(int s=-1;s<=1;s+=2)
                            m.Beam("White Paint",edge,rim+Loop(j+s)*.172f-Vector3.up*.37f,.009f);
                    }
                    var mark=P(a*.94f-side*.078f,0,3.22f);
                    for(int s=-1;s<=1;s+=2)
                    {
                        m.Beam(Iron,mark+n*(s*.31f),mark+n*(s*.31f)+Vector3.up*.45f,.023f);
                        var bar=mark+Vector3.up*(s==1?.45f:0);
                        m.Beam(Iron,bar-n*.31f,bar+n*.31f,.023f);
                    }
                    for(int j=-4;j<=4;j++)
                        m.Beam(Iron,P(a*1.1f,j*1.33f),P(a*1.1f,j*1.33f,3.8f),.04f);
                    for(int j=1;j<=10;j++)
                        m.Beam(Iron,P(a*1.1f,-5.32f,j*.38f),P(a*1.1f,5.32f,j*.38f),.018f);
                }
            }
            else
            {
                // Toddler slide, climbing tower and a two-place swing frame.
                for(int side=-1;side<=1;side+=2)
                {
                    for(int k=-1;k<=1;k+=2)
                    {
                        m.Beam("City timber",P(-4+side,k),P(-4+side,k,3.5f),.1f);
                        m.Beam("Park Navy",P(4+side*2.5f,k*1.6f),P(4+side*2.5f,0,3.25f),.1f);
                    }
                    if(HasCommandLineFlag("-nopedestrians"))
                    {
                        for(int k=-1;k<=1;k+=2)
                            m.Beam(Iron,P(4+side+k*.36f,0,.68f),P(4+side+k*.36f,0,3.23f),.026f);
                        m.Box("CS Taxi Yellow",P(4+side,0,.61f),t*.43f,n*.24f,.085f);
                    }
                    m.Beam("CS Safety Orange",P(-3,side*.53f,1.95f),P(.9f,side*.53f,.54f),.093f);
                }
                m.Beam("Park Navy",P(1.5f,0,3.25f),P(6.5f,0,3.25f),.12f);
                m.Box("Park Teal",P(-4,0,1.62f),t*1.16f,n*1.16f,.18f);
                m.Box("Park Wine",P(-4,0,3.47f),t*1.39f,n*1.39f,.22f);
                m.Face("CS Taxi Yellow",P(-3,-.53f,1.8f),P(-3,.53f,1.8f),P(.9f,.53f,.39f),P(.9f,-.53f,.39f));
                for(int j=1;j<=6;j++)
                    m.Beam("CS Brushed Steel",P(-5,-1,j*.27f),P(-5,1,j*.27f),.055f);
            }
        }

        private static void ParkTerrace(VillageMesh mesh,Vector3 centre,Vector3 t,Vector3 n,int seed,ShopBlock block)
        {
            var up=Vector3.up;
            mesh.Box("Bridge Stone",centre-up*.04f,t*4.9f,n*3.35f,.13f);
            // Two picnic tables with timber slats and alternating canvas panels.
            for(int side=-1;side<=1;side+=2)
            {
                var p=centre+t*(side*2.38f)+up*.09f;
                mesh.Beam("CS Black Iron",p,p+up*3.27f,.057f);
                for(int k=-2;k<=2;k++)
                    mesh.Box("City timber",p+n*(k*.18f)+up*.76f,t*1.19f,n*.083f,.074f);
                for(int sign=-1;sign<=1;sign+=2)
                {
                    mesh.Box("City timber",p+n*(sign*.86f)+up*.43f,t*1.19f,n*.178f,.081f);
                    for(int k=-1;k<=1;k+=2)
                    {
                        if(k==1 && sign==side) continue;
                        block.Seats.Add((p+n*(sign*.86f)+t*(k*.48f)+up*.511f,-n*sign,seed%100+side*3+sign+k+6));
                    }
                    var leg=p+t*(sign*.8f);
                    mesh.Beam("CS Black Iron",leg-n*.88f,leg+up*.77f-n*.16f,.078f);
                    mesh.Beam("CS Black Iron",leg+n*.88f,leg+up*.77f+n*.16f,.078f);
                    mesh.Beam("CS Black Iron",leg+up*.37f-n,leg+up*.37f+n,.07f);
                }
                Vector3 Rim(int i)=>p+up*2.58f+(t*Mathf.Cos(i*Mathf.PI/5)+n*Mathf.Sin(i*Mathf.PI/5))*1.87f;
                for(int i=0;i<10;i++)
                {
                    string colour=i%2==0?"Quay linen":seed%2==0?"Quay claret":"Quay denim";
                    var a=Rim(i);var b=Rim(i+1);
                    mesh.Face(colour,a,b,p+up*3.21f,p+up*3.21f);
                    mesh.Face(colour,a,b,b-up*.12f,a-up*.12f);
                }
            }
        }

        private static GameObject quayTree;
        private void PlantQuayTree(Transform root,Vector3 point,float height,int hash)
        {
            if(!quayTree) quayTree=Resources.Load<GameObject>("Buildings/NYC/tree");
            if(!quayTree) return;
            var tree=Instantiate(quayTree,point,Quaternion.Euler(0,hash%360,0),root);
            // The mesh bounds include the canopy. Keep the trunk centred on its grate.
            if(IsCityRun) tree.name="CitySample curb tree";
            if(!TryGetCombinedBounds(tree,out var b) || b.size.y<.1f) {Destroy(tree);return;}
            float width=IsCityRun?.57f+(hash%23)*.009f:.74f+(hash%37)*.012f;
            tree.transform.localScale=Vector3.Scale(tree.transform.localScale,new Vector3(width,1,width))*(height/b.size.y);
            if(TryGetCombinedBounds(tree,out b))
                tree.transform.position+=point-new Vector3(b.center.x,b.min.y+.15f,b.center.z);
            var renderers=tree.GetComponentsInChildren<Renderer>();
            // The FBX's original material references are missing in the player.
            // Its first submesh is bark, the second contains the leaf cards.
            foreach(var r in renderers)
            {
                var slots=r.sharedMaterials;
                for(int i=0;i<slots.Length;i++)
                {
                    bool bark=slots[i]!=null?slots[i].name.ToLowerInvariant().Contains("bark"):i==0;
                    slots[i]=materials[bark?"Hideout Bark PBR":hash%3==0?"Quay leaves":"Hideout Leaf Cutout"];
                }
                r.sharedMaterials=slots;
                r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.On;
            }
            var lod=tree.AddComponent<LODGroup>();
            lod.SetLODs(new[]{new LOD(RichDetailBudget?.006f:.011f,renderers)});
            lod.RecalculateBounds();
        }

        // The promenade lies seaward of the survey line. Everything here
        // extends inland, leaving its walking and jogging lanes unobstructed.
        private void BrooklynPark(Transform root,VillageMesh mesh,Vector3 a,Vector3 b,int index,
            List<Bounds> buildings,bool clear,ShopBlock block)
        {
            var up=Vector3.up;
            var along=(b-a).normalized;
            var outwards=Vector3.Cross(up,along)*Mathf.Sign(along.z);
            int seed=BlockHash(index,713);
            bool wharf=clear && seed%19==0 && block.Clear((a+b)*.5f+Vector3.left*5,9);
            bool crossing=index%6==2 || index%6==5;
            Vector3 P(float f,float depth,float rise=0)=>Vector3.Lerp(a,b,f)+Vector3.left*depth+up*rise;
            bool Room(Vector3 centre,float radius)
            {
                if(!block.Clear(centre,radius)) return false;
                foreach(var bounds in buildings)
                    if(bounds.SqrDistance(centre)<radius*radius) return false;
                return true;
            }
            void Strip(string key,float from,float to,float left,float right)
            {
                mesh.ParkGround(key,P(from,left),P(to,left),P(to,right),P(from,right));
            }

            // Continuous riverside apron, planted verge, inland path and lawn.
            Strip("NY Sidewalk",0,1,0,2.35f);
            Strip("NY Sidewalk",0,1,12,15.2f);
            Strip("NY Sidewalk",0,1,42,48);
            Strip("Quay lawn",0,1,48,94);
            Strip("NY Sidewalk",0,1,94,185);
            if(wharf || !clear || outwards.x<.52f)
            {
                Strip("Jersey Concrete",0,1,2.35f,12);
                Strip("NY Sidewalk",0,1,15.2f,42);
                if(wharf)
                {
                    BuildCrane(root,mesh,(a+b)*.5f,Vector3.left,seed);
                    block.Docks.Add((P(.5f,12,.02f),along));
                    for(int k=0;k<3;k++)
                        if(Room(P(.5f,18+k*3),6))
                            FreightBox(mesh,P(.5f,18+k*3),along,outwards,k+seed);
                }
                return;
            }
            // Keep clear of the inland path and the first line of buildings.
            var terrace=P(.5f,19.3f);
            bool picnic=RichDetailBudget && !crossing && index%3==0 && outwards.x>.85f && Room(terrace,6.4f);
            if(picnic) ParkTerrace(mesh,terrace,along,outwards,seed,block);
            var play=P(.5f,33);
            bool recreation=RichDetailBudget && !crossing && outwards.x>.84f && index%2==0 && Room(play,11.6f);
            if(recreation)
            {
                PlayArea(mesh,play,along,outwards,(index/2)%2==0);
                block.Parks.Add((play,along,outwards,(index/2)%2==0));
            }
            int beds=crossing?2:1;
            if(crossing)
            {
                Strip("NY Sidewalk",.41f,.59f,2.35f,12);
                Strip("NY Sidewalk",.41f,.59f,15.2f,42);
            }
            for(int k=0;k<beds;k++)
            {
                float lo=k==0?0:.59f, hi=crossing && k==0?.41f:1;
                Strip("Quay lawn",lo,hi,15.2f,42);
                bool mound=RichDetailBudget && block.Clear(P((lo+hi)*.5f,7),Vector3.Distance(a,b)*(hi-lo)*.5f+5);
                if(!mound) Strip("Quay lawn",lo,hi,2.35f,12);
                mesh.Beam("Bridge Stone",P(lo,2.35f),P(hi,2.35f),.12f);
                mesh.Beam("Bridge Stone",P(lo,12),P(hi,12),.09f);
                if(crossing)
                {
                    float f=k==0?hi:lo;
                    mesh.Beam("Bridge Stone",P(f,2.35f),P(f,12),.11f);
                }
                if(mound)
                {
                    // Gently rolling planted banks, kept flat at all four edges.
                    for(int i=0;i<5;i++)
                    {
                        float f=Mathf.Lerp(lo,hi,i*.2f),g=Mathf.Lerp(lo,hi,(i+1)*.2f);
                        Vector3 Ridge(float u,float depth)=>P(u,depth,
                            Mathf.Sin((u-lo)/(hi-lo)*Mathf.PI)*(.34f+.46f*Mathf.PerlinNoise(index+u,depth)));
                        mesh.ParkGround("Quay turf",P(f,2.35f),P(g,2.35f),Ridge(g,6),Ridge(f,6));
                        mesh.ParkGround("Quay turf",Ridge(f,6),Ridge(g,6),P(g,12),P(f,12));
                    }
                }
                for(int t=0;t<(crossing?1:2);t++)
                {
                    int h=BlockHash(index*5+k*2+t,147);
                    float f=crossing?(lo+hi)*.5f:.22f+t*.51f+(h%7)*.012f;
                    var point=P(f,5.1f+h%44*.1f);
                    if(Room(point,3.25f)) PlantQuayTree(root,point,7.8f+(h%59)*.1f,h);
                    else if(t==0 && Room(P(f,3.42f),1.1f))
                        PlantQuayTree(root,P(f,3.42f),6.8f+(h%26)*.1f,h);
                    var back=P(f,recreation?21:picnic?29+h%10:18+h%12);
                    if(RichDetailBudget && !(recreation && picnic) && Room(back,4.2f)) PlantQuayTree(root,back,9+(h>>3)%8,h>>3);
                    if(RichDetailBudget && !picnic)
                    {
                        var grove=P(f,17.2f);
                        if(Room(grove,2.7f))
                            for(int r=-3;r<=3;r++)
                                mesh.ShoreLeaves(grove+along*(r*.53f)+outwards*(r%2*.38f),1.18f,1.48f+((h+r)%8)*.12f,r,false);
                    }
                }
                if(!RichDetailBudget) continue;
                for(int n=0;n<21;n++)
                {
                    int h=BlockHash(index*47+k*23+n,316);
                    float f=Mathf.Lerp(lo+.036f,hi-.036f,(h%101)*.01f);
                    bool grass=n%3==0;
                    var spot=P(f,2.96f+((h>>6)%16)*.091f,.12f);
                    if(Room(spot,1))
                        mesh.ShoreLeaves(spot,grass?.46f:.83f,(grass?.42f:.81f)+h%8*.079f,h%23,grass);
                }
            }
            var lamp=P(.08f,11.4f);
            if(Room(lamp,1.1f))
            {
                mesh.Beam("CS Black Iron",lamp,lamp+up*4.27f,.074f);
                mesh.Box("CS Black Iron",lamp+up*4.27f,along*.29f,outwards*.29f,.11f);
                mesh.Box("Park Lamp",lamp+up*4.38f,along*.19f,outwards*.19f,.38f);
                mesh.Box("CS Black Iron",lamp+up*4.76f,along*.31f,outwards*.31f,.09f);
            }
            if(crossing && RichDetailBudget)
            {
                var bin=P(.36f,1.4f);
                if(Room(bin,.68f))
                {
                    mesh.Box("CS Newsstand Green",bin,along*.29f,outwards*.29f,.91f);
                    mesh.Box("CS Black Iron",bin+up*.91f,along*.32f,outwards*.32f,.11f);
                    for(int i=-2;i<=2;i++)
                        mesh.Beam("CS Black Iron",bin+along*(i*.11f)+outwards*.3f,bin+along*(i*.11f)+outwards*.3f+up*.9f,.017f);
                }
            }
            float seat=crossing?.21f:.42f+(seed%5)*.052f;
            var at=P(seat,1.48f);
            if(Room(at,1.8f)) ParkSeat(mesh,at,along,outwards);
            if(crossing && Room(P(.77f,1.48f),2)) ParkSeat(mesh,P(.77f,1.48f),along,outwards);
        }

        private void DressQuay(Transform root,VillageMesh mesh,Vector3 a,Vector3 b,Vector3 inland,int index)
        {
            int hash=BlockHash(index,713);
            var p=(a+b)*.5f;
            var along=Vector3.Cross(inland,Vector3.up);
            if (hash%5!=0)
            {
                var tree=p+inland*(4+hash%8);
                mesh.Beam("Bridge Stone",tree,tree+Vector3.up*6,.42f);
                float radius=3+hash%4;
                var crown=tree+Vector3.up*(4+radius);
                var tip=crown+Vector3.up*radius;
                Vector3 Rim(int k,float y) => crown+radius*(.88f*inland*Mathf.Cos(k*1.0472f)+along*Mathf.Sin(k*1.0472f)+Vector3.up*y);
                for (int k=0;k<6;k++)
                {
                    var mat=hash%2==0?"Low Leaf":"CS Newsstand Green";
                    mesh.Face(mat,Rim(k,-.45f),Rim(k,.48f),Rim(k+1,.48f),Rim(k+1,-.45f));
                    mesh.Face(mat,Rim(k,.48f),tip,tip,Rim(k+1,.48f));
                }
            }
            if (hash%19==0) BuildCrane(root,mesh,p,inland,hash);
        }
    }
}
