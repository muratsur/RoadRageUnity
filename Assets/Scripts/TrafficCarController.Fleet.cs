using UnityEngine;

namespace RoadRage.UnityRemake
{
    public sealed partial class TrafficCarController
    {
        private FleetSuspension fleetRig;
        private CarCrashDamage fleetDamage;
        private float slideVelocity;
        private float nextFleetContact;
        private FleetHit? pendingHit;

        // Effective loaded masses in tonnes. For passenger vehicles the footprint
        // interpolates from compact hatchbacks to pickups and touring vans.
        private float FleetMass => Role switch {
            VehicleRole.LogTruck=>19f, VehicleRole.FuelTanker=>17f,
            VehicleRole.CarHauler=>7.8f, VehicleRole.Bus=>HalfLength>5?12.5f:7.2f,
            VehicleRole.PostVan=>5.4f, VehicleRole.Ambulance=>4.1f,
            VehicleRole.FireTruck=>13f, _=>Mathf.Clamp(HalfLength*1.37f-1.69f,1.18f,3.2f)
        };

        // Road coordinates are lateral X, longitudinal Y. Convert the impulse
        // to local axes only for dent placement and moment about the mass centre.
        private Vector2 RoadVelocity=>new Vector2(IsWreck?slideVelocity:visualLateralSpeed,Direction*currentSpeedKph/3.6f);

        private struct FleetHit
        {
            internal Vector3 Point;
            internal Vector2 Change;
            internal float Severity;
            internal bool HeadOn;
        }

        private static Vector2 ImpactImpulse(Vector2 relative,Vector2 normal,float massA,float massB,
            out float closing,out float scrape)
        {
            closing=Mathf.Max(0,Vector2.Dot(relative,normal));
            Vector2 tangent=new Vector2(normal.y,-normal.x);
            float sliding=Vector2.Dot(relative,tangent);
            scrape=Mathf.Abs(sliding);
            float restitution=Mathf.Lerp(.24f,.055f,Mathf.InverseLerp(1,18,closing));
            float normalSpeed=(1+restitution)*closing;
            float friction=Mathf.Clamp(sliding,-.36f*normalSpeed,.36f*normalSpeed);
            return (normal*normalSpeed+tangent*friction)/(1/massA+1/massB);
        }

        private FleetHit Hit(Vector2 delta,Vector2 normal,Vector2 impulse,float closing,float scrape,bool headOn)
        {
            var point=new Vector3(
                normal.x!=0 ? -normal.x*(RemainingWidth-.114f) : Mathf.Clamp(-delta.x*.52f,-RemainingWidth*.84f,RemainingWidth*.84f),
                Mathf.Clamp(.29f+HalfWidth*.33f,.58f,.89f),
                normal.y!=0 ? -normal.y*(RemainingLength-.075f) : Mathf.Clamp(-delta.y,-RemainingLength*.85f,RemainingLength*.85f));
            point.x=point.x*Direction+SideOffset;
            point.z=point.z*Direction+CrushOffset;
            var change=impulse/FleetMass;
            // Delta-v drives structural crush. Scraping has a low damage ceiling.
            float energy=change.magnitude+.21f*closing+Mathf.Min(2.6f,.092f*scrape);
            return new FleetHit { Point=point,Change=change,HeadOn=headOn,
                Severity=Mathf.Clamp01(energy/19f) };
        }

        private void DentFleet(Vector3 local,float severity,Vector2 impulse=default)
        {
            if(severity<.045f) return;
            if(!fleetDamage) fleetDamage=gameObject.AddComponent<CarCrashDamage>();
            fleetDamage.Impact(fleetRig.Body,local,severity,new Vector3(impulse.x,0,impulse.y)*Direction);
        }

        private void ResetFleetDamage()
        {
            avoidance=default;
            fleetRig.Power.Reset();
            if(fleetDamage) fleetDamage.Repair();
            nextFleetContact=slideVelocity=0;
            pendingHit=null;
            HeadOnNext=crashedByPlayer=HasDetonated=false;
            HitPointNext=null;
            playerHitOnce=false;
            lastPlayerTouch=-10;
        }

        private void FleetPlayerContact(ArcadeCarController player,float longitudinal,float lateral)
        {
            bool fresh=Time.time-lastPlayerTouch>NewContactSeconds;
            lastPlayerTouch=Time.time;
            if(IsWreck) PlayerPressing(player.LateralOffset);
            if(!fresh || PlayerPassing || Ragdolled) return;
            bool side=HalfWidth+player.HalfWidth-Mathf.Abs(lateral) <
                      HalfLength+player.HalfLength-Mathf.Abs(longitudinal);
            Vector2 normal=side ? new Vector2(Mathf.Sign(lateral),0) : new Vector2(0,Mathf.Sign(longitudinal));
            Vector2 relative=new Vector2(player.LateralVelocity,player.SpeedKph/3.6f)-RoadVelocity;
            float mass=Mathf.Clamp(player.HalfLength*player.HalfWidth*.84f,1.1f,3.6f);
            var impulse=ImpactImpulse(relative,normal,mass,FleetMass,out float closing,out float scrape);
            if(closing<.45f && !(side && scrape>6 && !IsWreck)) return;
            var hit=Hit(new Vector2(lateral,longitudinal),normal,impulse,closing,scrape,!side && Direction<0);
            float armour=Mathf.Clamp(GameState.CurrentCar.Armour*(1+.06f*GameState.UpgradeArmour)*
                (1+.25f*GameState.TuningRamBar),.75f,2.7f);
            // A parking-speed tap or glancing scrape does not trigger a takedown.
            bool severe=closing>=5.2f || hit.Change.magnitude>4.2f;
            if(severe && !IsWreck)
            {
                crashedByPlayer=true;
                pendingHit=hit;
                player.ApplyTrafficImpact(this,longitudinal,lateral,transform.TransformPoint(hit.Point));
                // The takedown director may already have consumed the pending hit.
                if(pendingHit.HasValue) Crash(lateral,closing*3.6f);
            }
            else
            {
                if(IsWreck && severe && !playerHitOnce)
                    player.ApplyTrafficImpact(this,longitudinal,lateral,transform.TransformPoint(hit.Point));
                ApplyFleetHit(hit,false);
            }
            playerHitOnce|=severe;
            player.FleetRecoil(-impulse/(mass*armour));
            Debug.Log($"RR_EVENT playerhit {name} closing={closing*3.6f:F1} severity={hit.Severity:F2} wreck={IsWreck}");
        }

        internal void FleetPair(TrafficCarController other,float dz,float dx,bool headOn)
        {
            if(!fleetRig || !other.fleetRig || Ragdolled || other.Ragdolled || (IsWreck && other.IsWreck)) return;
            if(Time.time<nextFleetContact || Time.time<other.nextFleetContact) return;
            if(!headOn && !IsWreck && !other.IsWreck && Direction!=other.Direction)
            {
                TryHeadOn(other);
                return;
            }
            bool side=!headOn && LateralExtent+other.LateralExtent-Mathf.Abs(dx) <
                                LongitudinalExtent+other.LongitudinalExtent-Mathf.Abs(dz);
            Vector2 normal=side?new Vector2(Mathf.Sign(dx),0):new Vector2(0,Mathf.Sign(dz));
            var impulse=ImpactImpulse(RoadVelocity-other.RoadVelocity,normal,FleetMass,other.FleetMass,
                out float closing,out float scrape);
            if(closing<1.15f) return;
            nextFleetContact=other.nextFleetContact=Time.time+.58f;
            var d=new Vector2(dx,dz);
            bool major=headOn || closing>(IsWreck || other.IsWreck ? 11.1f:5f);
            // Use individual delta-v so a heavy vehicle can survive a glancing hit.
            bool losesControl=major && (headOn || impulse.magnitude/FleetMass>7.5f);
            bool otherLosesControl=major && (headOn || impulse.magnitude/other.FleetMass>7.5f);
            bool wasWreck=IsWreck,otherWreck=other.IsWreck;
            ApplyFleetHit(Hit(-d,-normal,-impulse,closing,scrape,headOn),
                losesControl && !IsHitAndRunner && Time.time>=crashImmunityUntil);
            other.ApplyFleetHit(other.Hit(d,normal,impulse,closing,scrape,headOn),
                otherLosesControl && !other.IsHitAndRunner && Time.time>=other.crashImmunityUntil);
            if((!wasWreck && IsWreck) || (!otherWreck && other.IsWreck))
            {
                CrashEffects.Active?.PlayAt((transform.position+other.transform.position)*.5f+Vector3.up*.65f);
                GameState.PileupDamage+=2500;
                GameState.BumpDaily("pileup",2500);
            }
        }

        private void CrashFleet(float push,float kph)
        {
            // Other producers include police, loose logs and blast shockwaves.
            var point=HitPointNext.HasValue ? transform.InverseTransformPoint(HitPointNext.Value)
                : new Vector3(Mathf.Clamp(-push*Direction,-1,1)*HalfWidth*.74f,.68f,HalfLength-.08f);
            var hit=pendingHit ?? new FleetHit {Point=point,Severity=Mathf.Clamp(kph/115f,.24f,1),
                Change=new Vector2(Mathf.Clamp(push,-1,1)*Mathf.Min(7,kph/14),-Direction*currentSpeedKph/6f),
                HeadOn=HeadOnNext};
            pendingHit=null;
            HitPointNext=null;
            HeadOnNext=false;
            ApplyFleetHit(hit,true);
        }

        private void ApplyFleetHit(FleetHit hit,bool major)
        {
            bool byPlayer=crashedByPlayer;
            crashedByPlayer=false;
            DentFleet(hit.Point,hit.Severity,hit.Change);
            var dv=hit.Change;
            float signedSpeed=currentSpeedKph/3.6f+dv.y*Direction;
            currentSpeedKph=Mathf.Clamp(signedSpeed*3.6f,0,220);
            if(!IsWreck && (!major || IsHeavy))
            {
                // Heavy rigs retain steering authority so they cannot wall off
                // a one-lane route. They still lose speed and take panel damage.
                separation=Mathf.Clamp(separation+dv.x*.14f,-MaxSeparation,MaxSeparation);
                if(byPlayer && Role==VehicleRole.LogTruck && hit.Severity>.75f)
                {
                    crashedByPlayer=true;
                    SpillLoad(dv.x,hit.Severity*140);
                }
                return;
            }
            if(byPlayer && Role==VehicleRole.FuelTanker && !HasDetonated && hit.Severity>.42f)
            {
                DetonateTanker();
                return;
            }
            if(!IsWreck)
            {
                IsWreck=true;
                Knocked=byPlayer && !hit.HeadOn;
                if(hit.HeadOn) shoveNotBefore=Time.time+HeadOnStaysSeconds;
                var rb=GetComponent<Rigidbody>();
                if(rb) rb.isKinematic=true;
            }
            // Rectangular yaw inertia per unit mass. A central strike creates
            // little spin; the same impulse on a corner produces a large moment.
            float moment=(hit.Point.z*dv.x-hit.Point.x*dv.y)*Direction;
            float inertia=(HalfLength*HalfLength+HalfWidth*HalfWidth)/3f;
            wreckYawRate=Mathf.Clamp(wreckYawRate+.61f*moment/inertia*Mathf.Rad2Deg,-245,245);
            slideVelocity=Mathf.Clamp(slideVelocity+dv.x,-11,11);
            if(!rolled)
            {
                wreckRoll=Mathf.Clamp(-dv.x*Direction*1.55f,-12,12);
                rolled=Mathf.Abs(dv.x)>8.7f && hit.Severity>.64f && HalfLength<3.4f;
                if(rolled)
                {
                    rollLift=HalfWidth;
                    foreach(var mesh in fleetRig.Body.GetComponentsInChildren<MeshFilter>())
                        if(mesh.sharedMesh) rollLift=Mathf.Max(rollLift,mesh.sharedMesh.bounds.max.y+mesh.transform.localPosition.y);
                }
            }
        }

        private void StepFleetSlide(float dt)
        {
            float friction=RoadRageBootstrap.Instance && RoadRageBootstrap.Instance.Weather!=WeatherKind.Clear?5.1f:7.4f;
            friction+=fleetRig.Resistance*3.5f+fleetRig.Power.Drag;
            wreckYawRate+=fleetRig.Pull*currentSpeedKph*.6f*dt;
            Vector2 velocity=Vector2.MoveTowards(new Vector2(slideVelocity,currentSpeedKph/3.6f),Vector2.zero,friction*dt);
            currentSpeedKph=velocity.y*3.6f;
            slideVelocity=velocity.x;
            laneDrift+=slideVelocity*dt;
        }
    }
}

