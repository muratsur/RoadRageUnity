using UnityEngine;
using static RoadRage.UnityRemake.StreetMap;

namespace RoadRage.UnityRemake
{
    public sealed partial class RoadRageBootstrap
    {
        internal static bool InExitGrid(float d) => !CircuitActive && RoadPath.Route!=null && RoadPath.Route==fdrRoute && StreetMap.District(d);

        private static int ParkFlow(int number,int side)
        {
            var row=side<0 ? Madison : Lexington;
            int i=number-row[0].Number;
            return i<0 || i>=row.Length ? 0 : row[i].CrossFlow;
        }

        private void ParkLink(VillageMesh mesh,int number,int side)
        {
            var row=side<0 ? Madison : Lexington;
            int i=number-row[0].Number;
            if (i<0 || i>=row.Length-1) return;
            // BuildParkSection adds the surveyed elevation to every vertex.
            Vector3 Pt(int k) => new(row[k].Across,.195f,row[k].Along);
            var a=Pt(i); var b=Pt(i+1);
            if (i==0) a.z-=7;
            if (i+2==row.Length) b.z+=7;
            StreetStrip(mesh,a,b,6.6f,true,row[i].AlongFlow);
            StreetStrip(mesh,new Vector3(side*24,.03f,row[i].Main),Pt(i),4.2f,false,row[i].CrossFlow);
            if (i+2==row.Length) StreetStrip(mesh,new Vector3(side*24,.03f,row[i+1].Main),Pt(i+1),4.2f,false,row[i+1].CrossFlow);
        }

        private void StreetStrip(VillageMesh mesh,Vector3 a,Vector3 b,float width,bool walks=true,int flow=0)
        {
            var f=(b-a).normalized;
            var r=Vector3.Cross(Vector3.up,f).normalized;
            float length=Vector3.Distance(a,b);
            Vector3 P(float x,float d,float y=0)=>a+f*d+r*x+Vector3.up*y;
            mesh.MappedAsphalt(a,b,r,width);
            void Paint(string name,float x,float w,float low,float high)
            {
                mesh.Face(name,P(x-w,low,.018f),P(x-w,high,.018f),P(x+w,high,.018f),P(x+w,low,.018f));
            }
            if(length<18) return;
            bool oneWay=Mathf.Abs(flow)==1;
            if(oneWay)
            {
                for(float d=12;d<length-12;d+=12) Paint("White Paint",0,.07f,d,d+3);
                for(float d=22;d<length-14;d+=40)
                for(int lane=-1;lane<=1;lane+=2)
                {
                    Vector3 A(float x,float y)=>P(lane*width*.5f+x*flow,d+y*flow,.018f);
                    mesh.Face("White Paint",A(-.11f,-1.9f),A(-.11f,.3f),A(.11f,.3f),A(.11f,-1.9f));
                    mesh.Face("White Paint",A(-.45f,.3f),A(0,1.9f),A(.45f,.3f),A(.45f,.3f));
                }
            }
            for(int side=-1;side<=1;side+=2)
            {
                if(!oneWay) Paint("Yellow Paint",side*.11f,.043f,7,length-7);
                Paint(oneWay && side==-flow ? "Yellow Paint" : "White Paint",side*(width-.32f),.075f,7,length-7);
                if(!walks) continue;
                float x=side*(width+1.7f);
                mesh.Box("NY Sidewalk",P(x,length*.5f,-.08f),r*1.68f,f*(length*.5f-7),.22f);
                mesh.Box("Bridge Stone",P(side*width,length*.5f,-.04f),r*.11f,f*(length*.5f-7),.17f);
                for(float d=16;d<length-13;d+=34)
                {
                    var p=P(side*(width+.85f),d);
                    mesh.Beam("CS Brushed Steel",p,p+Vector3.up*6,.085f);
                    var tip=p+Vector3.up*6-r*side*2;
                    mesh.Beam("CS Brushed Steel",p+Vector3.up*5.6f,tip,.09f);
                    mesh.Box("Park Lamp",tip,r*.56f,f*.21f,.12f);
                }
            }
            if (walks && length>35)
                for(float x=-width+1;x<width-.5f;x+=1.12f)
                {
                    Paint("CS Bus White",x,.28f,7,9);
                    Paint("CS Bus White",x,.28f,length-9,length-7);
                }
        }

        // Keep the surveyed street quadrilateral and step the upper floors
        // inward. Return the street wall height for the cornice and fire escapes.
        private float RiverEnvelope(VillageMesh mesh,Vector3[] ring,float height,int h)
        {
            bool glass=height>40 && (h>>5)%3!=0;
            var pool=glass?parkGlass:parkStone;
            if(pool.Count==0 || !RichDetailBudget)
            {
                var (key,tile)=FdrFacades[h%FdrFacades.Length];
                mesh.Building("NY "+key,"NY Roof",ring,height,tile,(h%17)/17f);
                return height;
            }
            var wall=pool[(h>>4)%pool.Count];
            float pitch=glass?3.85f:3.22f;
            float curb=height>30 && h%4!=0 ? height-pitch*(2+(h>>8)%3) : height;
            mesh.Building(wall.Material,"NY Roof",ring,curb,1,h%79,wall.Grid,wall.Bay,pitch);
            if(curb<height)
            {
                var centre=(ring[0]+ring[1]+ring[2]+ring[3])*.25f;
                var upper=new Vector3[4];
                for(int i=0;i<4;i++)
                    upper[i]=Vector3.Lerp(ring[i],centre,.15f+.05f*(h%3))+Vector3.up*curb;
                mesh.Building(wall.Material,"NY Roof",upper,height-curb,1,h%79,wall.Grid,wall.Bay,pitch);
            }
            return curb;
        }

        private void StreetWall(VillageMesh mesh,Vector3 a,Vector3 b,Vector3 depth,int seed)
        {
            int count=Mathf.Max(1,Mathf.RoundToInt(Vector3.Distance(a,b)/23));
            for(int i=0;i<count;i++)
            {
                int h=BlockHash(seed,i+11);
                var p=Vector3.Lerp(a,b,i/(float)count);
                var q=Vector3.Lerp(a,b,(i+.98f)/count);
                var ring=new[]{p,q,q+depth*17,p+depth*17};
                for(int k=0;k<4;k++) ring[k].y=Mathf.Min(p.y,q.y)-2;
                RiverEnvelope(mesh,ring,19+h%53,h);
                Store(mesh,(p+q)*.5f,(q-p).normalized,-depth,Mathf.Min(15,Vector3.Distance(p,q)-1),4,1.12f,(Business)(h%8),h%3);
            }
        }

        private static void Drain(VillageMesh mesh,Vector3 at,Vector3 right,Vector3 along)
        {
            mesh.Box("CS Black Iron",at,right*.24f,along*.56f,.012f);
            for(int k=-4;k<=4;k++)
                mesh.Box("CS Brushed Steel",at+along*(k*.114f)+Vector3.up*.013f,right*.21f,along*.014f,.008f);
        }

        private static float FrontageGrade(float d) =>
            Mathf.Lerp(-.83f,.14f,Mathf.Clamp01(Mathf.Min(d-960,1696-d)/55));

        private void DressFdrPavement(VillageMesh mesh)
        {
            var route=RoadPath.Route;
            if(CircuitActive || route==null || route!=fdrRoute) return;
            for(float d=SegBegin(146,670);d<segEnd;d+=670)
            {
                if(RoadPath.Covered(d,25) || FdrCity.NearBridge(d,7,28)) continue;
                float station=route.Fold(d);
                bool forward=route.Fold(d+1)>station;
                float gap=float.MaxValue;
                string next=null;
                foreach(var place in route.Places)
                {
                    float delta=(place.Distance-station)*(forward?1:-1);
                    if(delta<90 || delta>=gap) continue;
                    next=place.Name;gap=delta;
                }
                if(next==null) continue;
                var r=RoadPath.Right(d);var t=RoadPath.Forward(d);
                Vector3 P(float x,float y,float z=0)=>RoadPath.Point(d,x,y)+t*z;
                for(int side=0;side<2;side++)
                {
                    float x=side==0?0:14.4f;
                    mesh.Box("CS Brushed Steel",P(x,.06f),r*.17f,t*.24f,9.25f);
                    mesh.Box("Bridge Cable",P(x,.48f),r*.22f,t*.32f,.68f);
                }
                for(int k=0;k<2;k++)
                    mesh.Beam("CS Brushed Steel",P(0,7.7f+k*1.4f),P(14.4f,7.7f+k*1.4f),.115f);
                for(int k=0;k<12;k++)
                    mesh.Beam("CS Brushed Steel",P(k*1.2f,7.7f),P((k+1)*1.2f,9.1f),.071f);
                mesh.Box("CS Bus White",P(7.15f,6.49f,-.31f),r*5.21f,t*.14f,3.36f);
                mesh.Box("FDR guide",P(7.15f,6.59f,-.46f),r*5.11f,t*.045f,3.16f);
                string line=station<13700?"FDR DRIVE":"WEST SIDE";
                Lettering(line,P(7.15f,9.16f,-.53f),-t,.56f,9.3f);
                Lettering(next.ToUpperInvariant(),P(7.15f,8.21f,-.53f),-t,.89f,9.45f);
                for(int j=0;j<3;j++)
                {
                    float x=3.28f+3.88f*j;
                    var tip=P(x,6.86f,-.54f);
                    mesh.Beam("CS Bus White",tip,P(x,7.55f,-.54f),.07f);
                    for(int s=-1;s<=1;s+=2) mesh.Beam("CS Bus White",tip,P(x+s*.29f,7.19f,-.54f),.07f);
                    mesh.Box("Park Lamp",P(x,6.49f,-.58f),r*.58f,t*.12f,.085f);
                }
            }
            if(!RichDetailBudget) return;
            for(float d=SegBegin(19,43);d<segEnd;d+=43)
            {
                if(RoadPath.Covered(d,6)) continue;
                int k=Mathf.RoundToInt((d-19)/43);
                int h=BlockHash(k,391);
                Vector3 P(float x,float z,float y=.025f)=>RoadPath.Point(d+z,x,y);
                if(k%3==0)
                {
                    for(int side=-1;side<=1;side+=2)
                    {
                        mesh.Face("Bridge Cable",P(.35f*side,0),P(13.65f*side,.25f),P(13.65f*side,.39f),P(.35f*side,.14f));
                        mesh.Beam("CS Brushed Steel",P(.35f*side,-.02f),P(13.65f*side,.23f),.019f);
                        Drain(mesh,P(13.34f*side,1.4f,.035f),RoadPath.Right(d),RoadPath.Forward(d));
                    }
                }
                if(h%3==0) continue;
                float x=2.55f+h%3*4.42f, w=.42f+(h%9)*.071f, size=1.3f+(h%17)*.17f;
                mesh.Face("FDR resurfacing",P(x-w,-.2f),P(x+w,0),P(x+w-.06f,size),P(x-w+.04f,size+.07f));
                mesh.Beam("Bridge Cable",P(x-w,-.2f),P(x-w+.04f,size+.07f),.018f);
            }
        }

        private void FdrRoadside(VillageMesh mesh)
        {
            DressFdrPavement(mesh);
            // Complete the ends of the service road beyond the cross streets.
            if(parkStone.Count>0 && parkGlass.Count>0)
            {
                for(int d=976;d<1696;d+=32)
                {
                    if(d<segStart || d>=segEnd || (d>1050 && d<1580)) continue;
                    int seed=BlockHash(d,219);
                    RiverFrontRow(mesh,d,33.5f,seed-seed%5+(d/32)%3);
                }
            }
            // Follow the drive in short spans. The frontage road stays entirely
            // on the far side of the parapet, including around the Exit 15 bend.
            for(float d=Mathf.Max(960,segStart); d<Mathf.Min(1696,segEnd); d+=2)
            {
                float next=Mathf.Min(1696,d+2);
                Vector3 At(float s,float x,float y=0)
                {
                    return RoadPath.Point(s,x,FrontageGrade(s)+y);
                }
                void Strip(string mat,float x,float x2,float y)
                {
                    mesh.Face(mat,At(d,x,y),At(next,x,y),At(next,x2,y),At(d,x2,y));
                }
                Strip("NY Sidewalk",14.7f,18.6f,.12f);
                Strip("NY Sidewalk",27.65f,31.8f,.12f);
                var a=At(d,23.2f); var b=At(next,23.2f);
                mesh.MappedAsphalt(a,b,RoadPath.Right(d+1),4.55f);
                bool opening=false;
                foreach(var j in First) if(Mathf.Abs(d+1-j.Main)<7) opening=true;
                if(!opening)
                {
                    Strip("CS Bus White",27.42f,27.53f,.025f);
                    if((int)d%6==0) Strip("Yellow Paint",22.05f,22.19f,.025f);
                }
                Strip("CS Bus White",18.84f,18.96f,.024f);
            }
            for(float d=SegBegin(5,18);d<segEnd;d+=18)
            {
                if(RoadPath.Covered(d,10)) continue;
                var r=RoadPath.Right(d); var t=RoadPath.Forward(d);
                var up=Vector3.up;
                Vector3 P(float x,float h)=>RoadPath.Point(d,x,h);
                mesh.Box("CS Safety Orange",P(14.04f,.46f),r*.05f,t*.19f,.135f);
                mesh.Box("CS Bus White",P(.15f,.49f),r*.047f,t*.135f,.08f);
                if(d>=960 && d<1696)
                {
                    bool clear=true;
                    foreach(var j in First) if(Mathf.Abs(d-j.Main)<11) clear=false;
                    if(clear)
                    {
                        int seed=BlockHash((int)d,45);
                        float y=FrontageGrade(d)+.12f;
                        var tree=PlaceBiomeModelOnRoad("Buildings","NYC/tree",materials["Broadleaf Canopy"],
                            d,29.35f,y,new Vector3(0,seed%360,0),Vector3.one,"Frontage tree",false);
                        if(tree) NormalizeModelHeight(tree,6.4f+seed%4*.63f,0);
                        mesh.Box("CS Black Iron",P(29.35f,y+.01f),r*.79f,t*.79f,.04f);
                    }
                }
                int n=Mathf.FloorToInt(d/18);
                if(n%2==0 && RichDetailBudget) Drain(mesh,P(13.14f,.044f),r,t);
                if(n%2!=0) continue;
                var foot=P(14.69f,.16f);
                mesh.Box("CS Black Iron",foot,r*.22f,t*.22f,1.1f);
                mesh.Beam("CS Brushed Steel",foot,foot+up*9,.092f);
                var tip=foot+up*9.65f-r*4.35f;
                mesh.Beam("CS Brushed Steel",foot+up*8.9f,tip,.078f);
                mesh.Beam("CS Brushed Steel",foot+up*7.9f,tip+r*1.4f-up*.23f,.04f);
                mesh.Box("CS Black Iron",tip,r*.68f,t*.29f,.19f);
                mesh.Box("Park Lamp",tip-up*.055f,r*.58f,t*.24f,.055f);
            }
        }

        private void FdrLinks(VillageMesh mesh,Junction[] row)
        {
            bool east=row==First;
            bool Own(float d)=>d>=segStart && d<segEnd;
            for(int i=0;i<row.Length;i++)
            {
                // A long block can span three 150 m chunks. Its start may
                // unload while the car is still on the road near the far end.
                float owner=i+1<row.Length ? (row[i].Main+row[i+1].Main)*.5f : row[i].Main;
                if(!Own(owner)) continue;
                var a=Inner(row,i);
                var b=Outer(row,i);
                var dir=(b-a).normalized;
                if (!east) a+=dir*(RoadPath.HalfWidth+1.4f);
                StreetStrip(mesh,a,b+dir*7,5.3f,true,row[i].CrossFlow);
                // Continue the street wall around the outside of the mapped grid.
                if(i==0 || i==row.Length-1)
                {
                    var away=Vector3.Cross(Vector3.up,dir).normalized*(i==0?1:-1);
                    StreetWall(mesh,a+dir*18+away*13,b-dir*15+away*13,away,row[i].Number);
                }
                if (i==row.Length-1) break;
                var c=Inner(row,i+1); var d=Outer(row,i+1);
                if(!east) c+=(d-c).normalized*(RoadPath.HalfWidth+1.4f);
                var tangent=(d-b).normalized;
                var outside=Vector3.Cross(Vector3.up,tangent).normalized;
                StreetWall(mesh,b+tangent*12+outside*13,d-tangent*12+outside*13,outside,row[i].Number+71);
                StreetStrip(mesh,i==0 ? b-tangent*6 : b,i+2==row.Length ? d+tangent*6 : d,6.7f,true,row[i].AlongFlow);
                // Fill the actual quadrilateral between neighbouring mapped streets.
                // Leave sidewalks around all four edges, even on skewed blocks.
                Vector3 P(float u,float v)=>Vector3.Lerp(Vector3.Lerp(a,b,u),Vector3.Lerp(c,d,u),v);
                mesh.Face("NY Sidewalk",a-Vector3.up*.15f,b-Vector3.up*.15f,d-Vector3.up*.15f,c-Vector3.up*.15f);
                int cols=Mathf.Max(2,Mathf.FloorToInt(Vector3.Distance(a,b)/28));
                int rows=Mathf.Max(1,Mathf.FloorToInt(Mathf.Min(Vector3.Distance(a,c),Vector3.Distance(b,d))/32));
                for(int j=0;j<cols;j++)
                for(int k=0;k<rows;k++)
                {
                    int h=BlockHash(row[i].Number*100+j,k+47);
                    float u0=Mathf.Lerp(.085f,.92f,j/(float)cols)+.004f;
                    float u1=Mathf.Lerp(.085f,.92f,(j+1f)/cols)-.004f;
                    float margin=Mathf.Min(.28f,13/Mathf.Min(Vector3.Distance(a,c),Vector3.Distance(b,d)));
                    float v0=Mathf.Lerp(margin,1-margin,k/(float)rows)+.006f;
                    float v1=Mathf.Lerp(margin,1-margin,(k+1f)/rows)-.006f;
                    var ring=new[]{P(u0,v0),P(u1,v0),P(u1,v1),P(u0,v1)};
                    float y=Mathf.Min(ring[0].y,ring[1].y,ring[2].y,ring[3].y)-1;
                    for(int t=0;t<4;t++) ring[t].y=y;
                    float height=15+h%(east?38:70);
                    float wallHeight=RiverEnvelope(mesh,ring,height,h);
                    if(j==0)
                    {
                        var wallAxis=(ring[3]-ring[0]).normalized;
                        var front=Vector3.Cross(wallAxis,Vector3.up).normalized;
                        var mid=(ring[0]+ring[3])*.5f;
                        float half=Vector3.Distance(ring[0],ring[3])*.5f;
                        if(half>5) Store(mesh,mid+Vector3.up*1.04f,wallAxis,front,Mathf.Min(half*1.84f,20),4.2f,1.24f,(Business)(h%8),h%3);
                        mesh.Box("NY Cornice",mid+Vector3.up*5.45f,wallAxis*half,front*.46f,.24f);
                        mesh.Box("NY Cornice",mid+Vector3.up*(wallHeight-.48f),wallAxis*half,front*.32f,.38f);
                        if(RichDetailBudget)
                        {
                            RoofPlant(mesh,(ring[0]+ring[1]+ring[2]+ring[3])*.25f+Vector3.up*height,front,wallAxis,h);
                            if(height<=40 || (h>>5)%3==0)
                                BuildFacadeIronwork(mesh,mid+Vector3.up,wallAxis,front,half,wallHeight-1,h);
                            else for(float x=-half+.5f;x<half;x+=4.4f)
                                mesh.Box("CS Brushed Steel",mid+wallAxis*x+Vector3.up*5.7f,wallAxis*.09f,front*.24f,wallHeight-6.2f);
                        }
                    }
                    if(k==0 || k==rows-1)
                    {
                        var edge=k==0 ? ring[1]-ring[0] : ring[2]-ring[3];
                        var centre=k==0 ? P((u0+u1)*.5f,v0) : P((u0+u1)*.5f,v1);
                        var front=Vector3.Cross(Vector3.up,edge.normalized)*(k==0 ? 1 : -1);
                        if(edge.magnitude>=10) Store(mesh,centre,edge.normalized,front,Mathf.Min(15,edge.magnitude-.5f),4,1.1f,(Business)(h%8),h%3);
                    }
                }
            }
        }
    }
}
