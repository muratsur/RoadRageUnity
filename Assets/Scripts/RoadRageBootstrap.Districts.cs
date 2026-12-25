using UnityEngine;

namespace RoadRage.UnityRemake
{
    public sealed partial class RoadRageBootstrap
    {
        private const int DetroitIndex=23, CamdenIndex=24, GrandIndex=25, BaltimoreIndex=26, ChicagoIndex=27, PhillyIndex=28;
        private static readonly string[] cityKeys={"detroit","camden","stlouis","baltimore","chicago","philly"};
        private static readonly RoadRoute[] cityRoutes=new RoadRoute[6];
        private static bool CityIndex(int i)=>i>=DetroitIndex && i<=PhillyIndex;
        private bool IsCityRun=>CityId>=0 && CityId<cityKeys.Length;
        internal static bool OnCityRun=>RoadPath.Route!=null && System.Array.IndexOf(cityRoutes,RoadPath.Route)>=0;

        internal bool AfterDark=>dayTime==DayTime.Dusk || dayTime==DayTime.Night;
        private static readonly string[] crews={"Foundry","Tideway","Arc Light","Copperline","South Loop","Volt"};
        private static readonly string[] streets={"8 MILE RD","BROADWAY","GRAND BLVD","EASTERN AVE","63RD ST","KENSINGTON AVE"};
        internal int CityId=>System.Array.IndexOf(Biomes,biomeName)-DetroitIndex;
        private sealed class Parcel
        {
            public float station,height;
            public Vector2[] outline;
        }
        private static readonly Parcel[][] lots=new Parcel[6][];
        private void CityBlocks(VillageMesh m,int id)
        {
            if(lots[id]==null)
            {
                var path=System.IO.Path.Combine(Application.streamingAssetsPath,"CityRoutes",cityKeys[id]+".lots");
                if(!System.IO.File.Exists(path)) return;
                using var reader=new System.IO.BinaryReader(System.IO.File.OpenRead(path));
                var list=new System.Collections.Generic.List<Parcel>();
                while(reader.BaseStream.Position<reader.BaseStream.Length)
                {
                    var lot=new Parcel{station=reader.ReadSingle(),height=reader.ReadSingle(),outline=new Vector2[reader.ReadByte()]};
                    for(int i=0;i<lot.outline.Length;i++) lot.outline[i]=new Vector2(reader.ReadSingle(),reader.ReadSingle());
                    list.Add(lot);
                }
                lots[id]=list.ToArray();
                Debug.Log($"RR_CITY_LOTS {cityKeys[id]} count={list.Count}");
            }
            var length=cityRoutes[id].Length;
            for(float start=Mathf.Floor(segStart/length)*length;start<segEnd;start+=length)
            foreach(var lot in lots[id])
            {
                float d=start+lot.station;
                if(d<segStart) continue;
                if(d>=segEnd) break;
                var ring=new Vector3[lot.outline.Length];
                var origin=RoadPath.Point(d,0,-2);
                var right=RoadPath.Right(d);
                var forward=RoadPath.Forward(d);
                for(int k=0;k<ring.Length;k++)
                    ring[k]=origin+right*lot.outline[k].x+forward*lot.outline[k].y;
                int hash=BlockHash((int)d,(int)lot.outline[0].x);
                var (key,tile)=FdrFacades[hash%3];
                m.Building("NY "+key,"NY Roof",ring,2+lot.height,tile,hash%12*.08f);
            }
        }

        // Use the same station grid for the cross streets, lamps, paint and traffic.
        private static float CityStopLine(float d,float direction)
        {
            float block=Mathf.Floor((d+60)/120);
            return block*120+direction*48;
        }

        private void BuildCityPavement()
        {
            var mesh=new VillageMesh();
            float w=RoadPath.HalfWidthAt(segStart);
            for(int side=-1;side<=1;side+=2)
            for(float d=segStart;d<segEnd;d+=2)
            {
                float end=Mathf.Min(segEnd,d+2);
                var junction=Mathf.Abs(Mathf.Repeat(d+1,120)-60)<8;
                Vector3 At(float z,float x,float y)=>RoadPath.Point(z,side*(w+x),y);
                void Strip(string mat,float a,float b,float y)=>
                    mesh.Face(mat,At(d,a,y),At(d,b,y),At(end,b,y),At(end,a,y));
                if(junction)
                {
                    Strip("NY Street",0,64,.018f);
                    if(Mathf.Repeat(d,120)==52)
                    {
                        for(int k=-7;k<=7;k++)
                        {
                            float mid=d+8+k;
                            mesh.Face("NY Stripe",At(mid-.22f,2,.035f),At(mid+.22f,2,.035f),At(mid+.22f,4,.035f),At(mid-.22f,4,.035f));
                        }
                    }
                    if(Mathf.Repeat(d,120)==60)
                        mesh.Face("City Ochre",At(d,5,.031f),At(d,64,.031f),At(d+.13f,64,.031f),At(d+.13f,5,.031f));
                    continue;
                }
                Strip("NY Street",0,2.8f,.019f);
                float gap=Mathf.Abs(Mathf.Repeat(d+1,120)-60);
                int seed=BlockHash(Mathf.FloorToInt(d/24),side+CityId*13);
                // The same two-metre samples as the asphalt keep paint on the grade.
                if(gap>11)
                {
                    Strip("City Ochre",.09f-w,.205f-w,.037f);
                    Strip("NY Stripe",-.38f,-.26f,.037f);
                    for(float lane=RoadPath.LaneWidth;lane<w-.3f;lane+=RoadPath.LaneWidth)
                        if(Mathf.Repeat(d,12)<4)
                            Strip("NY Stripe",lane-w-.072f,lane-w+.072f,.037f);
                    if(seed%3==0 && Mathf.Repeat(d,24)<8)
                    {
                        float left=-1.8f-(seed%5)*.26f;
                        Strip("City Repair",left,left+1.43f,.027f);
                        if(Mathf.Repeat(d,24)==2)
                            mesh.PavementPatch("D_patch_repair",d+1.6f,side*(w+left+.72f),.030f,2.4f,8.5f);
                    }
                    if(Mathf.Repeat(d,24)==6)
                    {
                        float x=side*(w-1.16f-seed%5*.49f);
                        mesh.PavementPatch("D_grime_patch",d,x,.032f,3.8f,6.5f);
                        mesh.PavementPatch("D_oil_stain",d+3,side*(w+1.24f),.033f,1.56f,2.21f);
                    }
                    if(gap==19)
                        for(float lane=2.25f;lane<w;lane+=4.5f)
                            mesh.PavementPatch("D_tyre_streak",d,side*lane,.031f,1.97f,12);
                    if(Mathf.Repeat(d,42)==0)
                    {
                        float x=-(seed%2==0?2.96f:5.83f);
                        Vector3 Lid(int i,float r,float y)=>At(d+1+r*Mathf.Cos(i*Mathf.PI/10),x+r*Mathf.Sin(i*Mathf.PI/10),y);
                        for(int i=0;i<20;i++)
                        {
                            mesh.Face(Iron,Lid(i,.46f,.031f),Lid(i+1,.46f,.031f),Lid(i+1,.39f,.031f),Lid(i,.39f,.031f));
                            mesh.Face("City Casting",Lid(i,.39f,.031f),Lid(i+1,.39f,.031f),Lid(i+1,0,.031f),Lid(i,0,.031f));
                        }
                        for(int j=-3;j<=3;j++)
                        {
                            float span=.32f-.014f*j*j;
                            mesh.Face(Iron,At(d+1-span,x+j*.093f,.035f),At(d+1+span,x+j*.093f,.035f),
                                At(d+1+span,x+j*.093f+.023f,.035f),At(d+1-span,x+j*.093f+.023f,.035f));
                        }
                    }
                }
                if(gap>13 && Mathf.Repeat(d,8)==0)
                    mesh.Face("NY Stripe",At(d,.1f,.035f),At(d,1,.035f),At(d+.094f,1,.035f),At(d+.094f,.1f,.035f));
                Strip("Bridge Stone",2.51f,2.8f,.025f);
                Strip("City Casting",2.43f,2.51f,.027f);
                if(Mathf.Repeat(d,30)==0)
                {
                    mesh.Face(Iron,At(d,2.15f,.033f),At(d,2.78f,.033f),At(d+.91f,2.78f,.033f),At(d+.91f,2.15f,.033f));
                    for(int j=0;j<9;j++)
                    {
                        float z=d+.05f+.097f*j;
                        mesh.Face(Metal,At(z,2.18f,.038f),At(z,2.76f,.038f),At(z+.036f,2.76f,.038f),At(z+.036f,2.18f,.038f));
                    }
                }

                Strip("Bridge Stone",2.8f,3.1f,.15f);
                Strip("NY Sidewalk",3.1f,11,.144f);
                mesh.Face("Bridge Stone",At(d,2.8f,.01f),At(end,2.8f,.01f),At(end,2.8f,.15f),At(d,2.8f,.15f));
            }
            mesh.Build(this);
        }

        private void ElevatedWay(VillageMesh m,bool chicago)
        {
            float offset=chicago?9.3f:0;
            string truss=chicago?"Park Teal":"Mosel Steel";
            for(float d=segStart;d<segEnd;d+=4)
            {
                float end=Mathf.Min(segEnd,d+4);
                Vector3 A(float x,float y)=>RoadPath.Point(d,x+offset,y);
                Vector3 B(float x,float y)=>RoadPath.Point(end,x+offset,y);
                bool support=Mathf.RoundToInt(d)%20==0 && Mathf.Abs(Mathf.Repeat(d,120)-60)>9;
                if(!chicago) m.Face(Iron,A(-3.82f,10.6f),B(-3.82f,10.6f),B(3.82f,10.6f),A(3.82f,10.6f));
                m.Beam(truss,A(-3.92f,10.27f),A(3.92f,10.27f),.14f);
                if(support) m.Beam(truss,A(-11.95f-offset,9.85f),A(11.95f-offset,9.85f),.34f);
                for(int side=-1;side<=1;side+=2)
                {
                    float x=side*(RoadPath.HalfWidthAt(d)+3.1f)-offset;
                    if(support)
                    {
                        m.Beam(truss,A(x,0),A(x,10),.245f);
                        for(int edge=-1;edge<=1;edge+=2)
                        {
                            m.Box(truss,A(x+edge*.225f,.55f),RoadPath.Right(d)*.04f,RoadPath.Forward(d)*.33f,9.33f);
                            m.Box("City Casting",A(x,edge==1?.76f:9.43f),RoadPath.Right(d)*.36f,RoadPath.Forward(d)*.38f,.16f);
                        }
                        m.Beam(truss,A(x,7.25f),A(x-side*3.7f,9.85f),.175f);
                        m.Box("Bridge Stone",A(x,0),RoadPath.Right(d)*.41f,RoadPath.Forward(d)*.42f,.78f);
                        m.Beam(truss,A(x,9.85f),A(3*side,9.85f),.34f);
                    }
                    m.Beam(truss,A(side*3.65f,10.47f),B(side*3.65f,10.47f),.27f);
                    m.Beam(truss,A(side*3.65f,11.83f),B(side*3.65f,11.83f),.05f);
                    m.Beam(truss,A(side*3.65f,11),A(side*3.65f,11.83f),.05f);
                    m.Beam(Metal,A(0,10.5f),B(side*3.65f,10.5f),.085f);
                    for(int j=-1;j<=1;j+=2)
                    {
                        float rail=side*1.79f+j*.72f;
                        m.Beam(Metal,A(rail,10.8f),B(rail,10.8f),.125f);
                    }
                }
            }
        }

        private void StartCityLife(Transform root,float start)
        {
            AddResponseTraffic(root,start);
            var movement=root.gameObject.AddComponent<CityMovement>();
            movement.world=this;
            movement.test=HasCommandLineFlag("-nosave") && HasCommandLineFlag("-citycheck");
            if(CityId<4) return;
            movement.station=start+132;
            for(int i=0;i<4;i++)
            {
                var coach=new GameObject("Rapid transit "+i).transform;
                coach.SetParent(root,false);
                movement.cars[i]=coach;
                void Part(string mat,float x,float y,float z,float w,float h,float l)=>
                    FleetPart(coach,materials[mat],new Vector3(x,y,z),new Vector3(w,h,l));
                Part("Bridge Stone",0,1.83f,0,2.88f,2.69f,13.6f);
                Part("Mosel Steel",0,3.2f,0,2.72f,.26f,13.48f);
                Part("City Concrete",0,3.43f,-1,1.93f,.26f,5);
                Part(Iron,0,.38f,0,2.12f,.63f,11);
                for(int s=-1;s<=1;s+=2)
                {
                    Part(CityId==4?"Park Teal":"Lift enamel",s*1.45f,1.26f,0,.04f,.32f,13.6f);
                    Part("Bay shade",0,2.18f,s*6.81f,2.6f,1.22f,.05f);
                    for(int k=-4;k<=4;k++)
                    {
                        bool door=Mathf.Abs(k)==3;
                        if(door) Part(Metal,s*1.48f,1.71f,k*1.45f,.055f,2.36f,1.42f);
                        Part((k+i)%4==0?Lit:"Bay shade",s*1.52f,2.21f,k*1.45f,.04f,1.07f,1.17f);
                        if(door) Part(Iron,s*1.56f,1.71f,k*1.45f,.04f,2.36f,.046f);
                    }
                    Part(i==0?Lit:"Park Neon",s,1.22f,i==0?6.84f:-6.84f,.26f,.22f,.08f);
                }
            }
            Debug.Log("RR_CITY_RAIL "+cityKeys[CityId]);
        }

        private sealed class CityMovement:MonoBehaviour
        {
            internal RoadRageBootstrap world;
            internal readonly Transform[] cars=new Transform[4];
            internal float station;
            internal bool test;
            Transform heli,rotor,tail,beam;
            void Aircraft()
            {
                heli=new GameObject("Air patrol").transform;
                heli.SetParent(transform,false);
                Transform Part(Transform parent,PrimitiveType type,Material mat,Vector3 p,Vector3 size)
                {
                    var o=GameObject.CreatePrimitive(type);
                    var col=o.GetComponent<Collider>();
                    col.enabled=false;
                    Destroy(col);
                    o.transform.SetParent(parent,false);
                    o.transform.localPosition=p;
                    o.transform.localScale=size;
                    o.GetComponent<Renderer>().sharedMaterial=mat;
                    return o.transform;
                }
                var dark=world.materials[Iron];
                var paint=world.materials["Bridge Stone"];
                Transform Oval(Material mat,float x,float y,float z,float a,float b,float c)=>
                    Part(heli,PrimitiveType.Sphere,mat,new Vector3(x,y,z),new Vector3(a,b,c));
                Oval(paint,0,0,0,2.5f,2.23f,5.68f);
                Oval(world.CabGlass(),0,.14f,1.14f,2.44f,1.76f,3.75f);
                Oval(dark,0,.95f,-.67f,1.61f,.95f,2.95f);
                Oval(paint,0,.37f,-4.18f,.55f,.62f,6.97f).localRotation=Quaternion.Euler(8,0,0);
                Oval(dark,0,1.2f,-7,.2f,2.19f,.97f);
                for(int s=-1;s<=1;s+=2)
                {
                    Oval(s==1?world.Beacon(true):world.Beacon(false),s*1.17f,0,-.6f,.23f,.21f,.21f);
                    Oval(dark,s,-1.42f,0,.12f,.13f,4.6f);
                    for(int j=-1;j<=1;j+=2) Oval(dark,s*.91f,-1,j,.11f,1.14f,.14f);
                }
                rotor=Oval(dark,0,1.6f,0,.25f,.66f,.25f);
                tail=Oval(dark,.16f,1.17f,-7,.37f,.24f,.24f);
                // Unscaled rotor hubs keep blade lengths in metres.
                foreach(var hub in new[]{rotor,tail})
                {
                    bool main=hub==rotor;
                    var pivot=new GameObject("Rotor").transform;
                    pivot.SetParent(heli,false);
                    pivot.localPosition=hub.localPosition;
                    if(main) rotor=pivot; else tail=pivot;
                    for(int j=0;j<2;j++)
                        Part(pivot,PrimitiveType.Cube,dark,Vector3.zero,main?new Vector3(11,.066f,.22f):new Vector3(.06f,.13f,2))
                            .localRotation=main?Quaternion.Euler(0,j*90,0):Quaternion.Euler(j*90,0,0);
                }
                beam=new GameObject("Tracking spotlight").transform;
                beam.SetParent(heli,false);
                beam.localPosition=new Vector3(0,-1,1.6f);
                var light=beam.gameObject.AddComponent<Light>();
                light.type=LightType.Spot; light.range=110; light.spotAngle=17; light.intensity=3500;
                light.color=new Color(.88f,.94f,1);
                Debug.Log("RR_CITY_AIR patrol");
            }
            void Update()
            {
                if(!OnCityRun || Time.deltaTime<=0) return;
                float d=TrafficCarController.PlayerDistance,t=Time.time;
                if(cars[0])
                {
                    station-=17*Time.deltaTime;
                    if(station<d-130 || station>d+700) station=d+565;
                    for(int i=0;i<cars.Length;i++)
                    {
                        float a=station+14*i;
                        cars[i].SetPositionAndRotation(RoadPath.Point(a,world.CityId==4?7.51f:-1.79f,10.95f),RoadPath.Rotation(a)*Quaternion.Euler(0,180,0));
                    }
                }
                var police=RoadRagePolicePursuitDirector.Instance;
                if(test && police && t>1){test=false;police.AddHeat(1);police.AddHeat(1);}
                bool active=police && police.HeatLevel>=2 && !GameState.RunOver;
                if(heli) heli.gameObject.SetActive(active);
                if(!active) return;
                if(!heli) Aircraft();
                var aPos=RoadPath.Point(d+56+16*Mathf.Cos(t*.33f),10*Mathf.Sin(t*.37f),26+2*Mathf.Sin(t));
                var target=world.car.position;
                heli.SetPositionAndRotation(aPos,Quaternion.LookRotation(Vector3.ProjectOnPlane(target-aPos,Vector3.up))*Quaternion.Euler(7,0,8*Mathf.Sin(t*.37f)));
                rotor.Rotate(0,1150*Time.deltaTime,0);
                tail.Rotate(1900*Time.deltaTime,0,0);
                beam.LookAt(target);
            }
        }

        // Match the detailed FBX material slots, whose UVs differ from the simplified skyline atlases.
        private bool StreetBuilding(Vector3 curb,Vector3 outward,int seed,float width)
        {
            if(!RichDetailBudget) return false;
            string id=(seed%4) switch {0=>"00004",1=>"00274",2=>"00275",_=>"00276"};
            var prefab=Resources.Load<GameObject>("Buildings/USA_VRBN/Building_"+id+"_LOD_0");
            if(!prefab) return false;
            var go=Adopt(Instantiate(prefab));
            go.name="CitySample masonry "+id;
            var importRotation=Quaternion.Euler(0,90,0)*prefab.transform.localRotation;
            go.transform.SetPositionAndRotation(Vector3.zero,importRotation);
            foreach(var r in go.GetComponentsInChildren<MeshRenderer>())
            {
                if(r.name=="decals"){r.enabled=false;continue;}
                var slots=r.sharedMaterials;
                for(int i=0;i<slots.Length;i++)
                {
                    string label=slots[i]?slots[i].name.ToLowerInvariant():"";
                    string finish=label.Contains("interior") || r.name=="transparent"?
                        (AfterDark && (seed+i)%3==1?"Park Interior":"Bay shade"):
                        label.Contains("roof")?(seed%2==0?"City Brick":"NY Roof"):
                        label.Contains("metal") || label.Contains("atlas")?"City Casting":
                        label.Contains("stone")?"Bridge Stone":label.Contains("trim")?"NY Cornice":
                        seed%3==0?"City Sandstone":seed%3==1?"City Brick":"City Limestone";
                    slots[i]=materials[finish];
                }
                r.sharedMaterials=slots;
                r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.On;
            }
            if(!TryGetCombinedBounds(go,out var box) || box.size.x<.01f || box.size.y<.01f)
            { Destroy(go);return false; }
            float scale=Mathf.Min(width/box.size.x,14f/box.size.z,21/box.size.y);
            var rot=Quaternion.LookRotation(-outward);
            go.transform.localScale*=scale;
            go.transform.SetPositionAndRotation(curb-rot*new Vector3(box.center.x,box.min.y,box.max.z)*scale,rot*importRotation);
            if(!streetBuildingLogged)
            {
                Debug.Log($"RR_MASONRY {id} height={box.size.y*scale:F1} width={box.size.x*scale:F1}");
                streetBuildingLogged=true;
            }
            return true;
        }
        private bool streetBuildingLogged;
        private readonly System.Collections.Generic.List<(MeshRenderer renderer,float gloss,bool packed)> cityPanels=new();
        private MaterialPropertyBlock paintBlock;

        private void RegisterCityPaint(GameObject model,string kind)
        {
            if(!IsCityRun || !ReflectionsEnabled) return;
            // Packed maps multiply smoothness by the source alpha. Muted sedan and
            // pickup maps need more gain than convertibles and the player truck.
            float gain=kind.StartsWith("car_sedan") || kind.StartsWith("car_pickup")?1.32f:
                kind.StartsWith("car_hatch") || kind.StartsWith("car_suv")?1.19f:
                kind=="hero" || kind.Contains("convertible")?1f:1.1f;
            foreach(var panel in model.GetComponentsInChildren<MeshRenderer>())
            {
                var mat=panel.sharedMaterial;
                if(!mat || !mat.HasProperty("_Smoothness")) continue;
                bool packed=mat.HasProperty("_MetallicGlossMap") && mat.GetTexture("_MetallicGlossMap");
                cityPanels.Add((panel,packed?gain:.55f,packed));
                FinishPanel(panel,packed?gain:.55f,packed);
            }
            if(cityPanels.Count>320) cityPanels.RemoveAll(p=>!p.renderer);
        }

        private void FinishPanel(MeshRenderer panel,float gloss,bool packed)
        {
            bool wet=activeWeather==WeatherKind.Rain || activeWeather==WeatherKind.Storm;
            paintBlock??=new MaterialPropertyBlock();
            panel.GetPropertyBlock(paintBlock);
            paintBlock.SetFloat("_Smoothness",gloss+(wet?(packed?.08f:.16f):0));
            if(!packed) paintBlock.SetFloat("_Metallic",.15f);
            panel.SetPropertyBlock(paintBlock);
        }

        private void RefreshCityPaint()
        {
            if(!IsCityRun || !ReflectionsEnabled) return;
            cityPanels.RemoveAll(p=>!p.renderer);
            foreach(var entry in cityPanels) FinishPanel(entry.renderer,entry.gloss,entry.packed);
            Debug.Log($"RR_CITY_PAINT panels={cityPanels.Count} weather={activeWeather}");
        }

        private void CityBackdrop(VillageMesh mesh,int zone)
        {
            // Low brick podiums, setbacks and mechanical penthouses beyond the mapped blocks.
            bool industrial=zone==DetroitIndex || zone==CamdenIndex || zone==BaltimoreIndex;
            for(float d=SegBegin(0,80);d<segEnd;d+=80)
            for(int side=-1;side<=1;side+=2)
            {
                int seed=BlockHash(Mathf.RoundToInt(d/80),zone*19+side);
                var n=RoadPath.Right(d)*side;
                var f=RoadPath.Forward(d);
                var center=RoadPath.Point(d,side*(212+seed%90),-6);
                Vector3 P(float x,float z,float h)=>center+n*x+f*z+Vector3.up*h;
                float height=industrial?17+seed%26:26+seed%43;
                float frontage=14+seed%17;
                void Stack(float foot,float top,float span,float depth,int index)
                {
                    var (key,tile)=FdrFacades[index];
                    mesh.Building("NY "+key,"NY Roof",new[]{P(-depth,-span,foot),P(-depth,span,foot),
                        P(depth,span,foot),P(depth,-span,foot)},top-foot,tile,(seed%8)*.125f);
                    mesh.Box("NY Cornice",P(0,0,top-.5f),n*(depth+.32f),f*(span+.32f),.61f);
                }
                Stack(0,height,frontage,17,seed%3);
                if(!industrial && seed%3==1)
                {
                    Stack(height,height+24,frontage*.78f,14,3+seed%2);
                    height+=24;
                }
                mesh.Box("City Concrete",P(0,0,height),n*6,f*7,4.6f);
                if(seed%4==0)
                {
                    mesh.Beam(Metal,P(0,0,height),P(0,0,height+17),.24f);
                    mesh.Beam(Metal,P(-5,0,height),P(0,0,height+13),.12f);
                }
                if(industrial && seed%4==1)
                    for(int j=-1;j<=1;j++)
                    {
                        var origin=P(4,j*7,height);
                        for(int k=0;k<8;k++)
                        {
                            Vector3 Edge(int i,float h)=>origin+(n*Mathf.Cos(i*Mathf.PI/4)+f*Mathf.Sin(i*Mathf.PI/4))*(2.24f-h*.022f)+Vector3.up*h;
                            for(int band=0;band<5;band++)
                                mesh.Face(band%2==0?"City Brick":"Bridge Stone",Edge(k,band*7),Edge(k+1,band*7),Edge(k+1,band*7+7),Edge(k,band*7+7));
                        }
                    }
            }
        }

        private void BuildCityRun(int zone)
        {
            bool motor=zone==DetroitIndex,port=zone==CamdenIndex || zone==BaltimoreIndex;
            string road=streets[zone-DetroitIndex];
            float w=RoadPath.HalfWidthAt(segStart);
            var m=new VillageMesh();
            var u=Vector3.up;
            CityBlocks(m,zone-DetroitIndex);
            CityBackdrop(m,zone);
            if(zone==ChicagoIndex || zone==PhillyIndex) ElevatedWay(m,zone==ChicagoIndex);
            for(float d=SegBegin(60,120);d<segEnd;d+=120)
            {
                var n=RoadPath.Right(d);
                var f=RoadPath.Forward(d);
                for(int side=-1;side<=1;side+=2)
                {
                    // Return sidewalks and secondary facades give the cross street a visible destination.
                    Vector3 Cross(float x,float y,float z)=>RoadPath.Point(d+z,side*(w+x),y);
                    for(int bank=-1;bank<=1;bank+=2)
                    {
                        m.Face("NY Sidewalk",Cross(7,.141f,bank*8),Cross(58,.141f,bank*8),Cross(58,.141f,bank*10.3f),Cross(7,.141f,bank*10.3f));
                        m.Face("Bridge Stone",Cross(7,.013f,bank*8),Cross(58,.013f,bank*8),Cross(58,.141f,bank*8),Cross(7,.141f,bank*8));
                        int seed=BlockHash((int)d+bank,zone+side*9);
                        if(port && side==1)
                        {
                            for(int a=0;a<3;a++)
                                m.Box(a==1?"Park Navy":"Park Wine",Cross(29+10*a,-.32f,bank*12),n*4.8f,f*1.38f,3.38f);
                        }
                        else
                        {
                            var ring=new[]{Cross(27,-1,bank*10.5f),Cross(53,-1,bank*10.5f),Cross(53,-1,bank*17),Cross(27,-1,bank*17)};
                            m.Building("NY "+FdrFacades[seed%3].Key,"NY Roof",ring,9+seed%10,17,seed%8*.125f);
                        }
                        m.StreetLamp(Cross(16,.14f,bank*8.62f),-f*bank);
                        if(RichDetailBudget && bank==1) DisplayVehicle(Cross(17,.036f,6.44f),-n,seed);
                    }
                    var pole=RoadPath.Point(d+side*8.5f,side*(w+3.36f));
                    var arm=pole+u*7.22f;
                    m.Beam(Metal,pole,arm,.106f);
                    m.Beam(Metal,arm,arm-n*side*(w+2.4f),.088f);
                    m.Beam(Metal,arm-u*1.22f,arm-n*side*3.6f,.047f);
                    var panel=arm-n*side*2.6f+u*.51f;
                    m.Box("Park Teal",panel-u*.38f,n*2.12f,f*.072f,.76f);
                    m.Box("CS Bus White",panel-u*.338f,n*2.06f,f*.076f,.045f);
                    m.Box("CS Bus White",panel+u*.298f,n*2.06f,f*.076f,.045f);
                    m.Box("City Casting",pole,n*.24f,f*.24f,.72f);
                    m.Box(Metal,pole+u*.66f,n*.16f,f*.16f,.25f);
                    Lettering(road,panel-f*.084f,-f,.43f,3.86f);
                    for(int i=0;i<2;i++)
                    {
                        var head=arm-n*side*(w*(.28f+.48f*i)+3.36f)-u*1.23f;
                        m.Box("Yellow Paint",head,n*.235f,f*.175f,1.25f);
                        m.Box(Iron,head+u*.03f-f*side*.165f,n*.198f,f*.04f,1.18f);
                        for(int lens=0;lens<3;lens++)
                            m.Box(Iron,head+u*(.377f+lens*.39f)-f*side*.30f,n*.197f,f*.13f,.035f);
                        var signal=Adopt(new GameObject("CitySample signal")).AddComponent<AvenueSignal>();
                        signal.transform.SetPositionAndRotation(head-f*side*.218f,Quaternion.LookRotation(f*side));
                        signal.Setup(materials["Park Neon"],materials[Lit],materials["Park Cross"],materials[Iron]);
                    }
                    for(int i=0;i<w*2-1;i++)
                        m.Box("NY Stripe",RoadPath.Point(d-side*9.45f,i-w+1,.042f),n*.22f,f*.98f,.008f);
                    m.Box("NY Stripe",RoadPath.Point(d-side*11,side*w*.5f,.044f),n*(w*.49f),f*.14f,.009f);
                }
            }
            for(float d=SegBegin(0,20);d<segEnd;d+=20)
            for(int side=-1;side<=1;side+=2)
            {
                int block=Mathf.RoundToInt(d/20);
                if(Mathf.Abs(block%6)==3) continue;
                int h=BlockHash(block,zone*37+side)%10000;
                var n=RoadPath.Right(d)*side;
                var f=RoadPath.Forward(d);
                Vector3 P(float x,float y,float z=0)=>RoadPath.Point(d,side*(w+x),.15f+y)+f*z;
                void B(string mat,float x,float y,float z,float width,float height,float length)=>
                    m.Box(mat,P(x,y,z),n*(width*.5f),f*(length*.5f),height);
                void Wall(int type,float x,float z,float width,float depth,float high,float baseY=-.7f)
                {
                    var (key,tile)=FdrFacades[type];
                    Vector3 Corner(float offset,float sign)=>P(x+offset,baseY,z+sign*width*.5f);
                    var ring=new[]{Corner(0,-1),Corner(0,1),Corner(depth,1),Corner(depth,-1)};
                    if((h%3!=1 || zone==BaltimoreIndex) && parkStone.Count>0)
                    {
                        var pool=high>=17 && h%3==2 && parkGlass.Count>0?parkGlass:parkStone;
                        // Adjacent addresses cycle through different sets of bays, including attached houses.
                        int address=block*3+Mathf.RoundToInt(z/6.13f);
                        int offset=BlockHash(Mathf.FloorToInt(block/6f),zone+side)%pool.Count;
                        var photo=pool[((address+offset)%pool.Count+pool.Count)%pool.Count];
                        m.Building(photo.Material,"NY Roof",ring,high-baseY,tile,h%8*.125f,photo.Grid,photo.Bay,3.17f);
                    }
                    else m.Building("NY "+key,"NY Roof",ring,high-baseY,tile,h%8*.125f,new Vector2(6,6),2.45f,3.27f);
                    B("NY Cornice",x+depth*.5f,high-.17f,z,depth+.34f,.37f,width+.4f);
                    if(h%3!=0) B("NY Roof",x+depth*.42f,high,z+1,3,.91f,2.2f);
                    if(x>20) return;
                    B("City Casting",x-.14f,high-.43f,z,.35f,.19f,width+.15f);
                    B("NY Cornice",x-.18f,high-.66f,z,.24f,.11f,width+.16f);
                    for(int edge=-1;edge<=1;edge+=2)
                    {
                        float at=z+edge*(width*.5f-.21f);
                        B("Bridge Stone",x-.035f,0,at,.18f,high-.43f,.36f);
                        if(edge==1) B("City Casting",x-.172f,.17f,at,.1f,high-.63f,.1f);
                    }
                    if(width>10)
                    {
                        B("Bridge Stone",x-.22f,4.34f,z,.73f,.24f,width);
                        for(int j=-3;j<=3;j++)
                            B("NY Cornice",x-.19f,high-.94f,z+j*width*.14f,.39f,.33f,.31f);
                        if(h%2==1)
                        {
                            B(Metal,x-.45f,5.26f,z-4,.89f,.59f,1.22f);
                            for(int v=0;v<5;v++) B(Iron,x-.902f,5.33f+v*.096f,z-4,.029f,.05f,.99f);
                        }
                    }
                }
                if((block+side*2)%2==0)
                {
                    var foot=P(3.15f,0,-6);
                    m.StreetLamp(foot,-n);
                    m.Beam("Mosel Steel",foot+u*6.82f,foot+u*8-n*1.51f,.045f);
                    B("City Casting",3.15f,0,-6,.33f,.52f,.33f);
                    if((block+side)%4==1)
                    {
                        string flag=zone switch { DetroitIndex=>"8 MILE", CamdenIndex=>"CAMDEN", GrandIndex=>"GRAND",
                            ChicagoIndex=>"63RD", PhillyIndex=>"K & A", _=>"EAST" };
                        B(side==1?"Park Navy":"Park Wine",3.71f,3.8f,-6,.96f,1.72f,.07f);
                        for(int j=0;j<2;j++) B(Metal,3.69f,3.79f+j*1.71f,-6,1.14f,.05f,.11f);
                        B(Gold,3.71f,4.08f,-6,.91f,.064f,.08f);
                        Lettering(flag,P(3.71f,4.77f,-6.05f),-f,.23f,.89f);
                    }
                    CreateLocalLight(foot-n*2.03f+u*7.89f,new Color(1,.76f,.49f),AfterDark?126:7,16);
                }
                // Keep the pedestrian through path free between the curb furniture and shops.
                int lotSeed=BlockHash(block,side*17+zone);
                if(RichDetailBudget)
                {
                    m.PavementPatch("Street contact",d,side*(w+9.36f),.159f,4.1f,21.6f);
                    m.PavementPatch("Street contact",d,side*(w+2.87f),.029f,.99f,24);
                    if(block%2==0)
                        m.PavementPatch("Street contact",d-6,side*(w+3.27f),.158f,1.6f,1.85f);
                }
                bool canopy=(h%4==0 || !motor && h%3==1 || lotSeed%5==2) && !(port && h%3!=0 && lotSeed%2==1);
                if(canopy)
                {
                    float z=lotSeed%2==0?4.3f:-3.2f;
                    B("City Casting",5.8f,0,z,1.46f,.033f,1.62f);
                    for(int k=-5;k<=5;k++)
                        B(Iron,5.8f,.034f,z+k*.13f,1.39f,.012f,.049f);
                    m.PavementPatch("Street contact",d+z,side*(w+5.8f),.162f,2.71f,2.86f);
                    PlantQuayTree(chunkRoot,P(5.8f,.04f,z),5.45f+lotSeed%4*.71f,h);
                }
                if(RichDetailBudget && h%5<3 && !(port && block%4==1))
                {
                    float park=d+(lotSeed%7-3)*.68f;
                    if(DisplayVehicle(RoadPath.Point(park,side*(w+1.36f),.022f),RoadPath.ForwardPitched(park)*side,h,port && h%2==0))
                        m.PavementPatch("Street contact",park,side*(w+1.36f),.034f,3.01f,6.16f);
                }
                if(lotSeed%3==0)
                {
                    // Hydrant with side caps and bonnet, clear of the corner ramps.
                    B("City Casting",3.53f,0,2,.4f,.09f,.4f);
                    m.Beam("Lift enamel",P(3.53f,.08f,2),P(3.53f,.76f,2),.146f);
                    m.Beam("Lift enamel",P(3.53f,.49f,1.74f),P(3.53f,.49f,2.26f),.1f);
                    B("Lift enamel",3.53f,.71f,2,.36f,.1f,.36f);
                    B(Metal,3.53f,.81f,2,.14f,.09f,.14f);
                }
                else if(lotSeed%3==1)
                {
                    B("Park Teal",3.48f,0,-1,.63f,.88f,.68f);
                    B(Iron,3.48f,.89f,-1,.69f,.08f,.74f);
                    B("Park Teal",3.48f,.97f,-1,.58f,.08f,.61f);
                    for(int j=-2;j<=2;j++) B(Iron,3.16f,.06f,-1+j*.12f,.024f,.78f,.035f);
                }
                if(lotSeed%4==0)
                {
                    m.Beam(Metal,P(3.32f,0,-3),P(3.32f,2.84f,-3),.033f);
                    B("CS Bus White",3.32f,2.25f,-3,.56f,.68f,.05f);
                    B("Park Teal",3.32f,2.72f,-3,.57f,.2f,.064f);
                    Lettering("2 HR",P(3.32f,2.51f,-3.034f),-f,.143f,.46f);
                }
                if((motor || port || zone==GrandIndex) && side==(port?-1:1) && Mathf.Repeat(block,2)==0)
                {
                    // Span adjacent poles at fixed stations, even over chunk boundaries.
                    Vector3 Pole(float station,float x,float y)=>RoadPath.Point(station,side*(w+5.22f+x),y);
                    m.Beam("Park Walnut",Pole(d,0,0),Pole(d,0,11.68f),.116f);
                    m.Beam("Park Walnut",Pole(d,-1.36f,11.22f),Pole(d,1.36f,11.22f),.095f);
                    if(lotSeed%3==1)
                    {
                        B(Metal,5.6f,8.55f,0,.58f,.94f,.62f);
                        B("City Casting",5.6f,9.48f,0,.67f,.073f,.68f);
                    }
                    for(int j=-1;j<=2;j++)
                    {
                        float x=j==2?-.23f:j*1.12f,top=j==2?8.35f:11.58f;
                        if(j!=2) m.Beam(Metal,Pole(d,x,11.24f),Pole(d,x,top),.063f);
                        Vector3 Wire(float t)=>Vector3.Lerp(Pole(d,x,top),Pole(d+40,x,top),t)-u*(j==2?5.1f:3.35f)*t*(1-t);
                        for(int k=0;k<8;k++) m.Beam(Iron,Wire(k/8f),Wire((k+1)/8f),j==2?.035f:.017f);
                    }
                }
                if(Mathf.Abs(block%6)!=2 && Mathf.Abs(block%6)!=4 && h%3!=0 && !(port && side==1) && !(motor && side==1 && block%18==2)) Wall(motor?2:port?0:1,34+h%9,0,18,16,motor?8+h%8:port?10+h%13:18+h%27);
                // Each corridor has its own distant silhouette and street-level frontage.
                int parcel=((block%18)+18)%18;
                if(motor && side==1 && parcel==2)
                {
                    for(int a=-1;a<=1;a+=2)
                    for(int b=-1;b<=1;b+=2)
                    {
                        m.Beam("Mosel Steel",P(28+a*4,-1,b*4),P(28+a*3,18,b*3),.21f);
                        m.Beam(Metal,P(28+a*3.8f,3,b*3.8f),P(28+a*3,17,-b*3),.075f);
                        m.Beam(Metal,P(28+a*3.8f,3,b*3.8f),P(28-a*3,17,b*3),.075f);
                    }
                    Vector3 Drum(int i,float height,float radius)
                    {
                        var angle=i*Mathf.PI/12;
                        return P(28+radius*Mathf.Cos(angle),height,radius*Mathf.Sin(angle));
                    }
                    for(int i=0;i<24;i++)
                    {
                        void Band(string key,float low,float hi,float r1,float r2)=>
                            m.Face(key,Drum(i,low,r1),Drum(i+1,low,r1),Drum(i+1,hi,r2),Drum(i,hi,r2));
                        Band("Lamp enamel",14,18,.63f,5);
                        Band("Bridge Stone",18,24,5,5);
                        Band("Lift enamel",21.5f,22.6f,5.04f,5.04f);
                        Band("Mosel Steel",24,25.73f,5.24f,.24f);
                        m.Beam(Metal,Drum(i,18,5.12f),Drum(i+1,18,5.12f),.095f);
                    }
                    Lettering("8 MILE",P(28,20,-5.12f),-f,1.62f,7);
                }
                if(port && side==1 && (parcel==1 || parcel==7))
                {
                    for(int a=-1;a<=1;a+=2)
                    for(int b=-1;b<=1;b+=2)
                        m.Beam("Lift enamel",P(36+a*7,-2,b*7),P(36+a*4,21,b*4),.56f);
                    B("Lift enamel",33,20,0,32,1.75f,10);
                    B("Bridge Stone",27,17.55f,0,4,2.5f,4.8f);
                    B("Bay shade",26.9f,18,0,4.22f,1.4f,4.94f);
                    for(int a=-1;a<=1;a+=2)
                    {
                        m.Beam("Lift enamel",P(33,21,a*4.2f),P(36,31,a*4.2f),.28f);
                        m.Beam(Iron,P(36,31,a*4.2f),P(17,21.7f,a*4.2f),.087f);
                        m.Beam(Iron,P(36,31,a*4.2f),P(48,21.7f,a*4.2f),.087f);
                    }
                    for(int j=0;j<4;j++) B(j%2==0?"Park Teal":"Lift enamel",26+j*2.9f,-.3f,0,2.7f,2.9f+j%2*2.8f,11.7f);
                }
                // A deep industrial frontage with steel sash windows and north-light roof bays.
                bool works=motor || zone==ChicagoIndex || zone==CamdenIndex;
                if(works && (lotSeed%8==3 || block==2 && side==-1) && !(motor && side==1 && parcel==2))
                {
                    float eave=7.6f+h%3;
                    string brick=h%2==0?"City Brick":"City Sandstone";
                    B(brick,16.6f,-.62f,0,14.6f,eave+.62f,18.84f);
                    B("Bridge Stone",9.22f,0,0,.34f,.85f,18.88f);
                    for(int j=-2;j<=2;j++)
                    {
                        float a=j*3.61f;
                        B("City Casting",9.14f,.91f,a,.21f,3.53f,3.12f);
                        m.Face("Park Glass",P(9,.98f,a-1.46f),P(9,.98f,a+1.46f),P(9,4.28f,a+1.46f),P(9,4.28f,a-1.46f));
                        for(int k=-1;k<=1;k++)
                        {
                            B(Metal,8.92f,.97f,a+k*.73f,.083f,3.32f,.047f);
                            B(Metal,8.92f,2.6f+k*.82f,a,.083f,.047f,2.97f);
                        }
                        B("NY Cornice",9.02f,.81f,a,.56f,.15f,3.24f);
                        B(brick,9.07f,.24f,a-1.8f,.54f,eave,.34f);
                    }
                    B("City Casting",8.98f,4.63f,0,1.68f,.24f,18.86f);
                    B("NY Roof",16.64f,eave,0,14.98f,.24f,19);
                    string trade=motor?"AXLE & DIE":zone==ChicagoIndex?"STEEL WORKS":"MARINE SUPPLY";
                    Lettering(trade,P(9.21f,6.17f),-n,1.16f,15.3f);
                    for(int j=0;j<3;j++)
                    {
                        float z=j*6.2f-9.3f;
                        var a=P(9.32f,eave+.2f,z);
                        var b=P(9.32f,eave+2.74f,z+1.18f);
                        var c=P(9.32f,eave+.2f,z+6.2f);
                        m.Face("Bay shade",a,b,b+n*14,a+n*14);
                        m.Face("NY Roof",b,c,c+n*14,b+n*14);
                        m.Face(brick,a,b,c,c);
                        m.Face(brick,a+n*14,b+n*14,c+n*14,c+n*14);
                        m.Beam(Metal,b,c,.095f);
                        for(int k=0;k<=7;k++) m.Beam(Metal,a+n*k*2,b+n*k*2,.053f);
                    }
                    B(Iron,8.76f,0,6.88f,.21f,3.31f,1.73f);
                    B("Park Navy",8.62f,.07f,6.88f,.12f,3.13f,1.46f);
                    B(Gold,8.54f,1.23f,6.4f,.09f,.25f,.069f);
                    continue;
                }
                if(!motor && !(zone==GrandIndex && side==1 && parcel==1) &&
                   ((lotSeed%7==0 && parcel%6!=3 && block!=1 && side==(block%2==0?1:-1)) || block==1 && side==-1 && zone!=PhillyIndex && zone!=CamdenIndex) &&
                   StreetBuilding(P(9.4f,-.36f),n,lotSeed,16.6f))
                {
                    B("Bridge Stone",8.55f,0,0,1.78f,.14f,8);
                    for(int j=-1;j<=1;j+=2)
                    {
                        B("City Brick",8.28f,0,j*6.2f,1.8f,.48f,3.6f);
                        B("NY Cornice",8.28f,.46f,j*6.2f,1.9f,.095f,3.48f);
                        B("City Casting",8.28f,.56f,j*6.2f,1.59f,.05f,3.19f);
                        PlantQuayTree(chunkRoot,P(8.28f,.59f,j*6.2f),3.35f,lotSeed+j);
                    }
                    continue;
                }
                if(zone==GrandIndex && side==1 && parcel==1)
                {
                    Wall(0,9,0,19,16,17);
                    B("Park Wine",8.81f,0,0,.5f,5.4f,17.4f);
                    for(int k=-3;k<=3;k++)
                    {
                        B("Park Brass",8.49f,0,k*2.15f,.23f,3.7f,2.11f);
                        B("Bay shade",8.34f,.22f,k*2.15f,.12f,3.24f,1.87f);
                        B(Metal,8.25f,1.13f,k*2.15f,.08f,.085f,1.66f);
                    }
                    B("Park Wine",6.58f,3.9f,0,5.45f,2.05f,14.2f);
                    B(Lit,6.58f,4.17f,0,5.55f,1.4f,14.3f);
                    B("Bay shade",6.58f,4.26f,0,5.6f,1.22f,14.4f);
                    Lettering("GRAND   •   TONIGHT",P(6.59f,4.89f,-7.24f),-f,.59f,5.33f);
                    Lettering("MIDNIGHT   MATINEE",P(3.72f,4.89f),-n,.83f,12.82f);
                    B("Park Wine",7,5.92f,-5.6f,3.34f,11.86f,.7f);
                    for(int k=-1;k<=1;k+=2) B("Park Neon",7+k*1.48f,6,-5.6f,.14f,11.6f,.82f);
                    for(int k=0;k<5;k++)
                        Lettering("GRAND"[k].ToString(),P(7,16.41f-2.22f*k,-6),-f,1.64f,2.38f);
                    CreateLocalLight(P(5,3.51f,-4),new Color(1,.35f,.16f),85,10);
                    continue;
                }
                if(motor && (block%4==0 || h%5==1) || zone==ChicagoIndex && (parcel+side+1)%5==2)
                {
                    // Motor court with roller doors, recessed bays and a pole sign.
                    // Start beyond the walking strip. Join the graded pavement
                    // to a flat work apron without burying the walker's shoes.
                    for(int k=-9;k<9;k++)
                    {
                        Vector3 Seam(int dz)=>RoadPath.Point(d+dz,side*(w+5.25f),.151f);
                        m.Face("NY Street",Seam(k),Seam(k+1),P(6.24f,.012f,k+1),P(6.24f,.012f,k));
                    }
                    B("NY Street",9.74f,-.58f,0,7,.592f,18);
                    for(int k=-1;k<=1;k+=2) B("NY Stripe",9.68f,.018f,k*2.64f,5.79f,.008f,.073f);
                    B("City Concrete",19,-.4f,0,12,6.2f,17);
                    B("Lamp enamel",13,5.64f,0,1.05f,.42f,17.4f);
                    B("Lift enamel",12.8f,4.43f,0,.42f,1.22f,17.18f);
                    string shop=zone==ChicagoIndex?"63RD   /   MACHINE & TOOL":h%2==0?"EIGHT MILE   /   MOTOR WORKS":"NORTHLINE   •   TIRE & GLASS";
                    Lettering(shop,P(12.55f,5),-n,.73f,15);
                    for(int j=-1;j<=1;j++)
                    {
                        B("Bay shade",12.86f,0,j*5.35f,.38f,4.09f,4.84f);
                        for(int k=0;k<12;k++)
                            B(Metal,12.6f,.05f+k*.33f,j*5.35f,.11f,.305f,4.62f);
                        B(Lit,12.48f,3.94f,j*5.35f,.11f,.09f,2.9f);
                    }
                    B(Metal,6.6f,0,-6, .23f,7,.23f);
                    B("Lift enamel",6.6f,5,-6,4.5f,1.87f,.28f);
                    Lettering(zone==ChicagoIndex?"STEEL":h%2==0?"GARAGE":"TIRES",P(6.6f,6,-6.17f),-f,.95f,4.04f);
                    if(RichDetailBudget)
                    {
                        DisplayVehicle(P(9.48f,.016f,0),-n,h+1,workTruck:true);
                        m.ApronShadow(P(9.48f,.026f),n*3.04f,f*1.44f);
                    }
                }
                else if(port && (h%3!=0 || block==0) && !(block==1 && side==-1))
                {
                    // Narrow attached homes with stoops, party walls and alternating cornices.
                    for(int j=-1;j<=1;j++)
                    {
                        float z=j*6.13f,ht=7.87f+(h+j+2)%3*1.57f;
                        Wall((h+j)%2==0?0:1,9.6f,z,6.1f,13,ht);
                        B("Bay shade",9.41f,.64f,z-1.25f,.37f,2.53f,1.52f);
                        B((h+j)%2==0?"Park Wine":"Park Navy",9.18f,.65f,z-1.25f,.13f,2.41f,1.22f);
                        B("Park Glass",9.09f,1.81f,z-1.25f,.04f,.98f,.88f);
                        B(Gold,9.07f,1.56f,z-.83f,.09f,.15f,.07f);
                        B("CS Cafe Stone",9.32f,0,z+1.37f,.66f,.43f,2.77f);
                        if(zone==BaltimoreIndex)
                        {
                            // Preserve the photographed windows. Project only the masonry bands and lintels.
                            B("Bridge Stone",9.51f,3.36f,z,.32f,.18f,6.08f);
                            B("City Casting",9.38f,3.54f,z,.18f,.076f,6.08f);
                            B("Bridge Stone",9.41f,ht-.53f,z,.53f,.46f,6.07f);
                            for(int k=-2;k<=2;k++) B("NY Cornice",9.15f,ht-.82f,z+k*1.12f,.35f,.43f,.23f);
                            if((h+j)%5==0) for(int k=0;k<5;k++) B("Park Walnut",9.33f,.7f+k*.5f,z+1.2f,.18f,.47f,1.69f);
                        }
                        B("NY Cornice",9.09f,3.19f,z-1.25f,1.55f,.2f,1.95f);
                        for(int k=0;k<4;k++) B("Bridge Stone",8.19f+k*.33f,0,z-1.25f,.34f,.16f*(k+1),1.9f);
                        for(int b=-1;b<=1;b+=2) m.Beam(Iron,P(8,.69f,z-1.25f+b*.89f),P(9.51f,1.42f,z-1.25f+b*.89f),.043f);
                    }
                }
                else if(h%6==2 || block==1 && side==-1)
                {
                    // Closed unit and a weathered vehicle in a fenced setback.
                    Wall(2,15,0,17,12,6);
                    for(int k=-2;k<=2;k++)
                    {
                        B("Bay shade",14.9f,.34f,k*3,.27f,2.95f,2.4f);
                        for(int j=0;j<4;j++) B("Park Walnut",14.7f,.47f+j*.66f,k*3,.11f,.54f,2.31f);
                    }
                    // Freehand paint strokes across the boards, with an offset dark outline.
                    for(int j=-8;j<8;j++)
                    {
                        Vector3 Mark(int k)=>P(14.59f,1.51f+.77f*Mathf.Sin(k*2.3f+h)+.29f*Mathf.Cos(k*.66f),k*.74f);
                        var a=Mark(j);var b=Mark(j+1);
                        m.Beam(Iron,a,b,.18f);
                        m.Beam(h%2==0?"Lift enamel":"Park Teal",a-n*.14f,b-n*.14f,.116f);
                    }
                    Lettering(crews[zone-DetroitIndex].ToUpperInvariant(),P(14.67f,4.1f),-n,1.3f,12);
                    for(int j=-3;j<=3;j++) B(Iron,7,0,j*2.6f,.078f,1.6f,.078f);
                    for(int j=0;j<4;j++) B(Metal,7,.35f+j*.38f,0,.044f,.042f,15.6f);
                    var wreck=DisplayVehicle(P(10,0),Quaternion.Euler(0,17,0)*f,h);
                    if(wreck)
                    {
                        wreck.position-=u*.11f;
                        wreck.Rotate(0,0,5);
                        foreach(var renderer in wreck.GetComponentsInChildren<Renderer>())
                            if(renderer.name.ToLowerInvariant().Contains("wheel")){renderer.enabled=false;break;}
                    }
                }
                else
                {
                    float high=motor?5.7f+h%4:port?8.6f+h%6:zone==PhillyIndex?8.4f+h%5:zone==ChicagoIndex?9+h%8:12.6f+h%11;
                    Wall(motor?2:port?0:h%2,9.2f,0,18.74f,14,high);
                    bool bays=(port || zone==PhillyIndex || zone==GrandIndex) && lotSeed%3!=1;
                    if(bays)
                    {
                        string cladding=h%2==0?"Park Walnut":"City Casting";
                        for(int flank=-1;flank<=1;flank+=2)
                        {
                            float mid=flank*5.45f;
                            float top=high-.53f;
                            B(cladding,8.71f,4.62f,mid,1.12f,top-4.62f,3.84f);
                            int levels=Mathf.Max(1,Mathf.FloorToInt((top-4.62f)/2.75f));
                            float story=(top-4.62f)/levels;
                            for(int j=0;j<levels;j++)
                            {
                                float sill=4.62f+story*j+.46f;
                                B("NY Cornice",8.61f,sill-.17f,mid,1.37f,.17f,4.07f);
                                for(int k=-1;k<=1;k++)
                                {
                                    float z=mid+1.17f*k;
                                    float rise=story-.98f;
                                    string inside=AfterDark && (lotSeed+j+k)%4==0?"Park Interior":"Bay shade";
                                    B(inside,8.13f,sill,z,.09f,rise,1.06f);
                                    m.Face("Park Glass",P(8.04f,sill,z-.51f),P(8.04f,sill,z+.51f),
                                        P(8.04f,sill+rise,z+.51f),P(8.04f,sill+rise,z-.51f));
                                    B(Metal,8.02f,sill+rise*.51f,z,.064f,.062f,1.09f);
                                    B(Metal,8.02f,sill,z,.064f,rise,.047f);
                                }
                            }
                            B("NY Cornice",8.55f,top,mid,1.58f,.24f,4.2f);
                        }
                    }
                    if(high>12 && lotSeed%4==1)
                    {
                        float upper=3.3f*(1+lotSeed%3);
                        m.Building("NY office","NY Roof",new[]{P(11,high,-7),P(11,high,7),P(21,high,7),P(21,high,-7)},
                            upper,26,h%5*.2f);
                        B("City Casting",16,high+upper,0,10.44f,.24f,14.37f);
                        B("City Concrete",17,high+upper+.17f,3,3.1f,1.38f,4.47f);
                    }
                    var business=(h%5) switch {0=>Business.Cafe,1=>Business.Dining,2=>Business.Bank,3=>Business.Retail,_=>Business.Pharmacy};
                    if(h%4==0 && business!=Business.Bank)
                    {
                        Store(m,P(8.87f,0,-4.28f),f,-n,9.15f,4.35f,1.47f,business,h,waterfront:true);
                        Store(m,P(8.87f,0,4.58f),f,-n,8.48f,4.35f,1.47f,business==Business.Cafe?Business.Retail:Business.Cafe,h+13,waterfront:true);
                    }
                    else Store(m,P(8.87f,0),f,-n,17.7f,4.35f,1.68f,business,h,waterfront:true);
                    m.PavementPatch("Street contact",d,side*(w+7.38f),.158f,2.5f,20.2f);
                    if(zone==PhillyIndex || AfterDark && h%3==0)
                    {
                        string label=business switch {Business.Cafe=>"CAFE",Business.Pharmacy=>"RX",Business.Dining=>"EATS",Business.Bank=>"ATM",_=>"SHOP"};
                        string edge=h%2==0?"Park Neon":"Park Cross";
                        B(Iron,7.54f,4.17f,-7,3.38f,1.56f,.31f);
                        for(int j=0;j<2;j++) B(edge,7.54f,4.25f+1.31f*j,-7,3.42f,.085f,.36f);
                        Lettering(label,P(7.54f,4.92f,-7.17f),-f,.82f,3.13f);
                        B(edge,8.56f,3.92f,0,.084f,.09f,16.67f);
                        if(AfterDark) CreateLocalLight(P(6.2f,3.7f,-7),h%2==0?new Color(1,.22f,.08f):new Color(.1f,1,.67f),110,9);
                    }
                    if(!motor && !port && !bays && h%4!=0)
                    {
                        for(float y=7.4f;y<high-1;y+=3.3f)
                        {
                            B(Iron,8.61f,y,3,1.24f,.12f,4);
                            for(int k=0;k<11;k++)
                                B(Iron,8.36f,y-k*.286f,1.15f+k*.343f,.65f,.065f,.35f);
                            B(Iron,8.02f,y+.83f,3,.072f,.083f,4);
                            for(int j=0;j<9;j++) B(Iron,8.02f,y,1+j*.5f,.052f,.82f,.043f);
                            m.Beam(Iron,P(8.36f,y,1.15f),P(8.36f,y-3,4.81f),.078f);
                        }
                    }
                }
            }
            m.Build(this,true);
        }

        private void DistrictMaterials()
        {
            CreateStoreMaterials();
            if(IsCityRun)
            {
                BiomeMaterial("City Repair","NewYork","T_asphalt_D","T_asphalt_N",new Color(.57f,.575f,.59f),0,.27f);
                BiomeMaterial("City Ochre","NewYork","T_asphalt_D","T_asphalt_N",new Color(2.13f,1.36f,.23f),0,.25f);
                MakeMaterial("City Casting",new Color(.19f,.177f,.16f),.45f,.33f);
            }
            var road=BiomeMaterial("NY Highway","NewYork","T_asphalt_D","T_asphalt_N",
                new Color(.94f,.95f,.97f),0,.24f);
            var surface=Resources.Load<Shader>("NYCSurface");
            if(surface && surface.isSupported)
            {
                if(IsCityRun)
                {
                    foreach(var (key,_) in FdrFacades)
                    {
                        var wall=materials["NY "+key];
                        wall.shader=surface;
                        wall.SetFloat("_Kind",(float)NySurface.Photo);
                        wall.SetFloat("_Night",AfterDark?1:0);
                        wall.SetVector("_Grid",key switch {
                            "office"=>new Vector4(14,8,.455f,.39f),"glass"=>new Vector4(16,10,.46f,.46f),
                            "brick"=>new Vector4(6,6,.35f,.35f),_=>new Vector4(6,6,.32f,.28f)});
                    }
                    LoadParkPhotos(surface,AfterDark?1:0,true);
                }
                road.shader=surface;
                road.SetFloat("_Kind",0);
                road.SetFloat("_Night",IsCityRun && AfterDark?1f:biomeName==Biomes[5]?.82f:0);
                road.SetFloat("_LaneWidth",RoadPath.LaneWidth);
            }
            BiomeMaterial("NY Stripe","NewYork","T_asphalt_D","T_asphalt_N",new Color(2.1f,2.08f,2),0,.26f);
            MakeMaterial("Lamp enamel",new Color(.14f,.16f,.17f),.51f,.36f);
            MakeMaterial("Lift enamel",new Color(.72f,.12f,.05f),.38f,.44f);
            MakeMaterial("Hedge leaf",new Color(.18f,.32f,.105f),0,.12f);
            MakeMaterial("Bay shade",new Color(.061f,.065f,.072f),.06f,.24f);
            MakeMaterial("Fruit",new Color(.99f,.49f,.055f),0,.23f);
        }

        private void DistrictPavement()
        {
            for(int side=-1;side<=1;side+=2)
            {
                void Strip(float a,float b,float y,string key) =>
                    BuildRibbon("District Sidewalk",side<0?-b:a,side<0?-a:b,y,materials[key],sampleStep:2);
                Strip(13.48f,16.25f,.019f,"NY Street");
                Strip(16.25f,16.55f,.151f,"Bridge Stone");
                Strip(16.55f,26,.144f,"NY Sidewalk");
            }
        }

        private string DistrictVehicle(int i)
        {
            string want=biomeName==Biomes[3] && i%3==0?"car_van":
                i%5==1?"car_suv":i%5==2?"car_hatch":i%5==3?"car_pickup":
                i%5==4 && biomeName==Biomes[9]?"car_convertible":"car_sedan";
            var index=RodinCars.FindIndex(c=>c.Name.StartsWith(want));
            return index<0 ? NextRodinModel() : RodinModelPrefix+index;
        }

        private Transform DisplayVehicle(Vector3 at,Vector3 forward,int h,bool van=false,bool workTruck=false)
        {
            string model=van?"car_van":h%3==0?"car_convertible":h%3==1?"car_hatch":"car_sedan";
            if(IsCityRun)
            {
                model=workTruck?(h%2==0?"car_pickup_us":"car_offroad_us"):van?"car_minivan_us":(h%5) switch {
                    0=>"car_convertible_us",1=>"car_hatch_us",2=>"car_sedan_us",3=>"car_suv_us",_=>"car_minivan_us"};
            }
            int index=RodinCars.FindIndex(c=>c.Name.StartsWith(model));
            if(index<0) return null;
            var holder=Adopt(new GameObject("CitySample display car")).transform;
            BuildRodinVisual(holder,"Parked",RodinModelPrefix+index,h%10);
            foreach(var b in holder.GetComponentsInChildren<Collider>(true)) b.enabled=false;
            foreach(var body in holder.GetComponentsInChildren<Rigidbody>(true)) body.isKinematic=true;
            if(TryGetCombinedBounds(holder.gameObject,out var bounds))
                holder.localScale=Vector3.one*Mathf.Min(1,2.04f/bounds.size.x);
            if(IsCityRun && Mathf.Abs(forward.y)>.0001f)
            {
                // Ground at the axle midpoint before pitching, so the uphill
                // wheels do not lift the downhill pair off the kerb lane.
                float baseY=bounds.min.y*holder.localScale.y;
                holder.SetPositionAndRotation(at+Vector3.up*(.004f-baseY),Quaternion.LookRotation(forward));
                return holder;
            }
            holder.SetPositionAndRotation(at,Quaternion.LookRotation(forward));
            if(TryGetCombinedBounds(holder.gameObject,out bounds))
                holder.position+=Vector3.up*(at.y-bounds.min.y+.012f);
            return holder;
        }

        private void DressDistrict(int zone)
        {
            var m=new VillageMesh();
            bool hills=zone==9, market=zone==7, neon=zone==5, industrial=zone==3;
            float interval=hills?25:market?18:neon?24:26;
            for(float d=SegBegin(12,interval);d<segEnd;d+=interval)
            for(int side=-1;side<=1;side+=2)
            {
                int block=Mathf.RoundToInt((d-12)/interval);
                int h=BlockHash(block,side*351+zone)%10000;
                var r=RoadPath.Right(d)*side;var f=RoadPath.Forward(d);
                var up=Vector3.up;
                Vector3 P(float x,float y,float dz=0)=>RoadPath.Point(d,side*x,.15f+y)+f*dz;
                void Box(string key,float x,float y,float z,float depth,float height,float width)
                    =>m.Box(key,P(x,y,z),r*(depth*.5f),f*(width*.5f),height);
                // Roadside strips track the pitched road independently of flat building plots.
                for(int j=-4;j<4;j++)
                {
                    float a=d+j*interval/8,b=a+interval/8;
                    Vector3 C(float q,float y)=>RoadPath.Point(q,side*16.25f,y);
                    m.Face("Bridge Stone",C(a,.008f),C(b,.008f),C(b,.151f),C(a,.151f));
                    if(hills)
                    {
                        Vector3 W(float q,float y)=>RoadPath.Point(q,side*20.25f,y);
                        float top=.95f+Mathf.Sin((a+b)*.047f)*.19f;
                        m.Face("Bridge Stone",W(a,.1f),W(b,.1f),W(b,top),W(a,top));
                        if(Mathf.Abs(j+.5f)>1)
                            m.Box("Hedge leaf",W((a+b)*.5f,top-.12f),r*.42f,f*(interval/16+.04f),.92f);
                    }
                }
                if((block+(side>0?1:0))%2==0)
                {
                    float q=d+interval*.38f;
                    var pole=RoadPath.Point(q,16.62f*side,.15f);
                    var arm=pole+up*6.85f;
                    m.Box("Lamp enamel",pole,r*.105f,f*.105f,6.9f);
                    m.Beam("Lamp enamel",arm-up*.95f,arm-r*1.68f,.074f);
                    m.Beam("Lamp enamel",arm,arm-r*2.6f,.075f);
                    m.Box("Lamp enamel",arm-r*2.55f,r*.64f,f*.23f,.15f);
                    m.Box(Lit,arm-r*2.55f-up*.05f,r*.55f,f*.19f,.055f);
                    CreateLocalLight(arm-r*2.55f-up*.32f,neon?new Color(.48f,.78f,1):new Color(1,.79f,.54f),neon?22:9,12);
                }
                if(RichDetailBudget && (block+(side==1?0:2))%4==0)
                    DisplayVehicle(RoadPath.Point(d+2,14.92f*side,.04f),RoadPath.ForwardPitched(d+2)*side,h,industrial);
                if(hills)
                {
                    for(int k=-1;k<=1;k+=2)
                    {
                        Box("Bridge Stone",20,.02f,k*3.1f,.81f,2.08f,.82f);
                        Box(Lit,20,2.1f,k*3.1f,.39f,.18f,.39f);
                    }
                    for(int j=0;j<9;j++) Box("Park Walnut",20,.12f+j*.18f,0,.15f,.142f,5.7f);
                    Lettering((4100+Mathf.Abs(block)*2+(side>0?1:0)).ToString(),P(19.53f,1.31f,3.1f),-r,.23f,.72f);
                    if(h%3!=0) PlantQuayTree(chunkRoot,RoadPath.Point(d-6,side*19.48f,.14f),6.2f+h%4,h);
                    continue;
                }
                if(industrial)
                {
                    if((block+side)%3==0) continue;
                    Box("Bay shade",23.56f,0,0,.23f,5.1f,10);
                    Box("City Concrete",21.22f,4.89f,0,5.4f,.31f,10.3f);
                    Box("Lift enamel",18.55f,4.02f,0,.19f,1.22f,10.3f);
                    Lettering(h%2==0?"ALIGNMENT   /   TYRES":"AUTO SERVICE",P(18.43f,4.66f),-r,.61f,9);
                    for(int k=-1;k<=1;k+=2)
                    {
                        Box(Metal,21.2f,0,k*4.8f,5,4.95f,.33f);
                        Box("Lift enamel",21,0,k*1.68f,.41f,3.51f,.38f);
                        if(!RichDetailBudget) Box(Metal,21,1.1f,k*.98f,4.78f,.18f,.54f);
                        Box(Lit,20.6f,4.73f,k*2,3.71f,.1f,.18f);
                    }
                    if(RichDetailBudget)
                    {
                        var carOnLift=DisplayVehicle(P(21,1.29f),-r,h);
                        if(carOnLift)
                            for(int sideRail=-1;sideRail<=1;sideRail+=2)
                            {
                                var rail=GameObject.CreatePrimitive(PrimitiveType.Cube);
                                rail.GetComponent<Collider>().enabled=false;
                                rail.transform.SetParent(carOnLift,true);
                                rail.transform.SetPositionAndRotation(P(21,1.2f,sideRail*.84f),carOnLift.rotation);
                                rail.transform.localScale=new Vector3(.55f,.18f,4.86f)/carOnLift.localScale.x;
                                rail.GetComponent<Renderer>().sharedMaterial=materials[Metal];
                            }
                        var tech=Adopt(new GameObject("CitySample mechanic")).transform;
                        tech.SetPositionAndRotation(P(19.75f,0,2.72f),Quaternion.LookRotation(r-f));
                        var figure=RiverCrowd.NewStreetFigure(h,tech,materials[Iron],false,true);
                        var lift=tech.gameObject.AddComponent<WorkshopLift>();
                        lift.Initialize(carOnLift,figure,h);
                    }
                    continue;
                }
                var kind=market?(h%2==0?Business.Dining:Business.Retail):(h%3==0?Business.Bank:Business.Retail);
                Store(m,P(23.26f,0),f,-r,market?14:16,4.45f,2.18f,kind,h,waterfront:true);
                if(market)
                {
                    // Narrow residential towers rise behind the low shop row.
                    if(h%5!=0)
                    {
                        float x=30+h%7, height=29+h%41, w=6+h%3;
                        var (key,tile)=FdrFacades[(h/7)%5];
                        var ring=new[]{P(x,-1,-w),P(x,-1,w),P(x+14,-1,w),P(x+14,-1,-w)};
                        m.Building("NY "+key,"NY Roof",ring,height,tile,(h%10)*.1f);
                        Box("NY Cornice",x+7,height-1,0,14.4f,.37f,2*w+.4f);
                        Box("NY Roof",x+6,height-1,0,7,2+h%4,6);
                        float z=(h%2==0?1:-1)*(w-2.2f);
                        for(float y=12;y<height-3;y+=3.5f)
                        {
                            Box("NY Cornice",x-.54f,y,z,1.17f,.16f,4);
                            Box(Iron,x-1.08f,y+.16f,z,.09f,.71f,4);
                            Box("City Concrete",x-.33f,y+.2f,-z,.69f,.71f,1.1f);
                            Box("Lamp enamel",x-.69f,y+.31f,-z,.05f,.48f,.77f);
                        }
                    }
                    if(h%3==1) continue;
                    string color=h%2==0?"Park Wine":"Park Teal";
                    Box(color,20.49f,3.1f,0,2.63f,.16f,11);
                    Box(color,19.25f,2.82f,0,.15f,.35f,11);
                    for(int j=-5;j<=5;j++)
                    {
                        Box("CS Bus White",19.14f,2.84f,j,.06f,.31f,.32f);
                        if(j==0) continue;
                        Box("Park Walnut",19.84f,0,j,.78f,.84f,.93f);
                        Box((h+j)%2==0?"Fruit":"Lift enamel",19.84f,.84f,j,.69f,.19f,.83f);
                    }
                    for(int k=-1;k<=1;k+=2)
                    {
                        Box(Iron,19.33f,0,k*5.43f,.085f,3.13f,.085f);
                        if(k!=1) continue;
                        Box(Iron,21.38f,4.23f,6.34f,.13f,1.32f,.15f);
                        Box(color,20.45f,4.54f,6.34f,2.5f,.86f,.26f);
                        Box(Lit,20.45f,5.4f,6.34f,2.5f,.05f,.28f);
                        Lettering(h%2==0?"DIM SUM":"MARKET",P(20.45f,4.98f,6.19f),-f,.42f,2.23f);
                    }
                    CreateLocalLight(P(19,2.53f),new Color(1,.55f,.24f),13,7);
                }
                else
                {
                    var glow="Park Ad "+(h%4);
                    Box(Iron,21,4.52f,0,1.25f,3.4f,14.5f);
                    Box(glow,20.31f,4.69f,0,.16f,3.1f,14.2f);
                    Lettering("AFTER HOURS",P(20.18f,6.23f),-r,1.65f,11,true);
                    for(int k=-1;k<=1;k+=2) Box(glow,20.85f,0,k*7.84f,.24f,4.5f,.17f);
                    CreateLocalLight(P(18.84f,3),AdColors[h%4],23,10);
                }
            }
            m.Build(this,true);
        }
    }

    internal sealed class AvenueSignal : MonoBehaviour
    {
        readonly Renderer[] lenses=new Renderer[3];
        readonly Material[] lit=new Material[3];
        Material off;
        int last=-1;
        internal void Setup(Material red,Material amber,Material green,Material dark)
        {
            lit[0]=red;lit[1]=amber;lit[2]=green;off=dark;
            for(int i=0;i<3;i++)
            {
                var bulb=GameObject.CreatePrimitive(PrimitiveType.Sphere);
                DestroyImmediate(bulb.GetComponent<Collider>());
                bulb.transform.SetParent(transform,false);
                bulb.transform.localPosition=Vector3.up*(1.005f-i*.378f);
                bulb.transform.localScale=new Vector3(.305f,.305f,.084f);
                lenses[i]=bulb.GetComponent<Renderer>();
                lenses[i].shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            Update();
        }
        void Update()
        {
            int current=TrafficCarController.SignalRed?0:TrafficCarController.SignalAmber?1:2;
            if(current==last) return;
            for(int i=0;i<3;i++) lenses[i].sharedMaterial=i==current?lit[i]:off;
            last=current;
        }
    }

    internal sealed class CityRival : MonoBehaviour
    {
        TrafficCarController car;
        string crew;
        bool active;
        float start;
        int trip;
        TrafficCarController.Offence identity;
        internal void Bind(TrafficCarController vehicle,string title)
        {
            car=vehicle;
            trip=car.LampTrip;
            identity=car.Violation;
            crew=title;
            Debug.Log($"RR_CREW_CAR {crew} behaviour={car.Violation}");
        }
        void Update()
        {
            if(!car || !RoadRageBootstrap.OnCityRun || Time.deltaTime<=0) return;
            if(trip!=car.LampTrip)
            {
                trip=car.LampTrip;
                active=false;
                car.RestoreRival(identity);
            }
            float gap=car.GapToPlayer;
            if(active)
            {
                if(car.IsWreck || Mathf.Abs(gap)>180 || Time.time-start>26) active=false;
                else if(gap< -7)
                {
                    GameState.Award(650,crew.ToUpperInvariant()+"   /   PASSED");
                    active=false;
                }
                return;
            }
            if(!car.IsHitAndRunner && !car.IsWreck && car.IsFleeing && gap>20 && gap<83 && (start==0 || Time.time-start>35))
            {
                start=Time.time;
                active=true;
                GameState.Show(crew.ToUpperInvariant()+"   /   OVERTAKE");
                Debug.Log($"RR_RIVAL challenge={crew} gap={gap:F0}");
            }
        }
    }

    internal sealed class SignBallast : MonoBehaviour
    {
        Light lamp;
        float peak,phase;
        void Start()
        {
            lamp=GetComponent<Light>();
            peak=lamp.intensity;
            phase=Mathf.Abs(transform.position.z)%8;
        }
        void Update()
        {
            if(!lamp.enabled) return;
            float age=Mathf.Repeat(Time.time+phase,9.8f);
            lamp.intensity=peak*(age<.08f || age>.17f && age<.25f?.09f:1);
        }
    }

    internal sealed class WorkshopLift : MonoBehaviour
    {
        private Transform vehicle;
        private Vector3 rest;
        private float offset;
        private RoadRageBootstrap.IStreetFigure mechanic;
        public void Initialize(Transform car,RoadRageBootstrap.IStreetFigure tech,int seed)
        {
            vehicle=car;mechanic=tech;offset=seed%17;
            if(vehicle) rest=vehicle.position;
            mechanic?.Step(0,0,false,0);
        }
        private void Update()
        {
            if(Mathf.Abs(TrafficCarController.PlayerDistance-transform.position.z)>145) return;
            float t=Time.time+offset;
            mechanic?.Step(Time.deltaTime,0,false,0);
            if(vehicle) vehicle.position=rest+Vector3.up*(Mathf.SmoothStep(0,.41f,Mathf.PingPong(t*.17f,1)));
        }
    }
}

