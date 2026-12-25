using System.Collections.Generic;
using UnityEngine;

namespace RoadRage.UnityRemake
{
    public sealed partial class RoadRageBootstrap
    {
        // Capture-only view behind the turning lane at the next junction.
        internal static void ServiceLampCamera(Transform camera,float d)
        {
            float origin=ServiceOrigin(d);
            int block=Mathf.CeilToInt((d-origin)/BlockLength);
            float junction=origin+block*BlockLength;
            int sign=TurnDirection(block,Mathf.FloorToInt((SignalClock-Delay(block))/CycleSeconds));
            if (sign==0) sign=1;
            float lane=CircuitActive ? (sign>0 ? 25.9f : 22.8f) : (sign>0 ? 23.7f : 20.55f);
            float hold=sign>0 ? CrossingOffset+6.1f : 9.5f-(CircuitActive ? 2.38f : 4.3f);
            float y=CircuitActive ? .72f : -.83f;
            camera.position=ServicePoint(junction-sign*(hold+9),lane+1.5f*sign,y+3.1f);
            camera.LookAt(ServicePoint(junction-sign*(hold-2),lane,y+1));
        }

        private sealed class ServiceLamps
        {
            public Renderer Brake, Left, Right, Head;
            public float Nose;
            public float BlinkOffset;
        }

        private readonly Dictionary<Transform,ServiceLamps> serviceLights = new();
        private readonly List<Mesh> lampMeshes = new();
        private Material brakeLens, indicatorLens;

        private Material ServiceLens(string key, Color emission)
        {
            var material = MakeMaterial(key, new Color(.09f,.014f,.003f), 0, .48f);
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", emission);
            return material;
        }

        // Slice the normalized car once per template. Intersect the horizontal
        // outlines with rays from inside the bumpers to follow rounded corners.
        private void FitServiceLamps(Transform model,string modelName,GameObject lifetime=null)
        {
            if (!TryGetCombinedBounds(model.gameObject, out var bounds)) return;
            float width = bounds.extents.x, length = bounds.extents.z, height = bounds.size.y;
            var sections = new List<(Vector3 a,Vector3 b)>[3];
            bool pickup=modelName.Contains("pickup");
            float rear = pickup ? .61f : height<1.6f ? .602f : .55f;
            float[] levels = { height*rear, height*.42f, height*(pickup ? .91f : .68f) };
            for (int i=0; i<3; i++) sections[i]=new List<(Vector3,Vector3)>();
            foreach (var filter in model.GetComponentsInChildren<MeshFilter>())
            {
                var mesh=filter.sharedMesh;
                if (!mesh || !mesh.isReadable || !filter.TryGetComponent<Renderer>(out var r) || !r.enabled) continue;
                var points=mesh.vertices;
                var indices=mesh.triangles;
                var matrix=model.worldToLocalMatrix*filter.transform.localToWorldMatrix;
                for (int i=0; i<points.Length; i++) points[i]=matrix.MultiplyPoint3x4(points[i]);
                for (int i=0; i<indices.Length; i+=3)
                {
                    var a=points[indices[i]];
                    var b=points[indices[i+1]];
                    var c=points[indices[i+2]];
                    for (int k=0; k<3; k++)
                    {
                        float y=levels[k];
                        bool low=a.y<y, mid=b.y<y, high=c.y<y;
                        if (low==mid && mid==high) continue;
                        Vector3 Cut(Vector3 p,Vector3 q) => Vector3.LerpUnclamped(p,q,(y-p.y)/(q.y-p.y));
                        sections[k].Add((low!=mid ? Cut(a,b) : Cut(a,c),mid!=high ? Cut(b,c) : Cut(a,c)));
                    }
                }
            }

            Vector3 Surface(int level,float angle)
            {
                int end=level==1 ? 1 : -1;
                var origin=new Vector3(0,levels[level],end*length*(level==2 ? 0 : .58f));
                var ray=new Vector3(width*Mathf.Sin(angle),0,end*length*.42f*Mathf.Cos(angle));
                float depth=0;
                foreach (var (a,b) in sections[level])
                {
                    var edge=b-a;
                    float det=ray.x*edge.z-ray.z*edge.x;
                    if (Mathf.Abs(det)<.000001f) continue;
                    var delta=a-origin;
                    float u=(delta.x*ray.z-delta.z*ray.x)/det;
                    if (u<-.0001f || u>1.0001f) continue;
                    depth=Mathf.Max(depth,(delta.x*edge.z-delta.z*edge.x)/det);
                }
                if (depth<=0) depth=Mathf.Min((length-Mathf.Abs(origin.z))/Mathf.Abs(ray.z), width/Mathf.Max(.001f,Mathf.Abs(ray.x)));
                return origin+ray*depth+ray.normalized*.04f;
            }

            var verts=new List<Vector3>();
            var faces=new List<int>();
            void Strip(int level,float from,float to,float thickness,float lift=0)
            {
                var up=Vector3.up*(thickness*.5f);
                // Wind rear lenses toward -Z, front lenses toward +Z.
                if (level==1 ? from<to : from>to) (from,to)=(to,from);
                for (int j=0;j<=8;j++)
                {
                    float angle=Mathf.Lerp(from,to,j/8f);
                    var p=Surface(level,angle)+Vector3.up*lift;
                    var h=up*(j==0 || j==8 ? .52f : 1);
                    int v=verts.Count;
                    verts.Add(p-h);
                    verts.Add(p+h);
                    if (j==0) continue;
                    faces.Add(v-2); faces.Add(v-1); faces.Add(v);
                    faces.Add(v); faces.Add(v-1); faces.Add(v+1);
                }
            }
            void Lens(string name,Material material)
            {
                var mesh=new Mesh {name=name};
                mesh.SetVertices(verts);
                mesh.SetTriangles(faces,0);
                mesh.RecalculateNormals();
                mesh.UploadMeshData(true);
                // Bridge clones share the prototype lenses until that span unloads.
                if(lifetime!=null) lifetime.AddComponent<OwnedMesh>().Mesh=mesh;
                else lampMeshes.Add(mesh);
                var obj=new GameObject(name);
                obj.transform.SetParent(model,false);
                obj.AddComponent<MeshFilter>().sharedMesh=mesh;
                var renderer=obj.AddComponent<MeshRenderer>();
                renderer.sharedMaterial=material;
                renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows=false;
                renderer.enabled=false;
                verts.Clear();
                faces.Clear();
            }
            float inner=pickup ? .615f : .43f;
            float outer=pickup ? .89f : .83f;
            for (int side=-1;side<=1;side+=2)
            {
                Strip(0,side*inner,side*outer,.057f,.036f);
                Strip(0,side*inner,side*outer,.041f,-.029f);
            }
            Strip(2,-.085f,.085f,.049f);
            Lens("Stop lenses",brakeLens);
            Strip(1,-.55f,-.29f,.11f);
            Strip(1,.29f,.55f,.11f);
            Lens("Low beams",materials["City headlamp"]);
            for (int side=-1;side<=1;side+=2)
            {
                Strip(0,side*(pickup ? .62f : .53f),side*.94f,.084f,-.116f);
                Strip(1,side*.54f,side*1.05f,.105f);
                Lens(side<0 ? "Left indicators" : "Right indicators",indicatorLens);
            }
        }

        private void LightCar(Transform car,bool braking,int turn)
        {
            if (!car.gameObject.activeSelf) return;
            if (!serviceLights.TryGetValue(car,out var lights))
            {
                var stop=car.Find("Stop lenses");
                if (!stop) return;
                lights=new ServiceLamps
                {
                    Brake=stop.GetComponent<Renderer>(),
                    Head=car.Find("Low beams").GetComponent<Renderer>(),
                    Nose=car.Find("Low beams").GetComponent<MeshFilter>().sharedMesh.bounds.max.z+.3f,
                    Left=car.Find("Left indicators").GetComponent<Renderer>(),
                    Right=car.Find("Right indicators").GetComponent<Renderer>(),
                    BlinkOffset=Mathf.Repeat(serviceLights.Count*.618034f,1f)
                };
                serviceLights.Add(car,lights);
            }
            bool pulse=turn!=0 && Mathf.Repeat(Time.time*1.48f+lights.BlinkOffset,1)<.53f;
            lights.Head.enabled=cityNight>.22f || cityRain || activeWeather==WeatherKind.Fog;
            if (lights.Head.enabled) litTraffic.Add(car);
            lights.Brake.enabled=braking;
            lights.Left.enabled=pulse && turn<0;
            lights.Right.enabled=pulse && turn>0;
        }
    }
}
