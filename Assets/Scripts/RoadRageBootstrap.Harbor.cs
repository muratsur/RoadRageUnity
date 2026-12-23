using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace RoadRage.UnityRemake
{
    public sealed partial class RoadRageBootstrap
    {
        // Shared shoreline survey. The circuit uses Park Avenue coordinates.
        // Standalone FDR has a flattened northbound Hudson leg, so map those
        // sections into its longitudinal frame while keeping buildings rigid.
        private sealed class HarborTile
        {
            public int Side, Z;
            public readonly float[] Bank = new float[21];
            public readonly List<(int Id,float Height,Vector2[] Ring)> Parcels = new();
        }

        private static HarborTile[] harbor;
        private static readonly HashSet<int> harborIds = new();

        private static void LoadHarbor()
        {
            if (harbor != null) return;
            var file = Resources.Load<TextAsset>("Biomes/Routes/ny_harbor");
            if (!file) { harbor = System.Array.Empty<HarborTile>(); return; }
            using var reader = new BinaryReader(new MemoryStream(file.bytes));
            if (new string(reader.ReadChars(4)) != "NYH1") throw new InvalidDataException("Harbor map version");
            harbor = new HarborTile[reader.ReadInt32()];
            for (int i=0; i<harbor.Length; i++)
            {
                var tile = harbor[i] = new HarborTile { Side=reader.ReadInt32(), Z=reader.ReadInt32() };
                int count=reader.ReadInt32();
                for (int k=0;k<tile.Bank.Length;k++) tile.Bank[k]=reader.ReadSingle();
                for (int j=0;j<count;j++)
                {
                    int id=reader.ReadInt32();
                    float height=reader.ReadSingle();
                    var ring=new Vector2[reader.ReadUInt16()];
                    for (int k=0;k<ring.Length;k++) ring[k]=new Vector2(reader.ReadSingle(),reader.ReadSingle());
                    tile.Parcels.Add((id,height,ring));
                    if (id>0) harborIds.Add(id);
                }
            }
            Debug.Log($"RR_HARBOR {harbor.Length} waterfront sections");
        }

        internal static bool TryHarborLevel(float d,out float level)
        {
            level=0;
            if (CircuitActive) return circuit.Waterfront(d) || circuit.Promenade(Mathf.Repeat(d,circuit.Length));
            if (RoadPath.Route==null || RoadPath.Route!=fdrRoute) return false;
            level=RiverLevel((long)Mathf.Round((d-GridRowOffset)/GridRowStep));
            return !float.IsNaN(level);
        }

        private float HarborFog(float density,float player)
        {
            if (!CircuitActive) return density;
            float d=Mathf.Repeat(player,circuit.Length);
            float weight=Mathf.SmoothStep(0,1,Mathf.Clamp01(Mathf.Min(d-7400,30500-d)/600));
            return Mathf.Lerp(density,Mathf.Min(density,ManhattanNight ? .00045f : .00028f),weight);
        }

        private void StreamHarbor(float player)
        {
            var pos=RoadPath.Center(player);
            float range=RichDetailBudget ? 4900 : 3700;
            for (int i=0;i<harbor.Length;i++)
            {
                var tile=harbor[i];
                if (CircuitActive)
                {
                    float dx=pos.x-tile.Bank[10], dz=pos.z-tile.Z-250;
                    if (dx*dx+dz*dz>range*range) continue;
                    DrawHarborTile(i,long.MinValue+i,0,false,0);
                }
                else if (tile.Side<0)
                {
                    // The East River on standalone FDR already has its own projection.
                    float station=tile.Z+21750;
                    if (station<13700 || station>=RoadPath.Route.Length) continue;
                    foreach (var (d,back) in FdrCity.Passes(station,RoadPath.Route.Length,player-1800,player+range))
                    {
                        long key=(long)Mathf.Round(d)*64+(back?61:60);
                        float sea=RiverLevel((long)Mathf.Round((d-GridRowOffset)/GridRowStep));
                        if (float.IsNaN(sea)) sea=RoadPath.CenterY(d)-6;
                        DrawHarborTile(i,key,d,back,sea);
                    }
                }
            }
        }

        private void DrawHarborTile(int index,long key,float station,bool back,float sea)
        {
            fdrBridgeWanted.Add(key);
            if (fdrBridgeRoots.ContainsKey(key)) return;
            var tile=harbor[index];
            var root=new GameObject($"Harbor {(tile.Side<0?"Hudson":"East River")} {tile.Z}");
            var mesh=new VillageMesh();
            float baseY=sea+2.3f;
            float Z(float z) => station+(back?-1:1)*(z-tile.Z-250);
            float Offset(float z) => RoadPath.CenterX(Z(z))-1330-Mathf.Lerp(tile.Bank[0],tile.Bank[20],(z-tile.Z)/500);
            Vector3 Point(float x,float z) => CircuitActive ? new Vector3(x,baseY,z)
                : new Vector3(x+Offset(z),baseY,Z(z));
            Vector3 inland=Vector3.right*tile.Side;
            Vector3 down=Vector3.down*4;
            for (int k=0;k<20;k++)
            {
                float z=tile.Z+25*k;
                var a=Point(tile.Bank[k],z);
                var b=Point(tile.Bank[k+1],z+25);
                mesh.Face("Jersey Concrete",a,b,b+down,a+down);
                mesh.Face("NY Sidewalk",a,b,b+inland*16,a+inland*16);
                mesh.Face("NY Roof",a+inland*16,b+inland*16,b+inland*3000,a+inland*3000);
                var p=a+Vector3.down*2.65f;
                var q=b+Vector3.down*2.65f;
                mesh.Face("Harbor Water",p,q,q-inland*2500,p-inland*2500);
                DressQuay(root.transform,mesh,a,b,inland,k+tile.Z/25);
            }

            foreach (var (id,height,outline) in tile.Parcels)
            {
                if (!RichDetailBudget && height>0 && height<20) continue;
                var ring=new Vector3[outline.Length];
                float offset=CircuitActive?0:Offset(outline[0].y);
                for (int k=0;k<ring.Length;k++)
                {
                    var p=outline[k];
                    ring[k]=new Vector3(p.x+offset,sea-1,CircuitActive?p.y:Z(p.y));
                }
                if (height==0)
                {
                    mesh.Building("Bridge Stone","NY Sidewalk",ring,3.25f,5,0);
                    continue;
                }
                int seed=BlockHash(id,57);
                bool tower=height>=66;
                string style=tower ? (seed%3==0?"office":"glass")
                    : height<30 && seed%3!=0 ? "brick" : seed%2==0 ? "concrete" : "browntower";
                var panes=style=="office" ? new Vector2(14,8) : tower ? new Vector2(16,10) : new Vector2(6,6);
                Vector3 centre=Vector3.zero;
                foreach (var point in ring) centre+=point;
                centre/=ring.Length;
                void Tier(float bottom,float rise,float scale)
                {
                    var level=new Vector3[ring.Length];
                    for (int k=0;k<ring.Length;k++) level[k]=centre+(ring[k]-centre)*scale+Vector3.up*bottom;
                    mesh.Building("NY "+style,"NY Roof",level,rise,1,seed%97,panes,tower?1.7f:2.6f,tower?3.85f:3.15f);
                }
                float top=height+3.3f;
                if (tower && seed%3!=1)
                {
                    Tier(0,top*.76f,1);
                    Tier(top*.76f,top*.24f,.83f);
                }
                else Tier(0,top,1);
                if (height>38)
                {
                    var roof=centre+Vector3.up*top;
                    mesh.Box("NY Roof",roof,Vector3.right*4,Vector3.forward*5,tower?6:3);
                    if (height>125 && seed%3==0)
                        mesh.Beam("CS Brushed Steel",roof,roof+Vector3.up*20,.48f);
                }
            }

            fdrBridgeRoots.Add(key,root);
            var previous=chunkRoot;
            try { chunkRoot=root.transform; mesh.Build(this); ReflectHarbor(root); }
            finally { chunkRoot=previous; }
        }

        // The reflection camera sits underneath the highway. Only shoreline and
        // bridge renderers belong in its view, otherwise the deck obscures the river.
        internal const int HarborLayer=4; // Unity's Water layer
        private static void ReflectHarbor(GameObject root)
        {
            foreach (var renderer in root.GetComponentsInChildren<Renderer>())
                if (!renderer.name.EndsWith("Harbor Water"))
                    renderer.gameObject.layer=HarborLayer;
        }
        private void DressHarborEdge(float station,float d)
        {
            Vector3 At(float lateral,float y)
            {
                var point=RoadPath.Point(station,lateral);
                point.y=y;
                return point;
            }
            var hash=BlockHash((int)d/18,642);
            if (d%18<2 && hash%5!=2)
            {
                var spot=At(18+hash%3,.76f);
                var tree=BiomeModel("Buildings","NYC/tree",materials["Broadleaf Canopy"]);
                if (tree)
                {
                    tree.name="CitySample Waterfront Tree";
                    tree.transform.SetPositionAndRotation(spot,Quaternion.Euler(0,hash%360,0));
                    if (TryGetCombinedBounds(tree,out var bounds) && bounds.size.y>.01f)
                    {
                        tree.transform.localScale*=(7+hash%6)/bounds.size.y;
                        if (TryGetCombinedBounds(tree,out bounds))
                            tree.transform.position+=spot-new Vector3(bounds.center.x,bounds.min.y,bounds.center.z);
                    }
                }
            }
        }

        private static void DrawFerry(VillageMesh mesh,Vector3 boat,Vector3 along,Vector3 across)
        {
            Vector3 At(float x,float y,float z) => boat+across*x+Vector3.up*y+along*z;
            Vector3[] Hull(float w,float y,float length) => new[] {
                At(-w,y,-length),At(w,y,-length),At(w,y,length*.57f),
                At(w*.6f,y,length*.86f),At(0,y,length),At(-w*.6f,y,length*.86f),At(-w,y,length*.57f) };
            mesh.Building("CS Black Iron","NY Roof",Hull(5.6f,0,21),2.2f,4,0);
            mesh.Building("CS Safety Orange","CS Bus White",Hull(5.7f,2.2f,21),.42f,4,0);
            void Deck(float y,float half,float z)
            {
                mesh.Box("CS Bus White",At(0,y,z),across*4.9f,along*half,2.9f);
                mesh.Box("CS Black Iron",At(0,y+.9f,z),across*5,along*(half+.04f),1.55f);
                for (float k=-half;k<=half;k+=2.5f)
                    mesh.Box("CS Bus White",At(0,y+.85f,z+k),across*5.03f,along*.078f,1.7f);
                mesh.Box("CS Bus White",At(0,y+2.9f,z),across*5.45f,along*(half+.6f),.28f);
            }
            Deck(2.62f,14,-2);
            Deck(5.8f,8,1);
            var edge=Hull(5.43f,2.63f,20.7f);
            for (int i=0;i<edge.Length;i++) Railing(mesh,edge[i],edge[(i+1)%edge.Length]);
            Railing(mesh,At(-5.23f,5.8f,-16.5f),At(5.23f,5.8f,-16.5f));
            for (int side=-1;side<=1;side+=2)
            {
                Railing(mesh,At(side*5.23f,5.8f,-16.5f),At(side*5.23f,5.8f,-7));
                LifeRing(mesh,At(side*5.1f,3.72f,-14),along);
                LifeRing(mesh,At(side*3.7f,3.72f,-16.2f),across);
                mesh.Box("Bridge Blue",At(side*3.55f,5.8f,-11.5f),across*.65f,along*3,.74f);
                mesh.Box("CS Bus White",At(side*3.55f,6.54f,-11.5f),across*.67f,along*3,.2f);
                mesh.Beam("CS Black Iron",At(side*4.7f,1.85f,-21),At(side*4.7f,2.82f,-21),.18f);
                for (int k=0;k<3;k++)
                    mesh.Box("CS Black Iron",At(side*1.46f,7.6f+k*.45f,-11),across*.06f,along*1.25f,.18f);
            }
            mesh.Box("CS Bus White",At(0,9,5),across*2.4f,along*1.6f,1.2f);
            mesh.Box("CS Black Iron",At(0,10.2f,5),across*2.52f,along*1.7f,1.1f);
            mesh.Box("CS Bus White",At(0,11.3f,5),across*2.75f,along*1.9f,.25f);
            mesh.Box("CS Safety Orange",At(0,5.8f,-11),across*1.45f,along*1.6f,4);
            mesh.Box("CS Black Iron",At(0,9.8f,-11),across*1.5f,along*1.65f,.8f);
            mesh.Beam("CS Brushed Steel",At(0,9,1),At(0,14,1),.14f);
            mesh.Beam("CS Bus White",At(-1.8f,12,1),At(1.8f,12,1),.17f);
        }

        private void DressQuay(Transform root,VillageMesh mesh,Vector3 a,Vector3 b,Vector3 inland,int index)
        {
            int hash=BlockHash(index,713);
            var p=(a+b)*.5f;
            var along=Vector3.Cross(inland,Vector3.up);
            if (hash%5!=0)
            {
                var tree=p+inland*(4+hash%8);
                mesh.Beam("Bridge Stone",tree,tree+Vector3.up*6,.42f);
                float radius=3+hash%4;
                var crown=tree+Vector3.up*(4+radius);
                var tip=crown+Vector3.up*radius;
                Vector3 Rim(int k,float y) => crown+radius*(.88f*inland*Mathf.Cos(k*1.0472f)+along*Mathf.Sin(k*1.0472f)+Vector3.up*y);
                for (int k=0;k<6;k++)
                {
                    var mat=hash%2==0?"Low Leaf":"CS Newsstand Green";
                    mesh.Face(mat,Rim(k,-.45f),Rim(k,.48f),Rim(k+1,.48f),Rim(k+1,-.45f));
                    mesh.Face(mat,Rim(k,.48f),tip,tip,Rim(k+1,.48f));
                }
            }
            if (hash%19==0) BuildCrane(root,mesh,p,inland,hash);
        }
    }
}
