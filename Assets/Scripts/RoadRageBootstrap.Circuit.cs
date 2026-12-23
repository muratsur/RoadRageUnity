using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace RoadRage.UnityRemake
{
    public sealed partial class RoadRageBootstrap
    {
        private static ManhattanLoop circuit;
        private static bool CircuitActive => RoadPath.CircuitCenter != null;

        // Station keeps increasing through the finish. Only map lookups wrap.
        private sealed class ManhattanLoop
        {
            readonly Vector3[] samples;
            readonly float[] deck, places;
            readonly float waterStart, waterEnd, expresswayEnd;
            public readonly string[] Names;
            public readonly List<float> Stops = new();
            readonly List<float> offsets = new();
            public readonly HashSet<int> Skip = new();
            public readonly List<(int Station,int Id,float Height,int Year,Vector3[] Ring)> City = new();
            public float Length => samples.Length * 2f;
            public float Lap(float d) => Mathf.Floor(d / Length) * Length;
            public bool Waterfront(float distance)
            {
                float d = Mathf.Repeat(distance, Length);
                return d >= waterStart && d < expresswayEnd;
            }
            public bool Promenade(float d) => d >= expresswayEnd && d < waterEnd-18;
            public bool OnPark(float d) => d >= Edge(1) && d < Edge(parkAvenue.Streets.Length-2);
            static float Edge(int i) => parkAvenue.Streets[i] - parkAvenue.Widths[i]*.5f;

            public static ManhattanLoop Load()
            {
                var asset = Resources.Load<TextAsset>("Biomes/Routes/manhattan_loop");
                if (!asset) return null;
                using var r = new BinaryReader(new MemoryStream(asset.bytes));
                return new ManhattanLoop(r);
            }

            ManhattanLoop(BinaryReader r)
            {
                if (new string(r.ReadChars(4)) != "MNY1") throw new InvalidDataException("Manhattan circuit version");
                samples = new Vector3[r.ReadInt32()];
                waterStart = r.ReadSingle();
                waterEnd = r.ReadSingle();
                r.ReadSingle(); // Start of the original FDR survey
                for (int i=0; i<samples.Length; i++)
                    samples[i] = new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());

                // Each existing block is a planar mesh. Use one grade per block so
                // long painted lines sit on the asphalt throughout the climb.
                for (int j=1; j<parkAvenue.Streets.Length-2; j++)
                {
                    int a = Mathf.RoundToInt(Edge(j)/2), b = Mathf.RoundToInt(Edge(j+1)/2);
                    for (int k=a+1; k<b; k++) samples[k].y = Mathf.Lerp(samples[a].y,samples[b].y,(k-a)/(float)(b-a));
                    Stops.Add(parkAvenue.Streets[j]);
                    offsets.Add(parkAvenue.Widths[j]*.5f+4.5f);
                }
                for (int n=r.ReadInt32(); n>0; n--)
                {
                    Stops.Add(r.ReadInt32());
                    offsets.Add(10.5f);
                }
                for (int n=r.ReadInt32(); n>0; n--) Skip.Add(r.ReadInt32());
                for (int n=r.ReadInt32(); n>0; n--)
                {
                    int d=r.ReadInt32(), id=r.ReadInt32();
                    float height=r.ReadSingle();
                    int year=r.ReadUInt16();
                    float bottom=r.ReadSingle()-3;
                    var ring=new Vector3[r.ReadUInt16()];
                    for (int j=0; j<ring.Length; j++) ring[j]=new Vector3(r.ReadSingle(),bottom,r.ReadSingle());
                    City.Add((d,id,height+3,year,ring));
                }
                places=new float[r.ReadInt32()];
                Names=new string[places.Length];
                for (int j=0; j<places.Length; j++)
                {
                    places[j]=r.ReadSingle();
                    Names[j]=System.Text.Encoding.UTF8.GetString(r.ReadBytes(r.ReadByte()));
                }
                // 12th Avenue is still on the waterfront but has surface intersections.
                expresswayEnd=waterEnd;
                foreach (float stop in Stops)
                    if (stop>waterStart && stop<waterEnd) { expresswayEnd=stop-16; break; }
                // Fit the road-facing edge to the added service street. Preserve the
                // rear wall wherever the parcel still has room for a shallow building.
                foreach (var b in City)
                {
                    if (!Waterfront(b.Station)) continue;
                    var origin=Center(b.Station);
                    var right=Vector3.Cross(Vector3.up,Center(b.Station+1)-Center(b.Station-1)).normalized;
                    float near=float.MaxValue, far=float.MinValue;
                    foreach (var p in b.Ring)
                    {
                        float x=Vector3.Dot(p-origin,right);
                        near=Mathf.Min(near,x);
                        far=Mathf.Max(far,x);
                    }
                    const float setback=36;
                    if (near>=setback || near+far<=0 || far-near<.01f) continue;
                    float scale=Mathf.Max(5,far-setback)/(far-near);
                    for (int i=0;i<b.Ring.Length;i++)
                    {
                        float x=Vector3.Dot(b.Ring[i]-origin,right);
                        b.Ring[i]+=right*(setback+(x-near)*scale-x);
                    }
                }
                deck=new float[r.ReadInt32()];
                for (int j=0; j<deck.Length; j++) deck[j]=r.ReadSingle();
                Debug.Log($"RR_CIRCUIT {Length}m {City.Count} additional buildings {Stops.Count} junctions");
            }

            public Vector3 Center(float distance)
            {
                float t=Mathf.Repeat(distance,Length)*.5f;
                int i=(int)t;
                return Vector3.LerpUnclamped(samples[i%samples.Length],samples[(i+1)%samples.Length],t-i);
            }
            public float FromFdr(float d)
            {
                int i=Mathf.Clamp((int)(d/4),0,deck.Length-2);
                return Mathf.Lerp(deck[i],deck[i+1],d/4-i);
            }
            public int PlaceIndex(float distance)
            {
                int i=System.Array.BinarySearch(places,Mathf.Repeat(distance,Length));
                return i>=0 ? i : Mathf.Max(0,~i-1);
            }
            public string Place(float distance)
            {
                float d=Mathf.Repeat(distance,Length);
                int index=PlaceIndex(d);
                if (d>=waterStart && d<expresswayEnd && d-places[index]>450)
                    return d<FromFdr(13706) ? "FDR Drive" : "West Side Highway";
                return Names[index];
            }
            public bool Crossing(float d,float radius)
            {
                int i=Stops.BinarySearch(d-radius);
                if (i<0) i=~i;
                return i<Stops.Count && Stops[i]<=d+radius;
            }
            public float StopLine(float from,float direction)
            {
                float start=Lap(from);
                int i=Stops.BinarySearch(from-start);
                if (i<0) i=~i;
                if (direction<0) i--;
                if (i<0) { i=Stops.Count-1; start-=Length; }
                if (i==Stops.Count) { i=0; start+=Length; }
                return start+Stops[i]-direction*offsets[i];
            }
        }

        // Park's survey uses local x/z coordinates. Keep footprints and shop
        // fronts registered to that survey, including on subsequent laps.
        private void BuildParkSection(bool architecture)
        {
            float start=segStart, end=segEnd;
            for (float lap=circuit.Lap(start); lap<end; lap+=circuit.Length)
            {
                if (start-lap>=parkAvenue.Length) continue;
                int first=chunkRoot.childCount;
                try
                {
                    segStart=Mathf.Max(0,start-lap);
                    segEnd=Mathf.Min(parkAvenue.Length,end-lap);
                    if (architecture) BuildParkAvenueBuildings();
                    else BuildParkAvenueBlocks();
                }
                finally { segStart=start; segEnd=end; }
                for (int k=first;k<chunkRoot.childCount;k++)
                {
                    var child=chunkRoot.GetChild(k);
                    if (!child.name.StartsWith("Mosel Village Ground "))
                    {
                        child.position+=Vector3.up*circuit.Center(child.position.z).y;
                        continue;
                    }
                    var mesh=child.GetComponent<MeshFilter>().sharedMesh;
                    var vertices=mesh.vertices;
                    for (int j=0;j<vertices.Length;j++) vertices[j].y+=circuit.Center(vertices[j].z).y;
                    mesh.vertices=vertices;
                    mesh.RecalculateBounds();
                    mesh.RecalculateNormals();
                }
            }
        }

        private void BuildLoopCity()
        {
            BuildParkSection(true);
            var mesh=new VillageMesh();
            WaterfrontLots(mesh);
            BuildServiceJunctions(mesh);
            for (float lap=circuit.Lap(segStart);lap<segEnd;lap+=circuit.Length)
            foreach (var b in circuit.City)
            {
                if (lap+b.Station<segStart) continue;
                if (lap+b.Station>=segEnd) break;
                if (harborIds.Contains(b.Id)) continue;
                int seed=BlockHash(b.Id,46);
                bool glass=b.Year>=1980 || b.Height>125;
                string style=glass ? (b.Year>=1980 ? "glass" : "office")
                    : b.Year>=1950 && seed%2==0 ? "concrete" : seed%3==0 ? "browntower" : "brick";
                var grid=style=="glass" ? new Vector2(16,10) : glass ? new Vector2(14,8) : new Vector2(6,6);
                // Waterfront blocks sit on a street-level base rather than on the highway.
                if (circuit.Waterfront(b.Station))
                {
                    Vector3 middle=Vector3.zero;
                    foreach (var point in b.Ring) middle+=point;
                    middle/=b.Ring.Length;
                    // The simplified highway replaces portions of the original waterfront.
                    // The far bank has its own tiles; keep local blocks on dry land.
                    if (Vector3.Dot(middle-circuit.Center(b.Station),RoadPath.Right(b.Station))<0) continue;
                    WaterfrontBuilding(mesh,b.Ring,b.Height,seed,"NY "+style,grid,glass,
                        circuit.Center(b.Station),RoadPath.Right(b.Station),false);
                }
                else mesh.Building("NY "+style,"NY Roof",b.Ring,b.Height,1,seed%97,grid,glass?1.62f:2.64f,glass?3.95f:3.25f);
                if (b.Height>400 && Mathf.Abs(b.Station-circuit.FromFdr(15092))<800)
                {
                    var roof=Vector3.zero;
                    foreach (var v in b.Ring) roof+=v;
                    roof=roof/b.Ring.Length+Vector3.up*b.Height;
                    mesh.Beam("CS Brushed Steel",roof,roof+Vector3.up*95,2);
                    mesh.Beam("CS Brushed Steel",roof+Vector3.up*95,roof+Vector3.up*125,.65f);
                }
            }
            mesh.Build(this,true);
        }

        private void BuildCircuitBlocks()
        {
            BuildParkSection(false);
            var mesh=new VillageMesh();
            const float edge=RoadPath.HalfWidth;
            // A low floor beneath the fans at tight bends closes the inside
            // corner where the normals converge. Keep it below the river.
            var origin=RoadPath.Center((segStart+segEnd)*.5f);
            origin.y=-.25f;
            var east=Vector3.right*550;
            var north=Vector3.forward*550;
            mesh.Face("Harbor Water",origin-east-north,origin-east+north,origin+east+north,origin+east-north);
            for (float a=segStart; a<segEnd; a+=2)
            {
                float b=a+2, d=Mathf.Repeat(a+1,circuit.Length);
                bool avenue=circuit.OnPark(d), shore=circuit.Waterfront(d);
                bool crossing=!shore && circuit.Crossing(d,6);
                var right=RoadPath.Right(a);
                var forward=RoadPath.Forward(a);
                for (int side=-1;side<=1;side+=2)
                {
                    Vector3 P(float s,float x,float h) => RoadPath.Point(s,side*x,h);
                    Vector3 Ground(float s,float x,float y)
                    {
                        var p=P(s,x,0);
                        p.y=y;
                        return p;
                    }
                    void Strip(string mat,float x,float y,float w,float h) =>
                        mesh.Face(mat,P(a,x,y),P(b,x,y),P(b,w,h),P(a,w,h));
                    void Paint(string mat,float x,float width) => Strip(mat,x-width,.05f,x+width,.05f);
                    if (shore)
                    {
                        if (side>0)
                        {
                            DressHarborEdge(a,d);
                            void Grade(string material,float x,float w,float y) =>
                                mesh.Face(material,Ground(a,x,y),Ground(b,x,y),Ground(b,w,y),Ground(a,w,y));
                            Grade("NY Sidewalk",16,17.65f,.79f);
                            Grade("Iceland Moss",17.65f,21,.76f);
                            Grade("City Asphalt Trim",21,30,.72f);
                            Grade("NY Sidewalk",30,41,WalkLevel-.025f);
                            Grade("NY Sidewalk",41,92,.68f);
                            bool mouth = Mathf.Abs(Mathf.Repeat(d+80,160)-80)<6 && TurnStreet(Mathf.Round(d/160)*160);
                            if (!mouth)
                            {
                                Grade("Bridge Stone",29.86f,30.18f,WalkLevel);
                                mesh.Face("Bridge Stone",Ground(a,29.86f,.66f),Ground(b,29.86f,.66f),
                                    Ground(b,29.86f,WalkLevel),Ground(a,29.86f,WalkLevel));
                                if (d%40<2)
                                    Grade("CS Black Iron",29.13f,29.81f,.75f);
                            }
                            Grade("White Paint",21.3f,21.46f,.75f);
                            if (!mouth) Grade("White Paint",29.5f,29.66f,.75f);
                            if (d%12<4) Grade("Yellow Paint",24.27f,24.43f,.75f);
                            if (ServiceParkingAllowed(d,true)) Grade("White Paint",27.45f,27.56f,.75f);
                        }
                        Strip("Jersey Concrete",edge,0,edge+.55f,0);
                        Strip("Jersey Concrete",edge,0,edge,.87f);
                        Strip("Jersey Concrete",edge,.87f,edge+.55f,.87f);
                        Strip("Jersey Concrete",edge+.55f,.87f,edge+.55f,-2);
                        mesh.Face("Bridge Stone",P(a,edge+.55f,-2),P(b,edge+.55f,-2),
                            Ground(b,16,.6f),Ground(a,16,.6f));
                        float land=side<0 ? 0 : .6f;
                        mesh.Face(side<0 ? "Harbor Water" : "NY Roof",Ground(a,15,land),Ground(b,15,land),
                            Ground(b,1600,land),Ground(a,1600,land));
                    }
                    else if (side<0 && circuit.Promenade(d))
                    {
                        Strip("NY Sidewalk",edge,-.04f,24,-.04f);
                        mesh.Face("Bridge Stone",P(a,24,0),P(b,24,0),Ground(b,24,0),Ground(a,24,0));
                        mesh.Face("Harbor Water",Ground(a,24,0),Ground(b,24,0),Ground(b,1600,0),Ground(a,1600,0));
                        mesh.Beam("CS Black Iron",P(a,23.8f,0),P(a,23.8f,1.2f),.05f);
                        for (int j=1;j<=3;j++)
                            mesh.Beam("CS Black Iron",P(a,23.8f,j*.4f),P(b,23.8f,j*.4f),.045f);
                    }
                    else
                    {
                        Strip("NY Sidewalk",edge,-.04f,18,-.04f);
                        mesh.Face("NY Sidewalk",P(a,18,-.04f),P(b,18,-.04f),
                            Ground(b,350,.4f),Ground(a,350,.4f));
                        if (Vector3.Dot(RoadPath.Forward(b)-forward,right)*side>.018f)
                            mesh.Face("NY Sidewalk",P(a,18,-.08f),P(b,18,-.08f),
                                Ground(b,55,.5f),Ground(a,55,.5f));
                    }
                    if (avenue) continue;
                    if (!shore)
                    {
                        if (crossing)
                            Strip("NY Highway",edge,.025f,18,.025f);
                        else
                        {
                            Strip("Bridge Stone",edge,0,edge,.15f);
                            Strip("NY Sidewalk",edge,.15f,17.8f,.15f);
                        }
                    }
                    if (shore || !circuit.Crossing(d,10))
                    {
                        Paint("Yellow Paint",.16f,.06f);
                        Paint("White Paint",edge*.96f,.09f);
                        if (d%12<4)
                            for (int lane=1;lane<=2;lane++) Paint("White Paint",edge*lane/3,.078f);
                    }
                    if (d%36<2 && !circuit.Crossing(d,12))
                    {
                        var pole=P(a,shore ? edge+.28f : 14.5f,shore ? .86f : .15f);
                        var head=P(a,10,8);
                        mesh.Beam("CS Brushed Steel",pole,pole+Vector3.up*7,.095f);
                        mesh.Beam("CS Brushed Steel",pole+Vector3.up*7,head,.085f);
                        mesh.Box("CS Black Iron",head,right*.65f,forward*.28f,.17f);
                        mesh.Box("Park Lamp",head-Vector3.up*.1f,right*.61f,forward*.25f,.11f);
                        if (ManhattanNight || ManhattanGoldenHour)
                            CreateLocalLight(head-Vector3.up*.38f,new Color(1,.83f,.64f),ManhattanNight ? 46 : 16,21);
                        if (!shore && !circuit.Crossing(d+10,10))
                        {
                            var tree=PlaceBiomeModelOnRoad("Buildings","NYC/tree",materials["Broadleaf Canopy"],
                                a+10,side*16,.15f,new Vector3(0,d%360,0),Vector3.one,"CitySample Street Tree",false);
                            if (tree && TryGetCombinedBounds(tree,out var bounds) && bounds.size.y>.01f)
                            {
                                tree.transform.localScale*=7/bounds.size.y;
                                if (TryGetCombinedBounds(tree,out bounds))
                                    tree.transform.position+=P(a+10,16,.15f)-new Vector3(bounds.center.x,bounds.min.y,bounds.center.z);
                            }
                        }
                    }
                }
            }
            for (float lap=circuit.Lap(segStart);lap<segEnd;lap+=circuit.Length)
            foreach (float stop in circuit.Stops)
            {
                float z=lap+stop;
                if (z<segStart || z>=segEnd || circuit.OnPark(stop)) continue;
                for (int side=-1;side<=1;side+=2)
                {
                    ParkSignal(mesh,side,z+side*7.35f,true);
                    Vector3 P(float x,float s) => RoadPath.Point(z+side*s,side*x,.057f);
                    for (int i=0;i<24;i++)
                    {
                        float x=(i-11.5f)*1.1f;
                        mesh.Face("CS Bus White",P(x-.29f,6),P(x+.29f,6),P(x+.29f,9),P(x-.29f,9));
                    }
                    mesh.Face("White Paint",P(0,-10.7f),P(edge,-10.7f),P(edge,-10.3f),P(0,-10.3f));
                    if (side<0 && circuit.Promenade(stop)) continue;
                    var lateral=RoadPath.Right(z)*side;
                    var front=RoadPath.Forward(z)*6;
                    var start=RoadPath.Point(z,side*17,.025f);
                    mesh.Face("NY Highway",start-front,start+front,start+front+lateral*140,start-front+lateral*140);
                }
            }
            mesh.Build(this);
        }
    }
}
