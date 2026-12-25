using System.Collections.Generic;
using UnityEngine;

namespace RoadRage.UnityRemake
{
    public sealed partial class RoadRageBootstrap
    {
        private Transform serviceFleet;
        private Transform[] serviceCars;
        private static readonly Dictionary<int,float> serviceClearance = new();

        internal static bool ServiceAt(float d) => CircuitActive ? circuit.Waterfront(d)
            : RoadPath.Route != null && RoadPath.Route == fdrRoute && !StreetMap.District(d);

        private static bool ServiceParkingAllowed(float d, bool loop) => loop
            ? Mathf.Abs(Mathf.Repeat(d + 80, 160) - 80) > 13
            : Mathf.Abs(Mathf.Repeat(d - 32, 96) - 48) > 18;

        // Some mapped footprints extend into the nominal service strip. Reuse each
        // clearance test for both sidewalks and all three vehicle rows across laps.
        private static bool ServiceSpace(float d, float x)
        {
            if (!CircuitActive) return !StreetMap.District(d) && !RoadPath.Covered(d, 20);
            int key = Mathf.FloorToInt(Mathf.Repeat(d, circuit.Length) / 6);
            if (!serviceClearance.TryGetValue(key, out float limit))
            {
                float s = key * 6 + 3;
                limit = Vector3.Dot(RoadPath.Forward(s-18), RoadPath.Forward(s+18)) < .94f
                    ? 0 : FrontageDepth(s, circuit.Center(s), RoadPath.Forward(s), RoadPath.Right(s), 6);
                serviceClearance.Add(key, limit);
            }
            return x + 2.2f < limit;
        }

        private static Vector3 ServicePoint(float d, float x, float y)
        {
            var p = RoadPath.Point(d, x, y);
            // The circuit viaduct rises independently of the buildings below.
            if (CircuitActive) p.y = y;
            return p;
        }

        internal static bool ServiceWalk(float d, bool near, float offset, bool idle, out Vector3 p)
        {
            float x = (CircuitActive ? (near ? 16.8f : 32.9f) : (near ? 30.55f : 31.85f)) + offset;
            float y = CircuitActive ? (near ? .79f : WalkLevel-.025f) : -.64f;
            if (CircuitActive && !near)
            {
                float distance = Mathf.Abs(Mathf.Repeat(Mathf.Repeat(d,circuit.Length)+80,160)-80);
                if (idle && distance<6) { p=default; return false; }
                if (distance<5) y=.955f;
            }
            if (!CircuitActive)
            {
                float corner = Mathf.Abs(Mathf.Repeat(d-32,96)-48);
                if (idle && corner < 13) { p = default; return false; }
                x = Mathf.Lerp(near ? 28.8f : 29.75f, x, Mathf.SmoothStep(0, 1, (corner-9.7f)/4));
                y = Mathf.Lerp(-.83f, y, Mathf.InverseLerp(9.45f, 9.95f, corner));
            }
            p = ServicePoint(d, x, y);
            return ServiceSpace(d, x);
        }

        // A repeating wave keeps neighbouring offsets three seconds apart in
        // either direction. Each group shares one set of batched lens materials.
        private const float CycleSeconds = 40f, AmberAt = 18f, RedAt = 21f, WalkAt = 24f, WalkEnd = 39f;
        private static float SignalClock => Time.time + 5f;
        private static float BlockLength => CircuitActive ? 160 : 96;
        private static float CrossingOffset => CircuitActive ? 7.5f : 12.25f;
        private static int SignalGroup(int block) => Mathf.Abs((block%6+6)%6-3);
        private static float Delay(int block) => SignalGroup(block)*3f;
        private static float LocalPhase(int block) => Mathf.Repeat(SignalClock-Delay(block),CycleSeconds);
        private readonly string[,] serviceLenses = new string[4,5];
        private readonly int[] serviceAspects = new int[4];

        private void CreateServiceSignals()
        {
            brakeLens=ServiceLens("Local brake lamps",new Color(1.65f,.009f,.004f));
            indicatorLens=ServiceLens("Local amber lamps",new Color(2.8f,.33f,.004f));
            string[] labels = { "Local Red", "Local Amber", "Local Green", "Local Walk", "Local Wait" };
            for (int group=0;group<4;group++)
            {
                serviceAspects[group] = -1;
                for (int i=0;i<5;i++)
                {
                    string key = labels[i]+" "+group;
                    serviceLenses[group,i] = key;
                    MakeMaterial(key,new Color(.035f,.04f,.045f),0,.3f).EnableKeyword("_EMISSION");
                }
            }
            MakeMaterial("Local Signal Case", new Color(1,.5f,.015f),.14f,.35f);
            RefreshServiceSignals();
        }

        private void RefreshServiceSignals()
        {
            for (int group=0;group<4;group++)
            {
                float t = Mathf.Repeat(SignalClock-group*3f,CycleSeconds);
                bool walk = t >= WalkAt && t < WalkEnd;
                int lamp = t < AmberAt ? 2 : t < RedAt ? 1 : 0;
                int aspect = lamp + (walk ? 3 : 0);
                if (serviceAspects[group] == aspect) continue;
                serviceAspects[group] = aspect;
                for (int i=0;i<5;i++)
                {
                    bool lit = i < 3 ? i == lamp : i == (walk ? 3 : 4);
                    Color color = i < 3 ? ParkLensColors[i] : i == 3 ? Color.white * 3 : ParkLensColors[0];
                    materials[serviceLenses[group,i]].SetColor("_EmissionColor",color*(lit ? 1 : .004f));
                }
            }
        }

        private static float ServiceOrigin(float d) => CircuitActive ? circuit.Lap(d) : 80;
        private static bool HasJunction(float d) => ServiceAt(d) && ServiceSpace(d, CircuitActive ? 29 : 27)
            && ServiceSpace(d-CrossingOffset, CircuitActive ? 30 : 27) && ServiceSpace(d+CrossingOffset, 21);

        private void BuildServiceJunctions(VillageMesh mesh)
        {
            float origin = ServiceOrigin(segStart);
            for (int block=Mathf.CeilToInt((segStart-origin-BayOffset-20)/BlockLength); ;block++)
            {
                float bay=BayAt(origin+block*BlockLength);
                if (bay>=segEnd) break;
                if (bay<segStart) continue;
                DressCurb(mesh,bay,block);
            }
            for (float d = origin + Mathf.Ceil((segStart-origin)/BlockLength)*BlockLength; d < segEnd; d += BlockLength)
            {
                if (!HasJunction(d)) continue;
                int group = SignalGroup(Mathf.RoundToInt((d-origin)/BlockLength));
                float near = CircuitActive ? 21 : 18.8f, far = near + 8.9f;
                float asphalt = CircuitActive ? .72f : -.83f;
                float crossing = d - CrossingOffset;
                var right = RoadPath.Right(crossing);
                var along = RoadPath.Forward(crossing);
                if (CircuitActive)
                    mesh.Box("NY Sidewalk",ServicePoint(crossing,19.3f,.75f),right*1.7f,along*1.62f,.04f);
                for (int i=0; i<12; i++)
                    mesh.Box("White Paint",ServicePoint(crossing,near+.37f+i*.74f,asphalt+.035f),right*.21f,along*1.55f,.012f);
                for (int sign=-1;sign<=1;sign+=2)
                {
                    float lane = near + (sign > 0 ? 4.92f : 1.75f);
                    float line = d - sign*(CrossingOffset+2.6f);
                    mesh.Box("White Paint",ServicePoint(line,lane,asphalt+.038f),RoadPath.Right(line)*1.46f,
                        RoadPath.Forward(line)*.23f,.012f);
                    float z = d + sign*CrossingOffset;
                    float pole = sign > 0 ? far+.65f : near-.55f;
                    var n = RoadPath.Right(z)*sign;
                    var face = -RoadPath.Forward(z)*sign;
                    Vector3 P(float x,float h) => ServicePoint(z,x,asphalt+h);
                    const string iron = "CS Black Iron", steel = "CS Brushed Steel";
                    mesh.Box(steel,P(pole,0),n*.17f,face*.17f,.75f);
                    mesh.Box(steel,P(pole,.72f),n*.085f,face*.085f,6.22f);
                    mesh.Beam(steel,P(pole,6.25f),P(lane,6.25f),.085f);
                    mesh.Beam(steel,P(pole,6.9f),P(lane,6.25f),.045f);
                    mesh.Box("Local Signal Case",P(lane,4.68f),n*.36f,face*.21f,1.6f);
                    mesh.Box(iron,P(lane,4.74f)+face*.21f,n*.29f,face*.022f,1.48f);
                    for (int i=0; i<3; i++)
                    {
                        var c = P(lane,5.96f-.48f*i)+face*.24f;
                        mesh.Box(iron,c+Vector3.up*.194f+face*.09f,n*.23f,face*.115f,.03f);
                        Vector3 Rim(float a) => c+.194f*(Mathf.Cos(a)*n+Mathf.Sin(a)*Vector3.up);
                        for (int j=0;j<6;j++)
                        {
                            float a = j*Mathf.PI/3;
                            mesh.Face(serviceLenses[group,i],c,Rim(a),Rim(a+Mathf.PI/6),Rim(a+Mathf.PI/3));
                        }
                    }
                    // Pedestrian indicators face across the zebra crossing.
                    float x = sign > 0 ? far+.55f : near-.45f;
                    var basePoint = ServicePoint(crossing-1.95f,x,asphalt);
                    mesh.Box(steel,basePoint,right*.062f,along*.062f,2.45f);
                    mesh.Box(iron,basePoint+Vector3.up*1.78f,right*.15f,along*.27f,.72f);
                    for (int i=0;i<2;i++)
                        mesh.Box(serviceLenses[group,3+i],basePoint+Vector3.up*(1.87f+.31f*i)-right*sign*.16f,
                            right*.02f,along*.17f,.2f);
                }
            }
        }

        // A pair per block waits on opposite curbs and swaps sides each cycle.
        internal static float ServiceCrossingPace=>CircuitActive?12.3f/9.7f:21.9f/12.8f;

        internal static bool CrossingWalker(float player,int index,out Vector3 position,out Vector3 facing,out bool waiting)
        {
            position = default;
            facing = default;
            waiting = true;
            if (!ServiceAt(player) && !ServiceAt(player+250) && !ServiceAt(player-50)) return false;
            float origin = ServiceOrigin(player);
            int first = Mathf.FloorToInt((player-origin)/BlockLength);
            bool alongSidewalk = index>=8;
            int pair = alongSidewalk ? index-8 : index/2;
            int block = first + (pair-first%4+4)%4;
            float d = origin + block*BlockLength;
            if (d > player+265 || d < player-45 || !HasJunction(d)) return false;
            if (alongSidewalk)
            {
                if (!TurnStreet(d)) return false;
                // A pedestrian travelling parallel to the green light has
                // priority over cars entering and leaving the side street.
                int cycle = Mathf.FloorToInt((SignalClock-Delay(block))/CycleSeconds);
                float edge = CircuitActive ? 6.15f : 10.95f;
                float span = CircuitActive ? 9.7f : 12.8f;
                float start = CircuitActive ? 1.4f+(block%3)*.55f : 0;
                float step = Mathf.Clamp01((LocalPhase(block)-start)/span);
                int direction = (cycle+block)%2==0 ? 1 : -1;
                float offset = direction*edge*(2*step-1);
                waiting = step<=0 || step>=1;
                float height = CircuitActive ? .955f : -.83f+.19f*Mathf.InverseLerp(9.45f,9.95f,Mathf.Abs(offset));
                position = ServicePoint(d+offset,CircuitActive ? 32.6f : 29.35f,height);
                facing = RoadPath.Forward(d+offset)*direction*(step>=1 ? -1 : 1);
                return true;
            }
            float z = d-CrossingOffset+(index%2==0 ? -.62f : .62f);
            bool reverse = (Mathf.FloorToInt((SignalClock-Delay(block))/CycleSeconds)+index)%2!=0;
            float u = Mathf.Clamp01((LocalPhase(block)-WalkAt-index%2*.55f)/8.75f);
            waiting = u <= 0 || u >= 1;
            float x = Mathf.Lerp(CircuitActive ? 20.1f : 17.9f,CircuitActive ? 31 : 28.75f,reverse ? 1-u : u);
            float y = CircuitActive ? .72f : -.83f;
            float near = CircuitActive ? 21 : 18.8f;
            y += Mathf.Clamp01((near-x)*3)*(CircuitActive ? .07f : .14f);
            y += Mathf.Clamp01((x-near-8.8f)*3)*.19f;
            position = ServicePoint(z,x,y);
            facing = RoadPath.Right(z)*(reverse ? -1 : 1)*(u >= 1 ? -1 : 1);
            return true;
        }

        private static readonly Dictionary<int,bool> turnStreets = new();
        private static bool TurnStreet(float d)
        {
            if (!HasJunction(d)) return false;
            if (!CircuitActive) return !RoadPath.Covered(d-16,12);
            float s = Mathf.Repeat(d,circuit.Length);
            int key = Mathf.RoundToInt(s);
            if (turnStreets.TryGetValue(key,out bool open)) return open;
            var t = RoadPath.Forward(s);
            open = Mathf.Abs(s-160*Mathf.Round(s/160))<.1f &&
                Vector3.Dot(t,RoadPath.Forward(s-30))>=.985f &&
                Vector3.Dot(t,RoadPath.Forward(s+30))>=.985f &&
                FrontageDepth(s,circuit.Center(s),t,RoadPath.Right(s),23)>54;
            turnStreets[key] = open;
            return open;
        }

        // Reserve the side-street zebra crossing while a pair of cars exchanges
        // places. Only release a walker if there is time to clear the whole mouth.
        internal static bool WaitAtSideStreet(float d,int direction,float step,float speed,bool inner)
        {
            if (!ServiceAt(d) || CircuitActive && inner) return false;
            float origin = ServiceOrigin(d);
            int block = Mathf.RoundToInt((d-origin)/BlockLength);
            float station = origin+block*BlockLength;
            float edge = CircuitActive ? 6 : 10.8f;
            float remaining = (station-d)*direction;
            if (remaining<edge || remaining>edge+step || !TurnStreet(station)) return false;
            float clock = SignalClock-Delay(block);
            int cycle = Mathf.FloorToInt(clock/CycleSeconds);
            float phase = LocalPhase(block);
            if (phase>=22) { cycle++; phase-=CycleSeconds; }
            return TurnDirection(block,cycle)!=0 && (phase>=7 || phase+2*edge/speed>=13);
        }

        private static int TurnDirection(int block,int cycle)
        {
            int mode = ((block+cycle)%3+3)%3;
            return mode==1 ? -1 : mode==2 ? 1 : 0;
        }

        private readonly Transform[] departing = new Transform[10];
        private readonly float[] release = new float[10];
        private readonly int[] lastYield = new int[10];
        private readonly int[] exchangeCycle = new int[10];

        internal static float SidewalkSpawn(float d,bool inner)
        {
            if (!ServiceAt(d) || CircuitActive && inner) return d;
            float origin = ServiceOrigin(d);
            float station = origin+Mathf.Round((d-origin)/BlockLength)*BlockLength;
            float edge = CircuitActive ? 6.5f : 11.4f;
            return Mathf.Abs(d-station)<edge && TurnStreet(station) ? station+edge+(d-station+edge)*.45f : d;
        }

        private static float ThroughDistance(float time,float duration)
        {
            float t = Mathf.Clamp(time,0,duration);
            float left = duration-t;
            float run = duration-3;
            float progress = t<3 ? t*t/(6*run) : left<3 ? 1-left*left/(6*run) : (t-1.5f)/run;
            return BlockLength*progress;
        }

        private static float StartLag(int source,int cycle,int sign,int q)
        {
            if (q!=2 || sign<0 || TurnDirection(source,cycle)!=-1) return 0;
            // Longer headway for the last through car, within the green phase.
            return CircuitActive ? 2.4f : 1.1f;
        }

        // In a left-turn cycle all three opposing slots go straight. Sample
        // their actual motion curves, independently of the renderer update order.
        private static bool Oncoming(int source,int cycle,float time,float side,float junction)
        {
            float duration = 17.5f+Delay(source+1)-Delay(source);
            for (int q=0;q<3;q++)
            {
                float z = ThroughDistance(time-q*1.4f-StartLag(source,cycle,1,q),duration)-CrossingOffset-6.1f-q*7.6f;
                if (q==2 && BayClear(BayAt(junction)))
                    z=Mathf.Lerp(-CrossingOffset-21.3f,BayAt(junction)-junction,Mathf.SmoothStep(0,1,Mathf.InverseLerp(2.8f,StopArrival(source),time)));
                if (z<side+4.2f) return true;
            }
            return false;
        }

        // Integrate a constant acceleration ramp up to cruising speed.
        private static float Roll(float t,float speed)
        {
            t = Mathf.Max(0,t);
            return speed*(t<2 ? t*t*.25f : t-1);
        }

        // The last car in selected queues turns. A car from the opposite
        // side-street lane takes its place behind the through traffic.
        private void TurnPair(int slot,int cycle,int index,int source,int direction,float junction,float lane,
            float time,float finish,float stop,float asphalt)
        {
            bool loop = CircuitActive;
            float side = loop ? 2.38f : 4.3f;
            bool left = direction<0;
            float radius = left ? 9.5f : 6.5f;
            float arc = radius*Mathf.PI*.5f;
            float start = CrossingOffset+6.1f+15.2f;
            float straight = start-direction*side-radius;
            var right = RoadPath.Right(junction);
            var forward = RoadPath.Forward(junction);
            var centre = ServicePoint(junction,0,asphalt);
            Vector3 Side(float x,float z)
            {
                var p = centre+right*x+forward*z;
                if (loop) p.y += .235f*Mathf.InverseLerp(27,30,x);
                else p.y += RoadPath.Point(junction+z,0).y-centre.y+asphalt;
                return p;
            }
            // Quarter-circle bends meet the lane tangents at both ends.
            Vector3 Route(float distance,int sign)
            {
                if (distance<=0) return ServicePoint(junction+sign*(side+direction*(radius-distance)),lane,asphalt);
                if (distance>=arc) return Side(lane+radius+distance-arc,sign*side);
                float angle = distance/radius;
                var p = Side(lane+radius*(1-Mathf.Cos(angle)),sign*(side+direction*radius*(1-Mathf.Sin(angle))));
                var seam = ServicePoint(junction+sign*(side+direction*radius),lane,asphalt)-Side(lane,sign*(side+direction*radius));
                return p+seam*(1-Mathf.SmoothStep(0,1,distance/arc));
            }
            void Follow(Transform model,float distance,int sign)
            {
                var p = Route(distance,sign);
                bool visible = distance<arc+(loop ? 50.5f : 123)-lane-radius &&
                    (distance>=0 || ServiceSpace(junction+sign*(side+direction*(radius-distance)),lane));
                if (model.gameObject.activeSelf!=visible) model.gameObject.SetActive(visible);
                if (!visible) return;
                var tangent = Route(distance+.55f,sign)-Route(distance-.55f,sign);
                if (tangent.sqrMagnitude>.001f)
                    model.SetPositionAndRotation(p,Quaternion.LookRotation(-sign*tangent));
            }

            // Keep the approaching car on its path, then hand its through slot
            // to the merging car. The previous departure is reused next time.
            if (departing[slot]==null)
            {
                var other = serviceCars[index];
                for (int i=0;direction<0 && i<serviceCars.Length;i++)
                {
                    var candidate = serviceCars[(slot*7+i)%serviceCars.Length];
                    if (candidate && candidate.name.Split('(')[0]!=other.name.Split('(')[0])
                    { other=candidate; break; }
                }
                departing[slot]=Instantiate(other,serviceFleet);
                exchangeCycle[slot]=cycle-1;
            }
            bool newTrip = exchangeCycle[slot]!=cycle;
            if (newTrip)
            {
                (departing[slot],serviceCars[index])=(serviceCars[index],departing[slot]);
                exchangeCycle[slot]=cycle;
                release[slot]=-1;
                lastYield[slot]=-1;
            }
            var car = serviceCars[index];
            // Left turns creep to the tangent of the bend. Right turns wait
            // behind the stop bar, leaving the zebra crossing unobstructed.
            float hold = left ? radius-side : CrossingOffset+6.1f;
            float run = start-hold;
            float approachTime = run/5.4f+2;
            float arrived = 2.8f+approachTime;
            float t = Mathf.Clamp(time-2.8f,0,approachTime);
            float advance = t<2 ? Roll(t,5.4f) : run-Roll(approachTime-t,5.4f);
            if (time>=arrived && release[slot]<0)
            {
                bool opposing = left && Oncoming(source,cycle,time,side,junction);
                bool occupied = streetLife!=null && streetLife.InSideCrosswalk(junction,loop);
                if (ChaseCamera.ServiceView && Mathf.Abs(junction-TrafficCarController.PlayerDistance)<45)
                {
                    int reason = (opposing ? 1 : 0) | (occupied ? 2 : 0);
                    if (lastYield[slot]!=reason)
                        Debug.Log($"RR_YIELD street={source} left={left} phase={time:F2} oncoming={opposing} pedestrian={occupied}");
                    lastYield[slot]=reason;
                }
                if (!opposing && !occupied)
                {
                    // A freshly streamed junction may already have cleared.
                    release[slot]=newTrip ? Mathf.Min(time,14f) : time;
                }
            }
            float elapsed = release[slot]<0 ? 0 : Mathf.Max(0,time-release[slot]);
            float exit = advance-straight+Roll(elapsed,6);
            if (!loop && exit>arc) exit += Mathf.Min(exit-arc,12)*(exit-arc)*.055f;
            Follow(departing[slot],exit,-1);
            LightCar(departing[slot],t<=0 || (t>=approachTime-2 && elapsed<=0),
                exit<arc ? direction : 0);

            // The entering car brakes before the side-street zebra. On a left
            // turn the two arcs intersect, so the departing car goes first.
            float waitingX = loop ? 37.4f : 34.6f;
            float toMerge = arc+waitingX-lane-radius;
            float inboundSpeed = loop ? 3.6f : 10.6f;
            float inbound = toMerge+Roll(arrived-time,inboundSpeed);
            float gap = left ? 2.25f : 0;
            float mergeTime = gap+1+toMerge/6;
            bool braking = time>=arrived-2 && elapsed<=gap;
            if (time>=arrived) inbound = toMerge-Roll(elapsed-gap,6);
            if (elapsed>=mergeTime)
            {
                float duration = finish-release[slot]-mergeTime;
                float u = Mathf.Clamp01((elapsed-mergeTime)/duration);
                float length = direction*(stop-junction)-radius-direction*side;
                // Second derivative of the merge path changes sign at peak speed.
                braking = length*(6-12*u)+6*duration*(6*u-4)<=0;
                inbound = -(length*u*u*(3-2*u)+6*duration*u*(1-u)*(1-u));
            }
            Follow(car,inbound,1);
            LightCar(car,braking,inbound>0 && time>=arrived-4 ? direction : 0);
        }

        private void ResetServiceRoad()
        {
            if (serviceFleet != null) Destroy(serviceFleet.gameObject);
            serviceFleet = null;
            serviceCars = null;
            serviceClearance.Clear();
            serviceLights.Clear();
            if (wheelMist) Destroy(wheelMist.gameObject);
            wheelMist=null;
            litTraffic.Clear();
            citySurfaces.Clear();
            shopEntrances.Clear();
            foreach (var mesh in lampMeshes) Destroy(mesh);
            lampMeshes.Clear();
            turnStreets.Clear();
            System.Array.Clear(departing,0,departing.Length);
        }

        private void BuildServiceFleet(int count)
        {
            serviceFleet = new GameObject("Waterfront service traffic").transform;
            serviceCars = new Transform[count];
            // Build each paint/mesh combination once. Copies share render resources
            // and never acquire the highway car controller or a physics body.
            var candidates = new List<int>();
            for (int i = 0; i < RodinCars.Count; i++)
            {
                string name = RodinCars[i].Name;
                if (name.Contains("_us_") || name.StartsWith("car_sedan") ||
                    name.StartsWith("car_hatch_cyan") || name.StartsWith("car_suv_blue"))
                    candidates.Add(i);
            }
            if (candidates.Count == 0) return;
            int[] paints = { 6, 4, 7, 9, 2, 11, 8, 0, 10, 5, 13 };
            var models = new Transform[paints.Length];
            for (int i = 0; i < count; i++)
            {
                if (i>=15 && i<30 && i%3==2)
                {
                    serviceCars[i]=CityVehicle((i-15)/3,serviceFleet);
                    if (serviceCars[i]) continue;
                }
                int kind = BlockHash(i, 593) % models.Length;
                if (models[kind] == null)
                {
                    int index = candidates[kind % candidates.Count];
                    var model = new GameObject("Service car " + kind).transform;
                    model.SetParent(serviceFleet, false);
                    BuildRodinVisual(model, model.name, RodinModelPrefix + index, paints[kind]);
                    FitServiceLamps(model,RodinCars[index].Name);
                    foreach (var c in model.GetComponentsInChildren<Collider>(true)) DestroyImmediate(c);
                    foreach (var body in model.GetComponentsInChildren<Rigidbody>(true)) DestroyImmediate(body);
                    models[kind] = model;
                    serviceCars[i] = model;
                }
                else serviceCars[i] = Instantiate(models[kind], serviceFleet);
            }
        }

        private void UpdateServiceRoad(float player)
        {
            bool eastGrid=InExitGrid(player) && player<1696;
            bool active = eastGrid || ServiceAt(player) || ServiceAt(player + 260) || ServiceAt(player - 60);
            if (serviceFleet != null && serviceFleet.gameObject.activeSelf != active)
                serviceFleet.gameObject.SetActive(active);
            if (IsNewYork) StreetCustomers(player);
            if (active || biomeName==Biomes[FdrDriveIndex]) RefreshServiceSignals();
            if (!active) return;
            const int moving = 15, parking = 27;
            if (serviceFleet == null) BuildServiceFleet(moving * 2 + parking);
            bool loop = CircuitActive;
            float asphalt = loop ? .72f : -.83f;
            litTraffic.Clear();
            for (int i=0;i<parcels.Length;i++)
                if (parcels[i] && parcels[i].activeSelf) parcels[i].SetActive(false);
            Traffic(0,-1,loop ? 22.8f : 20.55f);
            Traffic(moving,1,loop ? 25.9f : 23.7f);
            Parked(loop ? 28.7f : 26.5f);
            AimTrafficLights(player);

            // Use the departure light for acceleration and the next light for
            // braking. Each queue slot retains its car across cycle boundaries.
            void Traffic(int start, int sign, float lane)
            {
                float origin = ServiceOrigin(player);
                int first = Mathf.FloorToInt((player-origin)/BlockLength) - (sign < 0 ? 1 : 0);
                for (int block = first; block < first+5; block++)
                for (int q=0;q<3;q++)
                {
                    int source = block-sign;
                    float delay = q*1.4f;
                    int cycle = Mathf.FloorToInt((SignalClock-delay)/CycleSeconds);
                    int slot = ((block-sign*cycle)%5+5)%5;
                    var car = serviceCars[start+slot*3+q];
                    if (!car) continue;
                    float local = SignalClock-cycle*CycleSeconds-Delay(source);
                    float stop = origin+block*BlockLength-sign*(CrossingOffset+6.1f+q*7.6f);
                    float junction = origin+source*BlockLength;
                    bool coach=sign==1 && q==2 && slot==0 && IsNewYork;
                    if(coach) stop-=3.3f;
                    float duration = 17.5f+Delay(block)-Delay(source);
                    if (q==2)
                    {
                        int turnSlot = sign<0 ? slot+5 : slot;
                        if (!coach && junction>player-BlockLength-60 && junction<player+BlockLength+290 &&
                            TurnDirection(source,cycle)==sign && TurnStreet(junction))
                        {
                            float finish = Mathf.Min(34,CycleSeconds+2-Delay(source));
                            TurnPair(turnSlot,cycle,start+slot*3+q,source,sign,junction,lane,local,finish,stop,asphalt);
                            continue;
                        }
                        if (departing[turnSlot]!=null && departing[turnSlot].gameObject.activeSelf)
                            departing[turnSlot].gameObject.SetActive(false);
                    }
                    if (sign==1 && q==2 && junction>player-BlockLength-60 && junction<player+275 && BayClear(BayAt(junction)))
                    {
                        CurbTrip(car,slot,BayAt(junction),StopArrival(source),local,Mathf.Min(34,CycleSeconds+2-Delay(source)),lane,stop,asphalt);
                        continue;
                    }
                    float travelTime = local-delay-StartLag(source,cycle,sign,q);
                    float d = stop-sign*(BlockLength-ThroughDistance(travelTime,duration));
                    Place(car,d,lane,sign,d>player-55 && d<player+290);
                    bool slowing = travelTime>=duration-3;
                    bool nextTurn = q==2 && slowing && TurnDirection(block,cycle+1)==sign &&
                        TurnStreet(origin+block*BlockLength);
                    if(coach && car.TryGetComponent<LocalTransit>(out var bus)) bus.Stop(-30,travelTime<=0 || slowing,0,false);
                    else LightCar(car,travelTime<=0 || slowing,nextTurn ? sign : 0);
                }
            }

            // Absolute slots preserve the same car as the camera passes it.
            void Parked(float lane)
            {
                const int count = parking, start = moving*2;
                const float spacing = 11;
                int first = Mathf.FloorToInt((player - 46) / spacing);
                for (int slot = first; slot < first + count; slot++)
                {
                    var vehicle = serviceCars[start + (slot % count + count) % count];
                    if (!vehicle) continue;
                    int seed = BlockHash(slot, 13 + start);
                    float d = slot * spacing + (seed % 101 - 50) * .032f;
                    float x = lane + ((seed >> 8) % 11 - 5) * .018f;
                    float distanceToBay=d-BayAt(d-Mathf.Repeat(d-ServiceOrigin(d),BlockLength));
                    Place(vehicle,d,x,1,Mathf.Abs(distanceToBay)>15 && seed%5!=0 && ServiceParkingAllowed(loop ? Mathf.Repeat(d,circuit.Length) : d,loop));
                }
            }

            void Place(Transform vehicle,float d,float x,int sign,bool allowed)
            {
                if (!vehicle) return;
                bool east=!loop && d>=960 && d<1696 && InExitGrid(d);
                bool show = allowed && (east || ServiceAt(d) && ServiceSpace(d,x));
                if(east && x>25)
                    foreach(var j in StreetMap.First) if(Mathf.Abs(j.Main-d)<11) show=false;
                if (vehicle.gameObject.activeSelf != show) vehicle.gameObject.SetActive(show);
                if (!show) return;
                float y=east ? FrontageGrade(d)+.015f : asphalt;
                var dir = ServicePoint(d + 1.5f, x, y) - ServicePoint(d - 1.5f, x, y);
                if (dir.sqrMagnitude < .01f) { vehicle.gameObject.SetActive(false); return; }
                vehicle.SetPositionAndRotation(ServicePoint(d,x,y),Quaternion.LookRotation(dir*sign));
            }
        }
    }
}
