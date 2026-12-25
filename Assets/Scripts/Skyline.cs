using UnityEngine;
using UnityEngine.Rendering;

namespace RoadRage.UnityRemake
{
    /// The real mountains beyond the drawn ground (it ends 1.2 km out), from
    /// Tools/Terrain/bake_skyline.py: per point of road, the highest real angle in each
    /// distance band all round. Each band is one silhouette strip a little past the
    /// ground, nearest band in front, so every ridge stands at the angle it really does
    /// from that point of the road. Lives under the horizon follower, which keeps it
    /// centred on the camera.
    public sealed class Skyline : MonoBehaviour
    {
        private const float Eye = 2f;
        private const float BottomAngle = -8f;
        /// Strip distance per band, nearest first: past the ground, inside the 1400 m far clip.
        private static readonly float[] Radii = { 1210f, 1260f, 1310f };

        private short[] angles;
        private byte[] distances;
        private byte[] heights;
        private int rows, azimuths, bands;
        private float step;
        private RoadRoute route;
        private float clearFog;
        private Color land;
        private float treeline;
        private bool stepped;
        /// Columns of vertices round the ring: one per azimuth and the first again to close it, or
        /// in steps two per azimuth, at either edge of its block.
        private int Columns => stepped ? azimuths * 2 : azimuths + 1;
        private Mesh mesh;
        private Vector3[] vertices;
        private Color[] colours;
        private Material material;
        private static readonly int HazeBoost = Shader.PropertyToID("_HazeBoost");

        /// Null when the file or material is missing: the biome then simply has no far mountains.
        /// stepped: each azimuth a flat-topped block, for a city's towers; smooth slopes between
        /// azimuths read as mountains.
        public static Skyline Build(Transform parent, string resourcePath, RoadRoute route, float clearFog, Color land, float treeline,
            bool stepped = false)
        {
            var bytes = RoadRoute.RouteBytes(resourcePath);
            var source = Resources.Load<Material>("Biomes/Mountains/M_skyline");
            if (bytes == null || source == null || route == null) return null;
            if (bytes.Length < 20 || bytes[0] != 'R' || bytes[1] != 'R' || bytes[2] != 'S' || bytes[3] != 'K') return null;
            var rows = System.BitConverter.ToInt32(bytes, 4);
            var step = System.BitConverter.ToSingle(bytes, 8);
            var azimuths = System.BitConverter.ToInt32(bytes, 12);
            var bands = System.BitConverter.ToInt32(bytes, 16);
            var header = 20 + (bands + 1) * 4;
            var count = rows * bands * azimuths;
            if (rows < 2 || step <= 0f || azimuths < 8 || bands != Radii.Length || bytes.Length < header + count * 4) return null;

            var go = new GameObject("Real Skyline");
            go.transform.SetParent(parent, false);
            var sky = go.AddComponent<Skyline>();
            sky.rows = rows;
            sky.step = step;
            sky.azimuths = azimuths;
            sky.bands = bands;
            sky.route = route;
            sky.clearFog = clearFog;
            sky.land = land;
            sky.treeline = treeline;
            sky.stepped = stepped;
            sky.angles = new short[count];
            sky.distances = new byte[count];
            sky.heights = new byte[count];
            for (var i = 0; i < count; i++)
            {
                var at = header + i * 4;
                sky.angles[i] = System.BitConverter.ToInt16(bytes, at);
                sky.distances[i] = bytes[at + 2];
                sky.heights[i] = bytes[at + 3];
            }

            var columns = sky.Columns;
            sky.vertices = new Vector3[bands * columns * 2];
            sky.colours = new Color[sky.vertices.Length];
            var triangles = new int[bands * (columns - 1) * 6];
            var t = 0;
            for (var b = 0; b < bands; b++)
            for (var q = 0; q < columns - 1; q++)
            {
                var v = (b * columns + q) * 2;
                triangles[t++] = v; triangles[t++] = v + 2; triangles[t++] = v + 1;
                triangles[t++] = v + 1; triangles[t++] = v + 2; triangles[t++] = v + 3;
            }
            sky.mesh = new Mesh { name = "Real Skyline" };
            sky.mesh.MarkDynamic();
            sky.mesh.vertices = sky.vertices;
            sky.mesh.colors = sky.colours;
            sky.mesh.triangles = triangles;
            // Rebuilt round the camera every frame; never cull it.
            sky.mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 4000f);
            go.AddComponent<MeshFilter>().sharedMesh = sky.mesh;
            sky.material = new Material(source) { name = "Real Skyline" };
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = sky.material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            return sky;
        }

        // US 550 retains multiple samples down each mountainside. Radial compression
        // keeps the DEM inside the game's far plane while preserving elevation angles.
        private byte[] relief;
        private float previousStation=float.NegativeInfinity;
        private Vector3[] bearings;
        private Color[] palette;
        private float[] depth,haze;

        public static void BuildSanJuan(Transform parent,RoadRoute path,float fog)
        {
            var data=RoadRoute.RouteBytes("Colorado/us550_skyline");
            var source=Resources.Load<Material>("Biomes/Mountains/M_skyline");
            if(data==null || !source || path==null || data.Length<20 ||
               System.BitConverter.ToInt32(data,0)!=0x35354f43) return;
            int rows=System.BitConverter.ToInt32(data,4);
            int rays=System.BitConverter.ToInt32(data,12);
            int rings=System.BitConverter.ToInt32(data,16);
            if(rows<2 || rings<2 || rays<8 || data.Length!=20L+4L*rays*rings*rows) return;
            var obj=new GameObject("San Juan relief");
            obj.transform.SetParent(parent,false);
            var sky=obj.AddComponent<Skyline>();
            sky.relief=data;
            sky.rows=rows;
            sky.route=path;
            sky.clearFog=fog;
            sky.step=System.BitConverter.ToSingle(data,8);
            sky.bands=rings;
            sky.azimuths=rays;
            sky.bearings=new Vector3[rays];
            sky.depth=new float[rings];
            sky.haze=new float[rings];
            sky.palette=new Color[256];
            for(int i=0;i<256;i++)
            {
                float h=1800+i*11;
                Color tint=Color.Lerp(new Color(.16f,.245f,.22f),new Color(.51f,.47f,.45f),Mathf.InverseLerp(2970,3660,h));
                tint=Color.Lerp(tint,new Color(.89f,.92f,.96f),Mathf.InverseLerp(3820,4190,h));
                sky.palette[i]=QualitySettings.activeColorSpace==ColorSpace.Linear?tint.linear:tint;
            }
            for(int j=0;j<rings;j++)
            {
                float k=j/(float)(rings-1);
                sky.depth[j]=1080+240*k;
                sky.haze[j]=Mathf.Lerp(.18f,.88f,k*k);
            }
            int stride=rings+1;
            sky.vertices=new Vector3[rays*stride];
            sky.colours=new Color[sky.vertices.Length];
            var faces=new int[rays*rings*6];
            int t=0;
            for(int a=0;a<rays;a++)
            {
                sky.bearings[a]=Quaternion.Euler(0,360f*a/rays,0)*Vector3.forward;
                for(int j=0;j<rings;j++)
                {
                    int l=a*stride+j,r=(a+1)%rays*stride+j;
                    faces[t++]=l;faces[t++]=r;faces[t++]=l+1;
                    faces[t++]=r;faces[t++]=r+1;faces[t++]=l+1;
                }
            }
            sky.mesh=new Mesh{name="US 550 distant terrain"};
            sky.mesh.MarkDynamic();
            sky.mesh.vertices=sky.vertices;
            sky.mesh.triangles=faces;
            obj.AddComponent<MeshFilter>().sharedMesh=sky.mesh;
            var renderer=obj.AddComponent<MeshRenderer>();
            renderer.sharedMaterial=sky.material=new Material(source);
            renderer.shadowCastingMode=ShadowCastingMode.Off;
            renderer.receiveShadows=false;
        }

        private void UpdateSanJuan(float d)
        {
            var forward=RoadPath.Forward(d);
            transform.localRotation=Quaternion.Euler(0,Mathf.Atan2(forward.x,forward.z)*Mathf.Rad2Deg,0);
            transform.localPosition=Vector3.up*(RoadPath.CenterY(d)+Eye);
            material.SetFloat(HazeBoost,Mathf.Clamp(RenderSettings.fogDensity/clearFog,1,6));
            if(Mathf.Abs(d-previousStation)<2) return;
            previousStation=d;
            bool back=Mathf.Repeat(d,2*route.Length)>route.Length;
            float row=Mathf.Clamp(route.Fold(d)/step,0,rows-1.001f);
            int i=(int)row,offset=bands*azimuths*4;
            float blend=row-i;
            for(int a=0;a<azimuths;a++)
            {
                int ray=back?(azimuths*3/2-a)%azimuths:a;
                int start=20+i*offset+ray*bands*4;
                int first=a*(bands+1);
                for(int b=0;b<bands;b++)
                {
                    int k=start+b*4,m=k+offset;
                    float angle=Mathf.Lerp(System.BitConverter.ToInt16(relief,k),System.BitConverter.ToInt16(relief,m),blend)/19000f;
                    int v=first+1+b;
                    vertices[v]=(bearings[a]*Mathf.Cos(angle)+Vector3.up*Mathf.Sin(angle))*depth[b];
                    float shade=.45f+Mathf.Lerp(relief[k+2],relief[m+2],blend)*.0036f;
                    Color c=Color.Lerp(palette[relief[k+3]],palette[relief[m+3]],blend)*shade;
                    c.a=haze[b];
                    colours[v]=c;
                }
                vertices[first]=bearings[a]*980-Vector3.up*480;
                colours[first]=colours[first+1];
            }
            mesh.vertices=vertices;
            mesh.colors=colours;
            mesh.bounds=new Bounds(Vector3.zero,Vector3.one*3000);
        }

        private void LateUpdate()
        {
            var camera = Camera.main;
            if (camera == null) return;
            var d = camera.transform.position.z;
            if(relief!=null){UpdateSanJuan(d);return;}
            // There and back: the return pass mirrors the outward one along the road (the
            // same side stays the same side), so ahead and behind swap.
            var back = Mathf.Repeat(d, 2f * route.Length) > route.Length;
            var f = Mathf.Clamp(route.Fold(d) / step, 0f, rows - 1.001f);
            var r = (int)f;
            var tr = f - r;
            var forward = RoadPath.Forward(d);
            var heading = Mathf.Atan2(forward.x, forward.z);
            var baseY = RoadPath.CenterY(d) + Eye;
            var linear = QualitySettings.activeColorSpace == ColorSpace.Linear;
            var columns = Columns;
            var bottomSin = Mathf.Sin(BottomAngle * Mathf.Deg2Rad);
            var bottomCos = Mathf.Cos(BottomAngle * Mathf.Deg2Rad);

            for (var b = 0; b < bands; b++)
            for (var c = 0; c < columns; c++)
            {
                var q = stepped ? c / 2 : c % azimuths;
                var baked = back ? ((azimuths / 2 - q) % azimuths + azimuths) % azimuths : q;
                var i0 = (r * bands + b) * azimuths + baked;
                var i1 = i0 + bands * azimuths;
                var angle = Mathf.Lerp(angles[i0], angles[i1], tr) * 0.01f * Mathf.Deg2Rad;
                var distance = Mathf.Lerp(distances[i0], distances[i1], tr) * 100f;
                var height = Mathf.Lerp(heights[i0], heights[i1], tr) * 16f;

                var yaw = heading + (q + (stepped ? (c % 2 == 0 ? -0.5f : 0.5f) : 0f)) * (2f * Mathf.PI / azimuths);
                var dir = new Vector3(Mathf.Sin(yaw), 0f, Mathf.Cos(yaw));
                var radius = Radii[b];
                var v = (b * columns + c) * 2;
                vertices[v] = dir * (radius * Mathf.Cos(angle)) + Vector3.up * (baseY + radius * Mathf.Sin(angle));
                vertices[v + 1] = dir * (radius * bottomCos) + Vector3.up * (baseY + radius * bottomSin);

                var ground = GroundColour(height);
                if (linear) ground = ground.linear;
                // The air between hides the ground more with distance.
                ground.a = 1f - Mathf.Exp(-distance / 14000f);
                colours[v] = ground;
                colours[v + 1] = new Color(ground.r * 0.7f, ground.g * 0.7f, ground.b * 0.7f, ground.a);
            }
            mesh.vertices = vertices;
            mesh.colors = colours;
            material.SetFloat(HazeBoost, Mathf.Clamp(RenderSettings.fogDensity / clearFog, 1f, 6f));
        }

        private void OnDestroy()
        {
            Destroy(mesh);
            Destroy(material);
        }

        /// Sea, the land's own colour, bare rock from treeline (rock to treeline + 400 m),
        /// snow from treeline + 650 m. A treeline above the highest peak leaves it all land.
        private Color GroundColour(float height)
        {
            var water = new Color(0.16f, 0.27f, 0.36f);
            var rock = new Color(0.36f, 0.37f, 0.38f);
            var snow = new Color(0.86f, 0.89f, 0.93f);
            if (height < 3f) return water;
            if (height < treeline + 600f) return Color.Lerp(land, rock, Mathf.InverseLerp(treeline, treeline + 400f, height));
            return Color.Lerp(rock, snow, Mathf.InverseLerp(treeline + 650f, treeline + 1000f, height));
        }
    }
}
