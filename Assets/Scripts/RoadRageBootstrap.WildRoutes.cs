using UnityEngine;

namespace RoadRage.UnityRemake
{
    public sealed partial class RoadRageBootstrap
    {
        private Material RouteSurface(string key,string pack,string tile,float gloss,float metal=0)
        {
            float value=tile switch { "salt_seal"=>.78f, "ochre_seal"=>.77f, "forest_seal"=>.9f,
                "gneiss"=>.76f,"lichen"=>.79f, "rhyolite"=>.72f,_=>1f };
            var material=BiomeMaterial(key,pack,"T_"+tile+"_D","T_"+tile+"_N",new Color(value,value,value),metal,gloss);
            if(!material.mainTexture || !material.GetTexture("_BumpMap"))
                Debug.LogError("Incomplete route material "+pack+"/"+tile);
            if(key=="Wild seal")
            {
                // One repeat per driving lane, nine metres along the carriageway.
                float lanes=LaneCountFor(System.Array.IndexOf(Biomes,biomeName));
                material.mainTextureScale=new Vector2(lanes/.08f,1f/(9f*.08f));
                Debug.Log($"RR_SURFACE {pack}/{tile} lanes={lanes*2}");
            }
            return material;
        }

        private void BuildWildMaterials()
        {
            if(biomeName==Biomes[0])
            {
                RouteSurface("Wild seal","BlackForest","forest_seal",.31f);
                RouteSurface("Woodland granite","BlackForest","gneiss",.17f);
                RouteSurface("Woodland lichen","BlackForest","lichen",.11f);
                RouteSurface("Spruce beams","BlackForest","spruce",.16f);
                MakeMaterial("End grain",new Color(.65f,.46f,.27f),0,.1f);
                MakeMaterial("Slate tiles",new Color(.18f,.21f,.2f),0,.13f);
            }
            if(biomeName==Biomes[IcelandIndex])
            {
                RouteSurface("Wild seal","Iceland","scoria_seal",.34f);
                RouteSurface("Turf roof","Iceland","turf",.1f);
                RouteSurface("Tarred boards","Iceland","tar",.28f);
                RouteSurface("Iceland Basalt","Iceland","basalt",.23f);
                RouteSurface("Iceland Moss","Iceland","turf",.12f);
                RouteSurface("Iceland Gravel","Iceland","shingle",.14f).mainTextureScale=new Vector2(8,3);
                MakeMaterial("Sedge green",new Color(.38f,.44f,.19f),0,.12f);
                MakeMaterial("Sedge straw",new Color(.58f,.48f,.26f),0,.12f);
                MakeMaterial("Fjord glass",new Color(.115f,.2f,.235f),.43f,.78f);
                MakeMaterial("Croft door",new Color(.42f,.115f,.07f),0,.25f);
            }
            if(biomeName==Biomes[6])
            {
                RouteSurface("Wild seal","RedCanyon","ochre_seal",.18f);
                MakeMaterial("Agave",new Color(.315f,.415f,.245f),0,.24f);
                MakeMaterial("Agave shade",new Color(.19f,.28f,.17f),0,.19f);
                MakeMaterial("Dry blade",new Color(.53f,.36f,.18f),0,.08f);
                MakeMaterial("Desert bloom",new Color(.83f,.49f,.17f),0,.15f);
                MakeMaterial("Creosote",new Color(.29f,.19f,.125f),0,.14f);
                MakeMaterial("Line wire",new Color(.1f,.08f,.075f),.25f,.2f);
                MakeMaterial("Ceramic",new Color(.53f,.62f,.52f),.1f,.49f);
            }
            if(biomeName==Biomes[1])
            {
                RouteSurface("Wild seal","IceStation","salt_seal",.37f);
                RouteSurface("Snow timber","IceStation","bleached",.21f);
                RouteSurface("Zinc steel","IceStation","galvanized",.44f,.54f);
                materials["Snow Ground"].color=new Color(.59f,.65f,.72f);
                MakeMaterial("Rescue orange",new Color(.57f,.164f,.078f),.14f,.33f);
                MakeMaterial("Station glass",new Color(.11f,.21f,.26f),.49f,.82f);
                CountrySurface("Snow Ground","Packed snow",new Color(.47f,.52f,.57f));
                RouteSurface("Granite","IceStation","rhyolite",.17f);
            }
        }

        private void DressWildRoute(int zone)
        {
            if(zone!=0 && zone!=1 && zone!=6 && zone!=IcelandIndex) return;
            var m=new VillageMesh();
            SealLines(m,zone);
            switch(zone)
            {
                case 0: TimberStops(m); ForestDetails(m); break;
                case 1: AlpinePass(m); SnowScreens(m); break;
                case 6: DesertLines(m); DesertFlora(m); break;
                case IcelandIndex: LavaTalus(m); LavaFields(m); TurfCrofts(m); break;
            }
            m.Build(this,true);
        }

        // Compress only the top of the requested range into the mesh's usable
        // height interval. Smaller stones retain individual silhouettes at distance.
        private static void FitOutcrop(GameObject item,float height,float burial,float width=0)
        {
            if(!TryGetCombinedBounds(item,out var bounds) || bounds.size.y<.01f) return;
            float limit=bounds.size.y*MaxModelScale;
            float start=.72f*limit;
            if(height>start)
                height=start+.27f*limit*(1-Mathf.Exp((start-height)/(.27f*limit)));
            NormalizeModelHeight(item,height,Mathf.Max(burial,-height*.42f),width);
        }

        private void SealLines(VillageMesh m,int zone)
        {
            if(!materials.ContainsKey("Sealant"))
                MakeMaterial("Sealant",new Color(.149f,.146f,.14f),.04f,.38f);
            for(float d=SegBegin(7,19);d<segEnd;d+=19)
            {
                int h=BlockHash(Mathf.RoundToInt(d),zone+53);
                float centre=((h%LaneCountFor(zone))+.5f)*RoadPath.LaneWidth*(h%5<2?-1:1);
                float x=centre+(h%19-9)*.11f;
                int count=5+h%16;
                Vector3 Point(int j,float side)
                {
                    float y=d+j*.58f;
                    float drift=.41f*Mathf.Sin(j*.39f+h%8)+.04f*(BlockHash(h,j)%7);
                    float radius=.032f*Mathf.Sin(Mathf.PI*j/count);
                    return RoadPath.Point(y,x+drift+side*radius,.042f);
                }
                for(int j=0;j<count;j++)
                    m.Face("Sealant",Point(j,-1),Point(j,1),Point(j+1,1),Point(j+1,-1));
            }
        }

        private void ForestDetails(VillageMesh m)
        {
            var up=Vector3.up;
            for(float d=SegBegin(18,33);d<segEnd;d+=33)
            for(int s=-1;s<=1;s+=2)
            {
                if(RoadPath.Covered(d,8)) continue;
                int h=BlockHash((int)d,s*23);
                var r=RoadPath.Right(d)*s;var f=RoadPath.Forward(d);
                float edge=RoadPath.HalfWidthAt(d)+2.15f;
                var p=WildFoot(d,s*edge);
                // Guardrail reflectors with black inset panels.
                m.Box("White Paint",p-up*.16f,r*.071f,f*.055f,1.24f);
                m.Box("Slate tiles",p+up*.76f,r*.074f,f*.06f,.25f);
                m.Box("White Paint",p+up*.8f-f*.064f,r*.04f,f*.009f,.15f);
                if(InCliffZone(d,s*(edge+4))) continue;
                // Log erosion control on the high side. Pegs are driven to grade individually.
                if(WildFoot(d,s*(edge+4)).y-p.y<1.15f || h%3==1) continue;
                for(int j=-3;j<=3;j++)
                {
                    float a=d+j*2;
                    var from=WildFoot(a,s*(edge+1.67f));
                    var to=WildFoot(a+2,s*(edge+1.67f));
                    m.Beam("Spruce beams",from-r*.16f-up*.21f,from-r*.16f+up*.73f,.077f);
                    for(int k=0;k<4;k++)
                        m.Beam("Pine Bark",from+up*(k*.166f),to+up*(k*.166f),.079f);
                }
            }
        }

        private void DesertFlora(VillageMesh m)
        {
            var up=Vector3.up;
            for(float d=SegBegin(16,13);d<segEnd;d+=13)
            {
                int h=BlockHash((int)d,419);
                int side=h%2==0?1:-1;
                var p=RoadPath.Point(d,side*(16.45f+(h%31)*.14f),-.08f);
                for(int clump=0;clump<1+h%3;clump++)
                {
                    var root=p+RoadPath.Forward(d)*(clump*1.36f);
                    float size=.53f+BlockHash(clump,h)%79*.012f;
                    for(int k=0;k<21;k++)
                    {
                        float angle=k*2.4f+h%9;
                        var dir=new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle));
                        var across=Vector3.Cross(dir,up)*(.074f*size);
                        var tip=root+size*(dir*(.87f-.032f*k)+up*(.19f+.048f*k));
                        var mid=Vector3.Lerp(root,tip,.48f)+up*.15f;
                        var leaf=k<4?"Dry blade":k%3==1?"Agave shade":"Agave";
                        m.Face(leaf,root,mid-across,tip,mid+across);
                    }
                    if(h%4==0 && clump==0)
                    {
                        m.Beam("Dry blade",root,root+up*2.34f,.027f);
                        for(int k=0;k<8;k++)
                        {
                            var q=root+up*(1.58f+k*.095f);
                            m.Beam("Desert bloom",q,q+new Vector3(.11f*Mathf.Sin(k*2),.17f,.11f*Mathf.Cos(k*2)),.047f);
                        }
                    }
                }
            }
            for(float d=SegBegin(36,54);d<segEnd;d+=54)
            {
                float bend=RoadPath.Forward(d+16).x-RoadPath.Forward(d-16).x;
                if(Mathf.Abs(bend)<.065f) continue;
                var r=RoadPath.Right(d)*Mathf.Sign(bend);var f=RoadPath.Forward(d);
                var p=RoadPath.Point(d,-Mathf.Sign(bend)*16.22f);
                m.Box("Creosote",p,r*.081f,f*.081f,2.72f);
                m.Box("Yellow Paint",p+up*1.39f,r*.53f,f*.05f,1.37f);
                var centre=p+up*2.07f-f*.071f;
                for(int k=-1;k<=1;k+=2)
                    m.Beam("Line wire",centre+r*.3f,centre-r*.28f+up*(k*.48f),.087f);
            }
        }

        private void TurfCrofts(VillageMesh m)
        {
            var up=Vector3.up;
            for(float d=SegBegin(47,473);d<segEnd;d+=473)
            {
                int seed=BlockHash((int)d,571);
                int side=d==47?-1:(seed%2==1?1:-1);
                if(RoadPath.Covered(d,25)) continue;
                float offset=side*(31+seed%9);
                if(RoadPath.Route!=null && RoadPath.Route.CoverAt(d,offset)==RoadRoute.CoverWater) continue;
                var r=RoadPath.Right(d)*side;var f=RoadPath.Forward(d);
                for(int t=0;t<2+seed%3;t++)
                {
                    float q=d+t*6.86f;
                    if(GroundSpread(q,offset,5)>1.85f) continue;
                    var p=WildFoot(q,offset)+r*(t%2);
                    float eave=2.25f+t%2*.42f;
                    Vector3 P(float x,float y,float z)=>p+r*x+up*y+f*z;
                    m.Box("Iceland Basalt",P(0,-1,0),r*4.24f,f*2.84f,1+eave);
                    m.Box("Tarred boards",P(-4.32f,.11f,0),r*.09f,f*2.55f,eave);
                    for(int k=-1;k<=1;k+=2)
                    {
                        m.Face("Turf roof",P(-4.74f,eave,k*3.28f),P(-4.74f,eave+2.32f,0),
                            P(4.7f,eave+2.32f,0),P(4.7f,eave,k*3.28f));
                        var a=P(k*4.42f,eave-.02f,-3.22f);
                        m.Face("Tarred boards",a,P(k*4.42f,eave+2.29f,0),P(k*4.42f,eave-.02f,3.22f),a);
                        m.Beam("White Paint",P(-4.75f,eave,k*3.28f),P(-4.75f,eave+2.32f,0),.077f);
                        m.Box("White Paint",P(-4.43f,.87f,1.45f*k),r*.04f,f*.48f,1.05f);
                        for(int j=-1;j<=1;j+=2)
                        for(int n=0;n<2;n++) m.Box("Fjord glass",P(-4.49f,.94f+n*.48f,1.45f*k+j*.21f),r*.025f,f*.182f,.415f);
                    }
                    m.Box("White Paint",P(-4.43f,.02f,0),r*.05f,f*.54f,2.12f);
                    m.Box("Croft door",P(-4.51f,.02f,0),r*.05f,f*.45f,2.02f);
                    m.Box("Iceland Basalt",P(-4.87f,-.47f,0),r*.42f,f*.78f,.63f);
                    if(t%2==0) m.Box("Tarred boards",P(.85f,eave+1.25f,.74f),r*.26f,f*.23f,1.76f);
                }
            }
        }

        private void SnowScreens(VillageMesh m)
        {
            var up=Vector3.up;
            for(float d=SegBegin(6,102);d<segEnd;d+=102)
            {
                int seed=BlockHash((int)d,313);
                int side=seed%2==0?1:-1;
                for(int j=0;j<6+seed%6;j++)
                {
                    float q=d+3.24f*j;
                    float x=side*(19.7f+seed%4);
                    var r=RoadPath.Right(q)*side;
                    var a=RoadPath.Point(q,x);var b=RoadPath.Point(q+3.24f,x);
                    m.Beam("Snow timber",a-up*.34f,a+up*2.12f,.088f);
                    if(j%2==0) m.Beam("Snow timber",a+up*1.74f,a+r*1.44f-up*.3f,.061f);
                    for(int k=0;k<8;k++)
                    {
                        float y=.28f+.241f*k;
                        m.Face("Snow timber",a+up*y,b+up*y,b+up*(y+.154f),a+up*(y+.154f));
                    }
                    m.Beam("Snow Ground",a+up*2.13f,b+up*2.13f,.065f);
                }
            }
        }

        private static Vector3 WildFoot(float d,float x)
        {
            var p=RoadPath.Point(d,x);
            if(RoadPath.Route!=null && RoadPath.Route.HasTerrain) p.y=GridGroundY(p);
            return p;
        }

        private void TimberStops(VillageMesh m)
        {
            var up=Vector3.up;
            // Broken rock is exposed on the uphill side of cuttings only.
            for(float d=SegBegin(0,3);d<segEnd;d+=3)
            for(int side=-1;side<=1;side+=2)
            {
                int h=BlockHash(Mathf.RoundToInt(d),side*419);
                float x=side*(14.3f+.28f*(h%8));
                if(h%5==0 || InCliffZone(d,x) || RoadPath.Covered(d,6)) continue;
                var at=WildFoot(d,x);
                if(at.y<RoadPath.CenterY(d)+.62f) continue;
                var piece=BiomeModel("ForestVillage","Rocks/SM_rock_0"+(1+h%3),materials[h%4==0?"Woodland lichen":"Woodland granite"]);
                if(!piece) continue;
                piece.name="Forest Ground Outcrop";
                piece.transform.SetPositionAndRotation(at,Quaternion.Euler(h%14,h%360,0));
                FitOutcrop(piece,1.75f+h%13*.137f,-.87f,4.4f);
            }
            for(float d=SegBegin(38,93);d<segEnd;d+=93)
            {
                int i=Mathf.RoundToInt((d-38)/93);
                int h=BlockHash(i,75);
                int side=h%2==0?1:-1;
                if(RoadPath.Covered(d,12)) continue;
                var r=RoadPath.Right(d)*side;
                var f=RoadPath.Forward(d);
                float offset=RoadPath.HalfWidthAt(d)+5.6f;
                var p=WildFoot(d,side*offset);
                if(Mathf.Abs(p.y-RoadPath.CenterY(d))>3 || InCliffZone(d,side*offset)) continue;
                // Ground both ends of a timber stack on the same grade.
                if(i%3!=0)
                {
                    float y0=WildFoot(d-2.6f,side*offset).y, y1=WildFoot(d+2.6f,side*offset).y;
                    if(Mathf.Abs(y1-y0)>.65f) continue;
                    p.y=Mathf.Min(p.y,y0,y1);
                }
                Vector3 P(float x,float y,float z)=>p+r*x+up*y+f*z;
                if(i%3!=0)
                {
                    // Stagger the logs in each course, with round end-grain caps.
                    for(int j=0;j<3+h%3;j++)
                    for(int k=0;k<7-j;k++)
                    {
                        var mid=P((k-3+j*.5f)*.344f,.13f+j*.296f,0);
                        float len=2.45f+.07f*(BlockHash(j*7+k,h)%8);
                        for(int n=0;n<10;n++)
                        {
                            Vector3 Ring(int a)=>.17f*(r*Mathf.Cos(a*.62832f)+up*Mathf.Sin(a*.62832f));
                            var a=Ring(n);var b=Ring(n+1);
                            var end=mid+f*len;var start=mid-f*len;
                            m.Face("Pine Bark",start+a,start+b,end+b,end+a);
                            m.Face("End grain",start,start+a,start+b,start);
                            m.Face("End grain",end,end+a,end+b,end);
                        }
                    }
                    continue;
                }
                // A raised trail shelter with an open front, benches and overlapping roof boards.
                m.Box("Spruce beams",P(0,-.12f,0),r*1.65f,f*2.64f,.34f);
                for(int k=-1;k<=1;k+=2)
                {
                    for(int j=-1;j<=1;j+=2) m.Box("Spruce beams",P(j*1.36f,-2,k*2.28f),r*.105f,f*.105f,4.65f);
                    m.Box("End grain",P(0,.64f,k*1.92f),r*1.31f,f*.23f,.11f);
                    for(int j=-1;j<=1;j+=2) m.Box("Spruce beams",P(j,.21f,k*1.92f),r*.12f,f*.2f,.45f);
                    m.Face("Slate tiles",P(0,3.82f,-2.93f),P(k*2,2.49f,-2.93f),P(k*2,2.49f,2.93f),P(0,3.82f,2.93f));
                    for(int j=-1;j<=1;j+=2) m.Beam("Spruce beams",P(0,3.76f,j*2.87f),P(k*2,2.43f,j*2.87f),.095f);
                }
                for(int k=0;k<13;k++) m.Box("Spruce beams",P(1.39f,.22f+k*.185f,0),r*.08f,f*2.33f,.178f);
            }
        }

        private void DesertLines(VillageMesh m)
        {
            var up=Vector3.up;
            for(float d=SegBegin(24,48);d<segEnd;d+=48)
            {
                Vector3 Top(float q)=>RoadPath.Point(q,-17.95f,9.6f);
                var r=RoadPath.Right(d);var f=RoadPath.Forward(d);
                var top=Top(d);
                m.Beam("Creosote",top-up*10.1f,top+up*.5f,.132f);
                m.Beam("Creosote",top-r*1.76f,top+r*1.76f,.094f);
                for(int s=-1;s<=1;s+=2) m.Beam("Line wire",top-up*1.19f,top+r*(s*1.14f),.045f);
                for(int k=-1;k<=1;k++)
                {
                    float dx=k*1.46f;
                    var a=top+r*dx;
                    m.Box("Ceramic",a,r*.09f,f*.09f,.24f);
                    var b=Top(d+48)+RoadPath.Right(d+48)*dx;
                    Vector3 Wire(float t)=>Vector3.Lerp(a,b,t)+up*(.24f-3.8f*t*(1-t));
                    for(int j=0;j<8;j++) m.Beam("Line wire",Wire(j/8f),Wire((j+1)/8f),.023f);
                }
            }
            // Low masonry parapets follow the outside of exposed bends.
            for(float d=SegBegin(0,3);d<segEnd;d+=3)
            {
                float bend=RoadPath.Forward(d+15).x-RoadPath.Forward(d-15).x;
                if(Mathf.Abs(bend)<.056f) continue;
                float x=-Mathf.Sign(bend)*15.1f;
                var a=RoadPath.Point(d,x,.32f);var b=RoadPath.Point(d+3,x,.32f);
                m.Beam("Canyon Stone",a,b,.38f);
                m.Beam("Canyon Cliff A",a+up*.41f,b+up*.41f,.1f);
            }
        }

        private void LavaTalus(VillageMesh m)
        {
            var up=Vector3.up;
            for(float d=SegBegin(0,3);d<segEnd;d+=3)
            for(int side=-1;side<=1;side+=2)
            {
                int h=BlockHash((int)d,side*1049);
                for(int k=0;k<3;k++)
                {
                    int seed=BlockHash(k,h);
                    float x=side*(k==0?8.4f+seed%150*.1f:k==1?22+seed%55:78+seed%130);
                    if(RoadPath.Route!=null && RoadPath.Route.CoverAt(d,x)==RoadRoute.CoverWater) continue;
                    var p=WildFoot(d,x);
                    float field=TerrainNoise(p.x,p.z,.019f);
                    if(k==0)
                    {
                        for(int j=0;j<14;j++)
                        {
                            float a=j*2.4f+seed%13;
                            var f=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                            var basePoint=p+f*(j*.018f)-up*.08f;
                            var tip=basePoint+up*(.33f+.031f*(j%9))+f*.19f;
                            var cross=Vector3.Cross(up,f)*.028f;
                            m.Face(j%4==0?"Sedge straw":"Sedge green",basePoint-cross,basePoint+cross,tip,tip-f*.035f);
                        }
                    }
                    if(field<-.19f || seed%5==0) continue;
                    float size=(k==0?.53f:k==1?1.13f:1.95f)*(.62f+seed%131*.01f);
                    // Fractured basalt with tapered edges and an uneven, partly mossed crown.
                    Vector3 Rim(int n,int tier)
                    {
                        n%=7;
                        int v=BlockHash(seed,n);
                        float a=n*.897598f+seed%63*.1f;
                        float radius=(.77f+.01f*(v%42))*(tier==0?1:tier==1?.87f:.55f);
                        float y=tier==0?-.68f:tier==1?.22f+v%9*.023f:.51f+v%8*.026f;
                        return p+size*new Vector3(Mathf.Cos(a)*radius,y,Mathf.Sin(a)*radius*.73f);
                    }
                    for(int n=0;n<7;n++)
                    {
                        var a=Rim(n,2);var b=Rim(n+1,2);
                        var top=p+up*(size*.66f);
                        string cap=field>.18f && seed%3!=0?"Iceland Moss":"Iceland Basalt";
                        m.Face("Iceland Basalt",Rim(n,0),Rim(n+1,0),Rim(n+1,1),Rim(n,1));
                        m.Face(cap,Rim(n,1),Rim(n+1,1),b,a);
                        m.Face(cap,a,b,top,top);
                    }
                }
            }
        }

        private void LavaFields(VillageMesh m)
        {
            var up=Vector3.up;
            for(float d=SegBegin(14,32);d<segEnd;d+=32)
            for(int side=-1;side<=1;side+=2)
            {
                var r=RoadPath.Right(d)*side;var f=RoadPath.Forward(d);
                var p=WildFoot(d,side*6.35f);
                m.Box("Yellow Paint",p-up*.09f,r*.082f,f*.042f,1.21f);
                m.Box("White Paint",p+up*.84f,r*.085f,f*.05f,.16f);
                int h=BlockHash(Mathf.RoundToInt(d),side*379);
                if((h%4!=0 && !(d==46 && side<0)) || RoadPath.Covered(d,12)) continue;
                float x=11+h%8;
                if(RoadPath.Route!=null && RoadPath.Route.CoverAt(d,x*side)==RoadRoute.CoverWater) continue;
                for(int j=-7;j<=7;j++)
                for(int k=0;k<3;k++)
                {
                    int seed=BlockHash(j*5+k,h);
                    var at=WildFoot(d+j*1.16f+.54f*(k%2),side*(x+k*1.02f));
                    var height=(.38f+(seed%10)*.11f+k*.58f)*(1.38f-.13f*Mathf.Abs(j));
                    var crown=at+up*height;
                    Vector3 Edge(int n)=>.72f*(r*Mathf.Cos(n*1.0472f)+f*Mathf.Sin(n*1.0472f));
                    for(int n=0;n<6;n++)
                    {
                        var a=Edge(n);var b=Edge(n+1);
                        m.Face("Iceland Basalt",at+a-up,at+b-up,crown+b,crown+a);
                        m.Face(seed%3==0?"Iceland Moss":"Iceland Basalt",crown,crown+a,crown+b,crown);
                    }
                }
            }
        }

        private void BuildBasaltFalls(Vector3 at,Quaternion facing,float bowl,float height)
        {
            // Continuous apron, scarp and plateau. Lift the stream out of the lip
            // gradually so the top touches the rock and the bottom clears the scree.
            Vector3 Local(float x,float y,float z)=>at+facing*new Vector3(x,y,z);
            var m=new VillageMesh();
            Vector3 Shelf(float x,int j)
            {
                float u=Mathf.Abs(x)/108;
                float rough=Mathf.InverseLerp(5,22,Mathf.Abs(x));
                float n=(Mathf.PerlinNoise(30+x*.055f,15+j*.24f)-.5f)*rough;
                float h=height*(1-Mathf.Pow(u,1.7f))+n*21;
                float y=j switch {0=>-14,1=>h*.16f,2=>h*.29f,3=>h*.66f,4=>h*.91f,5=>h,6=>h+4,7=>h*.73f,_=>-18};
                float z=j switch {0=>-36,1=>-40,2=>-44,3=>-46,4=>-47,5=>-46,6=>-62,7=>-104,_=>-155};
                if(j==5 && Mathf.Abs(x)<6) y=height;
                if(u>.88f) y=Mathf.Lerp(y,-14,Mathf.InverseLerp(.88f,1,u));
                return Local(x,y,z+rough*15*(1-u)+n*14);
            }
            for(int x=-108;x<108;x+=3)
            for(int j=0;j<8;j++)
                m.Face(j>=5?"Iceland Moss":j<2?"Iceland Basalt":"Iceland Cliff",
                    Shelf(x,j),Shelf(x+3,j),Shelf(x+3,j+1),Shelf(x,j+1));
            for(int k=0;k<9;k++)
            {
                float w=k==0?3.3f:.15f+(k%3)*.21f;
                float x=k==0?0:(k%2==0?1:-1)*(3+k*.3f);
                Vector3 Fall(float t,float sign)=>Local(x+sign*w*(1+.47f*t)+.31f*t*Mathf.Sin(k+t*9),
                    height-(height+1)*t*t,-bowl+(.2f+k*.07f)+t*(10+k*.55f));
                for(int j=0;j<16;j++)
                {
                    float a=j/16f,b=(j+1)/16f;
                    m.Face("Iceland Falls",Fall(a,-1),Fall(a,1),Fall(b,1),Fall(b,-1));
                }
            }
            m.Build(this,true);
        }

        private void MountainFlank(int side)
        {
            // Grid anchored to world coordinates. Each patch shares its boundary with the next.
            const int rows=51, cols=51;
            var pts=new Vector3[rows*cols];
            var uv=new Vector2[pts.Length];
            var colors=new Color[pts.Length];
            var tris=new int[6*(rows-1)*(cols-1)];
            int t=0;
            float Height(float x,float z)
            {
                float Noise(float scale)=>Mathf.PerlinNoise(100+side*x*scale,200+z*scale);
                float ridge=1-Mathf.Abs(2*Noise(.013f)-1);
                float foothill=Mathf.SmoothStep(0,1,Mathf.InverseLerp(33,90,x));
                return -2+foothill*(8+(.44f+.56f*ridge)*(x-36)*.69f+
                    (Noise(.047f)-.5f)*26+(Noise(.126f)-.5f)*10+(Noise(.29f)-.5f)*4);
            }
            for(int i=0;i<rows;i++)
            for(int j=0;j<cols;j++)
            {
                float d=segStart+3*i,x=34+3*j;
                int v=i*cols+j;
                float y=Height(x,d);
                pts[v]=RoadPath.Center(d)+new Vector3(side*x,y,0);
                uv[v]=new Vector2(side*x,d);
                float slope=new Vector2(Height(x+1,d)-Height(x-1,d),Height(x,d+1)-Height(x,d-1)).magnitude*.5f;
                float rock=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.56f,1.59f,slope));
                float blue=(1-rock)*Mathf.PerlinNoise(.13f*x,100+.13f*d);
                colors[v]=new Color(1-rock-blue,rock,blue,1);
                if(i==rows-1 || j==cols-1) continue;
                int a=v+(side>0?cols:1),b=v+(side>0?1:cols);
                tris[t++]=v;tris[t++]=a;tris[t++]=b;
                tris[t++]=b;tris[t++]=a;tris[t++]=v+cols+1;
            }
            CreateMeshObject("Alpine Ground",pts,tris,uv,materials.TryGetValue("Alpine rock",out var mat)?mat:materials["Packed snow"],colors);
        }

        private void AlpinePass(VillageMesh m)
        {
            var up=Vector3.up;
            for(int side=-1;side<=1;side+=2)
            {
                MountainFlank(side);
                Vector3 Bank(float d,int band)
                {
                    float n=Mathf.PerlinNoise(side*4+10,d*.084f+300);
                    float x=band switch {0=>13.51f,1=>14.6f,2=>15.6f+n,_=>18.9f};
                    float y=band switch {0=>.005f,1=>.17f+n*.19f,2=>.34f+n*.66f,_=>-.15f};
                    return RoadPath.Point(d,x*side,y);
                }
                for(float d=segStart;d<segEnd;d+=2)
                for(int k=0;k<3;k++)
                    m.Face(k==0?"Packed snow":"Snow Ground",Bank(d,k),Bank(d+2,k),Bank(d+2,k+1),Bank(d,k+1));
                for(float d=SegBegin(12,24);d<segEnd;d+=24)
                {
                    var p=RoadPath.Point(d,side*14.86f);
                    m.Beam("Rescue orange",p,p+up*2.49f,.053f);
                    for(int j=0;j<3;j++) m.Beam("White Paint",p+up*(1.54f+j*.32f),p+up*(1.69f+j*.32f),.057f);
                }
            }
            for(float d=SegBegin(62,301);d<segEnd;d+=301)
            {
                int seed=BlockHash(Mathf.RoundToInt(d),15);
                int side=seed%2==0?1:-1;
                var r=RoadPath.Right(d)*side;var f=RoadPath.Forward(d);
                Vector3 P(float x,float y,float z)=>RoadPath.Point(d,side*x,y)+f*z;
                int station=Mathf.RoundToInt((d-62)/301);
                if(station%4!=0)
                {
                    // Isolated meteorological mast between service depots.
                    if(station%4!=2) continue;
                    for(int k=-1;k<=1;k+=2)
                    {
                        m.Beam("Zinc steel",P(25,0,k*.85f),P(25,19,k*.32f),.088f);
                        m.Beam("Station glass",P(25,15,0),P(24,-.1f,k*9),.029f);
                        m.Box("Granite",P(25,-.5f,k*.85f),r*.75f,f*.62f,1.3f);
                    }
                    for(int j=0;j<14;j++)
                    {
                        float h=j*1.32f;
                        float z=(j%2==1?1:-1)*(.85f-h*.0279f);
                        m.Beam("Zinc steel",P(25,h,z),P(25,h+1.32f,-z),.056f);
                    }
                    m.Beam("Rescue orange",P(25,18.9f,-2.3f),P(25,18.9f,2.3f),.13f);
                    m.Beam("Station glass",P(25,18.9f,2),P(25,20.23f,2),.059f);
                    m.Box("Rescue orange",P(25,20.23f,2),r*.29f,f*.11f,.18f);
                    m.Box("Packed snow",P(24,0,4),r*1.3f,f*1.8f,2.4f);
                    for(int j=0;j<8;j++) m.Box("Station glass",P(22.68f,1+j*.13f,4),r*.055f,f*1.35f,.045f);
                    continue;
                }
                int bays=2+seed%3;
                float w=bays*2.7f;
                m.Box("Granite",P(26,-2,0),r*5,f*w,2.61f);
                m.Box("Rescue orange",P(26,.61f,0),r*5,f*w,4.85f);
                for(int k=-1;k<=1;k+=2)
                {
                    for(int i=0;i<31;i++) m.Box("Rescue orange",P(21.16f+i*.322f,.61f,k*w),r*.034f,f*.046f,4.83f);
                    m.Box("Packed snow",P(26,5.36f,k*w),r*5.34f,f*.19f,.19f);
                    m.Box("Zinc steel",P(21.03f,.54f,k*w),r*.11f,f*.1f,4.88f);
                    for(int j=0;j<4;j++)
                    {
                        m.Box("White Paint",P(22.2f+j*2.4f,2.61f,k*(w+.046f)),r*.87f,f*.06f,1.53f);
                        m.Box("White Paint",P(22.2f+j*2.4f,2.63f,k*(w+.15f)),r*.04f,f*.025f,1.45f);
                    }
                }
                for(int k=0;k<bays;k++)
                {
                    float z=-w+2.7f+k*5.4f;
                    m.Box("Station glass",P(20.94f,.56f,z),r*.1f,f*2.19f,4.19f);
                    for(int j=0;j<12;j++)
                        if(j!=8 && j!=9) m.Box("Zinc steel",P(20.8f,.6f+j*.34f,z),r*.06f,f*2.08f,.319f);
                    m.Box("White Paint",P(20.68f,4.94f,z),r*.19f,f*.78f,.14f);
                }
                for(int k=-1;k<=1;k+=2)
                {
                    m.Face("Snow Ground",P(26,7.89f,-w-.65f),P(26+k*5.8f,5.39f,-w-.65f),P(26+k*5.8f,5.39f,w+.65f),P(26,7.89f,w+.65f));
                    m.Face("Rescue orange",P(21,5.44f,k*w),P(26,7.87f,k*w),P(31,5.44f,k*w),P(21,5.44f,k*w));
                    for(int j=0;j<4;j++) m.Box("Station glass",P(22.2f+j*2.4f,2.7f,k*(w+.06f)),r*.79f,f*.075f,1.34f);
                }
                m.Beam("Zinc steel",P(29,6,0),P(29,14,0),.086f);
                for(int j=0;j<5;j++) m.Beam("Zinc steel",P(29,11+j*.6f,-1),P(29,11+j*.6f,1),.045f);
            }
        }
    }
}
