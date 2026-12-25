using UnityEngine;

namespace RoadRage.UnityRemake
{
    // Co-moving mass lattice. Centre-of-mass translation and yaw are resolved
    // by TrafficCarController. Nodes carry relative momentum and permanent set.
    internal sealed class FleetLattice
    {
        internal const float Step=1f/120f;
        const int X=5,Y=4,Slice=X*Y;
        readonly int slices;
        readonly Vector3 low,scale;
        readonly Vector3[] rest,pos,prior,velocity,plastic,offset;
        readonly float[] inverseMass;
        readonly Beam[] beams;
        internal int Broken {get;private set;}
        internal int Yielded {get;private set;}
        internal int Nodes=>rest.Length;
        internal float MaxSet {get;private set;}
        internal float HalfLength {get;private set;}
        internal float HalfWidth {get;private set;}
        internal float Height {get;private set;}

        struct Beam
        {
            internal int a,b;
            internal float length,natural,stiffness;
            internal bool fractured,worked;
        }
        internal struct Binding
        {
            internal int index;
            internal float u,v,w;
        }

        internal FleetLattice(Bounds bounds)
        {
            HalfLength=Mathf.Max(.8f,bounds.extents.z-.055f);
            HalfWidth=Mathf.Clamp(bounds.extents.x-.135f,.74f,1.23f);
            Height=Mathf.Clamp(bounds.max.y,1.2f,4.3f);
            slices=Mathf.Clamp(Mathf.CeilToInt(HalfLength*2/.57f)+1,8,22);
            low=new Vector3(-HalfWidth,.23f,-HalfLength);
            var size=new Vector3(HalfWidth*2,Height-low.y,HalfLength*2);
            scale=new Vector3((X-1)/size.x,(Y-1)/size.y,(slices-1)/size.z);
            int n=Slice*slices;
            rest=new Vector3[n]; pos=new Vector3[n]; prior=new Vector3[n];
            velocity=new Vector3[n]; plastic=new Vector3[n]; offset=new Vector3[n];
            inverseMass=new float[n];
            var list=new System.Collections.Generic.List<Beam>(n*10);
            for(int z=0;z<slices;z++)
            for(int y=0;y<Y;y++)
            for(int x=0;x<X;x++)
            {
                int i=z*Slice+y*X+x;
                pos[i]=rest[i]=low+new Vector3(x/scale.x,y/scale.y,z/scale.z);
                // Anchor the centre crossmember to the road controller. Both
                // longitudinal rails can now bend between the axles.
                bool crossmember=x>0 && x<X-1 && y==0 && z==slices/2;
                inverseMass[i]=crossmember?0f:y==0?.64f:1f;
                // Axial, shear and cross-cell braces. The passenger cell is
                // stiffer than the first and last crush bays.
                for(int dz=-1;dz<=0;dz++)
                for(int dy=-1;dy<=1;dy++)
                for(int dx=-1;dx<=1;dx++)
                {
                    if(x+dx<0 || x+dx>=X || y+dy<0 || y+dy>=Y || z+dz<0) continue;
                    int j=i+dz*Slice+dy*X+dx;
                    if(j>=i || inverseMass[i]+inverseMass[j]==0) continue;
                    float d=(rest[i]-rest[j]).magnitude;
                    float k=(z<2 || z>=slices-2)?.051f:.115f;
                    if(y==0 && dy==0 && x>0 && x<X-1) k*=1.6f;
                    list.Add(new Beam{a=i,b=j,length=d,natural=d,stiffness=k/d});
                }
            }
            beams=list.ToArray();
        }

        internal Binding Bind(Vector3 point)
        {
            Vector3 p=Vector3.Scale(point-low,scale);
            int x=Mathf.Clamp((int)p.x,0,X-2),y=Mathf.Clamp((int)p.y,0,Y-2),z=Mathf.Clamp((int)p.z,0,slices-2);
            return new Binding{index=x+X*y+Slice*z,u=Mathf.Clamp01(p.x-x),v=Mathf.Clamp01(p.y-y),w=Mathf.Clamp01(p.z-z)};
        }
        internal Vector3 Sample(Binding b)
        {
            int a=b.index,c=a+Slice;
            Vector3 Row(int j)=>Vector3.LerpUnclamped(offset[j],offset[j+1],b.u);
            return Vector3.LerpUnclamped(Vector3.LerpUnclamped(Row(a),Row(a+X),b.v),
                Vector3.LerpUnclamped(Row(c),Row(c+X),b.v),b.w);
        }

        internal void Strike(Vector3 at,Vector3 impulse,float force)
        {
            float reach=.96f+force*.97f;
            for(int i=0;i<pos.Length;i++)
            {
                if(inverseMass[i]==0) continue;
                Vector3 d=pos[i]-at;
                d.y*=.88f;
                float f=Mathf.SmoothStep(1,0,d.magnitude/reach);
                if(f==0) continue;
                // Plastic work at the mounts complements the axial yielding
                // within each beam. At low loads the mounts spring fully back.
                float buckle=Mathf.Sin(rest[i].z*11+rest[i].x*8+rest[i].y*6);
                var fold=impulse*(.92f+.14f*buckle)+Vector3.up*(.14f+.18f*buckle);
                velocity[i]+=fold*(force*f*14*inverseMass[i]);
                plastic[i]=Vector3.ClampMagnitude(plastic[i]+fold*(Mathf.Max(0,force-.085f)*f*.77f),.777f);
            }
        }

        internal void Advance()
        {
            for(int i=0;i<pos.Length;i++)
            {
                prior[i]=pos[i];
                if(inverseMass[i]==0) continue;
                var anchor=rest[i]+plastic[i];
                velocity[i]=velocity[i]*.843f+(anchor-pos[i])*(Step*1850f);
                pos[i]+=velocity[i]*Step;
            }
            // Position-based strain constraints, yielding under compression
            // or stretch. Alternate sweep direction to limit solver bias.
            for(int pass=0;pass<2;pass++)
            for(int k=0;k<beams.Length;k++)
            {
                ref Beam link=ref beams[pass==0?k:beams.Length-1-k];
                if(link.fractured) continue;
                int a=link.a,b=link.b;
                Vector3 d=pos[b]-pos[a];
                float len=d.magnitude;
                if(len<.00001f) continue;
                float extension=len-link.length;
                float strain=extension/link.natural;
                if(pass==0 && Mathf.Abs(strain)>.045f)
                {
                    if(!link.worked){link.worked=true;Yielded++;}
                    if(len>link.natural*1.23f || len<link.natural*.69f)
                    {
                        link.fractured=true;
                        Broken++;
                        continue;
                    }
                    link.length=Mathf.Clamp(link.length+extension*.34f,link.natural*.38f,link.natural*1.28f);
                }
                float invA=inverseMass[a],invB=inverseMass[b];
                Vector3 correction=d*(link.stiffness*(len-link.length)/(len*(invA+invB)));
                pos[a]+=correction*invA;
                pos[b]-=correction*invB;
            }
            for(int i=0;i<pos.Length;i++)
            {
                offset[i]=Vector3.ClampMagnitude(pos[i]-rest[i],.821f);
                if(rest[i].y+offset[i].y<.065f) offset[i].y=.065f-rest[i].y;
                pos[i]=rest[i]+offset[i];
                velocity[i]=(pos[i]-prior[i])/Step;
                MaxSet=Mathf.Max(MaxSet,offset[i].magnitude);
            }
        }

        internal Vector3 Rail(float x,float z)=>Sample(Bind(new Vector3(x,.23f,z)));

        internal float SideLoss(int side)
        {
            float sum=0;
            for(int i=side<0?0:X-1;i<offset.Length;i+=Slice)
                sum-=side*(offset[i].x+offset[i+X].x);
            return Mathf.Clamp(sum/(2*slices),0,.16f);
        }

        // Average the loaded bumper nodes rather than letting one loose
        // corner move the entire broad-phase contact box.
        internal float Crush(int end)
        {
            float sum=0;
            int start=end<0?0:Slice*(slices-1);
            for(int i=start;i<start+2*X;i++) sum-=end*offset[i].z;
            return Mathf.Clamp(sum/(2*X),0,.55f);
        }
    }
}

