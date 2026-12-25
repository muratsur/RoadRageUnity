using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace RoadRage.UnityRemake
{
    public sealed partial class RoadRageBootstrap
    {
        // Park Avenue northbound, East 46th to East 96th. The source and projection
        // live in Tools/Terrain/bake_park_avenue.py. The circuit reuses these blocks
        // once per lap, with the original straight map as a fallback.
        private static ParkAvenueMap parkAvenue;

        internal static float PavementHeight(float distance,float sidewalk)
        {
            if(OnCityRun)
            {
                float edge=Mathf.Abs(Mathf.Repeat(distance,120)-60);
                return Mathf.Lerp(.023f,sidewalk,Mathf.InverseLerp(7.82f,8.16f,edge));
            }
            if (parkAvenue == null) return sidewalk;
            float along=Mathf.Repeat(distance,CircuitActive ? circuit.Length : parkAvenue.Length);
            if (CircuitActive && !circuit.OnPark(along))
                return circuit.Crossing(along,6) ? .04f : sidewalk;
            int index=System.Array.BinarySearch(parkAvenue.Streets,along);
            if(index>=0) return .04f;
            index=~index;
            int next=Mathf.Clamp(index,1,parkAvenue.Streets.Length-1);
            float gap=Mathf.Min(along-parkAvenue.Streets[next-1]-parkAvenue.Widths[next-1]*.5f,
                parkAvenue.Streets[next]-along-parkAvenue.Widths[next]*.5f);
            return Mathf.Lerp(.04f,sidewalk,Mathf.Clamp01(gap*2));
        }

        private sealed class ParkAvenueMap
        {
            public readonly struct Building
            {
                public readonly int Id, Year;
                public readonly float Along, Height, Setback;
                public readonly Vector3[] Ring;

                public Building(BinaryReader reader)
                {
                    Id = reader.ReadInt32();
                    Along = reader.ReadSingle();
                    Height = reader.ReadSingle();
                    Year = reader.ReadUInt16();
                    Ring = new Vector3[reader.ReadUInt16()];
                    Setback = float.PositiveInfinity;
                    for (var i = 0; i < Ring.Length; ++i)
                    {
                        Ring[i] = new Vector3(reader.ReadSingle(), 0, reader.ReadSingle());
                        Setback = Mathf.Min(Setback, Mathf.Abs(Ring[i].x));
                    }
                }
            }

            public readonly float[] Streets, Widths;
            public readonly Building[] Buildings;
            public float Length => Streets[Streets.Length - 1];

            public static ParkAvenueMap Load()
            {
                var asset = Resources.Load<TextAsset>("Biomes/Routes/park_avenue");
                if (asset != null)
                {
                    using var reader = new BinaryReader(new MemoryStream(asset.bytes));
                    if (new string(reader.ReadChars(4)) == "PA01") return new ParkAvenueMap(reader);
                }
                Debug.LogWarning("Park Avenue map missing or incompatible. Using procedural Manhattan.");
                return null;
            }

            private ParkAvenueMap(BinaryReader reader)
            {
                Streets = new float[reader.ReadInt32()];
                Widths = new float[Streets.Length];
                Buildings = new Building[reader.ReadInt32()];
                for (int i = 0; i < Streets.Length; i++)
                {
                    Streets[i] = reader.ReadSingle();
                    Widths[i] = reader.ReadSingle();
                }
                Widths[Widths.Length - 1] = Widths[0];
                for (int i = 0; i < Buildings.Length; i++) Buildings[i] = new Building(reader);
                Debug.Log($"RR_PARK_AVE E46-E96: {Length:0.0} m, {Buildings.Length} mapped buildings, {Streets.Length} intersections");
            }

            public float StopLine(float from, float direction)
            {
                float start = Mathf.Floor(from / Length) * Length;
                int i = System.Array.BinarySearch(Streets, from - start);
                if (i < 0) i = ~i;
                if (direction < 0) i--;
                if (i < 0) { i = Streets.Length - 2; start -= Length; }
                return start + Streets[i] - direction * (Widths[i] * .5f + 4.5f);
            }
        }

        private static readonly string[] ParkLenses = { "Park Red", "Park Amber", "Park Green" };
        private static readonly Color[] ParkLensColors = {
            new Color(4f,.025f,.004f), new Color(4f,1.4f,.008f), new Color(.01f,3.2f,.72f)
        };
        private int parkSignalPhase = -1;

        private void CreateParkSignalMaterials()
        {
            foreach (var name in ParkLenses)
                MakeMaterial(name, new Color(.036f,.04f,.042f), 0f,.32f).EnableKeyword("_EMISSION");
            var housing = MakeMaterial("Park Signal Housing", new Color(1f,.58f,.025f),.1f,.38f);
            housing.EnableKeyword("_EMISSION");
            housing.SetColor("_EmissionColor", new Color(.095f,.036f,.001f));
            var lamp = MakeMaterial("Park Lamp", new Color(.85f,.84f,.78f));
            lamp.EnableKeyword("_EMISSION");
            lamp.SetColor("_EmissionColor", new Color(1f,.8f,.55f) * (ManhattanNight ? 3f : ManhattanGoldenHour ? 1f : .05f));
            parkSignalPhase = -1;
            UpdateParkSignals();
        }

        private void UpdateParkSignals()
        {
            int phase = TrafficCarController.SignalRed ? 0 : TrafficCarController.SignalAmber ? 1 : 2;
            if (phase == parkSignalPhase || !materials.ContainsKey(ParkLenses[0])) return;
            parkSignalPhase = phase;
            for (int i = 0; i < ParkLenses.Length; ++i)
                materials[ParkLenses[i]].SetColor("_EmissionColor", ParkLensColors[i]*(i == phase ? 1f : .006f));
        }

        private static void ParkSignal(VillageMesh mesh, int side, float z, bool curved = false)
        {
            // Far side of the intersection for each direction of travel.
            Vector3 P(float x,float y) => curved ? RoadPath.Point(z,side*x,y) : new Vector3(side*x,y,z);
            var outwards = (curved ? RoadPath.Right(z) : Vector3.right)*side;
            var front = (curved ? -RoadPath.Forward(z) : Vector3.back)*side;
            const string steel = "CS Brushed Steel", black = "CS Black Iron";
            float pole = RoadPath.HalfWidth + 1.15f;
            mesh.Box(steel,P(pole,.15f),outwards*.18f,front*.18f,.84f);
            mesh.Box(steel,P(pole,.98f),outwards*.105f,front*.105f,6.92f);
            mesh.Beam(steel,P(pole,6.77f),P(3.6f,6.77f),.085f);
            mesh.Beam(steel,P(pole,7.84f),P(4.1f,6.77f),.039f);
            mesh.Beam(steel,P(9.3f,7.31f),P(9.3f,6.77f),.036f);
            for (int head=0; head<2; ++head)
            {
                var foot = P(head == 0 ? 4.2f : 10.2f,5.1f);
                mesh.Box(steel,foot+Vector3.up*1.44f,outwards*.06f,front*.06f,.25f);
                mesh.Box("Park Signal Housing",foot,outwards*.325f,front*.19f,1.46f);
                var rear = foot-front*.21f;
                mesh.Box(black,rear+Vector3.up*.055f,outwards*.27f,front*.025f,1.35f);
                mesh.Box(steel,rear-front*.07f+Vector3.up*.12f,outwards*.045f,front*.05f,1.58f);
                mesh.Box(black,foot+front*.20f+Vector3.up*.05f,outwards*.267f,front*.016f,1.36f);
                for (int i=0; i<3; ++i)
                {
                    mesh.Box(steel,rear-front*.035f+Vector3.up*(1.14f-.44f*i),outwards*.215f,front*.02f,.06f);
                    var centre = foot + Vector3.up*(1.17f-.44f*i) + front*.225f;
                    mesh.Box(black,centre+Vector3.up*.18f+front*.09f,outwards*.20f,front*.115f,.032f);
                    Vector3 Rim(float angle) => centre + .17f*(outwards*Mathf.Cos(angle)+Vector3.up*Mathf.Sin(angle));
                    for (int j=0; j<6; ++j)
                    {
                        float a = j*Mathf.PI/3;
                        mesh.Face(ParkLenses[i],centre,Rim(a),Rim(a+Mathf.PI/6),Rim(a+Mathf.PI/3));
                    }
                }
            }
        }

        private void BuildParkAvenueBlocks()
        {
            var map = parkAvenue;
            var mesh = new VillageMesh();
            // Own a complete intersection and the following sidewalks by their start.
            for (float lap = Mathf.Floor(segStart / map.Length) * map.Length; lap < segEnd; lap += map.Length)
            for (int index = 0; index + 1 < map.Streets.Length; ++index)
            {
                if (circuit != null && (index == 0 || index >= map.Streets.Length-2)) continue;
                float z = lap + map.Streets[index];
                if (z < segStart || z >= segEnd) continue;
                float half = map.Widths[index] * .5f;
                float start = z + half;
                float end = lap + map.Streets[index + 1] - map.Widths[index + 1] * .5f;
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector3 P(float x, float y, float d) => new Vector3(side*x, y, d);
                    float edge = RoadPath.HalfWidth;
                    void Stripe(string paint, float x, float w, float from, float to)
                    {
                        mesh.Face(paint, P(x-w,.047f,from), P(x+w,.047f,from),
                            P(x+w,.047f,to), P(x-w,.047f,to));
                    }
                    float from = start+4.8f, to = end-4.8f;
                    Stripe("Yellow Paint", .16f,.06f,from,to);
                    Stripe("White Paint", edge*.96f,.09f,from,to);
                    int dashes = Mathf.Max(1,Mathf.RoundToInt((to-from)/11f));
                    float pitch = (to-from)/dashes;
                    for (int dash = 0; dash < dashes; dash++)
                    for (int lane = 1; lane < 3; lane++)
                        Stripe("White Paint",edge*lane/3,.075f,from+(dash+.27f)*pitch,from+(dash+.73f)*pitch);
                    mesh.CrossStreet(materials.ContainsKey("NY Highway") ? "NY Highway" : "Road",
                        side < 0 ? -230 : edge, side < 0 ? -edge : 230, z, half);
                    int stripes = Mathf.Max(2, Mathf.FloorToInt(2*half/1.12f));
                    for (int i=0; i<stripes; ++i)
                    {
                        float d = z+(i-(stripes-1)*.5f)*1.12f;
                        mesh.Face("CS Bus White",P(edge+.55f,.045f,d-.29f),P(edge+3.45f,.045f,d-.29f),
                            P(edge+3.45f,.045f,d+.29f),P(edge+.55f,.045f,d+.29f));
                    }
                    for (int curb=-1; curb<=1; curb+=2)
                    {
                        float d = z+curb*(half-.36f);
                        mesh.Face(curb==side*ParkFlow(index+46,side) ? "Yellow Paint" : "White Paint",P(edge+4,.04f,d-.07f),P(230,.04f,d-.07f),
                            P(230,.04f,d+.07f),P(edge+4,.04f,d+.07f));
                        mesh.Box("Bridge Stone",P((edge+230)*.5f,0,z+curb*(half+.12f)),
                            Vector3.right*((230-edge)*.5f),Vector3.forward*.12f,.165f);
                    }
                    ParkSignal(mesh,side,z+side*(half+1.35f));
                    DressCorner(mesh, index, side, z, half, start, end);
                    mesh.Face("NY Sidewalk", P(edge,.15f,start), P(230,.15f,start),
                        P(230,.15f,end), P(edge,.15f,end));
                    mesh.Box("Bridge Stone", P(edge+.13f,0,(start+end)*.5f),
                        Vector3.right*.13f, Vector3.forward*((end-start)*.5f), .17f);
                    // Zebra crossings at both ends, followed by the approach stop line.
                    float cross = z + side*(half + 2f);
                    for (int i = -11; i <= 11; i++)
                    {
                        var pt = new Vector3(i*1.12f,.056f,cross);
                        mesh.Face("CS Bus White", pt + new Vector3(-.29f,0,-1.45f), pt + new Vector3(.29f,0,-1.45f),
                            pt + new Vector3(.29f,0,1.45f), pt + new Vector3(-.29f,0,1.45f));
                    }
                    float line = z - side*(half+4.5f);
                    mesh.Face("CS Bus White", P(.3f,.055f,line-.18f), P(12.8f,.055f,line-.18f),
                        P(12.8f,.055f,line+.18f), P(.3f,.055f,line+.18f));
                    if (RichDetailBudget)
                    {
                        Drain(mesh,P(edge-.46f,.049f,start+6),Vector3.right,Vector3.forward);
                        Drain(mesh,P(edge-.46f,.049f,end-6),Vector3.right,Vector3.forward);
                    }
                    ParkLink(mesh,index+46,side);
                    DressParkBlock(mesh, index, side, start, end);
                }
            }
            mesh.Build(this);
        }

        private void DressParkBlock(VillageMesh mesh, int block, int side, float start, float end)
        {
            int seed = BlockHash(block + 46, side*31);
            float mid = (start+end)*.5f;
            float yaw = side > 0 ? -90f : 90f;
            void Prop(string model, string finish, float z, float x, float height, float turn)
            {
                var obj = PlaceBiomeModelOnRoad("Buildings", model, materials[finish], z, x*side, .15f,
                    new Vector3(0, turn, 0), Vector3.one, "CitySample Park Avenue " + model, false);
                if (obj == null || !TryGetCombinedBounds(obj,out var bounds) || bounds.size.y < .001f) return;
                obj.transform.localScale *= height/bounds.size.y;
                if (TryGetCombinedBounds(obj,out bounds))
                    obj.transform.position += new Vector3(side*x-bounds.center.x,.15f-bounds.min.y,z-bounds.center.z);
            }
            Prop("NYCBlock6/Fireplug", "CS Sedan Red", start+5, 14.35f, .78f, yaw);
            for (int i = 0; i < 2; i++)
            {
                float lamp = Mathf.Lerp(start, end, .23f + .54f*i);
                var pole = new Vector3(side*14.45f,.15f,lamp);
                var head = new Vector3(side*10.4f,8f,lamp);
                mesh.Box("CS Brushed Steel",pole,Vector3.right*.09f,Vector3.forward*.09f,7.35f);
                mesh.Beam("CS Brushed Steel",pole+Vector3.up*7.28f,head,.075f);
                mesh.Beam("CS Brushed Steel",pole+Vector3.up*6.42f,Vector3.Lerp(pole+Vector3.up*7.28f,head,.57f),.045f);
                mesh.Box("CS Black Iron",head,Vector3.right*.65f,Vector3.forward*.27f,.18f);
                mesh.Box("Park Lamp",head-Vector3.up*.09f,Vector3.right*.59f,Vector3.forward*.24f,.10f);
                var lens = head-Vector3.up*.09f;
                var x = Vector3.right*.59f;
                var zAxis = Vector3.forward*.24f;
                mesh.Face("Park Lamp",lens-x-zAxis,lens+x-zAxis,lens+x+zAxis,lens-x+zAxis);
                if (ManhattanNight || ManhattanGoldenHour)
                    CreateLocalLight(head-Vector3.up*.38f, new Color(1,.83f,.64f),
                        ManhattanNight ? 46f : 16f, 21f);
            }
            if (RichDetailBudget)
            {
                Prop("NYCBlock6/Basket01", "CS Black Iron", end-5, 14.6f, 1.02f, yaw);
                if ((seed & 3) == 0) Prop("NYCBlock6/Busstop", "CS Black Iron", mid+5, 15.5f, 3.1f, yaw);
                else Prop("DemoCity/bench", "CS Newsstand Green", mid+4, 15.4f, .91f, yaw);
            }
            int trees = block < 13 ? 2 : 4;
            for (int i = 0; i < trees; i++)
            {
                float z = Mathf.Lerp(start, end, trees == 2 ? .35f + i*.31f : .13f + i*.24f);
                var centre = new Vector3(15.5f*side,.151f,z);
                mesh.Box("CS Black Iron", centre, Vector3.right*.83f, Vector3.forward*.83f, .028f);
                Prop("NYC/tree", "Broadleaf Canopy", z, 15.5f, 6.8f + ((seed >> (i*3))&3)*.7f, seed%360+i*67);
            }
        }

        private void BuildParkAvenueBuildings()
        {
            var map = parkAvenue;
            var buildings = new VillageMesh();
            int count = 0;
            for (float lap = Mathf.Floor(segStart / map.Length) * map.Length; lap < segEnd; lap += map.Length)
            foreach (var b in map.Buildings)
            {
                if (circuit != null && circuit.Skip.Contains(b.Id)) continue;
                float z = lap + b.Along;
                if (z < segStart || (!RichDetailBudget && b.Setback > 200 && b.Height < 115)) continue;
                if (z >= segEnd) break;
                var ring = new Vector3[b.Ring.Length];
                for (int k = 0; k < ring.Length; ++k) ring[k] = b.Ring[k] + new Vector3(0, -.04f, lap);
                BuildParkBuilding(buildings, b, ring);
                count++;
            }
            buildings.Build(this, castShadows: true);
            Debug.Log($"RR_PARK_BLOCK {segStart:0} m: {count} buildings");
        }

        // NYC footprint IDs joined to PLUTO addresses through base_bbl.
        private readonly Dictionary<int, ParkPhoto> parkPhotos = new();
        private readonly List<ParkPhoto> parkStone = new();
        private readonly List<ParkPhoto> parkGlass = new();

        private sealed class ParkPhoto
        {
            public string Material;
            public Vector2 Grid;
            public float Bay;
            public bool Glass;
        }

        private void LoadParkPhotos(Shader shader, float night,bool texturesOnly=false)
        {
            parkPhotos.Clear();
            parkStone.Clear();
            parkGlass.Clear();
            // ReloadBiome constructs materials before it switches the active route.
            if(!texturesOnly)
            {
                parkAvenue ??= ParkAvenueMap.Load();
                if (parkAvenue == null) return;
                AssignTenants();
            }
            // Clockwise from the wall's upper left, in the raw JPEG at 500px
            // reference width. Only the clear upper storeys are sampled.
            void Wall(int address, int id, int columns, int rows, float bay, float glass, float exposure,
                float refHeight, Vector2 a, Vector2 b, Vector2 c, Vector2 d)
            {
                string key = $"Park {address}";
                var image = Resources.Load<Texture2D>($"Biomes/NewYork/Park/{address}");
                if (image == null) return;
                // Transform a unit square to the photographed quadrilateral.
                var x = b-c;
                var y = d-c;
                var delta = a-b+c-d;
                float det = x.x*y.y - y.x*x.y;
                float g = (delta.x*y.y - y.x*delta.y)/det;
                float h = (x.x*delta.y - delta.x*x.y)/det;
                var u = b*(1+g)-a;
                var v = d*(1+h)-a;
                var mat = MakeMaterial(key, Color.white);
                mat.shader = shader;
                mat.SetTexture("_BaseMap", image);
                mat.SetFloat("_Kind", (float)NySurface.StreetPhoto);
                mat.SetFloat("_Night", night);
                mat.SetFloat("_ParkAvenue", 1);
                mat.SetVector("_Grid", new Vector4(columns,rows,glass,exposure*(glass > .5f ? 1f : .63f)));
                var w = new Vector4(g,h,1,0);
                var horizontal = new Vector4(u.x,v.x,a.x,0)/500f;
                var vertical = w-new Vector4(u.y,v.y,a.y,0)/refHeight;
                // Some portrait shots have a landscape pixel array. Unity honors
                // their clockwise EXIF orientation during import.
                if (refHeight == 375 && address != 580)
                    (horizontal, vertical) = (vertical, w-horizontal);
                mat.SetVector("_PhotoU", horizontal);
                mat.SetVector("_PhotoV", vertical);
                mat.SetVector("_PhotoW", w);
                var photo = new ParkPhoto { Material = key, Grid = new Vector2(columns, rows),
                    Bay = bay, Glass = glass > .5f };
                if (id != 0) parkPhotos.Add(id, photo);
                (photo.Glass ? parkGlass : parkStone).Add(photo);
            }

            Wall(350,743863,16,7,1.45f,.74f,1.28f,667, new(220,257),new(338,311),new(354,476),new(211,454));
            Wall(390,749412,14,6,1.57f,.91f,.87f,398, new(202,176),new(348,92),new(348,288),new(183,352));
            Wall(425,422130,11,7,1.76f,.95f,.52f,667, new(214,112),new(352,184),new(393,302),new(198,215));
            Wall(535,650565,5,4,2.65f,0,1.25f,375, new(114,216),new(161,144),new(229,140),new(202,217));
            Wall(580,34089,12,4,2.12f,0,1.05f,375, new(186,112),new(326,174),new(334,220),new(181,171));
            Wall(730,234623,8,6,2.28f,0,1.32f,750, new(152,326),new(300,260),new(306,461),new(147,494));
            Wall(740,414943,10,5,2.68f,0,1.06f,375, new(176,222),new(220,67),new(314,54),new(302,222));
            Wall(760,468289,5,7,2.85f,0,1.12f,375, new(114,233),new(154,94),new(290,74),new(276,236));
            Wall(812,247610,7,5,2.3f,0,1.14f,375, new(162,253),new(119,149),new(233,145),new(254,260));
            Wall(840,403554,8,6,2.34f,0,.97f,375, new(148,182),new(172,63),new(302,46),new(289,182));
            Wall(860,402686,8,6,2.48f,0,1.16f,375, new(119,183),new(150,94),new(260,80),new(247,183));
            Wall(910,0,11,5,2.36f,0,1.24f,667, new(178,245),new(355,308),new(359,439),new(159,415));
            Wall(925,580923,5,7,2.58f,0,.98f,375, new(159,196),new(191,120),new(294,113),new(293,198));
            Wall(960,350541,7,6,2.58f,0,1.2f,375, new(130,202),new(173,63),new(305,51),new(289,202));
            Debug.Log($"RR_PARK_PHOTOS {parkPhotos.Count} address matches, {parkGlass.Count + parkStone.Count} wall textures");
            if(texturesOnly) return;
            // Allocate in route order so two nearby addresses don't get the
            // same wall, even when their streaming chunks load in reverse.
            var used = new Dictionary<ParkPhoto, float>();
            var originals = new Dictionary<ParkPhoto, float>();
            foreach (var b in parkAvenue.Buildings)
                if (parkPhotos.TryGetValue(b.Id, out var original)) originals[original] = b.Along;
            foreach (var b in parkAvenue.Buildings)
            {
                if (b.Setback >= 90 || b.Height <= 13 || parkPhotos.ContainsKey(b.Id)) continue;
                bool tower = b.Year >= 1980 || (b.Height > 130 && (b.Year >= 1950 || b.Year == 0));
                var pool = tower ? parkGlass : parkStone;
                int first = (BlockHash(b.Id, 46) >> 7) % (pool.Count + (tower ? 1 : 3));
                if (first >= pool.Count) continue;
                for (int i = 0; i < pool.Count; ++i)
                {
                    var candidate = pool[(first+i)%pool.Count];
                    if (used.TryGetValue(candidate, out float last) && b.Along-last < 100) continue;
                    if (originals.TryGetValue(candidate, out float exact) && Mathf.Abs(b.Along-exact) < 100) continue;
                    parkPhotos[b.Id] = candidate;
                    used[candidate] = b.Along;
                    break;
                }
            }
        }

        private void BuildParkBuilding(VillageMesh mesh, ParkAvenueMap.Building b, Vector3[] ring)
        {
            int seed = BlockHash(b.Id, 46);
            // The city records dimensions and age, not individual facade finishes.
            // Keep windows at storey scale even on a 200 m tower.
            bool modern = b.Year >= 1950 || (b.Year == 0 && b.Height > 80);
            bool glass = modern && (b.Year >= 1980 || b.Height > 130);
            string style = glass ? (b.Year >= 1980 ? "glass" : "office")
                : modern ? ((seed & 1) == 0 ? "concrete" : "browntower")
                : seed % 3 == 0 || (b.Height > 70 && seed % 2 == 0) ? "browntower" : "brick";
            var grid = style == "glass" ? new Vector2(16,10) :
                style == "office" ? new Vector2(14,8) : new Vector2(6,6);
            float bay = glass ? 1.62f : 2.64f;
            string wall = "NY " + style;
            if (parkPhotos.TryGetValue(b.Id, out var photo))
            {
                wall = photo.Material;
                glass = photo.Glass;
                grid = photo.Grid;
                bay = photo.Bay;
            }
            float floor = glass ? 3.95f : 3.25f;
            float height = b.Height + .04f;
            mesh.Building(wall, "NY Roof", ring, height, 1f, seed % 97, grid, bay, floor);
            if (b.Setback > 52 || b.Height < 6) return;

            bool ccw = VillageMesh.SignedArea(ring) > 0;
            for (int k = 0; k < ring.Length; k++)
            {
                var a = ring[k];
                var edge = ring[(k+1)%ring.Length] - a;
                float length = edge.magnitude;
                if (length < 3) continue;
                var tangent = edge/length;
                var normal = Vector3.Cross(tangent,Vector3.up) * (ccw ? -1f : 1f);
                var middle = a + edge*.5f;
                if (Mathf.Abs(middle.x) > 55 || normal.x * Mathf.Sign(middle.x) > -.55f) continue;
                if(RichDetailBudget && length>10)
                {
                    var top=middle+Vector3.up*(height-.54f);
                    mesh.Box(glass ? "CS Brushed Steel" : "NY Cornice",top,tangent*(length*.5f),normal*.36f,.43f);
                    if(!glass && photo==null && height>13 && height<41 && seed%3==0)
                        BuildFacadeIronwork(mesh,middle,tangent,normal,length*.5f,height,seed);
                    if(!glass && height>22)
                        for(float y=10.2f;y<Mathf.Min(height-3,50);y+=floor*4)
                            mesh.Box("NY Cornice",middle+Vector3.up*y,tangent*(length*.5f),normal*.28f,.17f);
                }
                DressParkFacade(mesh, middle, edge, normal, glass, height, floor, bay, seed, photo != null,b.Id,k);
            }
        }

        private void DressParkFacade(VillageMesh mesh, Vector3 mid, Vector3 edge, Vector3 normal,
            bool glass, float height, float floor, float bay, int seed, bool photographed,int building,int wall)
        {
            var up = Vector3.up;
            var trim = glass ? "CS Brushed Steel" : "NY Cornice";
            float width = edge.magnitude;
            int bays = Mathf.Max(1, Mathf.RoundToInt(width/bay));
            var step = edge / bays;
            var left = mid - edge*.5f;
            float rise = height / Mathf.Max(1, Mathf.Round(height/floor));
            float lobby = Mathf.Min(height*.72f, rise*(glass ? 1.94f : .98f));
            mesh.Box(trim, mid+up*(height-.45f), edge*.5f, normal*.3f, .45f);
            bool stores = width >= 7 && Mathf.Abs(mid.x) < 40 && Mathf.Abs(normal.x) > .87f;
            if (stores) BuildStoreRow(mesh,mid,edge,normal,Mathf.Clamp(rise*1.27f,3.9f,5.2f),seed,glass,building,wall);
            if (!stores)
            {
                mesh.Box("CS Black Iron", mid+up*lobby, edge*.5f, normal*.38f, .25f);
                mesh.Box(materials.ContainsKey("NY Shop") ? "NY Shop" : "City Windows",
                    mid+up*.22f, edge*.499f, normal*.11f, lobby-.22f);
            }
            for (int j = 0; j <= bays; ++j)
            {
                var foot = left + j*step;
                if (!stores) mesh.Box(trim, foot, edge.normalized*(glass ? .075f : .18f), normal*.22f, lobby);
                if (!RichDetailBudget || photographed) continue;
                if (glass)
                    mesh.Box("CS Brushed Steel", foot+up*lobby, edge.normalized*.055f, normal*.14f, height-lobby);
                else if (j < bays)
                    for (float y = rise*1.5f; y < Mathf.Min(height,32f); y += rise)
                        mesh.Box(trim, foot + step*.5f + up*(y - rise*.35f), step*.395f, normal*.21f, .145f);
            }
            if (width < 7f || stores) return;
            var canopy = glass ? "CS Brushed Steel" : AwningPalette[seed % AwningPalette.Length];
            var entry = mid + step*((seed%3)-1)*.5f;
            float top = Mathf.Min(lobby-.18f, glass ? 3.85f : 3.05f);
            float span = Mathf.Min(width*.28f, glass ? 3.6f : 2.25f);
            mesh.Box(canopy, entry + normal*1.23f + up*top, edge.normalized*span, normal*1.42f, .22f);
            mesh.Box(trim,entry+up*(top-.46f),edge.normalized*1.35f,normal*.27f,.46f);
            for (int sign = -1; sign <= 1; sign += 2)
            {
                var post = entry + sign*edge.normalized*(span-.16f);
                mesh.Box(trim,entry+sign*edge.normalized*1.23f,edge.normalized*.12f,normal*.32f,top);
                if (glass)
                    mesh.Beam("CS Black Iron", post+up*(top+1.1f), post+normal*2.45f+up*(top+.2f), .038f);
                else
                    mesh.Box("CS Black Iron",post+normal*2.45f,edge.normalized*.055f,normal*.055f,top);
            }
        }
    }
}
