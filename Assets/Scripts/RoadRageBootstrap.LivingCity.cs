using System.Collections.Generic;
using UnityEngine;

namespace RoadRage.UnityRemake
{
    public sealed partial class RoadRageBootstrap
    {
        // Preserve the route's starting light. A full day takes 24 minutes of play.
        private float cityHour, cityNight, nextCityUpdate;
        private float cityDaySeconds;
        private bool cityRain;
        private readonly List<Material> citySurfaces = new();
        private ParticleSystem wheelMist;
        private readonly List<Transform> litTraffic = new();
        private readonly Light[] trafficBeams = new Light[4];

        private void StartCityClock()
        {
            cityHour=ManhattanGoldenHour ? 17.8f : ManhattanNight || CommandLineValue("-manhattan=")=="night" ? 22 :
                biomeName==Biomes[FdrDriveIndex] ? 8 : 12;
            TrafficCarController.CityTraffic=true;
            cityDaySeconds=1440;
            if (float.TryParse(CommandLineValue("-cityday="),System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture,out float seconds)) cityDaySeconds=Mathf.Max(20,seconds);
            citySurfaces.Clear();
            nextCityUpdate=0;
            var glow=MakeMaterial("City interior",new Color(.82f,.62f,.39f));
            glow.EnableKeyword("_EMISSION");
            ServiceLens("City headlamp",new Color(2.5f,2.3f,1.93f));
            MakeMaterial("City timber",new Color(.41f,.245f,.135f));
            MakeMaterial("Quay umber",new Color(.415f,.229f,.154f),0,.27f);
            MakeMaterial("Quay sand",new Color(.887f,.623f,.455f),0,.29f);
            MakeMaterial("Quay charcoal",new Color(.105f,.12f,.145f),0,.09f);
            MakeMaterial("Quay linen",new Color(.84f,.78f,.7f),0,.12f);
            MakeMaterial("Quay denim",new Color(.16f,.31f,.48f),0,.1f);
            MakeMaterial("Quay claret",new Color(.59f,.13f,.17f),0,.12f);
            MakeMaterial("Quay ochre",new Color(.83f,.49f,.12f),0,.09f);
            MakeMaterial("Quay olive",new Color(.27f,.35f,.23f),0,.08f);
            MakeMaterial("City transit",new Color(.024f,.19f,.52f),.25f,.43f);
        }

        private BiomeMood CityLighting(BiomeMood day)
        {
            cityHour=Mathf.Repeat(cityHour+24*Time.deltaTime/cityDaySeconds,24);
            float solar=Mathf.Cos((cityHour-12)*Mathf.PI/12);
            cityNight=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.02f,-.33f,solar));
            float gold=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.04f,.47f,Mathf.Abs(solar)));
            float rush=Mathf.Min(Mathf.Abs(cityHour-8),Mathf.Abs(cityHour-17.5f));
            TrafficCarController.CityRush=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.65f,2.35f,rush));
            cityRain=activeWeather==WeatherKind.Rain || activeWeather==WeatherKind.Storm;
            if (biomeName==Biomes[8] || ManhattanGoldenHour)
                day=Neutralize(ManhattanDayMood());
            var mood=LerpMood(LerpMood(day,Neutralize(ManhattanGoldenHourMood()),gold),
                Neutralize(ManhattanNightMood()),cityNight);
            if (Time.time<nextCityUpdate) return mood;
            nextCityUpdate=Time.time+.18f;
            if (sunLight)
            {
                float azimuth=biomeName==Biomes[8] ? 130 : 64;
                sunLight.transform.rotation=Quaternion.Euler(8+Mathf.Max(0,solar)*34,azimuth+65*Mathf.Sin((cityHour-12)*Mathf.PI/12),0);
                sunLight.shadowStrength=Mathf.Lerp(cityRain ? .42f : .84f,.34f,cityNight);
            }
            bool dark=cityNight>.2f || cityRain || activeWeather==WeatherKind.Fog;
            SetHeadlights(dark);
            if (RoadPath.Route!=null) dayTime=cityNight>.5f ? DayTime.Dusk : cityHour<10 ? DayTime.Morning :
                cityHour>16 ? DayTime.Evening : DayTime.Midday;
            SkyHorizonSync.Tint=Color.Lerp(Color.Lerp(Color.white,new Color(1,.86f,.73f),gold),
                new Color(.17f,.21f,.35f),cityNight);
            if (citySurfaces.Count==0)
                foreach (var m in materials.Values)
                    if (m && m.HasProperty("_Night")) citySurfaces.Add(m);
            foreach (var m in citySurfaces)
                if (m) m.SetFloat("_Night",Mathf.Max(gold*.35f,cityNight));
            materials["Park Interior"].SetColor("_EmissionColor",new Color(.94f,.68f,.42f)*(.14f+.75f*cityNight));
            materials["Park Light"].SetColor("_EmissionColor",new Color(1,.77f,.49f)*(.81f+cityNight*2.1f));
            materials["City interior"].SetColor("_EmissionColor",new Color(1,.64f,.31f)*(.15f+cityNight*1.7f));
            if (materials.TryGetValue("Park Lamp",out var lamp))
                lamp.SetColor("_EmissionColor",new Color(1,.8f,.55f)*(.05f+cityNight*3));
            if(materials.TryGetValue("Span lighting",out var span))
                span.SetColor("_EmissionColor",new Color(1,.73f,.42f)*(.04f+cityNight*4+gold*.51f));
            if (reflectionProbe) reflectionProbe.intensity=.9f+cityNight*.22f;
            return mood;
        }

        private void CityWeatherFX(float speed)
        {
            if (!IsNewYork) return;
            UpdateRoadWater(TrafficCarController.PlayerDistance);
            if (cityRain && !wheelMist && car)
            {
                var material=Resources.Load<Material>("WeatherParticle");
                if (!material) return;
                var holder=new GameObject("Rear tyre spray");
                holder.transform.SetParent(car,false);
                holder.transform.localPosition=new Vector3(0,.19f,-1.78f);
                wheelMist=holder.AddComponent<ParticleSystem>();
                wheelMist.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
                var main=wheelMist.main;
                main.simulationSpace=ParticleSystemSimulationSpace.World;
                main.startSpeed=0; main.startLifetime=new ParticleSystem.MinMaxCurve(.24f,.48f);
                main.startSize=new ParticleSystem.MinMaxCurve(.11f,.42f);
                main.startColor=new Color(.76f,.84f,.9f,.24f);
                main.maxParticles=180;
                var emission=wheelMist.emission; emission.enabled=false;
                var shape=wheelMist.shape; shape.enabled=false;
                var fade=wheelMist.colorOverLifetime; fade.enabled=true;
                var gradient=new Gradient();
                gradient.SetKeys(new[]{new GradientColorKey(Color.white,0),new GradientColorKey(Color.white,1)},
                    new[]{new GradientAlphaKey(1,0),new GradientAlphaKey(0,1)});
                fade.color=gradient;
                holder.GetComponent<ParticleSystemRenderer>().sharedMaterial=material;
                wheelMist.Play();
            }
            if (wheelMist && cityRain && speed>13 && Time.deltaTime>0)
            {
                sprayDue+=Mathf.Min(speed,145)*Time.deltaTime*.85f;
                int count=Mathf.Min(8,(int)sprayDue);
                sprayDue-=Mathf.Floor(sprayDue);
                for(int side=-1;side<=1;side+=2)
                for(int i=0;i<count;i++)
                {
                    float f=Mathf.Repeat(Time.time*17+i*.618f,1);
                    var particle=new ParticleSystem.EmitParams {
                        position=car.TransformPoint(side*.83f,.18f,-1.72f),
                        velocity=car.TransformDirection(side*(.3f+f),.7f+2*f,-1-f*3)
                    };
                    wheelMist.Emit(particle,1);
                }
            }
        }
        private float sprayDue;
        private Mesh pools;
        private Material poolSurface;
        private GameObject roadWater;
        private int poolBlock=int.MinValue;
        private readonly List<Vector3> poolPoints=new();
        private readonly List<Vector2> poolUV=new();
        private readonly List<int> poolIndices=new();

        private void ResetRoadWater()
        {
            if (roadWater) Destroy(roadWater);
            if (pools) Destroy(pools);
            if (poolSurface) Destroy(poolSurface);
            roadWater=null;
            poolBlock=int.MinValue;
        }

        private void UpdateRoadWater(float station)
        {
            if (!cityRain)
            {
                if (roadWater && roadWater.activeSelf) roadWater.SetActive(false);
                return;
            }
            if (!roadWater)
            {
                if (!materials.TryGetValue("NY Highway",out var asphalt)) return;
                roadWater=new GameObject("Rain in roadside depressions");
                pools=new Mesh {name="Shoulder puddles"};
                pools.MarkDynamic();
                roadWater.AddComponent<MeshFilter>().sharedMesh=pools;
                poolSurface=new Material(asphalt);
                poolSurface.SetFloat("_Wetness",1);
                poolSurface.SetFloat("_Smoothness",.86f);
                poolSurface.color=asphalt.color*.65f;
                var renderer=roadWater.AddComponent<MeshRenderer>();
                renderer.sharedMaterial=poolSurface;
                renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            if (!roadWater.activeSelf) roadWater.SetActive(true);
            int block=Mathf.FloorToInt(station/16);
            if (block==poolBlock) return;
            poolBlock=block;
            poolPoints.Clear(); poolUV.Clear(); poolIndices.Clear();
            const int sides=18;
            for(int i=block-3;i<=block+10;i++)
            {
                int seed=BlockHash(i,37);
                float d=16*i+3+seed%10;
                if (RoadPath.Covered(d,3)) continue;
                float x=(RoadPath.HalfWidthAt(d)-1.55f)*((seed/10)%2==0 ? -1 : 1);
                float length=1.1f+(seed%23)*.09f;
                int start=poolPoints.Count;
                poolPoints.Add(RoadPath.Point(d,x,.036f));
                poolUV.Add(new Vector2(x,d));
                for(int j=0;j<sides;j++)
                {
                    float a=2*Mathf.PI*j/sides;
                    float r=.54f+.66f*Mathf.PerlinNoise(i+Mathf.Cos(a),5+Mathf.Sin(a));
                    float px=x+.79f*r*Mathf.Cos(a), pz=d+length*r*Mathf.Sin(a);
                    poolPoints.Add(RoadPath.Point(pz,px,.036f));
                    poolUV.Add(new Vector2(px,pz));
                    poolIndices.Add(start);
                    poolIndices.Add(start+1+(j+1)%sides);
                    poolIndices.Add(start+1+j);
                }
            }
            pools.Clear();
            pools.SetVertices(poolPoints); pools.SetUVs(0,poolUV);
            pools.SetTriangles(poolIndices,0);
            pools.RecalculateNormals(); pools.RecalculateTangents();
        }

        // Share a small number of actual spotlights across the closest moving vehicles.
        private void AimTrafficLights(float player)
        {
            bool on=cityNight>.22f || cityRain || activeWeather==WeatherKind.Fog;
            int limit=on ? (RichDetailBudget ? 4 : 2) : 0;
            var eye=RoadPath.Center(player);
            for(int i=0;i<trafficBeams.Length;i++)
            {
                Transform best=null;
                float dist=95*95;
                if (i<limit)
                {
                    foreach(var candidate in litTraffic)
                    {
                        float d=(candidate.position-eye).sqrMagnitude;
                        if (d<dist) { best=candidate; dist=d; }
                    }
                }
                var beam=trafficBeams[i];
                if (!best) { if (beam) beam.enabled=false; continue; }
                litTraffic.Remove(best);
                if (!beam)
                {
                    beam=trafficBeams[i]=new GameObject("City low beam").AddComponent<Light>();
                    beam.transform.SetParent(serviceFleet,false);
                    beam.type=LightType.Spot;
                    beam.color=new Color(1,.92f,.77f);
                    beam.spotAngle=65;
                    beam.innerSpotAngle=32;
                    beam.shadows=LightShadows.None;
                    beam.range=23;
                    beam.intensity=68;
                }
                beam.enabled=true;
                beam.transform.SetPositionAndRotation(best.TransformPoint(0,.76f,serviceLights[best].Nose),
                    best.rotation*Quaternion.Euler(9,0,0));
            }
        }

        // The final vehicle of each outbound queue gets a curb assignment.
        // Slots persist when the moving window of visible blocks advances.
        private enum CurbRole { Shuttle, Taxi, Delivery, Local, Cab }
        private static float BayOffset => BlockLength*.5f-4;
        private static float BayAt(float source)
        {
            float d=source+BayOffset;
            if (!CircuitActive || BayClear(d)) return d;
            if (BayClear(d-20)) return d-20;
            if (BayClear(d+20)) return d+20;
            return d;
        }
        private static float StopArrival(int block) => Delay(block+1)>Delay(block) ? 19 : CircuitActive ? 16 : 14;
        private static bool BayClear(float station) => ServiceAt(station) &&
            ServiceSpace(station,31) && ServiceSpace(station-10,30) && ServiceSpace(station+10,30);
        private readonly GameObject[] parcels=new GameObject[5];
        private void CityPart(Transform parent,string material,Vector3 centre,Vector3 scale)
        {
            var part=GameObject.CreatePrimitive(PrimitiveType.Cube);
            DestroyImmediate(part.GetComponent<Collider>());
            part.transform.SetParent(parent,false);
            part.transform.localPosition=centre;
            part.transform.localScale=scale;
            part.GetComponent<Renderer>().sharedMaterial=materials[material];
        }

        private Transform CityVehicle(int slot,Transform parent)
        {
            var role=(CurbRole)slot;
            bool taxi=role==CurbRole.Taxi || role==CurbRole.Cab;
            if(IsNewYork && role==CurbRole.Shuttle)
            {
                var coach=new GameObject("M116 local service").transform;
                coach.SetParent(parent,false);
                var service=coach.gameObject.AddComponent<LocalTransit>();
                BuildCivilian(coach,"Traffic/ny_bus");
                service.Rig=coach.GetComponent<FleetSuspension>();
                for(int j=0;j<2;j++)
                {
                    var rider=service.Riders[j]=new GameObject("M116 passenger "+j).transform;
                    rider.SetParent(coach,false);
                    service.Figures[j]=CreateStreetFigure(3+j*3,rider,FleetFinish("Crew fabric",Color.white,0),false);
                    rider.gameObject.SetActive(false);
                }
                service.Cabin=service.Rig.Body.GetComponent<CityCabin>();
                service.Inspect=HasCommandLineFlag("-transitcheck") && !string.IsNullOrEmpty(CommandLineValue("-shot="));
                return coach;
            }
            string prefix=role==CurbRole.Delivery ? "special_post_" :
                taxi ? (slot==1 ? "car_sedan_de" : "car_minivan_us") : "car_hatch_us";
            int index=RodinCars.FindIndex(c=>c.Name.StartsWith(prefix));
            if (index<0) return null;
            var root=new GameObject("City "+role).transform;
            root.SetParent(parent,false);
            BuildRodinVisual(root,root.name,RodinModelPrefix+index,taxi ? 11 : 6);
            var visual=root.GetChild(0);
            if (TryGetCombinedBounds(root.gameObject,out var bounds))
            {
                // Keep the shuttle inside one queue slot and a single travel lane.
                var scale=visual.localScale;
                var size=bounds.size;
                var factor=new Vector3(Mathf.Min(1,2.13f/size.x),Mathf.Min(1,2.86f/size.y),Mathf.Min(1,6.35f/size.z));
                if (Mathf.Abs(visual.forward.x)>.7f) (factor.x,factor.z)=(factor.z,factor.x);
                visual.localScale=Vector3.Scale(scale,factor);
                if (TryGetCombinedBounds(root.gameObject,out bounds))
                    visual.position-=new Vector3(bounds.center.x,bounds.min.y,bounds.center.z);
            }
            foreach (var c in root.GetComponentsInChildren<Collider>(true)) DestroyImmediate(c);
            foreach (var b in root.GetComponentsInChildren<Rigidbody>(true)) DestroyImmediate(b);
            FitServiceLamps(root,RodinCars[index].Name);
            if (taxi && TryGetCombinedBounds(root.gameObject,out bounds))
            {
                CityPart(root,"CS Black Iron",Vector3.up*bounds.max.y,new Vector3(.9f,.1f,.38f));
                CityPart(root,"CS Taxi Yellow",Vector3.up*(bounds.max.y+.14f),new Vector3(.8f,.21f,.3f));
                for(int k=-1;k<=1;k++)
                    CityPart(root,"CS Black Iron",new Vector3(k*.19f,bounds.max.y+.14f,0),new Vector3(.095f,.1f,.32f));
            }
            return root;
        }

        private void CurbTrip(Transform vehicle,int slot,float bay,float arrival,float time,float finish,float lane,float stop,float asphalt)
        {
            var bus=slot==0 ? vehicle.GetComponent<LocalTransit>() : null;
            float from=stop-BlockLength;
            float leave=arrival+7;
            float progress=Mathf.SmoothStep(0,1,Mathf.InverseLerp(2.8f,arrival,time));
            float depart=Mathf.SmoothStep(0,1,Mathf.InverseLerp(leave,finish,time));
            float d=Mathf.Lerp(from,bay,progress)+(stop-bay)*depart;
            float curb=CircuitActive ? 28.58f : 26.42f;
            Vector3 Point(float z)
            {
                float drift=Mathf.SmoothStep(0,1,Mathf.InverseLerp(14,2,Mathf.Abs(z-bay)));
                return ServicePoint(z,Mathf.Lerp(lane,curb,drift),asphalt);
            }
            bool visible=ServiceSpace(d,lane) && ServiceAt(d);
            if (vehicle.gameObject.activeSelf!=visible) vehicle.gameObject.SetActive(visible);
            if (!visible) return;
            var tangent=Point(d+1)-Point(d-1);
            if (tangent.sqrMagnitude<.01f) {vehicle.gameObject.SetActive(false);return;}
            vehicle.SetPositionAndRotation(Point(d),Quaternion.LookRotation(tangent));
            bool braking=time<=2.8f || progress>.5f && time<=leave || depart>.5f;
            int signal=d>bay-21 && time<arrival ? 1 : time>leave-1.6f && d<bay+14 ? -1 : 0;
            if(bus)
            {
                float seconds=time-arrival;
                bool riders=streetLife && streetLife.On && pedestriansOn && Mathf.Abs(bay-TrafficCarController.PlayerDistance)<145;
                bus.Stop(seconds,braking,signal,riders);
                if(!riders) return;
                // The front passenger waits beyond the door sweep. The rear
                // passenger steps down independently, then follows the pavement.
                Vector3 front=Point(bay+1)-Point(bay-1);
                var orientation=Quaternion.LookRotation(front);
                var pavement=ServicePoint(bay,curb,CircuitActive?WalkLevel:-.64f).y-Point(bay).y;
                for(int i=0;i<2;i++)
                {
                    bool enter=i==0;
                    float t=seconds-(enter?1.05f:.94f);
                    int id=enter?bus.Next:1-bus.Next;
                    var actor=bus.Riders[id];
                    if(!enter && t>10)
                    {
                        actor.gameObject.SetActive(false);
                        continue;
                    }
                    bool aboard=enter?t>=2.17f:t<=0;
                    float crossing=Mathf.Clamp01(t/2.17f);
                    float x=Mathf.Lerp(.04f,enter?2.68f:2.03f,enter?1-crossing:crossing);
                    float z=enter?5.06f:-.73f;
                    float path=Mathf.Max(0,t-2.17f);
                    if(enter) z-=Mathf.Min(5.79f,path*1.43f);
                    else
                    {
                        z-=path*1.33f;
                        x+=Mathf.SmoothStep(0,1.28f,Mathf.InverseLerp(1.45f,2.65f,path));
                    }
                    float y=Mathf.SmoothStep(.6f,pavement,Mathf.InverseLerp(1,1.76f,x));
                    float turn=Mathf.SmoothStep(0,1,Mathf.InverseLerp(1.91f,2.4f,t));
                    var face=Vector3.Slerp(enter?Vector3.left:Vector3.right,Vector3.back,turn);
                    if(enter) face=Vector3.Slerp(face,Vector3.right,Mathf.InverseLerp(3.76f,4.19f,path));
                    var local=new Vector3(x,y,z);
                    if(aboard) actor.SetLocalPositionAndRotation(local,Quaternion.LookRotation(face));
                    else actor.SetPositionAndRotation(Point(bay)+orientation*local,orientation*Quaternion.LookRotation(face));
                    float pace=t<=0 || enter && path>=4.05f?0:t<2.17f?(enter?1.22f:.92f):1.36f;
                    bus.Figures[id]?.Step(Time.deltaTime,pace,false,0);
                }
                return;
            }
            LightCar(vehicle,braking,signal);
            if (!streetLife || !streetLife.On || !pedestriansOn || Mathf.Abs(bay-TrafficCarController.PlayerDistance)>145) return;
            var role=(CurbRole)slot;
            if (role==CurbRole.Local) return;
            bool unloading=role==CurbRole.Delivery;
            float u=time-arrival;
            if (unloading && (u<0 || u>6.8f) || !unloading && u>6) return;
            float walkY=CircuitActive ? WalkLevel-.025f : -.64f;
            float walkX=CircuitActive ? 31.02f : 28.72f;
            int people=role==CurbRole.Shuttle ? 3 : 1;
            for(int i=0;i<people;i++)
            {
                float t=Mathf.Clamp01((u-.35f-i*1.65f)/1.85f);
                if (!unloading && t>=1) continue;
                float x=Mathf.Lerp(walkX,curb+1.07f,t);
                float z=bay+Mathf.Lerp(2.2f+i*.54f,people==1 ? -.62f : 1.95f,t);
                var facing=-RoadPath.Right(z);
                bool walking=t>0;
                if (unloading)
                {
                    float path=Mathf.Clamp01(u/4.7f);
                    z=bay-3.55f+.55f*path;
                    x=Mathf.Lerp(curb+1.22f,walkX+2.4f,path);
                    facing=-facing;
                    walking=path<1;
                }
                var pos=ServicePoint(z,x,walkY+.025f);
                if (x<curb+1.45f) pos.y=Mathf.Lerp(pos.y,Point(bay).y+.015f,.65f);
                streetLife.CityPerson(slot*3+i,pos,facing,walking);
                if (!unloading) continue;
                if (!parcels[slot])
                {
                    var box=parcels[slot]=new GameObject("Courier parcel");
                    box.transform.SetParent(serviceFleet,false);
                    CityPart(box.transform,"City timber",Vector3.zero,new Vector3(.46f,.34f,.43f));
                    CityPart(box.transform,"CS Taxi Yellow",Vector3.zero,new Vector3(.07f,.345f,.44f));
                }
                parcels[slot].SetActive(true);
                parcels[slot].transform.position=pos+facing*.34f+Vector3.up*Mathf.Lerp(1.05f,.17f,Mathf.InverseLerp(4.7f,5.5f,u));
            }
        }

        private readonly List<(Transform owner,Vector3 door,Vector3 front)> shopEntrances=new();
        private void StreetCustomers(float player)
        {
            if (!streetLife || !streetLife.On || !pedestriansOn) return;
            int count=0;
            var origin=RoadPath.Center(player);
            for (int i=shopEntrances.Count-1;i>=0;i--)
            {
                var entry=shopEntrances[i];
                if (!entry.owner) { shopEntrances.RemoveAt(i); continue; }
                if (count>=8 || (entry.door-origin).sqrMagnitude>115*115) continue;
                var n=entry.front;
                var t=Vector3.Cross(n,Vector3.up);
                float phase=Mathf.Repeat(Time.time+Mathf.Abs(Vector3.Dot(entry.door,new Vector3(.73f,0,.32f))),24);
                if (phase>15) continue;
                bool leaving=phase>8;
                float u=Mathf.Clamp01((leaving ? 15-phase : phase)/7);
                var point=entry.door+n*Mathf.Lerp(1.75f,-1.2f,Mathf.SmoothStep(0,1,Mathf.InverseLerp(.7f,1,u)))
                    +t*(leaving?-1:1)*Mathf.Max(0,6.1f-u*8.3f);
                var facing=Vector3.Lerp(-t*(leaving?-1:1),-n,Mathf.InverseLerp(.62f,.82f,u));
                streetLife.CityPerson(15+count++,point+Vector3.up*.045f,leaving?-facing:facing,true);
            }
        }

        private static void RoofPlant(VillageMesh mesh,Vector3 p,Vector3 n,Vector3 t,int seed)
        {
            var up=Vector3.up;
            mesh.Box("CS Brushed Steel",p-t*2,t*1.65f,n*1.1f,1.4f);
            for(int i=-4;i<=4;i++)
                mesh.Box("CS Black Iron",p-t*2+n*1.11f+up*(.68f+i*.125f),t*1.54f,n*.04f,.06f);
            if (seed%3!=0) return;
            var at=p+t*2.4f;
            for(int i=0;i<4;i++)
            {
                var leg=n*(i%2==0?1:-1)+t*(i<2?1:-1);
                mesh.Beam("CS Black Iron",at+leg*1.5f,at+leg+up*2.5f,.13f);
                mesh.Beam("CS Black Iron",at+leg,at-leg+up*2.5f,.055f);
            }
            for(int i=0;i<16;i++)
            {
                Vector3 Ring(int j) => at+up*2.45f+1.97f*(n*Mathf.Cos(j*Mathf.PI/8)+t*Mathf.Sin(j*Mathf.PI/8));
                var a=Ring(i); var b=Ring(i+1);
                mesh.Face("City timber",a,b,b+up*4.2f,a+up*4.2f);
                var peak=at+up*7.85f;
                mesh.Face("CS Brushed Steel",a+up*4.2f,b+up*4.2f,peak,peak);
                for(int j=0;j<4;j++) mesh.Beam("CS Black Iron",a+up*(.26f+1.21f*j),b+up*(.26f+1.21f*j),.052f);
            }
        }

        private void DressCurb(VillageMesh mesh,float bay,int block)
        {
            if (!BayClear(bay)) return;
            bool loop=CircuitActive;
            var n=RoadPath.Right(bay);
            var t=RoadPath.Forward(bay);
            var up=Vector3.up;
            var origin=ServicePoint(bay,loop?30:27.7f,loop?WalkLevel-.025f:-.64f);
            Vector3 At(float x,float z,float h=0)=>origin+n*x+t*z+up*h;
            void B(string m,float x,float z,float y,float w,float length,float height)=>
                mesh.Box(m,At(x,z,y),n*(w*.5f),t*(length*.5f),height);
            const string steel="CS Brushed Steel",navy="City transit",orange="CS Safety Orange";
            // Shelter behind the waiting line and a double-sided stop flag.
            B(steel,.6f,3.7f,0,.11f,.11f,3.55f);
            B(navy,.6f,3.7f,2.68f,.7f,.14f,.77f);
            B("CS Bus White",.6f,3.7f,2.83f,.43f,.17f,.34f);
            B(navy,.6f,3.7f,3.01f,.29f,.19f,.12f);
            B(steel,.6f,3.7f,1.31f,.33f,.16f,.76f);
            for(int sign=-1;sign<=1;sign+=2)
                B(steel,1.66f,sign*2.05f,0,.12f,.12f,2.64f);
            if (materials.ContainsKey("Park Glass"))
                mesh.Face("Park Glass",At(1.65f,-2),At(1.65f,2),At(1.65f,2,2.55f),At(1.65f,-2,2.55f));
            B(navy,1.04f,0,2.59f,2.02f,4.65f,.18f);
            B("City interior",1.01f,0,2.52f,.14f,3.86f,.07f);
            B(steel,1.27f,0,.43f,.53f,3.5f,.11f);
            for(int sign=-1;sign<=1;sign+=2) B(Iron,1.27f,sign*1.44f,0,.21f,.14f,.45f);
            if (!RichDetailBudget) return;
            int kind=BlockHash(block,582)%4;
            if (kind==0)
            {
                // Covered sidewalk and a short coned-off work bay.
                for(int j=0;j<5;j++)
                {
                    float z=9+j*2.4f;
                    for(int side=0;side<2;side++)
                        B(steel,.54f+side*3.8f,z,0,.095f,.095f,5.4f);
                    if (j==4) break;
                    mesh.Beam(steel,At(.54f,z,3.3f),At(.54f,z+2.4f,5.3f),.053f);
                    mesh.Beam(steel,At(.54f,z,5.3f),At(.54f,z+2.4f,3.3f),.053f);
                    B(orange,-.12f,z,.04f,.32f,.32f,.63f);
                    B("White Paint",-.12f,z,.38f,.34f,.34f,.13f);
                    B(Iron,-.12f,z,0,.47f,.47f,.09f);
                }
                B("CS Newsstand Green",2.4f,13.8f,3.04f,4.34f,10,.22f);
                B("CS Newsstand Green",.4f,13.8f,3.26f,.12f,10,.84f);
            }
            else if (kind==1)
            {
                // Counter, glass case, striped cart umbrella and wheels.
                B(steel,1,11,.22f,1.23f,2.3f,.78f);
                B("CS Taxi Yellow",1,11,.75f,1.3f,2.36f,.17f);
                B(Iron,1,11,1,.08f,.08f,1.58f);
                for(int j=0;j<12;j++)
                {
                    Vector3 Edge(int k)=>At(1+1.5f*Mathf.Cos(k*Mathf.PI/6),11+1.5f*Mathf.Sin(k*Mathf.PI/6),2.21f);
                    var top=At(1,11,2.69f);
                    mesh.Face(j%2==0?"CS Taxi Yellow":navy,Edge(j),Edge(j+1),top,top);
                }
                B("City interior",1,11.65f,1,.75f,.82f,.44f);
                for(int i=-1;i<=1;i+=2) B(Iron,1,11+i*.82f,0,1.28f,.31f,.32f);
            }
            else if (kind==2)
            {
                for(int i=0;i<2;i++)
                {
                    float z=10+i*3.8f;
                    B(Iron,1.31f,z,0,.14f,.14f,2.42f);
                    B("CS Cafe Stone",1.31f,z,.8f,1.04f,1.04f,.08f);
                    B("Park Wine",1.31f,z,2.32f,2.33f,2.38f,.15f);
                    for(int side=-1;side<=1;side+=2)
                    {
                        B("City timber",1.3f,z+side*.95f,.45f,.55f,.59f,.09f);
                        B(Iron,1.3f,z+side*.95f,0,.24f,.24f,.45f);
                        B("City timber",1.3f,z+side*1.2f,.53f,.55f,.075f,.42f);
                    }
                }
            }
            else
            {
                B("CS Newsstand Green",1.24f,11,0,1.85f,3.42f,2.5f);
                B("CS Black Iron",1.24f,11,2.5f,2.27f,3.96f,.2f);
                for(int j=0;j<3;j++) for(int k=0;k<6;k++)
                    B((j+k)%3==0?"Park Wine":(j+k)%3==1?"CS Bus White":navy,.29f,9.75f+.5f*k,.65f+j*.45f,.14f,.43f,.37f);
                B("City interior",.25f,11,2.13f,.18f,3.09f,.18f);
            }
        }
    }
}
