using UnityEngine;
using static RoadRage.UnityRemake.StreetMap;

namespace RoadRage.UnityRemake
{
    internal static partial class StreetMap
    {
        internal readonly struct Junction
        {
            internal readonly int Number;
            internal readonly float Main, Along, Across;
            // Legal direction: 1 away from the main road / up the row, -1 back, anything else two-way.
            internal readonly int CrossFlow, AlongFlow;
            internal Junction(int number,float main,float along,float across,int crossFlow,int alongFlow)
            { Number=number; Main=main; Along=along; Across=across; CrossFlow=crossFlow; AlongFlow=alongFlow; }
        }

        // First street that legally leads back to the main road, following the avenue from i. -1 if none.
        internal static int WayBack(Junction[] row,int i)
        {
            int step=row[0].AlongFlow;
            for(i+=step;i>=0 && i<row.Length;i+=step) if (row[i].CrossFlow!=1) return i;
            return -1;
        }
        internal static bool CanEnter(Junction[] row,int i) => row[i].CrossFlow!=-1 && WayBack(row,i)>=0;

        internal static Vector3 RampStart => RoadPath.Point(Exit15-16,2.25f,.045f);
        internal static Vector3 RampEnd => RoadPath.Point(Entrance102,2.25f,.045f);
        internal static bool District(float d) => d>=960 && d<1696 || d>=20896 && d<21696;
        internal static bool Opening(float d) => d>=976 && d<1096 || d>=1552 && d<1648 ||
            d>20900 && d<21690 && NearWest(d);
        private static bool NearWest(float d)
        {
            foreach(var j in Eleventh) if (Mathf.Abs(j.Main-d)<16) return true;
            return false;
        }
        internal static Vector3 Outer(Junction[] row,int i,float lap=0)
        {
            var j=row[i];
            if (row==Madison || row==Lexington)
                return RoadPath.Point(lap+j.Along,j.Across,.19f);
            // Use a common tangent for each grid. Projecting each corner off a
            // different highway normal can fold adjacent blocks over one another.
            float anchor=row==First ? 1290 : 21330;
            var p=RoadPath.Point(anchor,j.Across)+RoadPath.Forward(anchor)*(j.Along-anchor);
            p.y=RoadPath.Center(j.Main).y+.15f;
            return p;
        }
        internal static Vector3 Inner(Junction[] row,int i,float lap=0) =>
            RoadPath.Point(lap+row[i].Main,row==First ? 22 : 0,row==First ? .15f : .05f);
    }

    // A branch owns the player's pose only between the two merge points.
    // The main station continues to stream scenery, while the odometer measures
    // actual travel including the transverse streets.
    internal sealed class StreetDrive
    {
        private Junction[] row;
        private int index,choice,click,side;
        private float lap,gap,station,offset;
        private string label;
        private bool canLeft,canRight,autoUsed;
        private readonly bool clean=RoadRageBootstrap.CommandLineValue("-cleanshot")!=null;
        private readonly string test=RoadRageBootstrap.CommandLineValue("-sidetest=");
        private enum Leg { Main, Ramp, Across, Avenue, Return, Merge }
        private Leg leg;
        internal bool Active => leg!=Leg.Main;
        private Vector3 start,bend,end,next;
        private float startD,endD,nextD,progress,span;
        private bool curved;
        private int returnIndex;
        // The avenue's legal direction: 1 onwards along the main road, -1 back round the block.
        private int Step => row[0].AlongFlow;
        private string Cross => (row==Eleventh ? "W " : "E ")+row[index].Number+" St";
        private string Avenue => row==First ? "First Ave" : row==Eleventh ? "11th Ave" : row==Madison ? "Madison Ave" : "Lexington Ave";

        internal void Reset()
        {
            leg=Leg.Main; row=null; choice=click=0; label=null;
        }

        internal float Plan(float d,float x)
        {
            if (!TrafficCarController.CityTraffic) { if (Active || row!=null) Reset(); return float.MaxValue; }
            int key=GameInput.StreetTurn();
            if (click!=0) key=click;
            click=0;
            if (!Active)
            {
                float cycle=RoadRageBootstrap.StreetLap(d);
                bool park=cycle>=0;
                float local=park ? d-cycle : d;
                var options=park ? Lexington : local<1800 ? First : Eleventh;
                bool Left(int i)=>park && CanEnter(Madison,i);
                // A queued turn keeps its street, even while a nearer one is still just ahead.
                int k=choice==0 ? 0 : index;
                while(choice==0 && k<options.Length && (!Left(k) && !CanEnter(options,k) ||
                    options!=First && options[k].Main-local<18)) k++;
                gap=k==options.Length ? -1 : (options==First ? Exit15 : options[k].Main)-local;
                if (gap<0 || gap>145 || !park && RoadPath.Route==null)
                { label=null; choice=0; row=null; return float.MaxValue; }
                lap=park ? cycle : 0;
                index=k;
                canLeft=Left(k); canRight=CanEnter(options,k);
                if (!autoUsed && test!=null && gap<95 && (test=="left" ? canLeft : canRight))
                { key=test=="left" ? -1 : 1; autoUsed=true; }
                if (key==1 && canRight || key==-1 && canLeft) choice=choice==key ? 0 : key;
                row=choice<0 ? Madison : options;
                label=row==First ? "Exit 15  /  "+Cross : Cross;
                if (choice==0) return float.MaxValue;
                if (gap<=16)
                {
                    side=choice;
                    start=RoadPath.Point(d,x,.03f); startD=d;
                    offset=choice=0;
                    if (row==First)
                    {
                        leg=Leg.Ramp; index=0;
                        ServiceRoad();
                    }
                    else Enter();
                    Debug.Log($"RR_STREET enter {label} at {d:F1}");
                }
                return Mathf.Clamp(29+gap*.83f,32,115);
            }
            canLeft=canRight=false;
            gap=span-progress;
            if (leg==Leg.Avenue && !curved)
            {
                int turn=-side*Step;
                bool legal=row[index].CrossFlow!=1;
                canLeft=legal && turn<0; canRight=legal && turn>0;
                if (!legal) choice=0;
                else if (key==turn) choice=choice==0 ? turn : 0;
                // Heading back round the block, or at the last legal street, the turn is taken for the player.
                if (legal && (Step<0 || test!=null && index==returnIndex || WayBack(row,index)<0)) choice=turn;
                label=Avenue+"  /  "+Cross;
                if (gap<=12)
                {
                    start=Vector3.Lerp(start,end,progress/span); startD=station; offset=0;
                    if (choice!=0) Back();
                    else Continue();
                }
            }
            else label=leg==Leg.Ramp ? (CanEnter(row,index) ? "Exit 15  /  "+Cross : "Exit 15") : leg==Leg.Merge ? "Merge ahead" :
                leg==Leg.Return ? Cross+"  /  "+(row==First ? "FDR Drive" : row==Eleventh ? "12th Ave" : "Park Ave") : Cross+"  /  "+Avenue;
            return curved ? 31 : Mathf.Clamp(29+(gap-12)*1.25f,30,74);
        }

        private void Straight(Vector3 p,float d)
        {
            end=p; endD=d; curved=false; progress=0; span=Mathf.Max(.01f,Vector3.Distance(start,end));
        }
        private void Turn(Vector3 corner,float joint,Vector3 destination,float d)
        {
            bend=corner; next=destination; nextD=d;
            float t=Mathf.Min(.4f,12/Vector3.Distance(corner,destination));
            Straight(Vector3.Lerp(corner,destination,t),Mathf.Lerp(joint,d,t));
            curved=true;
            span=(Vector3.Distance(start,bend)+Vector3.Distance(bend,end)+Vector3.Distance(start,end))*.5f;
        }
        // Follow the ramp past streets that cannot be entered legally.
        private void ServiceRoad()
        {
            var join=Inner(row,index);
            float t=CanEnter(row,index) ? 1-15/Vector3.Distance(start,join) : 1;
            Straight(Vector3.Lerp(start,join,t),Mathf.Lerp(startD,row[index].Main,t));
        }
        private void Enter()
        {
            leg=Leg.Across;
            returnIndex=WayBack(row,index);
            var centre=Inner(row,index,lap);
            if (row!=First) centre+=RoadPath.Right(lap+row[index].Main)*Mathf.Clamp(Vector3.Dot(start-centre,RoadPath.Right(startD)),-9,9);
            Turn(centre,lap+row[index].Main,Outer(row,index,lap),lap+row[index].Along);
        }
        private void Continue()
        {
            leg=Leg.Avenue;
            index+=Step;
            Straight(Outer(row,index,lap),lap+row[index].Along);
        }
        private void Back()
        {
            leg=Leg.Return; choice=0;
            Turn(end,endD,Inner(row,index,lap),lap+row[index].Main);
            Debug.Log($"RR_STREET return via {Cross}");
        }
        private void StartMerge()
        {
            leg=Leg.Merge;
            if(row==First)
            {
                var node=end;
                float joint=endD;
                index++;
                if(index<row.Length) Turn(node,joint,Inner(row,index),row[index].Main);
                else Turn(node,joint,RampEnd,Entrance102);
                return;
            }
            float d=endD+31;
            var corner=end;
            corner+=RoadPath.Right(endD)*2.25f;
            Turn(corner,endD,RoadPath.Point(d,2.25f,.03f),d);
        }

        internal void Move(ArcadeCarController car,float travel,float steer,float lift)
        {
            progress=Mathf.Min(span,progress+travel);
            float t=progress/span;
            Vector3 a=curved ? Vector3.Lerp(start,bend,t) : start;
            Vector3 b=curved ? Vector3.Lerp(bend,end,t) : end;
            Vector3 tangent=(b-a).normalized;
            station=Mathf.Lerp(startD,endD,t);
            car.RoadDistance=station;
            float room=curved || leg==Leg.Merge ? 0 : Mathf.Clamp01((span-progress-10)/8);
            offset=Mathf.Clamp(offset+steer*travel*.36f,-2.6f*room,2.6f*room);
            var point=Vector3.Lerp(a,b,t)+Vector3.Cross(Vector3.up,tangent)*offset;
            car.LateralOffset=Vector3.Dot(point-RoadPath.Center(station),RoadPath.Right(station));
            car.transform.SetPositionAndRotation(point+Vector3.up*(.48f+lift),
                Quaternion.LookRotation(tangent)*Quaternion.Euler(0,steer*room*7,0));
            if (!curved && leg==Leg.Across && span-progress<=12)
            {
                start=point; startD=station; offset=0; leg=Leg.Avenue;
                index+=Step;
                Turn(end,endD,Outer(row,index,lap),lap+row[index].Along);
                return;
            }
            if (!curved && leg==Leg.Return && span-progress<=13)
            {
                start=point; startD=station; offset=0; StartMerge(); return;
            }
            if (!curved && leg==Leg.Avenue) return;
            if (progress<span) return;
            start=end; startD=endD;
            if (curved) Straight(next,nextD);
            else if (leg==Leg.Ramp)
            {
                if (CanEnter(row,index)) Enter();
                else { index++; ServiceRoad(); }
            }
            else if (leg==Leg.Merge && row==First && index<row.Length)
            {
                index++;
                if (index<row.Length) Straight(Inner(row,index),row[index].Main);
                else Straight(RampEnd,Entrance102);
            }
            else if (leg==Leg.Merge)
            {
                car.LateralOffset=2.25f;
                Debug.Log($"RR_STREET rejoined at {station:F1}");
                Reset();
            }
        }

        private GUIStyle banner,button;
        internal void Draw()
        {
            if (label==null || Time.timeScale<=0 || clean) return;
            banner??=new GUIStyle(GUI.skin.box){fontSize=17,fontStyle=FontStyle.Bold,alignment=TextAnchor.MiddleCenter};
            button??=new GUIStyle(GUI.skin.button){fontSize=15,fontStyle=FontStyle.Bold};
            float w=Mathf.Min(392,Screen.width*.74f), x=(Screen.width-w)*.5f, y=Screen.height*.86f;
            var tint=GUI.backgroundColor;
            GUI.backgroundColor=new Color(.08f,.28f,.29f,1);
            GUI.Box(new Rect(x,y,w,34),label+"     "+Mathf.CeilToInt(gap)+" m",banner);
            float half=canLeft && canRight ? w*.5f : w;
            GUI.backgroundColor=choice<0 ? Color.green : tint;
            if (canLeft && GUI.Button(new Rect(x,y+34,half,34),choice<0 ? "LEFT queued" : "Q   /   LB     Left",button)) click=-1;
            GUI.backgroundColor=choice>0 ? Color.green : tint;
            if (canRight && GUI.Button(new Rect(x+w-half,y+34,half,34),choice>0 ? "RIGHT queued" : "Right     E   /   RB",button)) click=1;
            GUI.backgroundColor=tint;
        }
    }
}
