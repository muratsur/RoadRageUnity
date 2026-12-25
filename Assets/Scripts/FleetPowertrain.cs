using UnityEngine;

namespace RoadRage.UnityRemake
{
    // Traffic uses road speed, so resolve torque at the tyre contact patch
    // and return a longitudinal acceleration to the existing driving controller.
    internal sealed class FleetPowertrain
    {
        private readonly bool front,rear,commercial;
        internal readonly bool Electric,RearEngine;
        private readonly float radius,frontZ,rearZ;
        private readonly float[] axles;
        private readonly float[] shafts;
        private static readonly float[] Auto={3.91f,2.45f,1.64f,1.16f,.88f,.69f};
        private static readonly float[] Diesel={5.3f,3.62f,2.55f,1.83f,1.34f,1,.78f,.61f};
        private readonly float[] ratios;
        private int gear;
        private float shift,engine,gearbox,cooling,heat,prop;
        internal float Rpm {get;private set;}
        internal int Selected=>gear;
        internal int PairCount=>ratios.Length;
        internal int InputTeeth(int index)=>Mathf.RoundToInt(60f/(1+(Electric?FinalDrive:ratios[index])));
        internal float ShaftRpm=>Seized || Jammed?0:Rpm;
        internal bool Seized=>engine>=1 || heat>=1;
        internal bool Jammed {get;private set;}
        internal bool Leaking=>cooling>.3f;
        internal bool Smoking=>!Electric && (engine>.56f || heat>.72f);
        internal float EngineEnd=>RearEngine?-1:1;
        internal bool Ignited {get;private set;}
        internal float BoxZ=>RearEngine?rearZ+.25f:frontZ-.38f;
        internal float Drag=>Jammed?4.1f:gearbox*.48f+prop*.23f+(Seized && !Electric?.85f:0);
        private float FinalDrive=>Electric?9.1f:commercial?4.45f:3.52f;
        private float Limit=>Electric?15500:commercial?2650:6550;

        internal FleetPowertrain(string id,float tyre,float[] layout)
        {
            axles=layout;
            radius=tyre;
            frontZ=layout[layout.Length-1];
            rearZ=layout[0];
            shafts=new float[layout.Length];
            Electric=id.EndsWith("_car_ev");
            RearEngine=id.EndsWith("_bus");
            commercial=!id.Contains("_car_") && !id.EndsWith("_utility");
            bool all=id.EndsWith("_4wd") || id.EndsWith("_pickup") || id.EndsWith("_defender") ||
                id.EndsWith("_crossover") || id.EndsWith("_wagon") || id.EndsWith("_utility") ||
                id.EndsWith("_estate") || id.EndsWith("_fire") || id.EndsWith("_camper");
            front=all || Electric || id.EndsWith("_hatch") || id.EndsWith("_tourer") ||
                id.EndsWith("_sportback") || id.EndsWith("_shuttle") || id.EndsWith("_sedan") ||
                id.EndsWith("_delivery");
            rear=all || !front;
            ratios=Electric?new[]{1f}:commercial?Diesel:Auto;
        }

        internal void Reset()
        {
            gear=0;
            shift=engine=gearbox=cooling=heat=prop=Rpm=0;
            BoxMissing=Jammed=Ignited=false;
            System.Array.Clear(shafts,0,shafts.Length);
        }

        internal bool Driven(int axle)=>axle==axles.Length-1?front:rear;
        internal bool BoxMissing {get;private set;}
        internal bool Locked(int hub)=>!BoxMissing && Jammed && Driven(hub/2) && shafts[hub/2]<1;
        internal void Disconnect(RunningGearKit.Part kind,int axle)
        {
            switch(kind)
            {
                case RunningGearKit.Part.Block: case RunningGearKit.Part.Diesel:
                case RunningGearKit.Part.Motor: case RunningGearKit.Part.Inverter: engine=1;break;
                case RunningGearKit.Part.Radiator: cooling=1;break;
                case RunningGearKit.Part.Gearbox: case RunningGearKit.Part.Reduction:
                case RunningGearKit.Part.Bell: BoxMissing=true; Jammed=false;break;
                case RunningGearKit.Part.Prop: prop=1;break;
                case RunningGearKit.Part.Diff: case RunningGearKit.Part.Half: shafts[axle]=1;break;
            }
        }
        internal void BreakAxle(int hub)=>shafts[hub/2]=1;

        // Open differentials lose their axle's torque path if a half-shaft tears.
        // The other end of an AWD vehicle can continue under reduced power.
        private float Coupling()
        {
            if(BoxMissing) return 0;
            float sum=0;
            int count=0;
            for(int a=0;a<axles.Length;a++)
            {
                if(!Driven(a)) continue;
                float path=1-shafts[a];
                if(a<axles.Length-1 && !RearEngine) path*=1-prop;
                sum+=path;
                count++;
            }
            return sum/count;
        }

        internal void Impact(Vector3 hit,float severity,float halfLength)
        {
            if(severity<=.22f) return;
            float end=EngineEnd*(halfLength-.54f);
            float scale=commercial?1.15f:1;
            // A component's crush zone is wider across the vehicle than along it.
            float Work(float z,float span,float width)
            {
                float dx=hit.x/width,dz=(hit.z-z)/(span*scale),dy=(hit.y-.6f)/1.48f;
                float load=severity*Mathf.Clamp01(1-.65f*(dx*dx+dz*dz+dy*dy));
                return Mathf.Pow(Mathf.Max(0,load-.22f)/.71f,2);
            }
            float motor=Work(end,1.67f,1.62f);
            Ignited|=!Electric && severity>.94f && motor>.84f && Mathf.Abs(hit.x)<.29f;
            float transmission=Work(BoxZ,1.19f,1.47f);
            cooling=Mathf.Clamp01(cooling+Work(end+EngineEnd*.32f,1.14f,1.84f)*2.6f);
            engine=Mathf.Clamp01(engine+motor*1.26f);
            gearbox=Mathf.Clamp01(gearbox+transmission*1.16f);
            if(!BoxMissing && gearbox>=1 && transmission>.58f) Jammed=true;
            if(rear && !RearEngine)
                prop=Mathf.Clamp01(prop+Work(Mathf.Clamp(hit.z,rearZ,BoxZ),.85f,1.52f)*1.17f);
            for(int i=0;i<axles.Length;i++)
                if(Driven(i)) shafts[i]=Mathf.Clamp01(shafts[i]+Work(axles[i],.99f,1.45f)*1.06f);
        }

        // Mount distortion is a peak load. Sampling the same settled frame
        // twice must never accumulate an extra dose of damage.
        internal void FrameLoad(FleetLattice frame)
        {
            Vector3 mount=frame.Rail(0,BoxZ);
            Vector3 diff=frame.Rail(0,rearZ);
            if(rear && !RearEngine)
            {
                Vector3 span=mount-diff;
                float offset=Mathf.Sqrt(span.x*span.x+span.y*span.y);
                prop=Mathf.Max(prop,Mathf.InverseLerp(.085f,.38f,offset));
            }
            Vector3 twist=frame.Rail(.45f,BoxZ)-frame.Rail(-.45f,BoxZ);
            gearbox=Mathf.Max(gearbox,Mathf.InverseLerp(.14f,.58f,twist.magnitude));
        }

        internal float Step(float kph,float target,float dt,float brakeRate=55f)
        {
            float speed=kph/3.6f;
            float throttle=Mathf.Clamp01((target-kph)/12);
            float wheelRpm=speed*9.5493f/radius;
            float input=wheelRpm*FinalDrive;
            if(Leaking && !Seized)
                heat=Mathf.Clamp01(heat+dt*(cooling*(.024f+.123f*throttle)-.006f));
            if(Seized || Jammed) Rpm=0;
            else
            {
                shift=Mathf.Max(0,shift-dt);
                if(Rpm==0)
                    while(gear+1<ratios.Length && input*ratios[gear]>Limit*.77f) gear++;
                if(shift<=0 && gearbox<.62f)
                {
                    int before=gear;
                    if(gear+1<ratios.Length && input*ratios[gear]>Limit*(.61f+.23f*throttle)) gear++;
                    else if(gear>0 && input*ratios[gear-1]<Limit*(.43f+.12f*throttle)) gear--;
                    if(before!=gear) shift=.16f+gearbox*.61f;
                }
                float idle=Electric?0:commercial?630:820;
                float slip=gearbox*gearbox*throttle;
                Rpm=Mathf.Clamp(input*ratios[gear]+slip*Limit*.38f,idle,Limit*1.08f);
            }
            float drive=0;
            if(!Seized && !Jammed && Rpm<Limit)
            {
                float band=Rpm/Limit;
                float torque=Electric?Mathf.Min(1,.42f/Mathf.Max(.01f,band)):1-.9f*(band-.54f)*(band-.54f);
                float output=(1-engine)*(1-gearbox)*(1-heat*heat)*Coupling();
                float ratio=ratios[gear]/ratios[0];
                drive=(commercial?3.45f:5.95f)*ratio*torque*output*(shift>0?.12f:1f);
            }
            float resistance=.145f+.00042f*speed*speed+Drag;
            float coast=Mathf.Max(0,kph+(drive-resistance)*3.6f*dt);
            // Brakes remain available after an engine or driveline failure.
            return target<kph?Mathf.Min(coast,Mathf.Max(target,kph-brakeRate*dt)):Mathf.Min(target,coast);
        }

        internal void Verify(string id,float length)
        {
            void Check(bool ok,string stage)
            {
                if(!ok) throw new System.InvalidOperationException(id+" powertrain "+stage);
            }
            Reset();
            float v=0;
            for(int i=0;i<600;i++) v=Step(v,125,1f/60);
            Check(v>32 && (Electric?gear==0:gear>0),"acceleration");
            int gears=gear+1;
            var motor=new Vector3(0,.6f,EngineEnd*(length-.54f));
            Impact(motor,.15f,length);
            Check(engine==0 && gearbox==0 && Coupling()==1,"tap");
            Impact(motor,.62f,length);
            Check(Leaking && !Seized && engine>0,"cooling");
            for(int i=0;i<1800;i++) Step(34,100,1f/60);
            Check(Seized && Step(34,100,.1f)<34,"thermal cutoff");
            Reset();
            Impact(motor,1,length);
            Check(Seized && Step(0,90,.1f)==0,"motor");
            Reset();
            float healthy=Step(16,90,.25f);
            Reset();
            var box=new Vector3(0,.6f,BoxZ);
            Impact(box,.61f,length);
            Check(!Jammed && gearbox>0 && Step(16,90,.25f)<healthy,"gear loss");
            Reset();
            Impact(box,1,length);
            Check(Jammed && Step(55,100,.1f)<54,"gear lock");
            Reset();
            if(front && rear)
            {
                BreakAxle((axles.Length-1)*2);
                Check(Coupling()>0 && Coupling()<1,"AWD fallback");
                Reset();
            }
            if(rear && !RearEngine)
            {
                Impact(new Vector3(0,.6f,(rearZ+BoxZ)*.5f),1,length);
                Check(prop==1 && Coupling()<1,"prop shaft");
                Reset();
            }
            for(int i=0;i<axles.Length;i++) if(Driven(i)) BreakAxle(i*2);
            Check(Coupling()==0 && Step(30,100,.1f)<30,"shaft");
            Reset();
            Check(Step(0,100,.1f)>0 && !Jammed && !Leaking && Coupling()==1,"repair");
            Reset();
            Debug.Log($"RR_POWER {id} drive={(front && rear?"AWD":front?"FWD":"RWD")} motor={(Electric?"EV":RearEngine?"rear":"front")} gearsUsed={gears} kph10={v:F1} restored");
        }
    }
}
