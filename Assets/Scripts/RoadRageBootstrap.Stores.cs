using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace RoadRage.UnityRemake
{
    public sealed partial class RoadRageBootstrap
    {
        private enum Business { Bank, Cafe, Retail, Hotel, Office, Dining, Pharmacy, Residence, Subway }
        private static readonly string[][] Names =
        {
            new[]{"UNION BANK","MERIDIAN BANK","EAST BANK"},
            new[]{"OAK COFFEE","MORNING CUP","CAFE ROSE"},
            new[]{"M A R L O W","FORM STUDIO","ATELIER 9"},
            new[]{"HOTEL LINDEN","THE BELMONT","PARK GRAND"},
            new[]{"PARK PLAZA","STERLING","NORTH TOWER"},
            new[]{"VIA ROMA","EAST PIZZA","BISTRO 46"},
            new[]{"PARK PHARMACY","CITY DRUGS","EAST RX"},
            new[]{"THE COURT","PARK HOUSE","THE ROWAN"}
        };
        private static readonly string[] ShopColors = { "Park Navy","Park Teal","CS Black Iron","Park Wine",
            "CS Black Iron","Park Wine","Park Teal","CS Newsstand Green" };
        private readonly List<(float along,float x,Business kind)> places = new();
        private readonly Dictionary<(int building,int wall,int unit),Business> tenants = new();
        private readonly Vector4[] reflectedCars = new Vector4[10];
        private readonly List<Transform> hotelDoors = new();
        private readonly List<TextMesh> adSigns = new();
        private readonly List<MeshRenderer> shopLabels = new();
        private float lastLabelUpdate;
        private static readonly string[] NightAds = {"NIGHT LINE","ORBIT","AFTER HOURS","METRO 24"};
        private static readonly string[] MarketNames = {"Jade Kitchen","Pearl Tea","Dim Sum","Harbour Goods","East Market","Lotus Trading"};
        private static readonly string[] Ads = {"CITY\nLIVE","JAZZ\n8 PM","ART\nWEEK","RUN\nNYC"};
        private static readonly Color[] AdColors = {new Color(.03f,.32f,.83f),new Color(.91f,.05f,.21f),
            new Color(.04f,.55f,.41f),new Color(.88f,.26f,.02f)};
        private int adFrame = -1;
        private Font shopFont;
        private Material shopText;
        private const string Iron="CS Black Iron", Metal="CS Brushed Steel", Gold="Park Brass", Lit="Park Light";

        private void CreateStoreMaterials()
        {
            shopFont = Resources.Load<Font>("Fonts/RobotoCondensed-Bold");
            var textShader = Resources.Load<Shader>("ShopText");
            if (shopFont && textShader && !shopText)
                shopText = new Material(textShader) { name = "Shop Text", mainTexture = shopFont.material.mainTexture };
            places.Clear();
            hotelDoors.Clear();
            adSigns.Clear();
            shopLabels.Clear();
            lastLabelUpdate=float.NegativeInfinity;
            adFrame=-1;
            var file = Resources.Load<TextAsset>("Biomes/Routes/park_places");
            if (file != null)
            foreach (var row in file.text.Split('\n'))
            {
                var f = row.Split(',');
                if (f.Length == 5 && System.Enum.TryParse(f[2],out Business kind))
                    places.Add((float.Parse(f[0],CultureInfo.InvariantCulture),float.Parse(f[1],CultureInfo.InvariantCulture),kind));
            }
            Debug.Log($"RR_PARK_PLACES {places.Count} points");
            MakeMaterial("Park Navy",new Color(.035f,.12f,.24f));
            MakeMaterial("Park Teal",new Color(.01f,.29f,.245f));
            MakeMaterial("Park Wine",new Color(.39f,.045f,.062f));
            MakeMaterial(Gold,new Color(.86f,.62f,.28f),.66f,.56f);
            MakeMaterial("Park Walnut",new Color(.42f,.23f,.135f));
            var glass=Resources.Load<Shader>("ParkGlass");
            if (glass != null && glass.isSupported)
                materials["Park Glass"]=new Material(glass){name="Park Glass"};
            void Glow(string key,Color color,float power)
            {
                var m=MakeMaterial(key,color);
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor",color*power);
            }
            Glow(Lit,new Color(1,.78f,.48f),ManhattanNight?2.6f:1.1f);
            Glow("Park Interior",new Color(.87f,.69f,.49f),ManhattanNight?.57f:.19f);
            Glow("Park Cross",new Color(.04f,1,.55f),1.8f);
            Glow("Park Neon",new Color(1,.055f,.012f),ManhattanNight?2.6f:.74f);
            Glow("Park Screen",new Color(.02f,.26f,.55f),.7f);
            for(int i=0;i<Ads.Length;i++) Glow("Park Ad "+i,AdColors[i]*.36f,1);
        }

        private void UpdateShopReflections()
        {
            // Don't submit lettering too small to read in the chase camera.
            float player=TrafficCarController.PlayerDistance;
            if(Mathf.Abs(player-lastLabelUpdate)>8 || RiverShot=="walk" || RiverShot=="shops")
            {
                lastLabelUpdate=player;
                var view=(RiverShot=="walk" || RiverShot=="shops") && Camera.main ? Camera.main.transform.position : RoadPath.Center(player);
                for(int i=shopLabels.Count-1;i>=0;i--)
                {
                    var label=shopLabels[i];
                    if(!label) { shopLabels.RemoveAt(i); continue; }
                    float gap=Vector3.Distance(label.transform.position,view);
                    label.enabled=gap<160;
                }
            }
            for(int i=hotelDoors.Count-1;i>=0;i--)
            {
                var pivot=hotelDoors[i];
                if(!pivot) { hotelDoors.RemoveAt(i); continue; }
                if(Vector3.Distance(pivot.position,RoadPath.Center(player))<90)
                    pivot.localRotation=Quaternion.Euler(0,Time.time*27f,0);
            }
            int frame=Mathf.FloorToInt(Time.time*.33f);
            if(frame!=adFrame)
            {
                adFrame=frame;
                for(int i=adSigns.Count-1;i>=0;i--)
                {
                    var sign=adSigns[i];
                    if(!sign) { adSigns.RemoveAt(i); continue; }
                    sign.text=(biomeName==Biomes[5]?NightAds:Ads)[(frame+Mathf.RoundToInt(sign.transform.position.z)) & 3];
                }
                for(int i=0;i<Ads.Length;i++)
                    materials["Park Ad "+i].SetColor("_EmissionColor",AdColors[(frame+i)&3]);
            }
            if (!materials.TryGetValue("Park Glass",out var glass)) return;
            int count=0;
            if (car != null) reflectedCars[count++]=car.transform.position;
            var traffic=TrafficCarController.All;
            for(int i=0;i<traffic.Count && count<reflectedCars.Length;i++)
            {
                var t=traffic[i];
                if (!t || Mathf.Abs(t.RoadDistance-TrafficCarController.PlayerDistance)>75) continue;
                var p=t.transform.position;
                reflectedCars[count++]=new Vector4(p.x,p.y,p.z,(i%4)*.31f);
            }
            glass.SetInt("_ParkCount",count);
            glass.SetVectorArray("_ParkCars",reflectedCars);
        }

        private void Lettering(string words,Vector3 p,Vector3 normal,float height,float width,bool ad=false)
        {
            if (!shopFont) return;
            var go=Adopt(new GameObject("CitySample Sign "+words));
            go.transform.SetPositionAndRotation(p,Quaternion.LookRotation(-normal,Vector3.up));
            var text=go.AddComponent<TextMesh>();
            text.font=shopFont;
            text.fontSize=64;
            text.anchor=TextAnchor.MiddleCenter;
            text.characterSize=height*.21f;
            text.text=words;
            if(ad) adSigns.Add(text);
            var renderer=go.GetComponent<MeshRenderer>();
            shopLabels.Add(renderer);
            renderer.sharedMaterial=shopText ? shopText : shopFont.material;
            renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows=false;
            var size=renderer.localBounds.size;
            go.transform.localScale=Vector3.one*Mathf.Min(width/Mathf.Max(.01f,size.x),height/Mathf.Max(.01f,size.y));
        }

        private static int Units(float width)=>Mathf.Clamp(Mathf.RoundToInt(width/13f),1,6);

        private void AssignTenants()
        {
            tenants.Clear();
            var slots=new List<(int building,int wall,int unit,Vector3 p)>();
            foreach(var b in parkAvenue.Buildings)
            {
                if(b.Height<6 || b.Setback>52) continue;
                bool ccw=VillageMesh.SignedArea(b.Ring)>0;
                for(int k=0;k<b.Ring.Length;k++)
                {
                    var a=b.Ring[k];
                    var edge=b.Ring[(k+1)%b.Ring.Length]-a;
                    var mid=a+edge*.5f;
                    float width=edge.magnitude;
                    if(width<7 || Mathf.Abs(mid.x)>=40 || Mathf.Abs(edge.z)<=width*.87f ||
                       edge.z*Mathf.Sign(mid.x)*(ccw?1:-1)>0) continue;
                    int count=Units(width);
                    for(int i=0;i<count;i++)
                        slots.Add((b.Id,k,i,a+edge*((i+.5f)/count)));
                }
            }
            // Match the closest available doorway on the same side first.
            // A point can label only one unit, even across chunk boundaries.
            var candidates=new List<(float cost,int point,int slot)>();
            for(int i=0;i<places.Count;i++)
            {
                var record=places[i];
                if(record.kind==Business.Subway) continue;
                for(int j=0;j<slots.Count;j++)
                {
                    var p=slots[j].p;
                    float dz=Mathf.Abs(p.z-record.along);
                    if(p.x*record.x>0 && dz<17)
                        candidates.Add((dz+.35f*Mathf.Abs(p.x-record.x),i,j));
                }
            }
            candidates.Sort();
            var used=new HashSet<int>();
            foreach(var candidate in candidates)
            {
                var s=slots[candidate.slot];
                var key=(s.building,s.wall,s.unit);
                if(tenants.ContainsKey(key) || !used.Add(candidate.point)) continue;
                tenants.Add(key,places[candidate.point].kind);
            }
            Debug.Log($"RR_PARK_TENANTS {tenants.Count} businesses, hotel={tenants.ContainsValue(Business.Hotel)}");
        }

        private Business ChooseBusiness(Vector3 p,int hash,bool glass)
        {
            float along=Mathf.Repeat(p.z,parkAvenue.Length);
            var kind=along>1350 && hash%3!=0 ? Business.Residence :
                glass && hash%3==0 ? Business.Office : ((hash>>5)%6) switch
                {
                    0=>Business.Pharmacy, 1=>Business.Dining, 2=>Business.Cafe,
                    3=>Business.Office, _=>Business.Retail
                };
            return kind;
        }

        private void DressCorner(VillageMesh m,int block,int side,float z,float half,float start,float end)
        {
            Vector3 P(float x,float y,float d)=>new Vector3(x*side,y,d);
            void Box(string mat,float x,float y,float d,float width,float height,float length)
                =>m.Box(mat,P(x,y,d),Vector3.right*(width*.5f),Vector3.forward*(length*.5f),height);
            float pole=RoadPath.HalfWidth+1.15f;
            float sign=z+side*(half+1.35f);
            Box("CS Newsstand Green",pole,3.66f,sign,2.64f,.56f,.14f);
            Lettering($"E {46+block} ST",P(pole,3.94f,sign-.081f),Vector3.back,.4f,2.37f);
            Box("CS Newsstand Green",pole,4.24f,sign,.14f,.5f,2.1f);
            Lettering("PARK AV",P(pole-.08f,4.49f,sign),Vector3.left*side,.37f,1.95f);
            if (!RichDetailBudget) return;
            int seed=BlockHash(block+17,side);
            float mid=(start+end)*.5f;
            // Park on the cross street beyond its zebra crossing.
            if (half>3.3f && (seed%3!=0 || block<4))
                ParkVehicle(m,P(22.5f,.04f,z+side*(half-1.6f)),side,(block+(side>0?1:0))%3==0);
            Box("Park Navy",15.4f,.15f,start+3.3f,.77f,1.09f,.63f);
            Box("CS Sedan Blue",15.4f,1.24f,start+3.3f,.8f,.21f,.7f);
            Box(Iron,15.4f,1.15f,start+2.975f,.51f,.07f,.035f);
            Lettering("MAIL",P(15.4f,.85f,start+2.97f),Vector3.back,.18f,.58f);
            float bed=end-8;
            Box("CS Cafe Stone",15.3f,.15f,bed,.89f,.57f,1.87f);
            Box("CS Newsstand Green",15.3f,.72f,bed,.83f,.23f,1.78f);
            for(int j=0;j<9;j++)
                Box(j%2==0?"CS Sedan Red":"CS Taxi Yellow",15.3f+.22f*Mathf.Sin(j*5),.94f,bed-.73f+j*.18f,.16f,.13f,.15f);

            // A stairwell along the side street at the mapped subway entrance.
            foreach(var point in places)
            {
                if(point.kind!=Business.Subway || point.x*side<=0 ||
                   Mathf.Abs(point.along-parkAvenue.Streets[block])>25) continue;
                float x=Mathf.Abs(point.x), d=z+Mathf.Sign(point.along-parkAvenue.Streets[block])*(half+1.4f);
                Box(Iron,x,.16f,d,5,.04f,2);
                for(int j=0;j<7;j++) Box("CS Manhole Iron",x-2.36f+j*.31f,.2f,d,.25f,.02f,1.87f);
                for(int s=-1;s<=1;s+=2)
                {
                    Box("CS Newsstand Green",x,1.12f,d+s,5,.15f,.13f);
                    for(int j=0;j<=12;j++) Box(Iron,x-2.45f+j*.403f,.18f,d+s,.055f,1,.055f);
                    Box(Iron,x-2.47f,.16f,d+s,.13f,2.23f,.13f);
                    Box("Park Cross",x-2.47f,2.36f,d+s,.32f,.33f,.32f);
                }
                Box(Iron,x,1.23f,d-1,4,.62f,.14f);
                Lettering("Subway",P(x,1.53f,d-1.08f),Vector3.back,.47f,3.6f);
            }
            if(seed%4==0)
            {
                Box("CS Newsstand Green",15.45f,.15f,mid,1.55f,2.53f,3.2f);
                Box(Iron,15.45f,2.66f,mid,1.84f,.26f,3.5f);
                Box("Park Interior",14.65f,.95f,mid,.12f,1.41f,2.95f);
                for(int j=0;j<6;j++) Box(j%2==0?"CS Bus White":"Park Wine",14.51f,.98f,mid-1.15f+j*.44f,.26f,.52f,.39f);
                Lettering("NEWS",P(15.45f,2.15f,mid-1.62f),Vector3.back,.42f,1.4f);
            }
            else if(seed%4==1)
            {
                Box(Iron,15.43f,.15f,mid,1.42f,2.95f,.3f);
                int phase=Mathf.RoundToInt(mid-.215f)&3;
                Box("Park Ad "+phase,15.43f,.41f,mid-.17f,1.29f,2.55f,.065f);
                Lettering(Ads[(phase+Mathf.Max(0,adFrame))&3],P(15.43f,1.75f,mid-.215f),Vector3.back,1.4f,1.02f,true);
            }
            if(seed%9==0)
            {
                Box("CS Newsstand Green",17.28f,3.58f,mid-10,3.1f,.54f,12);
                for(int j=0;j<=4;j++)
                {
                    var foot=P(15.86f,.15f,mid-16+j*3);
                    m.Beam(Metal,foot,foot+Vector3.up*3.5f,.069f);
                    if(j<4)m.Beam(Metal,foot,foot+Vector3.up*3.5f+Vector3.forward*3,.043f);
                    m.Beam(Metal,foot+Vector3.up*3.39f,foot+Vector3.up*3.39f+Vector3.right*side*2.98f,.066f);
                }
            }
        }

        private void ParkVehicle(VillageMesh m,Vector3 p,int side,bool van)
        {
            var root=Adopt(new GameObject("CitySample Parked vehicle")).transform;
            int model=van ? RodinCars.FindIndex(v=>v.Name.StartsWith("car_van_")) : -1;
            if (model>=0) BuildRodinVisual(root,"Delivery",RodinModelPrefix+model);
            else
            {
                var prefab=Resources.Load<GameObject>(ParkedCars[0]);
                if (!prefab) return;
                if (!materials.TryGetValue("Park Cab",out var paint))
                {
                    paint=new Material(materials["Street Racer Atlas"]){name="Park Cab"};
                    paint.mainTexture=Resources.Load<Texture2D>("Vehicles/PolygonStreetRacer_Veh_Tex_Taxi");
                    materials["Park Cab"]=paint;
                }
                var cab=Instantiate(prefab,root);
                cab.transform.localRotation=Quaternion.Euler(0,0,90);
                foreach(var collider in cab.GetComponentsInChildren<Collider>()) collider.enabled=false;
                foreach(var r in cab.GetComponentsInChildren<Renderer>())
                {
                    var mats=r.sharedMaterials;
                    for(int i=0;i<mats.Length;i++)
                        mats[i]=mats[i] && mats[i].name.ToLowerInvariant().Contains("glass") ? materials["Street Racer Glass"] : paint;
                    r.sharedMaterials=mats;
                }
                NormalizeVehicleVisual(cab,4.65f);
                if(TryGetCombinedBounds(cab,out var bounds))
                    m.Box("Taxi Sign",p+Vector3.up*bounds.max.y,Vector3.right*.18f,Vector3.forward*.48f,.25f);
            }
            root.SetPositionAndRotation(p,Quaternion.Euler(0,side*90,0));
        }

        private void BuildStoreRow(VillageMesh mesh,Vector3 mid,Vector3 edge,Vector3 normal,float h,int seed,bool glass,int building,int wall)
        {
            var tangent=edge.normalized;
            int units=Units(edge.magnitude);
            float width=edge.magnitude/units;
            for(int i=0;i<units;i++)
            {
                var centre=mid+edge*((i+.5f)/units-.5f);
                centre.y=.16f;
                int hash=BlockHash(seed,i+19);
                if(!tenants.TryGetValue((building,wall,i),out var kind)) kind=ChooseBusiness(centre,hash,glass);
                float clearance=Mathf.Min(Mathf.Abs(centre.x-tangent.x*width*.5f),Mathf.Abs(centre.x+tangent.x*width*.5f))-17.4f;
                if (clearance<.7f) continue;
                float depth=Mathf.Min(2.35f,clearance);
                Store(mesh,centre,tangent,normal,width,h,depth,kind,seed%3+i);
            }
        }

        private void Store(VillageMesh m,Vector3 c,Vector3 t,Vector3 n,float width,float h,float depth,Business kind,int hash,bool waterfront=false,ShopBlock patrons=null)
        {
            float w=width*.5f;
            var up=Vector3.up;
            var color=ShopColors[(int)kind];
            string name=biomeName==Biomes[7]?MarketNames[(kind==Business.Dining?0:3)+hash%3]:Names[(int)kind][hash%3];
            if(IsCityRun)
            {
                string district=CityId switch {0=>"EIGHT MILE",1=>"BROADWAY",2=>"GRAND",3=>"HARBOR",4=>"63RD",_=>"KENSINGTON"};
                if(hash%4==1) name=district+(kind switch {
                    Business.Cafe=>" COFFEE",Business.Dining=>" GRILL",Business.Bank=>" SAVINGS",Business.Pharmacy=>" RX",_=>" SUPPLY"});
                if(hash%7==2) color="Park Wine";
                else if(hash%7==3) color="Park Navy";
                else if(hash%7==4) color="City Casting";
            }
            bool cafe=kind==Business.Cafe || kind==Business.Dining;
            bool hotel=kind==Business.Hotel;
            bool home=kind==Business.Residence;
            bool bank=kind==Business.Bank;
            bool pharmacy=kind==Business.Pharmacy;
            bool shop=kind==Business.Retail;
            if (!waterfront && chunkRoot && (CircuitActive || biomeName==Biomes[FdrDriveIndex])) shopEntrances.Add((chunkRoot,c+n*depth,n));
            bool ornate=home || hotel || bank;
            var trim=ornate?Gold:Iron;
            float top=h-.89f;
            Vector3 P(float x,float y,float z)=>c+t*x+up*y+n*z;
            void B(string mat,float x,float y,float z,float span,float rise,float thick)
                =>m.Box(mat,P(x,y,z),t*(span*.5f),n*(thick*.5f),rise);
            B(home?"Park Walnut":"Park Interior",0,0,.075f,width,top,.14f);
            B("CS Cafe Stone",0,0,depth*.5f,width,.085f,depth);
            B(color,0,top,depth*.5f,width,.83f,depth+.28f);
            B(trim,0,h-.06f,depth*.5f,width,.12f,depth+.48f);
            B(Lit,0,top-.075f,depth*.66f,width*.91f,.065f,.13f);
            for(int side=-1;side<=1;side+=2)
            {
                B(ornate?"CS Cafe Stone":color,side*(w-.17f),0,depth*.5f,.34f,top,depth+.22f);
                B(trim,side*1.05f,0,depth,.12f,top,.2f);
                B(Gold,side*.13f,.84f,depth+.09f,.038f,.64f,.065f);
                B(Iron,side*(w+1)*.5f,.09f,depth,w-1,.27f,.14f);
            }
            B(trim,0,2.42f,depth,width,.12f,.14f);
            B(trim,0,0,depth,.055f,2.42f,.09f);
            int bays=Mathf.Max(2,Mathf.RoundToInt(width/2.2f));
            for(int j=1;j<bays;j++)
            {
                float x=width*j/bays-w;
                if(Mathf.Abs(x)>1.4f) B(trim,x,.34f,depth,.06f,top-.34f,.09f);
            }
            if(materials.ContainsKey("Park Glass"))
                m.Face("Park Glass",P(-w,.09f,depth),P(w,.09f,depth),P(w,top,depth),P(-w,top,depth));
            Lettering(name,P(0,top+.42f,depth+.16f),n,.61f,width*.83f);
            if (!home && width>8)
            {
                float x=(w-.58f)*Mathf.Sign(t.z);
                var blade=P(x,top+.15f,depth+.83f);
                m.Box(color,blade-up*.6f,t*.11f,n*.81f,1.2f);
                string tag=bank?"BANK":hotel?"HOTEL":pharmacy?"RX":shop?"SHOP":cafe?(kind==Business.Cafe?"CAFE":"EAT"):"PLAZA";
                var signNormal=-t*Mathf.Sign(t.z);
                Lettering(tag,blade+signNormal*.125f,signNormal,.49f,1.46f);
            }
            if(cafe || home || hotel)
            {
                float span=home?3.4f:hotel?Mathf.Min(7,width-.5f):width-.52f;
                B(color,0,2.77f,depth+.66f,span,.20f,1.52f);
                B(trim,0,2.74f,depth+1.4f,span,.055f,.075f);
                if(kind==Business.Dining) B("Park Neon",0,2.72f,depth+1.45f,span,.044f,.05f);
                if(hotel && Mathf.Abs(c.x)-depth>19.3f)
                {
                    B("Park Walnut",2.38f,0,depth+1.51f,.86f,1.06f,.57f);
                    B(Gold,2.38f,1.06f,depth+1.51f,.94f,.076f,.62f);
                    Lettering("VALET",P(2.38f,.78f,depth+1.81f),n,.18f,.74f);
                    B("Park Wine",0,.02f,depth+1.16f,2.18f,.024f,2.35f);
                }
                if(cafe)
                    for(float x=-span*.5f+.27f;x<span*.5f;x+=.87f)
                        B("CS Bus White",x,2.77f,depth+1.43f,.25f,.2f,.055f);
                else for(int s=-1;s<=1;s+=2)
                    B(trim,s*(span*.5f-.14f),0,depth+1.29f,.08f,2.77f,.08f);
            }
            if(pharmacy)
            {
                B("Park Cross",-w+.86f,top+.06f,depth+.21f,.22f,.7f,.11f);
                B("Park Cross",-w+.86f,top+.30f,depth+.21f,.7f,.22f,.11f);
            }
            if (bank)
            {
                B("Park Navy",w-1.1f,0,depth+.17f,1.18f,2.21f,.47f);
                B("Park Screen",w-1.1f,1.16f,depth+.42f,.77f,.53f,.06f);
                B(Metal,w-1.1f,.94f,depth+.48f,.83f,.12f,.32f);
                Lettering("ATM",P(w-1.1f,1.94f,depth+.43f),n,.24f,.88f);
            }
            if (!RichDetailBudget) return;
            if(IsCityRun)
            {
                B("City Casting",0,.095f,depth+.055f,width,.125f,.12f);
                B(Metal,0,2.52f,depth+.05f,width,.061f,.092f);
                B("CS Cafe Stone",0,.01f,depth+.17f,2.41f,.078f,.48f);
                for(int side=-1;side<=1;side+=2)
                {
                    B("Bay shade",side*.52f,1.64f,depth+.034f,.63f,.29f,.027f);
                    if(side==1) Lettering("OPEN",P(.52f,1.78f,depth+.064f),n,.147f,.56f);
                    for(int j=0;j<3;j++)
                    {
                        float sx=side*(1.26f+(j+.5f)*(w-1.5f)/3);
                        B("Park Walnut",sx,2.83f,.215f,(w-1.6f)/3,.43f,.093f);
                        B(Lit,sx,2.91f,.276f,(w-1.86f)/3,.17f,.043f);
                        if(!cafe) continue;
                        B(Iron,sx,2.38f,depth*.81f,.025f,.94f,.025f);
                        B(color,sx,2.33f,depth*.81f,.35f,.16f,.35f);
                        B(Lit,sx,2.28f,depth*.81f,.26f,.07f,.26f);
                    }
                    if(cafe && width>12)
                    {
                        float sx=side*(w-1.91f);
                        B(Iron,sx,0,depth+.81f,.091f,.75f,.091f);
                        B("Park Walnut",sx,.74f,depth+.81f,.82f,.071f,.71f);
                        for(int k=-1;k<=1;k+=2)
                        {
                            B(Metal,sx+k*.69f,.02f,depth+.81f,.065f,.44f,.32f);
                            B(color,sx+k*.69f,.46f,depth+.81f,.43f,.064f,.44f);
                            B(color,sx+k*.91f,.49f,depth+.81f,.062f,.44f,.44f);
                        }
                    }
                }
            }
            if(!waterfront && (ManhattanNight || ManhattanGoldenHour))
                CreateLocalLight(P(0,2.51f,depth+.64f),cafe?new Color(1,.60f,.31f):new Color(1,.85f,.65f),12,8);
            for(int s=-1;s<=1;s+=2)
            {
                float x=s*(w+1)*.5f;
                float z=depth*.52f;
                if(shop || pharmacy)
                {
                    for(int shelf=0;shelf<4;shelf++)
                    {
                        B("Park Walnut",x,.46f+shelf*.45f,.36f,w-1.55f,.07f,.41f);
                        for(int item=-2;item<=2;item++)
                            B(ShopColors[(item+shelf+2)%7],x+item*.34f,.53f+shelf*.45f,.38f,.25f,.29f,.21f);
                    }
                    if(shop)
                    {
                        B("CS Cafe Stone",x,.28f,z+.15f,.27f,.74f,.19f);
                        B(color,x,.95f,z+.15f,.46f,.62f,.23f);
                        B("CS Cafe Stone",x,1.58f,z+.15f,.23f,.29f,.22f);
                    }
                }
                else if(cafe)
                {
                    B("Park Walnut",x,.1f,z,w-1.68f,.98f,.54f);
                    B(Gold,x,1.08f,z,w-1.56f,.08f,.61f);
                    B(Iron,x,1.61f,.22f,1.86f,.86f,.08f);
                    Lettering(s==1?"ESPRESSO":"DAILY MENU",P(x,2.06f,.28f),n,.21f,1.61f);
                    B(Lit,x,2.48f,z,.41f,.17f,.42f);
                    B(Iron,x,2.65f,z,.026f,top-2.65f,.026f);
                    if (!IsCityRun && Mathf.Abs(c.x)-depth>20.2f)
                    {
                        float patio=depth+(waterfront?.96f:1.37f);
                        B(Iron,x,0,patio,.09f,.77f,.09f);
                        B("Park Walnut",x,.77f,patio,.92f,.07f,.76f);
                        for(int k=-1;k<=1;k+=2)
                        {
                            B(Iron,x+k*.79f,0,patio,.11f,.45f,.11f);
                            B(color,x+k*.79f,.45f,patio,.43f,.08f,.44f);
                            if(patrons!=null && (s<0 || hash%2==0))
                            {
                                patrons.Seats.Add((P(x+k*.76f,.53f,patio),-t*k,hash+5+2*s+k));
                            }
                            B(color,x+k*.98f,.52f,patio,.065f,.41f,.44f);
                        }
                        if(s<0)
                        {
                            B(Metal,x,.77f,patio,.05f,1.63f,.05f);
                            for(int k=0;k<8;k++)
                            {
                                Vector3 Rim(int j)=>P(x+1.16f*Mathf.Cos(j*Mathf.PI/4),2.07f,patio+.82f*Mathf.Sin(j*Mathf.PI/4));
                                m.Face(k%2==0?color:"CS Bus White",Rim(k),Rim(k+1),P(x,2.43f,patio),P(x,2.43f,patio));
                            }
                        }
                    }
                }
                else
                {
                    B("Park Walnut",x,.1f,z,w-1.55f,.93f,.61f);
                    B("CS Cafe Stone",x,1.03f,z,w-1.49f,.1f,.68f);
                    B(Iron,x,1.13f,z,.09f,.28f,.08f);
                    B(Iron,x,1.31f,z,.65f,.36f,.07f);
                    B(Gold,x,1.98f,.19f,1.64f,.64f,.06f);
                    B(Lit,x,2.1f,.23f,1.38f,.40f,.04f);
                    if(bank || kind==Business.Office)
                        B(Metal,s*.74f,.09f,z,.16f,1.02f,.63f);
                }
                if(hotel)
                {
                    var basePoint=P(s*2.1f,h,depth);
                    m.Beam(Gold,basePoint,basePoint+n*1.25f+up*1.4f,.043f);
                    m.Face(color,basePoint+n*.5f+up*.53f,basePoint+n*1.25f+up*1.4f,
                        basePoint+n*1.25f+up*.04f,basePoint+n*.5f-up*.68f);
                }
            }
            if(hotel && depth>1.7f && materials.TryGetValue("Park Glass",out var pane))
            {
                var origin=P(0,.08f,depth-.77f);
                var pivot=Adopt(new GameObject("CitySample Revolving Door")).transform;
                pivot.position=origin;
                hotelDoors.Add(pivot);
                B(Gold,0,.08f,depth-.77f,.1f,2.36f,.1f);
                for(int j=0;j<3;j++)
                {
                    var rotation=Quaternion.AngleAxis(j*120,up);
                    var axis=rotation*Vector3.right;
                    Primitive(PrimitiveType.Cube,"Door leaf",origin+axis*.36f+up*1.15f,
                        new Vector3(.72f,2.3f,.022f),pane,pivot).transform.rotation=rotation;
                    Primitive(PrimitiveType.Cube,"Door rail",origin+axis*.72f+up*1.15f,
                        new Vector3(.06f,2.3f,.06f),materials[Gold],pivot);
                }
            }
        }
    }
}
