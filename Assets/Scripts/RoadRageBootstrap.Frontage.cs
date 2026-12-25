using UnityEngine;

namespace RoadRage.UnityRemake
{
    public sealed partial class RoadRageBootstrap
    {
        // Absolute elevations in the circuit's waterfront survey (metres above water).
        private const float WalkLevel=.94f;

        // Keep the surveyed roof elevation. Replace only the lowest storey and
        // extend its foundation below grade, including under the entrance slab.
        private void WaterfrontBuilding(VillageMesh mesh,Vector3[] ring,float rise,int seed,
            string wall,Vector2 grid,bool glass,Vector3 road,Vector3 inward,bool infill)
        {
            float roof=ring[0].y+rise;
            float lobby=Mathf.Min(roof-WalkLevel,glass?5.85f:4.45f);
            if (lobby<2.8f)
            {
                mesh.Building(wall,"NY Roof",ring,rise,1,seed%97,grid,2.64f,3.25f);
                return;
            }
            float split=WalkLevel+lobby;
            string stone=glass?"CS Brushed Steel":(seed%3==0?"Bridge Stone":"CS Cafe Stone");
            mesh.Building(stone,"NY Roof",ring,split-ring[0].y,5,0);
            if (roof>split+.01f)
            {
                var upper=new Vector3[ring.Length];
                for (int i=0;i<ring.Length;i++) upper[i]=new Vector3(ring[i].x,split,ring[i].z);
                mesh.Building(wall,"NY Roof",upper,roof-split,1,seed%97,grid,glass?1.62f:2.64f,glass?3.95f:3.25f);
            }

            bool ccw=VillageMesh.SignedArea(ring)>0;
            var up=Vector3.up;
            for (int k=0;k<ring.Length;k++)
            {
                Vector3 a=ring[k], b=ring[(k+1)%ring.Length];
                float length=Vector3.Distance(a,b);
                if (length<2) continue;
                var tangent=(b-a)/length;
                var normal=Vector3.Cross(tangent,up)*(ccw?-1:1);
                var mid=(a+b)*.5f;
                mid.y=WalkLevel;
                float face=Vector3.Dot(normal,-inward);
                float offset=Vector3.Dot(mid-road,inward);
                if (offset>98 || face<-.35f)
                {
                    mesh.Box("City Windows",mid+up*.32f,tangent*length*.49f,normal*.075f,lobby-.68f);
                    mesh.Box("CS Black Iron",mid+up*(lobby-.36f),tangent*length*.5f,normal*.36f,.32f);
                    if (offset<180 && length>6)
                    {
                        int piers=Mathf.Max(2,Mathf.RoundToInt(length/5));
                        for (int j=0;j<=piers;j++)
                            mesh.Box("Bridge Stone",mid+tangent*(length*j/piers-length*.5f),tangent*.24f,normal*.22f,lobby);
                        mesh.Box(AwningPalette[seed%5],mid+up*2.95f+normal*1.2f,
                            tangent*Mathf.Min(length*.4f,4),normal*1.3f,.32f);
                    }
                    continue;
                }
                float width=length*.5f;
                void Band(string mat,float y,float h,float depth)
                    =>mesh.Box(mat,mid+up*y,tangent*width,normal*depth,h);
                // Paving, granite kick plate, shadow reveal and projecting cornice.
                float apron=offset<32?1.15f:2.4f;
                mesh.Box("NY Sidewalk",mid+normal*apron*.5f-up*.64f,tangent*width,normal*(apron*.5f+.02f),.64f);
                Band("CS Black Iron",0,.32f,.19f);
                Band("City Asphalt Trim",lobby-.36f,.18f,.36f);
                Band(stone,lobby-.18f,.25f,.51f);
                if (length<4) continue;
                if (roof>split+1)
                    Band(stone,roof-WalkLevel-.37f,.39f,.38f);
                if (length>=9 && offset<88 && roof>split+6)
                {
                    // Reveal structural bays above the shop fascia, with aligned
                    // vertical piers and darker intermediate spandrels.
                    int columns=Mathf.Max(2,Mathf.RoundToInt(length/(glass?4.86f:5.28f)));
                    for (int j=0;j<=columns;j++)
                        mesh.Box(glass?"CS Brushed Steel":"Bridge Stone",
                            mid+up*lobby+tangent*(length*j/columns-width),
                            tangent*(glass?.064f:.155f),normal*.21f,roof-split);
                    float step=glass?3.95f:3.25f;
                    int floors=Mathf.Max(1,Mathf.RoundToInt((roof-split)/step));
                    for (int j=3;j<floors;j+=glass?5:3)
                        Band(glass?"CS Black Iron":"NY Cornice",lobby+(roof-split)*j/floors-.13f,.26f,.3f);
                }
                int bays=Mathf.Clamp(Mathf.RoundToInt(length/5.1f),1,24);
                float span=length/bays;
                bool shops=(infill || offset>=34 && offset<39 && length<=55) && face>.85f && length>=10;
                if (shops)
                {
                    int units=Mathf.Clamp(Mathf.RoundToInt(length/12),1,3);
                    for (int j=0;j<units;j++)
                    {
                        int choice=BlockHash(seed,j+5);
                        var kind=glass?Business.Office:(Business)(choice%8);
                        var centre=mid+tangent*length*((j+.5f)/units-.5f);
                        Store(mesh,centre,tangent,normal,length/units,lobby-.4f,1.65f,kind,choice%3);
                    }
                    if (!glass && length>=12 && roof>11 && roof<36)
                        BuildFacadeIronwork(mesh,mid,tangent,normal,width,roof-WalkLevel,seed);
                    continue;
                }
                string glazing=materials.ContainsKey("NY Shop")?"NY Shop":"City Windows";
                for (int j=0;j<bays;j++)
                {
                    var p=mid+tangent*((j+.5f)*span-width);
                    var half=tangent*(span*.5f-.22f);
                    bool entry=j==bays/2 && span>3.4f && offset>20;
                    float low=entry?.07f:.4f;
                    float top=lobby-.63f;
                    var front=p+normal*.065f;
                    mesh.Face(glazing,front-half+up*low,front+half+up*low,front+half+up*top,front-half+up*top);
                    mesh.Box(stone,p-tangent*span*.5f,tangent*.2f,normal*.22f,lobby-.35f);
                    mesh.Box("CS Black Iron",front+up*2.55f,half,normal*.09f,.12f);
                    mesh.Box("CS Black Iron",front,tangent*.055f,normal*.105f,top);
                    if (!entry) continue;
                    for (int side=-1;side<=1;side+=2)
                        mesh.Box("CS Brushed Steel",front+tangent*side*1.12f,tangent*.065f,normal*.13f,2.55f);
                    var canopy=p+up*2.92f+normal*1.04f;
                    mesh.Box(glass?"CS Black Iron":AwningPalette[seed%AwningPalette.Length],
                        canopy,tangent*(span*.5f),normal*1.12f,.32f);
                    mesh.Box("Park Lamp",canopy-up*.05f,tangent*1.25f,normal*.18f,.06f);
                    for (int side=-1;side<=1;side+=2)
                        mesh.Beam("CS Brushed Steel",canopy+tangent*side*1.3f+normal*.86f,
                            p+tangent*side*1.3f+up*(lobby-.42f),.04f);
                }
                if (!glass && length>=12 && roof>11 && roof<36 && face>.5f)
                    BuildFacadeIronwork(mesh,mid,tangent,normal,width,roof-WalkLevel,seed);
            }
        }

        // Find the first surveyed wall across the full width of the proposed lot.
        // Project whole footprints rather than testing just their centre points.
        private static float FrontageDepth(float station,Vector3 origin,Vector3 along,Vector3 across,float half,float from=0)
        {
            float nearest=130;
            foreach (var building in circuit.City)
            {
                if (building.Station<station-320) continue;
                if (building.Station>station+320) break;
                float lo=9999,hi=-9999,near=9999,far=-9999;
                foreach (var corner in building.Ring)
                {
                    var delta=corner-origin;
                    float x=Vector3.Dot(delta,across),z=Vector3.Dot(delta,along);
                    lo=Mathf.Min(lo,z);hi=Mathf.Max(hi,z);
                    near=Mathf.Min(near,x);far=Mathf.Max(far,x);
                }
                if (lo<half && hi>-half && far>from) nearest=Mathf.Min(nearest,near);
            }
            return nearest;
        }

        // Planting beds kept behind the street wall. Each lot is independently
        // bounded so a new chunk does not leave half a planter behind.
        private void PlantCourt(VillageMesh mesh,Vector3 centre,Vector3 n,Vector3 t,int hash,bool compact=false)
        {
            float half=compact?7:14;
            mesh.Box("Bridge Stone",centre,n*6,t*half,.48f);
            mesh.Box("Iceland Moss",centre+Vector3.up*.48f,n*5.73f,t*(half-.24f),.09f);
            for (int i=-1;i<=1;i+=compact?2:1)
            {
                var p=centre+t*(i*half*.65f)+n*(i==0?2:-2)+Vector3.up*.57f;
                var tree=BiomeModel("Buildings","NYC/tree",materials["Broadleaf Canopy"]);
                if (!tree) continue;
                tree.name="CitySample Courtyard Tree";
                tree.transform.SetPositionAndRotation(p,Quaternion.Euler(0,(hash%360)+i*110,0));
                if (!TryGetCombinedBounds(tree,out var bounds) || bounds.size.y<.05f) continue;
                tree.transform.localScale*=(compact?5+hash%2:9+(hash%4)+i)/bounds.size.y;
                if (TryGetCombinedBounds(tree,out bounds))
                    tree.transform.position+=p-new Vector3(bounds.center.x,bounds.min.y,bounds.center.z);
            }
            for(int i=-1;i<=1;i+=2)
            {
                var seat=centre+t*i*6-n*6.5f;
                mesh.Box("CS Black Iron",seat,n*.31f,t*1.48f,.38f);
                mesh.Box("Bridge Stone",seat+Vector3.up*.38f,n*.35f,t*1.55f,.09f);
                mesh.Box("Bridge Stone",seat+Vector3.up*.48f+n*.32f,n*.07f,t*1.55f,.48f);
            }
        }

        // Mix adjoining walk-ups, setback apartment houses and curtain-wall
        // offices with the prefab catalogue, all inside a single 32 m plot.
        private void RiverFrontRow(VillageMesh mesh,float d,float setback,int seed)
        {
            var along=RoadPath.Forward(d);
            var front=-RoadPath.Right(d);
            var up=Vector3.up;
            var street=RoadPath.Point(d,setback,StreetMap.District(d)?FrontageGrade(d)+.12f:-.64f);
            bool split=seed%5==0;
            float joint=(seed>>5)%6-3;
            for(int unit=0;unit<(split?2:1);unit++)
            {
                int h=BlockHash(seed,93+unit);
                bool office=!split && seed%5==2;
                var set=office ? parkGlass : parkStone;
                var wall=set[((h>>7)+unit)%set.Count];
                float left=unit==0 ? -14.65f : joint+.12f;
                float right=split && unit==0 ? joint-.12f : 14.65f;
                float width=right-left, depth=15+(h>>4)%6;
                float recess=office?2.7f:.25f+(h%5)*.45f;
                var basePoint=street+along*((left+right)*.5f)-front*recess;
                Vector3 P(float x,float y,float z)=>basePoint+along*x+front*z+up*y;
                float half=width*.5f;
                int floors=split ? 4+(h>>6)%4 : office ? 10+(h>>6)%13 : 8+(h>>6)%7;
                float pitch=office?3.85f:3.22f;
                float crown=4.1f+floors*pitch;
                float step=split ? crown : crown-pitch*(2+h%3);
                var trim=office ? "CS Brushed Steel" : h%2==0 ? "Bridge Stone" : "NY Cornice";
                void Volume(float y,float top,float cut)
                {
                    var ring=new[]{P(-half+cut,y,-cut),P(half-cut,y,-cut),
                        P(half-cut,y,-depth+cut),P(-half+cut,y,-depth+cut)};
                    mesh.Building(wall.Material,"NY Roof",ring,top-y,1,h%79,wall.Grid,wall.Bay,pitch);
                    mesh.Box(trim,P(0,top-.36f,-depth*.5f),along*(half-cut+.24f),front*(depth*.5f-cut+.24f),.43f);
                }
                mesh.Box("Bridge Stone",P(0,-1.7f,-depth*.5f),along*half,front*(depth*.5f),5.8f);
                mesh.Box("NY Sidewalk",P(0,-.46f,(recess+2)*.5f),along*half,front*((recess+2)*.5f),.47f);
                Volume(4.1f,step,0);
                if(step<crown) Volume(step,crown,office ? 2.5f : 1.65f);
                int doors=split || office ? 1 : 2;
                for(int j=0;j<doors;j++)
                {
                    int k=BlockHash(h,13+j);
                    var kind=office ? Business.Office : (Business)(k%8);
                    Store(mesh,P(width*((j+.5f)/doors-.5f),.02f,0),along,front,width/doors-.36f,4.05f,1.05f,kind,k%3);
                }
                mesh.Box(trim,P(0,4.02f,.12f),along*(half+.12f),front*.55f,.32f);
                if(!RichDetailBudget) continue;
                if(office)
                {
                    mesh.Box("CS Black Iron",P(0,3.8f,2.1f),along*5,front*2.1f,.24f);
                    for(int s=-1;s<=1;s+=2)
                        mesh.Beam(trim,P(s*4,3.94f,4),P(s*4,6,.05f),.06f);
                    for(float x=-half+.2f;x<half;x+=4.8f)
                        mesh.Box(trim,P(x,4.3f,0),along*.095f,front*.2f,step-4.7f);
                }
                else if(split) BuildFacadeIronwork(mesh,basePoint,along,front,half,crown,h);
                else
                {
                    for(int s=-1;s<=1;s+=2)
                    for(float y=5;y<step-2;y+=pitch)
                    {
                        var shelf=P(s*(half-4),y,.78f);
                        mesh.Box(trim,shelf,along*2.95f,front*.92f,.17f);
                        var rail=shelf+front*.89f;
                        mesh.Beam("CS Black Iron",rail-along*2.93f+up*1.18f,rail+along*2.93f+up*1.18f,.052f);
                        for(int k=-3;k<=3;k++)
                            mesh.Beam("CS Black Iron",rail+along*k*.97f,rail+along*k*.97f+up*1.18f,.037f);
                    }
                }
                RoofPlant(mesh,P(0,crown,-depth*.5f),front,along,h);
            }
        }

        // The standalone drive uses prefabs. Measure both spans after fitting,
        // then bridge the gap between the level entry and the sloping pavement.
        private static void FdrBuildingBase(VillageMesh mesh,GameObject building,float d,bool shop)
        {
            if (!building || !TryGetCombinedBounds(building,out var bounds)) return;
            var n=RoadPath.Right(d);
            var t=RoadPath.Forward(d);
            var origin=RoadPath.Center(d);
            if (!TryProjectSpan(building,origin,n,out var front,out var rear) ||
                !TryProjectSpan(building,origin,t,out var a,out var b)) return;
            float half=(b-a)*.5f;
            if (half<3 || rear-front<3) return;
            var centre=origin+t*((a+b)*.5f)+n*front;
            centre.y=bounds.min.y;
            float width=shop ? 1.32f : 2.25f;
            var up=Vector3.up;
            var floor=centre-n*width*.5f;
            mesh.Box("Bridge Stone",floor-up*1.35f,t*half,n*(width*.5f+.15f),1.55f);
            mesh.Box("NY Sidewalk",floor+up*.2f,t*half,n*(width*.5f+.22f),.09f);
            mesh.Box("CS Black Iron",centre+up*.29f,t*half,n*.14f,.18f);
            if (!shop)
            {
                float high=Mathf.Min(5.2f,bounds.size.y*.32f);
                if (high<3) return;
                mesh.Box("City Windows",centre+up*.45f,t*half,n*.09f,high-.45f);
                int bays=Mathf.Max(2,Mathf.RoundToInt(half*.52f));
                for (int i=0;i<=bays;i++)
                    mesh.Box("Bridge Stone",centre+t*((2f*i/bays-1)*half),t*.22f,n*.29f,high);
                mesh.Box("CS Black Iron",centre+up*high,t*(half+.2f),n*.61f,.38f);
                mesh.Box("CS Brushed Steel",centre+up*3.2f-n*1.65f,t*3.5f,n*1.8f,.24f);
            }
            for (int side=-1;side<=1;side+=2)
            {
                var p=centre+t*(side*(half-2.35f))-n*(width+.84f);
                mesh.Box("Bridge Stone",p,t*1.52f,n*.5f,.62f);
                mesh.Box("CS Newsstand Green",p+up*.62f,t*1.39f,n*.4f,.56f);
            }
        }

        private void WaterfrontLots(VillageMesh mesh)
        {
            for (float lap=circuit.Lap(segStart);lap<segEnd;lap+=circuit.Length)
            for (float d=Mathf.Ceil(Mathf.Max(0,segStart-lap)/40)*40;d+lap<segEnd && d<circuit.Length;d+=40)
            {
                if (!circuit.Waterfront(d)) continue;
                var road=circuit.Center(d);
                var t=RoadPath.Forward(d);
                var n=RoadPath.Right(d);
                if (Vector3.Dot(t,RoadPath.Forward(d-30))<.985f || Vector3.Dot(t,RoadPath.Forward(d+30))<.985f) continue;
                float depth=FrontageDepth(d,road,t,n,23);
                int hash=BlockHash((int)d/40,452);
                // A long apartment block can cover the curb but leave the
                // entire inner court open. Check the rear strip independently.
                if (FrontageDepth(d,road,t,n,20,65)>100)
                {
                    var rear=road+n*78;
                    rear.y=.69f;
                    mesh.Box("Bridge Stone",rear-Vector3.up*.08f,n*12,t*16,.14f);
                    mesh.Box("Iceland Moss",rear+Vector3.up*.06f,n*11.74f,t*15.74f,.05f);
                    rear.y+=.11f;
                    PlantCourt(mesh,rear,n,t,hash);
                    for (int side=-1;side<=1;side+=2)
                    {
                        var path=rear+n*(side*8);
                        mesh.Box("NY Sidewalk",path,n*1.6f,t*16,.05f);
                        var post=path+n*side*1.65f+t*side*8;
                        mesh.Beam("CS Black Iron",post,post+Vector3.up*5.6f,.11f);
                        mesh.Box("CS Bus White",post+Vector3.up*5.6f,n*.35f,t*.35f,.6f);
                        mesh.Box("CS Black Iron",post+Vector3.up*6.2f,n*.45f,t*.45f,.12f);
                    }
                }
                if (depth<36)
                {
                    // At the end of a long slab a full building won't fit, but
                    // there can still be open space on one side of the corner.
                    for (int side=-1;side<=1;side+=2)
                    {
                        var corner=road+t*(side*10);
                        if (FrontageDepth(d,corner,t,n,8)<61) continue;
                        corner+=n*48;
                        corner.y=.69f;
                        PlantCourt(mesh,corner,n,t,hash,true);
                    }
                    continue;
                }
                Vector3 At(float x,float z,float y=WalkLevel)
                {
                    var p=road+x*n+z*t;
                    p.y=y;
                    return p;
                }
                // Break up large setbacks with low commercial buildings. Leave
                // periodic side streets and landscaped forecourts between them.
                float end=Mathf.Min(depth-3,54+hash%9);
                if (end>46 && d%160!=0)
                {
                    float start=36+hash%3;
                    float half=12+hash%5;
                    var ring=new[]{At(start,-half,0),At(start,half,0),At(end,half,0),At(end,-half,0)};
                    bool glass=hash%5==0;
                    float height=(glass?6.8f:5.4f)+(1+hash%4)*(glass?3.95f:3.25f);
                    WaterfrontBuilding(mesh,ring,height,hash,glass?"NY office":hash%2==0?"NY brick":"NY concrete",
                        glass?new Vector2(14,8):new Vector2(6,6),glass,road,n,true);
                    var roof=At((start+end)*.5f,0,height);
                    RoofPlant(mesh,roof,n,t,hash);
                    for (int i=0;i<4;i++)
                    {
                        var corner=ring[i];
                        var next=ring[(i+1)%4];
                        var edge=next-corner;
                        mesh.Box("NY Cornice",(corner+next)*.5f+Vector3.up*(height-.22f),
                            edge*.505f,Vector3.Cross(Vector3.up,edge.normalized)*.21f,.48f);
                    }
                }
                else if (d%160==0 && TurnStreet(d))
                {
                    // Continue the apron into a covered parking access behind
                    // the frontage. Leave the centre clear of lamps and bollards.
                    mesh.Box("City Asphalt Trim",At(41.8f,0,.69f),n*12.2f,t*5,.265f);
                    mesh.Box("Yellow Paint",At(42,0,.965f),n*11,t*.064f,.012f);
                    mesh.Box("Bridge Stone",At(49,0,4.6f),n*5,t*5.6f,.56f);
                    mesh.Box("CS Black Iron",At(53.8f,0,.94f),n*.15f,t*5,3.7f);
                    // Recess the driveway beneath a mixed-use building.
                    var upper = new[]{At(44,-11,5.1f),At(44,11,5.1f),At(54,11,5.1f),At(54,-11,5.1f)};
                    mesh.Building(hash%2==0?"NY brick":"NY concrete","NY Roof",upper,
                        10.5f+3.4f*(hash%4),1,hash%97,new Vector2(6,6),3.1f,3.4f);
                    mesh.Box("NY Cornice",At(44,0,4.95f),n*.36f,t*11.2f,.38f);
                    mesh.Box("CS Black Iron",At(43.9f,0,4.24f),n*.24f,t*5.3f,.54f);
                    for(int stripe=-4;stripe<=4;stripe++)
                        mesh.Box("White Paint",At(32.6f,stripe,.974f),n*1.08f,t*.22f,.014f);
                    for(int side=-1;side<=1;side+=2)
                    {
                        mesh.Box("Bridge Stone",At(49,side*8.05f,.64f),n*5,t*2.95f,4.5f);
                        mesh.Box("Garage Door",At(43.94f,side*8.05f,.95f),n*.08f,t*2.3f,3.34f);
                        mesh.Box("Park Lamp",At(43.62f,side*2.5f,4.42f),n*.06f,t*1.2f,.115f);
                        mesh.Box("White Paint",At(42,side*4.6f,.98f),n*11,t*.07f,.02f);
                    }
                }
                else if (depth>54)
                {
                    mesh.Box("City Asphalt Trim",At(42,0,.69f),n*12,t*5,.26f);
                    for(int side=-1;side<=1;side+=2)
                        mesh.Box("White Paint",At(42,side*4.6f,.98f),n*11,t*.07f,.02f);
                }
                if (d%160==80 && BayClear(d-4)) continue;
                for (int side=-1;side<=1;side+=2)
                {
                    var planter=At(31.35f,side*(d%160==0?12:10));
                    mesh.Box("Bridge Stone",planter,n*.77f,t*2.2f,.55f);
                    mesh.Box("Low Leaf",planter+Vector3.up*.55f,n*.64f,t*2.06f,.45f);
                }
                var lamp=At(31,d%160==0 && TurnStreet(d) ? 6.2f : 0);
                mesh.Beam("CS Brushed Steel",lamp,lamp+Vector3.up*7,.1f);
                mesh.Beam("CS Brushed Steel",lamp+Vector3.up*7,lamp+Vector3.up*7.35f-n*2,.09f);
                mesh.Box("Park Lamp",lamp+Vector3.up*7.21f-n*2,n*.64f,t*.28f,.18f);
                if (ManhattanNight || ManhattanGoldenHour)
                    CreateLocalLight(lamp+Vector3.up*6.8f-n*2,new Color(1,.82f,.61f),32,18);
            }
        }
    }
}
