using UnityEngine;
using static RoadRage.UnityRemake.StreetMap;

namespace RoadRage.UnityRemake
{
    public sealed partial class RoadRageBootstrap
    {
        internal static bool InExitGrid(float d) => !CircuitActive && RoadPath.Route!=null && RoadPath.Route==fdrRoute && StreetMap.District(d);
        internal static float StreetLap(float d) => CircuitActive ? circuit.Lap(d) : -1;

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
                var (key,tile)=FdrFacades[h%FdrFacades.Length];
                mesh.Building("NY "+key,"NY Roof",ring,19+h%53,tile,(h%13)/13f);
                Store(mesh,(p+q)*.5f,(q-p).normalized,-depth,Mathf.Min(15,Vector3.Distance(p,q)-1),4,1.12f,(Business)(h%8),h%3);
            }
        }

        private void FdrLinks(VillageMesh mesh,Junction[] row)
        {
            bool east=row==First;
            bool Own(float d)=>d>=segStart && d<segEnd;
            if (east)
            {
                if(Own(Exit15)) StreetStrip(mesh,RampStart,Inner(row,0),5.6f,false,1);
                if(Own(row[^1].Main)) StreetStrip(mesh,Inner(row,row.Length-1),RampEnd,5.6f,false,1);
            }
            for(int i=0;i<row.Length;i++)
            {
                // A long block can span three 150 m chunks. Its start may
                // unload while the car is still on the road near the far end.
                float owner=i+1<row.Length ? (row[i].Main+row[i+1].Main)*.5f : row[i].Main;
                if(!Own(owner)) continue;
                var a=Inner(row,i);
                var b=Outer(row,i);
                var dir=(b-a).normalized;
                if (!east) a+=dir*(RoadPath.HalfWidth-.5f);
                StreetStrip(mesh,a,b+dir*7,5.3f,true,row[i].CrossFlow);
                // Continue the street wall around the outside of the playable grid.
                if(i==0 || i==row.Length-1)
                {
                    var away=Vector3.Cross(Vector3.up,dir).normalized*(i==0?1:-1);
                    StreetWall(mesh,a+dir*18+away*13,b-dir*15+away*13,away,row[i].Number);
                }
                if (i==row.Length-1) break;
                var c=Inner(row,i+1); var d=Outer(row,i+1);
                if(!east) c+=(d-c).normalized*(RoadPath.HalfWidth-.5f);
                if (east) StreetStrip(mesh,a,c,5.6f);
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
                    var (key,tile)=FdrFacades[h%FdrFacades.Length];
                    float height=15+h%(east?38:70);
                    mesh.Building("NY "+key,"NY Roof",ring,height,tile,(h%17)/17f);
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
