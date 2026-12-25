using UnityEngine;
using System.Collections.Generic;

namespace RoadRage.UnityRemake
{
    public sealed partial class RoadRageBootstrap
    {
        internal int FleetZone => biomeName==Biomes[0]?0:biomeName==Biomes[1]?1:
            biomeName==Biomes[6]?6:biomeName==Biomes[IcelandIndex]?IcelandIndex:-1;
        private string Cruiser => IsCityRun?(CityId%2==0?"car_sedan_us":"car_suv_us"):FleetZone switch {
            0=>"car_estate_de", 6=>"car_sedan_us", 1=>"car_crossover_ca", _=>"car_suv_us" };

        private string Region=>IsCityRun?cityKeys[CityId]:FleetZone switch {0=>"wald",1=>"summit",6=>"mesa",_=>"island"};
        private Color CityAccent=>CityId switch {
            0=>new Color(.34f,.58f,.93f),1=>new Color(.95f,.66f,.16f),2=>new Color(.08f,.29f,.6f),
            3=>new Color(.93f,.49f,.06f),4=>new Color(.55f,.81f,.97f),_=>new Color(.13f,.6f,.79f)};
        private bool AmericanLights=>IsCityRun || FleetZone==1 || FleetZone==6;
        private int PolicePaint=>IsCityRun?(CityId%2==0?9:6):FleetZone switch {0=>7,6=>9,_=>6};

        private Material FleetFinish(string key,Color color,float metal=.25f)
        {
            if(materials.TryGetValue(key,out var mat)) return mat;
            return MakeMaterial(key,color,metal,.48f);
        }

        private Material FleetPanel(int service,bool rear)
        {
            string file="Fleet_"+Region+"_"+service;
            string key=file+(rear?" tail":" door");
            if(materials.TryGetValue(key,out var found)) return found;
            var mat=MakeMaterial(key,Color.white,.12f,.42f);
            mat.mainTexture=RouteTexture("Police/"+file,".png",false);
            if(!mat.mainTexture) Debug.LogError("Missing response markings: "+file);
            mat.mainTextureScale=new Vector2(1,.485f);
            mat.mainTextureOffset=new Vector2(0,rear?.008f:.508f);
            return mat;
        }

        private static Renderer FleetPart(Transform root,Material mat,Vector3 p,Vector3 size,bool panel=false,float yaw=0)
        {
            var go=GameObject.CreatePrimitive(panel?PrimitiveType.Quad:PrimitiveType.Cube);
            go.name=mat.name;
            go.transform.SetParent(root,false);
            go.transform.localPosition=p;
            go.transform.localRotation=Quaternion.Euler(0,yaw,0);
            go.transform.localScale=size;
            var c=go.GetComponent<Collider>();
            c.enabled=false;
            Destroy(c);
            var renderer=go.GetComponent<Renderer>();
            renderer.sharedMaterial=mat;
            renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            return renderer;
        }

        private Material Beacon(bool red)
        {
            var mat=FleetFinish(red?"Fleet ruby":"Fleet cobalt",red?new Color(.86f,.03f,.02f):new Color(.035f,.19f,.84f));
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor",red?new Color(4,.065f,.035f):new Color(.11f,.57f,4));
            return mat;
        }

        private Material CabGlass()
        {
            const string key="Response glass";
            if(materials.TryGetValue(key,out var found)) return found;
            var mat=MakeMaterial(key,Color.white,.25f,.86f);
            // Tinted laminated glass with a darker visor and soft horizon reflection.
            const int size=128;
            var texture=new Texture2D(size,size,TextureFormat.RGB24,true){name=key,wrapMode=TextureWrapMode.Clamp};
            var pixels=new Color[size*size];
            for(int j=0;j<size;j++)
            for(int i=0;i<size;i++)
            {
                float u=(float)i/size,v=(float)j/size;
                float t=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.16f,.86f,v+u*.13f));
                float gleam=Mathf.Exp(-Mathf.Pow((u+v*.52f-.88f)*9,2));
                float shadow=v>.875f?.62f:1f;
                pixels[j*size+i]=shadow*(Color.Lerp(new Color(.058f,.071f,.086f),
                    new Color(.282f,.36f,.414f),t)+Color.white*(gleam*.086f));
            }
            texture.SetPixels(pixels);
            texture.Apply(true,true);
            stagedMaps[key]=texture;
            mat.mainTexture=texture;
            return mat;
        }

        private Material ResponseFinish(int slot,int service)
        {
            return slot switch
            {
                0=>FleetFinish("Response rubber",new Color(.072f,.078f,.082f),0),
                1=>FleetFinish("Response black",new Color(.045f,.056f,.068f),.16f),
                2=>FleetFinish("Response brightwork",new Color(.86f,.88f,.9f),.68f),
                3=>FleetFinish("Response brushed alloy",new Color(.57f,.6f,.63f),.46f),
                4=>CabGlass(),
                5=>FleetFinish("Response ceramic",new Color(.87f,.9f,.9f),.17f),
                6=>FleetFinish("Response red "+Region,FleetZone==6?new Color(.64f,.046f,.027f):new Color(.81f,.046f,.05f),.23f),
                7=>FleetFinish("Response amber",new Color(1,.5f,.026f)),
                8=>FleetFinish("Response lens",new Color(.92f,.96f,1f),.42f),
                9=>FleetFinish("Response stripe "+Region,IsCityRun?CityAccent:FleetZone switch {
                    0=>new Color(1,.145f,.045f),6=>new Color(1,.58f,.056f),
                    1=>new Color(.86f,.042f,.056f),_=>new Color(.79f,.91f,.04f)}),
                10=>FleetFinish("Response blue",new Color(.023f,.158f,.51f)),
                11=>FleetFinish("Response chassis",new Color(.177f,.198f,.209f),.32f),
                12=>FleetFinish("Response hose",new Color(.86f,.47f,.077f),0),
                13=>FleetPanel(service,false),
                14=>FleetPanel(service,true),
                15 or 16=>Beacon(AmericanLights && (slot==15 || service==2)),
                _=>throw new System.IO.InvalidDataException("Unknown response finish")
            };
        }

        private static readonly string[][] Passengers={
            new[]{"estate","hatch","sportback","tourer"},
            new[]{"shuttle","crossover","4wd","sedan"},
            new[]{"pickup","roadster","muscle","cruiser"},
            new[]{"defender","ev","wagon","camper"}
        };
        private int LocalIndex=>IsCityRun?2:FleetZone switch {0=>0,1=>1,6=>2,_=>3};
        private readonly List<int> passengerBag=new();
        private int lastPassenger=-1;
        private string PassengerKey(int n)=>LocalModel("car_"+Passengers[LocalIndex][n]);
        private string NextPassenger()
        {
            if(passengerBag.Count==0)
            {
                for(int i=0;i<Passengers[LocalIndex].Length;i++) passengerBag.Add(i);
            }
            int pick=Random.Range(0,passengerBag.Count);
            if(passengerBag.Count>1 && passengerBag[pick]==lastPassenger) pick=(pick+1)%passengerBag.Count;
            lastPassenger=passengerBag[pick];
            passengerBag.RemoveAt(pick);
            return PassengerKey(lastPassenger);
        }
        private string LocalModel(string type)=>"Traffic/"+(IsCityRun?"mesa":Region)+"_"+type;

        private string LocalTrafficKey(string model,TrafficCarController.VehicleRole role)
        {
            switch(role)
            {
                case TrafficCarController.VehicleRole.FuelTanker:return LocalModel("tanker");
                case TrafficCarController.VehicleRole.CarHauler:return LocalModel("carrier");
                case TrafficCarController.VehicleRole.LogTruck:return LocalModel("logger");
                case TrafficCarController.VehicleRole.Standard:
                    if(model.Contains("Truck")) return LocalModel("delivery");
                    if(model.StartsWith("SK_Veh")) return NextPassenger();
                    break;
            }
            return model;
        }

        // Existing metallic paint atlas indices, weighted toward local neutrals.
        private static readonly int[][] RoadPaints={
            new[]{0,3,4,6,7,7,8,9,10}, new[]{0,2,4,5,6,6,7,8,9},
            new[]{0,2,6,7,8,9,11,12,13}, new[]{0,2,4,6,6,7,8,9,10}
        };
        private int LocalPaint()
        {
            var pool=RoadPaints[LocalIndex];
            return pool[Random.Range(0,pool.Length)];
        }

        private Material CivilFinish(string key,int slot)
        {
            if(key.StartsWith("Traffic/ny_"))
            {
                bool busModel=key=="Traffic/ny_bus";
                if(slot==4)
                {
                    string glassKey=key+" laminated glass";
                    if(materials.TryGetValue(glassKey,out var glass)) return glass;
                    glass=MakeMaterial(glassKey,new Color(.21f,.34f,.41f,busModel?.49f:.54f),.08f,.91f);
                    glass.SetFloat("_Surface",1);
                    glass.SetFloat("_Blend",0);
                    glass.SetFloat("_SrcBlend",(float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                    glass.SetFloat("_DstBlend",(float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                    glass.SetFloat("_ZWrite",0);
                    glass.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    glass.SetShaderPassEnabled("ShadowCaster",false);
                    glass.renderQueue=(int)UnityEngine.Rendering.RenderQueue.Transparent;
                    return glass;
                }
                if(slot==9)
                {
                    string enamel=key+" enamel";
                    if(materials.TryGetValue(enamel,out var paint)) return paint;
                    var finish=busModel?new Color(.038f,.232f,.582f):
                        key=="Traffic/ny_taxi"?new Color(1,.705f,.042f):new Color(.93f,.95f,.97f);
                    return MakeMaterial(enamel,finish,.19f,.745f);
                }
                if(slot==10) return FleetFinish("Transit blue",new Color(.024f,.49f,.89f));
                if(slot==12 || slot==13 || slot==14)
                {
                    string file=key+"_"+slot;
                    if(materials.TryGetValue(file,out var ready)) return ready;
                    var mat=MakeMaterial(file,Color.white,.04f,.37f);
                    var tex=new Texture2D(2,2,TextureFormat.RGB24,true){name=file,wrapMode=TextureWrapMode.Clamp};
                    tex.LoadImage(System.IO.File.ReadAllBytes(System.IO.Path.Combine(Application.streamingAssetsPath,file+".png")),true);
                    stagedMaps[file]=tex;
                    mat.mainTexture=tex;
                    if(busModel && slot==13)
                    {
                        mat.EnableKeyword("_EMISSION");
                        mat.SetTexture("_EmissionMap",tex);
                        mat.SetColor("_EmissionColor",Color.white*1.7f);
                    }
                    return mat;
                }
                return ResponseFinish(slot,0);
            }
            if(slot==13 || slot==14)
            {
                var file=LocalModel(slot==13?"route":"company");
                if(materials.TryGetValue(file,out var cached)) return cached;
                var board=MakeMaterial(file,Color.white,.02f,.36f);
                board.mainTexture=RouteTexture(file,".png",false);
                if(!board.mainTexture) Debug.LogError("Missing vehicle sign "+file);
                return board;
            }
            bool bus=key.EndsWith("_bus");
            if(slot==9 || slot==10)
            {
                var color=FleetZone switch {
                    0=>new Color(.035f,.37f,.285f),6=>new Color(.74f,.225f,.072f),
                    1=>new Color(.117f,.23f,.395f),_=>new Color(.087f,.41f,.62f)};
                if(slot==10) color=FleetZone==6?Color.black:new Color(.9f,.708f,.174f);
                else if(bus) color=FleetZone switch {
                    0=>new Color(.173f,.625f,.47f),6=>new Color(1,.62f,.018f),
                    1=>new Color(.78f,.105f,.064f),_=>new Color(.84f,.883f,.92f)};
                else if(key.EndsWith("_utility")) color=FleetZone switch {
                    0=>new Color(.698f,.734f,.76f),6=>new Color(.44f,.257f,.171f),
                    1=>new Color(.136f,.18f,.23f),_=>new Color(.7f,.79f,.84f)};
                else if(key.EndsWith("_logger")) color=FleetZone switch {
                    0=>new Color(.14f,.254f,.148f),6=>new Color(.54f,.131f,.075f),
                    1=>new Color(.37f,.245f,.151f),_=>new Color(.248f,.327f,.38f)};
                else if(key.EndsWith("_tanker")) color=FleetZone switch {
                    0=>new Color(.82f,.798f,.682f),6=>new Color(.278f,.29f,.334f),
                    1=>new Color(.812f,.848f,.876f),_=>new Color(.827f,.388f,.09f)};
                else if(key.EndsWith("_carrier")) color=FleetZone switch {
                    0=>new Color(.816f,.498f,.025f),6=>new Color(.815f,.706f,.462f),
                    1=>new Color(.85f,.357f,.038f),_=>new Color(.626f,.088f,.043f)};
                return FleetFinish(key+" paint "+slot,color,.34f);
            }
            return ResponseFinish(slot,0);
        }

        private void BuildCivilian(Transform root,string key,int paint=-1)
        {
            if(key.Contains("_car_"))
            {
                if(paint<0) paint=LocalPaint();
                BuildFleetMesh(root,key,0,paint);
                if(key==PassengerKey(0))
                {
                    var rack=new GameObject("Touring gear").transform;
                    rack.SetParent(root.GetComponent<FleetSuspension>().Body,false);
                    rack.localPosition=FleetZone switch {
                        0=>new Vector3(0,1.5f,-.638f),6=>new Vector3(0,1.936f,-.046f),
                        1=>new Vector3(0,1.84f,-.64f),_=>new Vector3(0,1.998f,-.62f)};
                    BuildFleetMesh(rack,LocalModel("rack"),0);
                }
                return;
            }
            BuildFleetMesh(root,key,0);
            if(key.StartsWith("Traffic/ny_"))
            {
                var cabin=root.GetComponent<FleetSuspension>().Body;
                var cloth=FleetFinish("Crew fabric",Color.white,0);
                bool bus=key=="Traffic/ny_bus",patrol=key=="Traffic/ny_patrol";
                int model=bus?10:patrol?14:new[]{0,6,11,15,16,17}[root.GetSiblingIndex()%6];
                RiverCrowd.SeatOccupant(cabin,model,bus?new Vector3(-.643f,1.79f,5.02f):
                    new Vector3(-.415f,patrol?.756f:.61f,.047f),cloth,true,bus);
                if(bus)
                {
                    RiverCrowd.SeatOccupant(cabin,15,new Vector3(.84f,1.77f,2.04f),cloth,false,true);
                    RiverCrowd.SeatOccupant(cabin,6,new Vector3(-.84f,1.77f,.64f),cloth,false,true);
                    RiverCrowd.SeatOccupant(cabin,17,new Vector3(.84f,1.77f,-2.34f),cloth,false,true);
                    RiverCrowd.SeatOccupant(cabin,16,new Vector3(-.84f,1.77f,-3.12f),cloth,false,true);
                }
            }
            if(key=="Traffic/ny_patrol")
            {
                var body=root.GetComponent<FleetSuspension>().Body;
                for(int s=-1;s<=1;s+=2)
                {
                    var lens=FleetPart(body,Beacon(s<0),new Vector3(s*.334f,2,0),new Vector3(.63f,.102f,.284f));
                    lens.name=s<0?"Patrol red":"Patrol blue";
                }
                body.gameObject.AddComponent<CheckpointFlash>().Configure(Beacon(true),Beacon(false));
            }
            if(key.EndsWith("_logger"))
            {
                // Deck top, load centre and usable bed length from build_local_traffic.py.
                var bed=FleetZone switch {
                    0=>new Vector3(1.145f,-.97f,6.18f),6=>new Vector3(1.198f,-1.69f,5.98f),
                    1=>new Vector3(1.167f,-1.47f,6.30f),_=>new Vector3(1.278f,-1.04f,6.40f)};
                LogTruckBuilder.AddLoad(root,root.GetComponent<FleetSuspension>().Body,bed.x,bed.y,bed.z);
            }
        }

        private void TrafficPreview()
        {
            var stand=new GameObject("Traffic review").transform;
            bool heavy=HasCommandLineFlag("-freight");
            bool inspect=HasCommandLineFlag("-passengers");
            bool check=HasCommandLineFlag("-crashcheck");
            if(check)
            {
                // Test every layout on a disposable stand. No controller or live traffic changes.
                foreach(var type in new[]{"bus","utility","logger","tanker","carrier","delivery","ambulance","fire"})
                {
                    var test=new GameObject("Panel inspection").transform;
                    if(type=="ambulance" || type=="fire") BuildResponse(test,type=="ambulance"?1:2);
                    else BuildCivilian(test,LocalModel(type));
                    TryGetLocalFootprint(test.gameObject,out float l,out float w);
                    test.gameObject.AddComponent<CarCrashDamage>().VerifyPanels(test.GetComponent<FleetSuspension>().Body,l,w);
                    test.gameObject.SetActive(false);
                    Destroy(test.gameObject);
                }
            }
            void Place(string type,float x,float z,int paint=0)
            {
                var holder=new GameObject(type).transform;
                holder.SetParent(stand,false);
                BuildCivilian(holder,type.StartsWith("Traffic/")?type:LocalModel(type),paint);
                if(check && inspect)
                {
                    TryGetLocalFootprint(holder.gameObject,out float l,out float w);
                    var body=holder.GetComponent<FleetSuspension>().Body;
                    var damage=holder.gameObject.AddComponent<CarCrashDamage>();
                    damage.VerifyPanels(body,l,w);
                    float end=HasCommandLineFlag("-tail")?-1:1;
                    var contact=x>0 && z>0 ? new Vector3(w-.12f,.81f,.22f) :
                        new Vector3(x>0?.13f:.68f,.71f,end*(l-.09f));
                    if(z<0 && HasCommandLineFlag("-mechanics"))
                        contact=new Vector3(w-.12f,.51f,end*(l-.82f));
                    if(HasCommandLineFlag("-gearview"))
                    {
                        foreach(var r in holder.GetComponentsInChildren<Renderer>()) r.enabled=false;
                        var rig=holder.GetComponent<FleetSuspension>();
                        rig.FitInternals(l);
                        foreach(var r in body.Find("Powertrain mounts").GetComponentsInChildren<Renderer>()) r.enabled=true;
                        if(HasCommandLineFlag("-internalview"))
                        {
                            rig.InspectMotion();
                            holder.localRotation=Quaternion.Euler(0,114,0);
                            holder.localPosition=Vector3.up*.26f-holder.localRotation*new Vector3(0,0,l-1.02f);
                            return;
                        }
                    }
                    else damage.Impact(body,contact,z<0?(x>0?.95f:.64f):(x>0?.46f:.23f));
                }
                holder.localRotation=Quaternion.Euler(0,inspect?(HasCommandLineFlag("-tail")?52:128):heavy?70:113,0);
                holder.localPosition=new Vector3(x,0,z);
            }
            if(inspect)
            {
                for(int i=0;i<4;i++)
                {
                    if(HasCommandLineFlag("-internalview") && i!=(FleetZone==0 || FleetZone==1 || FleetZone==6?0:1)) continue;
                    Place(PassengerKey(i),i%2==0?-3.52f:3.52f,i<2?3.31f:-3.53f,FleetZone switch {
                        0=>new[]{10,3,7,4}[i],6=>new[]{5,2,11,8}[i],
                        1=>new[]{4,6,3,7}[i],_=>new[]{12,7,5,6}[i]});
                }
            }
            else if(heavy)
            {
                Place("logger",-5.9f,5.3f);
                Place("carrier",5.9f,5.3f);
                Place("tanker",-5.9f,-4.7f);
                Place("delivery",5.9f,-4.7f);
            }
            else
            {
                for(int i=0;i<4;i++) Place(PassengerKey(i),(i-1.5f)*6,5.6f,2+i*2);
                Place("bus",-3.74f,-4.03f);
                Place("utility",6.91f,-4.03f);
            }
            FleetDeck(stand,HasCommandLineFlag("-internalview")?.54f:inspect?4.62f:7.27f);
        }

        private string ResponseKey(int service)=>"Response/"+(IsCityRun?"mesa":Region)+(service==1?"_ambulance":"_fire");

        // See Tools/Blender/build_response_chassis.py for mesh stations and finish indices.
        private Renderer[] BuildResponse(Transform root,int service)
        {
            return BuildFleetMesh(root,ResponseKey(service),service);
        }

        private Renderer[] BuildFleetMesh(Transform root,string key,int service,int paint=-1)
        {
            var source=Resources.Load<TextAsset>(key);
            byte[] data=source?source.bytes:null;
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            if(data==null)
                data=System.IO.File.ReadAllBytes(System.IO.Path.Combine(Application.streamingAssetsPath,key+".bytes"));
#endif
            if(data==null) throw new System.IO.FileNotFoundException(key);
            using var reader=new System.IO.BinaryReader(new System.IO.MemoryStream(data));
            bool accessory=key.EndsWith("_rack");
            if(reader.ReadUInt32()!=(accessory?0x31465252u:0x32465252u)) throw new System.IO.InvalidDataException(key);
            int groups=reader.ReadInt32();
            var lights=new Renderer[2];
            List<Renderer>[] circuits=null;
            Vector3 nose=Vector3.zero;
            var model=new GameObject(key).transform;
            model.SetParent(root,false);
            var owner=model.gameObject.AddComponent<ResponseGeometry>();
            FleetSuspension suspension=null;
            if(!accessory)
            {
                suspension=root.gameObject.AddComponent<FleetSuspension>();
                suspension.Kit=GetGearKit();
                suspension.ReadLayout(reader,model,HasCommandLineFlag("-wheelcheck"));
            }
            Transform[] leaves=key=="Traffic/ny_bus"?new Transform[4]:null;
            var total=0;
            for(int i=0;i<groups;i++)
            {
                int slot=reader.ReadInt32(),count=reader.ReadInt32(),num=reader.ReadInt32();
                if(count<3 || count>65535 || num<3 || num>300000 || num%3!=0)
                    throw new System.IO.InvalidDataException(key);
                var points=new Vector3[count];
                var normals=new Vector3[count];
                var uv=new Vector2[count];
                Vector3 Vector()=>new Vector3(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());
                Vector3 origin=Vector3.zero;
                for(int j=0;j<count;j++)
                {
                    var point=Vector();
                    if((slot==15 || slot==16) && j==0) origin=point;
                    points[j]=point-origin;
                    normals[j]=Vector();
                    uv[j]=new Vector2(reader.ReadSingle(),reader.ReadSingle());
                }
                var triangles=new int[num];
                for(int j=0;j<num;j++) triangles[j]=reader.ReadInt32();
                total+=num/3;
                var mesh=new Mesh{name=key+" "+slot,vertices=points,normals=normals,uv=uv,triangles=triangles};
                owner.Parts.Add(mesh);
                // Runtime body meshes are unique per vehicle. Keep the panels
                // readable for local dents; wheels and roof accessories stay rigid.
                mesh.UploadMeshData(accessory || slot==21);
                if(slot==21 && suspension)
                {
                    suspension.BuildWheels(mesh,WheelFinish());
                    continue;
                }
                var parent=model;
                if(leaves!=null && slot>=22 && slot<34)
                {
                    int leaf=(slot-22)/3;
                    if(!leaves[leaf])
                    {
                        leaves[leaf]=new GameObject("Transit leaf "+leaf).transform;
                        leaves[leaf].SetParent(model,false);
                    }
                    parent=leaves[leaf];
                    slot=((slot-22)%3) switch { 0=>1,1=>4,_=>7 };
                }
                var mat=slot>=17 && slot<=20 ? RoadLamps.Idle(slot-17) : paint>=0 && slot==9
                    ? FleetFinish("Passenger enamel "+paint,RodinPaints[paint]??new Color(.44f,.49f,.53f),.39f)
                    : service==0?CivilFinish(key,slot):ResponseFinish(slot,service);
                var part=new GameObject(mat.name);
                part.transform.SetParent(parent,false);
                part.transform.localPosition=origin;
                part.AddComponent<MeshFilter>().sharedMesh=mesh;
                var renderer=part.AddComponent<MeshRenderer>();
                renderer.sharedMaterial=mat;
                if(slot>=17 && slot<=20)
                {
                    circuits??=new List<Renderer>[4];
                    circuits[slot-17]=new List<Renderer>{renderer};
                    if(slot==17) nose=mesh.bounds.center;
                    renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                }
                else if(slot==15 || slot==16)
                {
                    renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                    lights[slot-15]=renderer;
                }
            }
            if(leaves!=null) model.gameObject.AddComponent<CityCabin>().Leaves=leaves;
            if(circuits!=null) RoadLamps.Register(root,circuits,nose);
            if(service!=0 && (!lights[0] || !lights[1])) throw new System.IO.InvalidDataException(key+" warning lamps");
            Debug.Log($"RR_CHASSIS {key} triangles={total}");
            return lights;
        }

        private void EquipPatrol(Transform root,Bounds b,bool stationaryBar)
        {
            PatrolLenses(root,b);
            float w=b.extents.x,l=b.extents.z,h=b.size.y;
            var black=FleetFinish("Fleet graphite",new Color(.053f,.068f,.084f));
            Renderer Box(Material mat,float x,float y,float z,float dx,float dy,float dz)=>
                FleetPart(root,mat,new Vector3(x,y,z),new Vector3(dx,dy,dz));
            float mid=-.02f*l,y=h*.465f,span=l*.81f;
            float side=PolizeiLivery.SideAt(root,root.GetChild(0).gameObject,y,mid-span*.44f,mid+span*.44f,b);
            for(int s=-1;s<=1;s+=2)
                FleetPart(root,FleetPanel(0,false),new Vector3(s*(side+.011f),y,mid),new Vector3(span,.302f,1),true,-90*s);
            FleetPart(root,FleetPanel(0,true),new Vector3(0,h*.415f,-l-.008f),new Vector3(w*1.11f,.267f,1),true);
            // Front protection on the two high-clearance units.
            if(FleetZone!=0)
            {
                for(int s=-1;s<=1;s+=2) Box(black,s*.38f,.561f,l+.029f,.073f,.56f,.096f);
                Box(black,0,.73f,l+.077f,1.12f,.062f,.055f);
                Box(black,0,.421f,l+.077f,.94f,.063f,.055f);
            }
            Box(black,.26f,h-.033f,-.57f,.015f,.49f,.015f);
            if(!stationaryBar) return;
            Box(black,0,h+.043f,-.1f,1.23f,.077f,.23f);
            for(int s=-1;s<=1;s+=2)
                Box(FleetFinish(s<0 && AmericanLights?"Patrol red":"Patrol blue",s<0 && AmericanLights?Color.red:Color.blue),
                    .359f*s,h+.107f,-.1f,.49f,.09f,.214f);
        }

        internal bool FitPolice(Transform parent,out Bounds b,bool bar=false)
        {
            b=default;
            if(FleetZone<0 && !IsCityRun) return false;
            int index=RodinCars.FindIndex(c=>c.Name.StartsWith(Cruiser));
            if(index<0) return false;
            var body=new GameObject("Local police "+Region);
            if(!BuildRodinVisual(body.transform,body.name,RodinModelPrefix+index,PolicePaint) ||
                !TryGetCombinedBounds(body,out b))
            {
                Destroy(body);
                return false;
            }
            EquipPatrol(body.transform,b,bar);
            if(bar) body.AddComponent<CheckpointFlash>().Configure(Beacon(AmericanLights),Beacon(false));
            body.transform.SetParent(parent,false);
            body.transform.localPosition=Vector3.down*.4f;
            return true;
        }

        private void AddResponseTraffic(Transform parent,float start)
        {
            int index=RodinCars.FindIndex(c=>c.Name.StartsWith(Cruiser));
            if(index>=0) CreateTrafficVehicle(parent,"Local patrol",RodinModelPrefix+index,Color.white,
                start+493f,.5f,73,-1,false,0);
            if(FleetZone!=0)
            {
                AddWorkingVehicle(parent,start,"ambulance",TrafficCarController.VehicleRole.Ambulance,745,.5f,76,-1);
                AddWorkingVehicle(parent,start,"fire",TrafficCarController.VehicleRole.FireTruck,1100,-.5f,67,1);
            }
        }

        // Verification only. Inspect the same models under the current biome's lighting.
        private void FleetPreview()
        {

            var stand=new GameObject("Fleet review").transform;
            for(int k=0;k<3;k++)
            {
                string kind=k==0?Cruiser:ResponseKey(k);
                var holder=new GameObject(kind).transform;
                if(k==0)
                {
                    var cop=holder.gameObject.AddComponent<PoliceVehicleController>();
                    cop.Initialize(null,1,0,0);
                    cop.enabled=false;
                    if(!holder.Find("Local police "+Region)) Debug.LogError("Regional pursuit model missing");
                }
                else
                {
                    BuildResponse(holder,k);
                }
                Debug.Log($"RR_FLEET_VIEW {Region} {kind}");
                holder.SetParent(stand,false);
                holder.localRotation=Quaternion.Euler(0,HasCommandLineFlag("-fleetfront")?122:65,0);
                holder.localPosition=new Vector3(k==0?-4.18f:k==1?3.13f:0,k==0?.4f:0,k==2?-4.84f:3.84f);
            }
            FleetDeck(stand,5.37f);
        }

        private void FleetDeck(Transform stand,float size)
        {
            stand.position=Vector3.up*2500;
            var deck=GameObject.CreatePrimitive(PrimitiveType.Cube);
            deck.transform.position=stand.position-Vector3.up*.111f;
            deck.transform.localScale=new Vector3(180,.22f,180);
            deck.GetComponent<Renderer>().sharedMaterial=FleetFinish("Fleet apron",new Color(.285f,.301f,.32f),0);
            Camera.main.gameObject.AddComponent<FleetCamera>().Size=size;
        }
    }

    [DefaultExecutionOrder(26002)]
    internal sealed class LocalTransit : MonoBehaviour
    {
        internal FleetSuspension Rig;
        internal CityCabin Cabin;
        internal bool Inspect,Brake;
        internal int Signal;
        private Vector3 last,heading;
        internal float Steering;
        internal readonly Transform[] Riders=new Transform[2];
        internal readonly RoadRageBootstrap.IStreetFigure[] Figures=new RoadRageBootstrap.IStreetFigure[2];
        private int next;
        private bool departing;
        internal int Next=>next;
        private float clock;
        private int phase=-1;
        private void OnDisable(){heading=Vector3.zero;}
        internal void Stop(float t,bool brake,int signal,bool riders)
        {
            if(departing && t<0)
            {
                next=1-next;
                departing=false;
            }
            if(t>=7) departing=true;
            clock=t;
            for(int i=0;i<2;i++)
                if(Riders[i]) Riders[i].gameObject.SetActive(riders && t>-30);
            Brake=brake;
            Signal=signal;
            float distance=Vector3.Distance(last,transform.position);
            if(heading!=Vector3.zero && distance<5)
            {
                float yaw=Vector3.SignedAngle(heading,transform.forward,Vector3.up);
                Steering=Mathf.Clamp(yaw*7/Mathf.Max(.08f,distance),-32,32);
                Rig.RollTransit(distance,Steering);
            }
            heading=transform.forward;
            last=transform.position;
            float opening=Mathf.Clamp01(Mathf.Min((t-.2f)/.69f,(6.62f-t)/.75f));
            Cabin.Doors(opening);
            if(!Inspect) return;
            int step=t<0?0:t<.9f?1:t<3.3f?2:t<5.87f?3:t<6.62f?4:t<7?5:6;
            if(step==phase) return;
            phase=step;
            Debug.Log($"RR_TRANSIT phase={step} time={t:F2} open={opening:F2} leaves={Cabin.Leaves.Length} riders={riders} brake={brake}");
        }
        private void LateUpdate()
        {
            if(!Inspect || !Camera.main) return;
            var cam=Camera.main;
            bool rear=clock>3.35f && clock<5.8f;
            Vector3 aim=transform.TransformPoint(1.2f,1.29f,rear?-1.25f:4.23f);
            var eye=transform.TransformPoint(3.12f,1.68f,rear?-5.74f:7.9f);
            cam.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(aim-eye));
            cam.fieldOfView=51;
        }
    }

    internal sealed class CityCabin : MonoBehaviour
    {
        internal System.Action<float,float,float> Pose;
        internal Transform[] Leaves;
        private TrafficCarController driver;
        private LocalTransit service;
        private float elapsed,turn,load,previous;
        private void Start()
        {
            driver=GetComponentInParent<TrafficCarController>();
            service=GetComponentInParent<LocalTransit>();
            if(driver) previous=driver.SpeedKph;
        }

        private void LateUpdate()
        {
            float dt=Time.deltaTime;
            if(dt<=0 || !Camera.main) return;
            float distance=(transform.position-Camera.main.transform.position).sqrMagnitude;
            if(distance>115*115) return;
            elapsed+=dt;
            if(elapsed<(distance>35*35?.083f:.024f)) return;
            float steer=service?service.Steering/32:0,braking=0;
            if(driver)
            {
                if(driver.IsWreck) return;
                steer=Mathf.Clamp(driver.LampSteering*.5f,-1,1);
                braking=Mathf.Clamp((previous-driver.SpeedKph)/(elapsed*18),-.35f,1);
                previous=driver.SpeedKph;
            }
            turn=Mathf.MoveTowards(turn,steer,elapsed*3);
            load=Mathf.MoveTowards(load,braking,elapsed*4);
            Pose?.Invoke(elapsed,turn,load);
            elapsed=0;
        }

        internal void Doors(float amount)
        {
            // Plug out of the seals first, then telescope aft, clear of the mirror.
            float lift=Mathf.SmoothStep(0,1,Mathf.InverseLerp(0,.31f,amount));
            float slide=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.26f,1,amount));
            for(int i=0;i<Leaves.Length;i++)
                if(Leaves[i]) Leaves[i].localPosition=new Vector3((.132f+.115f*(i%2))*lift,0,-(.73f+.704f*(i%2))*slide);
        }
    }

    [DefaultExecutionOrder(26001)]
    internal sealed class NYFleetCamera : MonoBehaviour
    {
        internal readonly Transform[] Cars=new Transform[3];
        float time;
        void LateUpdate()
        {
            time+=Time.unscaledDeltaTime;
            int i=(int)(time/2)%3;
            Transform t=Cars[i];
            if(!t || !Camera.main) return;
            var cam=Camera.main;
            var target=t.TransformPoint(0,i==2?1.47f:.81f,0);
            var eye=target+t.rotation*(i==2?new Vector3(11,2,10):new Vector3(4.8f,1.02f,4.8f));
            cam.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye));
            cam.fieldOfView=36;
        }
    }

    internal sealed class ResponseGeometry : MonoBehaviour
    {
        internal readonly List<Mesh> Parts=new();
        private void OnDestroy()
        {
            foreach(var mesh in Parts) if(mesh) Destroy(mesh);
        }
    }

    internal sealed class CheckpointFlash : MonoBehaviour
    {
        private Renderer left,right;
        internal void Configure(Material a,Material b)
        {
            var all=GetComponentsInChildren<Renderer>();
            foreach(var r in all)
            {
                if(r.name!="Patrol red" && r.name!="Patrol blue") continue;
                if(r.transform.localPosition.x<0) { left=r; r.sharedMaterial=a; }
                else { right=r; r.sharedMaterial=b; }
            }
        }
        private void Update()
        {
            var phase=Mathf.Repeat(Time.time*2.8f,1)<.5f;
            if(left) left.enabled=phase;
            if(right) right.enabled=!phase;
        }
    }

    [DefaultExecutionOrder(25000)]
    internal sealed class FleetCamera : MonoBehaviour
    {
        internal float Size;
        private void LateUpdate()
        {
            var cam=GetComponent<Camera>();
            cam.orthographic=true;
            cam.orthographicSize=Size;
            transform.rotation=Quaternion.Euler(33,0,0);
            transform.position=new Vector3(0,2501.45f,-.65f)-transform.forward*23;
        }
    }
}
