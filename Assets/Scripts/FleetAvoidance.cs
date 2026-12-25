using UnityEngine;

namespace RoadRage.UnityRemake
{
    public sealed partial class TrafficCarController
    {
        private struct Avoidance
        {
            internal bool active,passing;
            internal float clearAt,target,velocity,indicator,delay;
        }
        private Avoidance avoidance;

        private struct Obstacle
        {
            internal float gap,x,width,end;
            internal bool wreck;
        }

        private static bool Wreck(IRoadVehicle v)
            => v is TrafficCarController car && (car.IsWreck || car.AtScene) ||
               v is PoliceVehicleController police && police.IsWrecked ||
               v is TrailerHitch trailer && trailer.Rig && trailer.Rig.IsWreck;

        private static float SignedSpeed(IRoadVehicle v)
        {
            if(v is TrafficCarController t) return t.Direction*t.SpeedKph/3.6f;
            if(v is PoliceVehicleController p) return p.SpeedKph/3.6f;
            if(v is ArcadeCarController a) return a.SpeedKph/3.6f;
            if(v is TrailerHitch h && h.Rig) return h.Rig.Direction*h.Rig.SpeedKph/3.6f;
            return 0;
        }

        private bool Relevant(IRoadVehicle v)=>!ReferenceEquals(v,this) && v is Object obj && obj && v.ContactActive &&
            v.ContactHeight<1.5f && !(v is TrailerHitch hitch && hitch.Rig==this);

        // All positions are in the road's tangent frame. Predict lateral drift
        // briefly, then widen the envelope for a rolling wheel or sliding wreck.
        private void Consider(ref Obstacle next,float centre,float x,float halfLength,float halfWidth,
            Vector2 velocity,bool wreck,float lateral,float speed)
        {
            float gap=centre-LongitudinalExtent-halfLength;
            if(centre<=0 || gap>=next.gap || gap< -LongitudinalExtent) return;
            float closing=speed-velocity.y*Direction;
            if(closing< -1f) return;
            float t=Mathf.Max(0,gap)/Mathf.Max(3,closing);
            x+=velocity.x*Mathf.Min(t,.72f);
            halfWidth+=Mathf.Min(.48f,Mathf.Abs(velocity.x)*.1f);
            if(Mathf.Abs(x-lateral)>halfWidth+HalfWidth+.24f) return;
            next=new Obstacle{gap=gap,x=x,width=halfWidth,wreck=wreck,
                end=RoadDistance+Direction*(centre+halfLength+LongitudinalExtent+2.8f)};
        }

        private Obstacle Scan(float horizon,float lateral,float speed)
        {
            var next=new Obstacle{gap=horizon};
            if(CrashResponse.Closure(out var zone,out var extent))
                Consider(ref next,(zone.y-RoadDistance)*Direction,zone.x,extent.y,extent.x,Vector2.zero,true,lateral,speed);
            var vehicles=VehicleContacts.Vehicles;
            for(int i=0;i<vehicles.Count;i++)
            {
                var v=vehicles[i];
                if(!Wreck(v) || !Relevant(v)) continue;
                float centre=(v.ContactDistance-RoadDistance)*Direction;
                if(centre<0 || centre>horizon+20) continue;
                var vel=v is TrafficCarController t?t.RoadVelocity:new Vector2(0,SignedSpeed(v));
                Consider(ref next,centre,v.ContactLateral,v.ContactHalfLength,v.ContactHalfWidth,
                    vel,true,lateral,speed);
            }
            for(int i=0;i<RoadFragment.Count;i++)
            {
                if(!RoadFragment.Hazard(i,this,out var at,out var half,out var vel)) continue;
                float centre=(at.y-RoadDistance)*Direction;
                if(centre>horizon+12 || centre<0) continue;
                Consider(ref next,centre,at.x,half.y,half.x,vel,false,lateral,speed);
            }
            return next;
        }

        // Test the complete change of lane, including fast vehicles approaching
        // from behind. Never start a pass across a median or a blind crest.
        private bool LaneFree(float x,float target,float speed,float distance,float seconds)
        {
            if(CrashResponse.Closure(out var zone,out var extent) &&
                Mathf.Abs(target-zone.x)<extent.x+HalfWidth+.3f &&
                Mathf.Abs(zone.y-RoadDistance-Direction*distance*.5f)<extent.y+distance*.5f+HalfLength) return false;
            float edge=Mathf.Min(RoadPath.HalfWidthAt(RoadDistance),RoadPath.HalfWidthAt(RoadDistance+Direction*distance));
            if(Mathf.Abs(target)+HalfWidth>edge+1.35f) return false;
            bool across=target*Mathf.Sign(LaneFraction)<HalfWidth+RoadPath.MedianHalf;
            if(across)
            {
                if(RoadPath.MedianHalf>0 || !NarrowRoad) return false;
                float sight=Direction*Mathf.Max(60,distance+42);
                if(Vector3.Dot(RoadPath.Forward(RoadDistance),RoadPath.Forward(RoadDistance+sight))<.975f ||
                    RoadPath.Gradient(RoadDistance)*Direction-RoadPath.Gradient(RoadDistance+sight)*Direction>.05f) return false;
            }
            var cars=VehicleContacts.Vehicles;
            for(int i=0;i<cars.Count;i++)
            {
                var other=cars[i];
                if(!Relevant(other)) continue;
                float gap=(other.ContactDistance-RoadDistance)*Direction;
                float pad=HalfLength+other.ContactHalfLength+2;
                float move=SignedSpeed(other)*Direction;
                float relative=move-speed;
                float horizon=Mathf.Max(seconds+.65f,distance/Mathf.Max(6,speed)+.7f);
                if(across) horizon=Mathf.Max(horizon+1.5f,4.5f);
                float future=gap+relative*horizon;
                if(Mathf.Max(gap,future)<-pad-2) continue;
                if(Mathf.Min(gap,future)>pad+4 && !(move<=1 && gap<=distance+pad)) continue;
                float y=other.ContactLateral;
                float clearance=HalfWidth+other.ContactHalfWidth+.4f;
                if(Mathf.Abs(y-target)<clearance) return false;
                // Cannot cut across a neighbour to reach an empty outer lane.
                if((y-target)*(y-x)<0 && (Mathf.Abs(gap)<pad+1 ||
                    Mathf.Abs(gap+relative*seconds*.5f)<pad+1)) return false;
            }
            for(int i=0;i<RoadFragment.Count;i++)
            {
                if(!RoadFragment.Hazard(i,this,out var p,out var h,out var v)) continue;
                float gap=(p.y-RoadDistance)*Direction;
                if(gap< -HalfLength-h.y || gap>distance+HalfLength+h.y+6) continue;
                float expected=p.x+v.x*Mathf.Clamp(gap/Mathf.Max(speed,4),0,.72f);
                if(Mathf.Abs(expected-target)<HalfWidth+h.x+.33f) return false;
            }
            return true;
        }

        private void PlanAvoidance(ref float desired,ref float brakeRate,float dt)
        {
            if(dt<=0 || Ragdolled || IsAirborne) return;
            var weather=RoadRageBootstrap.Instance?RoadRageBootstrap.Instance.Weather:WeatherKind.Clear;
            float grip=weather switch {WeatherKind.Snow=>.54f,WeatherKind.Storm=>.66f,WeatherKind.Rain=>.78f,_=>1};
            bool truck=HalfLength>3.6f || IsHeavy;
            float speed=currentSpeedKph/3.6f;
            float reaction=.32f+(variationSeed&7)*.035f+(truck?.17f:0);
            float decel=(truck?5.6f:7.8f)*grip;
            float lateralAccel=(truck?2.15f:3.55f)*grip;
            float sight=weather==WeatherKind.Fog?68:weather==WeatherKind.Storm?104:195;
            float horizon=Mathf.Clamp((avoidance.active?14:0)+speed*(reaction+1.15f)+speed*speed/(2*decel)+11,27,sight);
            float x=LaneOffset;
            float home=RoadPath.LaneLateral(RoadDistance,LaneFraction);
            var threat=Scan(horizon,x,speed);
            bool blocked=threat.gap<horizon;
            if(!blocked && !avoidance.active) return;
            if(!avoidance.active)
            {
                avoidance.active=true;
                avoidance.delay=Mathf.Min(reaction,Mathf.Max(0,threat.gap/Mathf.Max(1,speed)-.95f));
                avoidance.target=x;
            }
            overtakeDriftTarget=0;
            overtakeBlockerRoad=float.MinValue;
            avoidance.delay=Mathf.Max(0,avoidance.delay-dt);
            float target=x;
            float rate=(truck?2.3f:3.5f)*Mathf.Sqrt(grip);
            float stopGap=truck?8.8f:7.2f;
            bool hold=avoidance.passing && (avoidance.clearAt-RoadDistance)*Direction>0;
            if(blocked)
            {
                float distance=Mathf.Max(0,threat.gap-stopGap);
                float room=HalfWidth+threat.width+(threat.wreck?.82f:.62f);
                float best=float.PositiveInfinity;
                for(int s=-1;s<=1;s+=2)
                {
                    float lane=threat.x+s*room;
                    float shift=Mathf.Abs(lane-x);
                    float duration=Mathf.Max(2*Mathf.Sqrt(shift/lateralAccel),shift/rate+rate/lateralAccel);
                    float score=shift+Mathf.Abs(lane-home)*.25f+
                        (lane*Mathf.Sign(LaneFraction)<HalfWidth?7:0)+
                        (hold && Mathf.Abs(lane-avoidance.target)>.65f?4:0);
                    if(score>=best || !LaneFree(x,lane,speed,threat.gap+HalfLength,duration)) continue;
                    target=lane;
                    best=score;
                }
                bool pass=best<float.PositiveInfinity;
                if(pass)
                {
                    avoidance.target=target;
                    avoidance.clearAt=threat.end;
                    avoidance.passing=true;
                }
                else avoidance.passing=false;
                // Follow a stopping envelope even when the chosen gap closes.
                // Creep allows the front wheels to steer around a stopped queue.
                float safe=Mathf.Sqrt(2*decel*.75f*distance);
                if(pass)
                {
                    float shift=Mathf.Abs(target-x);
                    float seconds=2*Mathf.Sqrt(shift/lateralAccel)+avoidance.delay+.22f;
                    safe=Mathf.Max(safe,Mathf.Max(2.1f,Mathf.Max(0,threat.gap-1)/seconds));
                    safe=Mathf.Min(safe,Mathf.Max(6,cruiseSpeedKph/3.6f*.84f));
                }
                if(avoidance.delay<=0 || distance<speed*speed/(2*decel))
                {
                    desired=Mathf.Min(desired,safe*3.6f);
                    // Ease onto the brakes when there is time. Reserve peak
                    // deceleration for a late obstruction or a closing escape gap.
                    float demand=speed*speed/(2*Mathf.Max(.5f,distance));
                    float service=pass?2.3f:demand*1.12f;
                    if(distance<speed*speed/(1.5f*decel)) service=decel;
                    brakeRate=3.6f*Mathf.Clamp(service,1.7f,decel);
                }
            }
            else if(hold) target=avoidance.target;
            else
            {
                avoidance.passing=false;
                float offset=Mathf.Abs(home-x);
                if(offset<.09f && Mathf.Abs(avoidance.velocity)<.36f)
                {
                    avoidance=default;
                    return;
                }
                if(LaneFree(x,home,speed,Mathf.Max(16,speed*1.7f),2.1f)) target=home;
            }
            float error=target-x;
            avoidance.indicator=Mathf.Abs(error)>.25f?Mathf.Sign(error):0;
            if(avoidance.delay>0) return;
            float maxSide=Mathf.Min(rate,speed*.48f);
            float requested=Mathf.Sign(error)*Mathf.Min(maxSide,Mathf.Sqrt(2*lateralAccel*Mathf.Abs(error)));
            avoidance.velocity=Mathf.MoveTowards(avoidance.velocity,requested,lateralAccel*dt);
            float step=avoidance.velocity*dt;
            if(Mathf.Abs(step)>Mathf.Abs(error) && step*error>0){step=error;avoidance.velocity=0;}
            laneDrift+=step;
        }

        // Synchronous, off-camera driving checks. Neither the test traffic
        // nor its fragments survive the screenshot setup frame.
        internal void TestApproach(TrafficCarController obstacle,int scenario,TrafficCarController left,TrafficCarController right)
        {
            float home=LaneOffset;
            float marker=obstacle.RoadDistance;
            float span=HalfLength+obstacle.HalfLength;
            float required=HalfWidth+obstacle.HalfWidth;
            if(scenario<2)
            {
                var rig=obstacle.fleetRig;
                var damage=obstacle.gameObject.AddComponent<CarCrashDamage>();
                damage.Impact(rig.Body,rig.FrontHub,1);
                damage.Impact(rig.Body,rig.MotorMount,1);
                RoadFragment part=scenario==0?obstacle.GetComponentInChildren<FreeWheel>():
                    System.Array.Find(obstacle.GetComponentsInChildren<LooseCasting>(),c=>c.name=="Broken Block");
                if(!part){Debug.LogError("RR_AVOID missing test hardware");return;}
                part.transform.position=RoadPath.Point(marker,home,.36f);
                part.StageObstacle(scenario==0);
                obstacle.enabled=false;
                span=HalfLength+.48f;
                required=HalfWidth+.45f;
            }
            else obstacle.IsWreck=true;
            bool stopped=scenario==3;
            float peak=0,slowest=currentSpeedKph,minClear=100;
            float dt=1f/30f;
            for(int k=0;k<480;k++)
            {
                float wanted=cruiseSpeedKph,rate=55;
                PlanAvoidance(ref wanted,ref rate,dt);
                currentSpeedKph=fleetRig.Power.Step(currentSpeedKph,wanted,dt,rate);
                RoadDistance+=Direction*currentSpeedKph/3.6f*dt;
                slowest=Mathf.Min(slowest,currentSpeedKph);
                peak=Mathf.Max(peak,Mathf.Abs(LaneOffset-home));
                if(Mathf.Abs(marker-RoadDistance)<=span)
                    minClear=Mathf.Min(minClear,Mathf.Abs(LaneOffset-home)-required);
            }
            float gap=(marker-RoadDistance)*Direction-span;
            bool pass=stopped?gap>0 && gap<10 && currentSpeedKph<.1f && peak<.12f:
                gap<0 && minClear>0 && minClear<99 && !avoidance.active && Mathf.Abs(LaneOffset-home)<.15f;
            Debug.Log($"RR_AVOID {fleetRig.Body.name} scenario={scenario} direction={Direction} peak={peak:F2} slow={slowest:F1} clearance={minClear:F2} gap={gap:F1} pass={pass}");
            if(!stopped) return;
            left.enabled=right.enabled=false;
            minClear=100;
            for(int k=0;k<450;k++)
            {
                float wanted=cruiseSpeedKph,rate=55;
                PlanAvoidance(ref wanted,ref rate,dt);
                currentSpeedKph=fleetRig.Power.Step(currentSpeedKph,wanted,dt,rate);
                RoadDistance+=Direction*currentSpeedKph/3.6f*dt;
                if(Mathf.Abs(marker-RoadDistance)<=span)
                    minClear=Mathf.Min(minClear,Mathf.Abs(LaneOffset-home)-required);
            }
            bool resumed=RoadDistance>marker+span && minClear>0 && minClear<99 &&
                !avoidance.active && Mathf.Abs(LaneOffset-home)<.15f;
            Debug.Log($"RR_REJOIN {fleetRig.Body.name} clearance={minClear:F2} pass={resumed}");
        }
    }

    public sealed partial class RoadRageBootstrap
    {
        private void CheckAvoidance()
        {
            var state=Random.state;
            string[] bodyTypes={"bus","utility","logger","tanker","carrier","delivery","ambulance","fire"};
            for(int model=0;model<12;model++)
            for(int i=0;i<4;i++)
            {
                var group=new GameObject("Avoidance trial");
                float direction=i==1?-1:1;
                float station=2000;
                float lane=TrafficCarController.NarrowRoad?1:.39f;
                TrafficCarController Make(float z,float fraction,float speed)
                {
                    var root=new GameObject("Trial");
                    root.transform.SetParent(group.transform,false);
                    if(speed==0) BuildCivilian(root.transform,PassengerKey(0));
                    else if(model<4) BuildCivilian(root.transform,PassengerKey(model));
                    else if(model>=10) BuildResponse(root.transform,model-9);
                    else BuildCivilian(root.transform,LocalModel(bodyTypes[model-4]));
                    TryGetLocalFootprint(root,out float l,out float w);
                    var car=root.AddComponent<TrafficCarController>();
                    car.SetFootprint(l,w);
                    car.Initialize(z,-fraction*direction,speed,direction);
                    return car;
                }
                var driver=Make(station-direction*165,lane,92);
                var obstacle=Make(station,lane,0);
                TrafficCarController left=null,right=null;
                if(i==3)
                {
                    float shift=3.25f/(RoadPath.HalfWidthAt(station)-RoadPath.LaneWidth*.5f);
                    left=Make(station,lane-shift,0);
                    right=Make(station,lane+shift,0);
                }
                driver.TestApproach(obstacle,i,left,right);
                group.SetActive(false);
                Destroy(group);
            }
            Random.state=state;
        }
    }
}

