using UnityEngine;
using System.Collections.Generic;

namespace RoadRage.UnityRemake
{
    public sealed partial class RoadRageBootstrap
    {
        private RunningGearKit gearKit;
        private RunningGearKit GetGearKit()
        {
            if(gearKit) return gearKit;
            gearKit=gameObject.AddComponent<RunningGearKit>();
            gearKit.Init(WheelFinish());
            return gearKit;
        }
    }

    // One palette and one shared mesh per casting across the traffic pool.
    internal sealed class RunningGearKit : MonoBehaviour
    {
        internal enum Part { Block, Diesel, Motor, Cover, Inverter, Radiator, Bell, Gearbox, Reduction, Prop, Diff, Half, Pulley, Piston, Rod, Throw, Rotor, Shaft, Collar, Flywheel, Cradle, GearBase=100 }
        internal Material Finish;
        private Texture2D palette;
        private readonly Dictionary<Part,Mesh> shapes=new();
        private readonly List<Vector3> v=new();
        private readonly List<Vector2> uv=new();
        private readonly List<int> ix=new();
        private const int Iron=0,Alloy=1,Steel=2,Rubber=3,Paint=4,Brass=5,Copper=6,Dark=7;
        internal void Init(Material source)
        {
            palette=new Texture2D(8,1,TextureFormat.RGB24,false){filterMode=FilterMode.Point};
            palette.SetPixels(new[]{new Color(.23f,.24f,.25f),new Color(.57f,.59f,.6f),new Color(.82f,.81f,.76f),
                new Color(.055f,.055f,.06f),new Color(.57f,.095f,.045f),new Color(.77f,.53f,.19f),
                new Color(.96f,.32f,.045f),new Color(.115f,.135f,.14f)});
            palette.Apply(false,true);
            Finish=new Material(source){name="Cast alloy and steel",mainTexture=palette,enableInstancing=true};
        }
        private void OnDestroy()
        {
            foreach(var m in shapes.Values) Destroy(m);
            Destroy(Finish); Destroy(palette);
        }
        private void Face(int color,Vector3 a,Vector3 b,Vector3 c,Vector3 d)
        {
            int i=v.Count;
            v.Add(a);v.Add(b);v.Add(c);v.Add(d);
            for(int j=0;j<4;j++) uv.Add(new Vector2((color+.5f)/8,.5f));
            ix.Add(i);ix.Add(i+1);ix.Add(i+2);
            if(c!=d){ix.Add(i);ix.Add(i+2);ix.Add(i+3);}
        }
        private void Box(int mat,float x,float y,float z,float w,float h,float l)
        {
            Vector3 o=new Vector3(x,y,z);
            for(int axis=0;axis<3;axis++)
            {
                Vector3 a=Vector3.zero,b=a,c=a;
                Vector3 half=new Vector3(w,h,l)*.5f;
                a[axis]=half[axis];b[(axis+1)%3]=half[(axis+1)%3];c[(axis+2)%3]=half[(axis+2)%3];
                Face(mat,o+a-b-c,o+a+b-c,o+a+b+c,o+a-b+c);
                Face(mat,o-a-b+c,o-a+b+c,o-a+b-c,o-a-b-c);
            }
        }
        private void Tube(int mat,Vector3 a,Vector3 b,float r,float end=0,int n=12)
        {
            var dir=(b-a).normalized;
            Vector3 u=Vector3.Cross(dir,Mathf.Abs(dir.y)>.9f?Vector3.right:Vector3.up).normalized;
            Vector3 t=Vector3.Cross(dir,u);
            if(end==0) end=r;
            var p=u;
            for(int i=1;i<=n;i++)
            {
                float angle=2*Mathf.PI*i/n;
                var q=u*Mathf.Cos(angle)+t*Mathf.Sin(angle);
                Face(mat,a+p*r,a+q*r,b+q*end,b+p*end);
                Face(mat,a,a+q*r,a+p*r,a+p*r);
                Face(mat,b,b+p*end,b+q*end,b+q*end);
                p=q;
            }
        }
        private void Ring(int mat,float z,float depth,float radius,float r2=0)
            =>Tube(mat,new Vector3(0,0,z-depth*.5f),new Vector3(0,0,z+depth*.5f),radius,r2,18);
        internal Mesh Shape(Part kind)
        {
            if(shapes.TryGetValue(kind,out var mesh)) return mesh;
            v.Clear();uv.Clear();ix.Clear();
            if((int)kind>(int)Part.GearBase)
            {
                int teeth=(int)kind-(int)Part.GearBase;
                // Module 3.6 mm, pitch circles tangent at a fixed shaft spacing.
                float pitch=.0018f*teeth,root=pitch-.0044f,tip=pitch+.0036f;
                int material=teeth%2==0?Alloy:Steel;
                Ring(Iron,0,.019f,root);
                Ring(material,0,.023f,root*.91f);
                Ring(Brass,0,.027f,.013f);
                float step=Mathf.PI*2/teeth;
                for(int j=0;j<teeth;j++)
                {
                    Vector3 P(float t,float r)=>new Vector3(Mathf.Cos((j+t)*step),Mathf.Sin((j+t)*step),0)*r;
                    var a=P(-.31f,root*.96f);var b=P(-.151f,tip);
                    var c=P(.151f,tip);var d=P(.31f,root*.96f);
                    var h=Vector3.forward*.011f;
                    Face(material,a+h,b+h,c+h,d+h);Face(material,d-h,c-h,b-h,a-h);
                    Face(Iron,a-h,b-h,b+h,a+h);Face(Steel,b-h,c-h,c+h,b+h);Face(Iron,c-h,d-h,d+h,c+h);
                }
                if(teeth>21) for(int j=0;j<6;j++)
                {
                    float a=j*Mathf.PI/3;
                    var at=new Vector3(Mathf.Cos(a),Mathf.Sin(a),0)*root*.63f;
                    Tube(Dark,at-Vector3.forward*.012f,at+Vector3.forward*.012f,root*.13f);
                }
            }
            switch(kind)
            {
                case Part.Piston:
                    Tube(Alloy,Vector3.down*.023f,Vector3.up*.033f,.038f,0,24);
                    for(int j=0;j<3;j++)
                        Tube(Dark,Vector3.up*(.014f+j*.006f),Vector3.up*(.017f+j*.006f),.0386f,0,24);
                    Tube(Steel,Vector3.up*.033f,Vector3.up*.037f,.0375f,0,24);
                    Tube(Iron,Vector3.up*.037f,Vector3.up*.038f,.025f,0,24);
                    Ring(Dark,0,.077f,.011f);Ring(Brass,0,.079f,.0075f);
                    break;
                case Part.Rod:
                    Box(Alloy,0,.071f,0,.018f,.142f,.011f);
                    for(int s=-1;s<=1;s+=2) Box(Steel,.009f*s,.071f,0,.004f,.132f,.017f);
                    Ring(Steel,0,.021f,.023f);Ring(Brass,0,.022f,.016f);
                    Tube(Steel,new Vector3(0,.142f,-.01f),new Vector3(0,.142f,.01f),.015f);
                    break;
                case Part.Throw:
                    Ring(Steel,0,.139f,.018f);
                    Tube(Brass,new Vector3(0,.043f,-.029f),new Vector3(0,.043f,.029f),.014f);
                    for(int s=-1;s<=1;s+=2)
                    {
                        Box(Iron,0,.011f,.03f*s,.04f,.077f,.023f);
                        Tube(Iron,new Vector3(0,-.03f,s*.018f),new Vector3(0,-.03f,s*.042f),.036f);
                        Tube(Alloy,new Vector3(0,.043f,s*.018f),new Vector3(0,.043f,s*.042f),.02f);
                    }
                    break;
                case Part.Rotor:
                    Ring(Steel,0,.55f,.035f);
                    Ring(Copper,0,.41f,.108f);
                    for(int j=-5;j<=5;j++) Ring(Alloy,j*.033f,.028f,.112f);
                    for(int j=0;j<12;j++)
                    {
                        var o=new Vector3(Mathf.Cos(j*Mathf.PI/6),Mathf.Sin(j*Mathf.PI/6),0)*.11f;
                        Tube(Copper,o-Vector3.forward*.21f,o+Vector3.forward*.21f,.009f);
                    }
                    break;
                case Part.Shaft: Ring(Steel,0,1,.009f);break;
                case Part.Collar: Ring(Brass,0,.012f,.025f); Ring(Copper,0,.006f,.027f);break;
                case Part.Flywheel: Ring(Iron,0,.027f,.113f); Ring(Alloy,0,.032f,.092f);Ring(Brass,0,.04f,.039f);break;
                case Part.Cradle:
                    Box(Dark,0,-.177f,0,.356f,.04f,.556f);
                    for(int s=-1;s<=1;s+=2) Box(Iron,s*.157f,-.127f,0,.052f,.076f,.55f);
                    break;
                case Part.Block: case Part.Diesel:
                    int count=kind==Part.Block?4:6;
                    Box(Iron,0,0,0,.39f,.32f,.56f);
                    Box(Dark,0,-.166f,0,.43f,.042f,.58f);
                    Box(Iron,0,-.209f,-.045f,.335f,.09f,.45f);
                    Box(Alloy,0,.152f,0,.455f,.091f,.582f);
                    for(int j=0;j<count;j++)
                    {
                        float z=((j+.5f)/count-.5f)*.545f;
                        Tube(Brass,new Vector3(-.16f,.135f,z),new Vector3(-.295f,.055f,z),.035f);
                        Tube(Iron,new Vector3(-.295f,.055f,z),new Vector3(-.255f,-.06f,z),.036f);
                        Tube(Alloy,new Vector3(.165f,.12f,z),new Vector3(.275f,.054f,z),.041f);
                        Box(Alloy,.197f,-.036f,z,.025f,.195f,.012f);
                    }
                    Tube(Dark,new Vector3(-.255f,-.06f,-.32f),new Vector3(-.255f,-.06f,.27f),.044f);
                    Tube(Alloy,new Vector3(.27f,.051f,-.258f),new Vector3(.27f,.051f,.258f),.059f);
                    for(int s=-1;s<=1;s+=2)
                        Box(Dark,s*.235f,-.093f,0,.14f,.06f,.12f);
                    break;
                case Part.Cover: case Part.Inverter:
                    Box(Rubber,0,-.04f,0,.405f,.018f,.55f);
                    Box(kind==Part.Cover?Paint:Alloy,0,0,0,.39f,.08f,.54f);
                    for(int j=-3;j<=3;j++) Box(Steel,j*.041f,.046f,0,.013f,.012f,.43f);
                    for(int s=-1;s<=1;s+=2) for(int j=-2;j<=2;j++)
                        Tube(Steel,new Vector3(s*.179f,.038f,j*.116f),new Vector3(s*.179f,.053f,j*.116f),.012f,0,6);
                    if(kind==Part.Inverter)
                        for(int j=-1;j<=1;j++) Tube(Copper,new Vector3(j*.06f,0,.25f),new Vector3(j*.06f,-.14f,.31f),.018f);
                    else Tube(Rubber,new Vector3(.112f,.04f,.145f),new Vector3(.112f,.075f,.145f),.04f);
                    break;
                case Part.Motor:
                    Ring(Dark,0,.51f,.227f);
                    for(int j=-6;j<=6;j++) Ring(Alloy,j*.036f,.019f,.248f);
                    Ring(Copper,.25f,.035f,.224f); Ring(Steel,.28f,.04f,.21f,.15f);
                    Ring(Iron,-.268f,.06f,.21f);
                    break;
                case Part.Pulley:
                    Ring(Rubber,0,.059f,.119f);Ring(Iron,.033f,.016f,.094f);Ring(Steel,.05f,.034f,.034f);
                    for(int j=0;j<6;j++)
                    {
                        var o=new Vector3(Mathf.Sin(j*1.0472f),Mathf.Cos(j*1.0472f),0)*.066f;
                        Tube(Brass,o,o+Vector3.forward*.054f,.012f,0,6);
                    }
                    break;
                case Part.Radiator:
                    Box(Dark,0,0,0,.93f,.414f,.05f);
                    for(int j=-12;j<=12;j++) Box(Alloy,0,j*.016f,0,.86f,.005f,.057f);
                    for(int s=-1;s<=1;s+=2) Box(Rubber,s*.45f,0,0,.058f,.45f,.088f);
                    Box(Alloy,0,.21f,0,.9f,.025f,.082f);
                    break;
                case Part.Bell:
                    Ring(Alloy,0,.18f,.145f,.236f);Ring(Steel,.086f,.023f,.252f);
                    for(int i=0;i<10;i++)
                    {
                        float a=i*.62832f;
                        var p=new Vector3(Mathf.Sin(a),Mathf.Cos(a),0)*.224f;
                        Tube(Iron,p-Vector3.forward*.031f,p+Vector3.forward*.103f,.013f,0,6);
                    }
                    break;
                case Part.Reduction: case Part.Gearbox:
                    Ring(Iron,0,.49f,.09f,.16f);
                    for(int j=-4;j<=4;j++) Ring(Alloy,j*.052f,.018f,.145f+j*.008f);
                    Box(Dark,0,-.127f,0,.21f,.055f,.29f);
                    Box(Alloy,0,-.157f,0,.228f,.014f,.31f);
                    Ring(Steel,-.251f,.044f,.087f);
                    if(kind==Part.Reduction) Tube(Alloy,Vector3.left*.26f,Vector3.right*.26f,.093f);
                    break;
                case Part.Diff:
                    Tube(Iron,Vector3.left*.156f,Vector3.right*.156f,.128f);
                    Ring(Dark,0,.265f,.145f);Ring(Alloy,.133f,.029f,.149f);
                    Ring(Iron,.169f,.065f,.133f,.067f);
                    for(int j=-2;j<=2;j++) Box(Alloy,j*.042f,0,-.129f,.012f,.19f,.041f);
                    break;
                case Part.Prop: case Part.Half:
                    bool cv=kind==Part.Half;
                    Ring(cv?Iron:Dark,0,1,cv?.024f:.041f);
                    for(int s=-1;s<=1;s+=2)
                    {
                        Ring(Alloy,s*.46f,.08f,.066f);
                        if(cv) for(int j=0;j<4;j++) Ring(Rubber,s*(.395f-j*.046f),.04f,.075f-j*.009f);
                        else Ring(Brass,s*.418f,.026f,.053f);
                    }
                    break;
            }
            mesh=new Mesh{name=kind.ToString()};
            mesh.SetVertices(v);mesh.SetUVs(0,uv);mesh.SetTriangles(ix,0);mesh.RecalculateNormals();
            shapes.Add(kind,mesh);
            return mesh;
        }
    }
}

