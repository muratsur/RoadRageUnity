using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace RoadRage.UnityRemake
{
    /// Pedestrians and cyclists on Park Avenue and both waterfront service roads.
    ///
    /// The corridor is fully dressed - flagstone sidewalk, trees in cast-iron grates,
    /// benches, bus shelters, cafe tables, parked cars - and had nobody standing on any
    /// of it, which is the difference between a film set and a street. This walks a fixed
    /// pool of people along the pavement around the player and recycles each one ahead
    /// once they are behind, so a crowd costs the same however long the run is.
    ///
    /// There is no navmesh and no physics: the pavement is a ribbon at a known lateral
    /// offset from the road centreline, so a pedestrian is a road distance plus an
    /// offset, exactly as a traffic car is. That also means none of them can be hit -
    /// the car's lateral range stops at the kerb.
    ///
    /// Nearby actors share the waterfront meshes and motion clips. The simple meshes remain a fallback.
    public sealed class StreetLife : MonoBehaviour
    {
        /// The bootstrap enables the pool in mapped Manhattan.
        public bool On;
        public bool District;

        /// Desktop only. The phone tier is failing Gate A already; thirty animated walkers
        /// are not what an unmeasured mobile build needs on top.
        private const int PoolSize = 30;
        private const float SpawnAhead = 175f;
        /// Near edge of the seed band. People well up the pavement are three pixels tall from
        /// the chase camera; the street only reads as inhabited if it starts just ahead of the
        /// bonnet, where somebody is sixty pixels rather than six.
        private const float SpawnNear = 9f;
        /// Recycled once this far behind the player: out of view, but not so early that a
        /// walker vanishing is visible.
        private const float SpawnBehind = 18f;
        private const float WalkBandNear = 3.15f;
        private const float WalkBandFar = 3.68f;
        private const float SidewalkHeight = .15f;
        private const float FootLift = 0.015f;
        private const float HipHeight = 0.86f;
        /// One walker in five stands still - at a shelter, a bench, a shop window.
        private const int IdleEvery = 5;

        private sealed class Walker
        {
            public Transform Root;
            public RoadRageBootstrap.IStreetFigure Figure;
            public float Accumulated;
            public int Slot;
            public Transform LegLeft;
            public Transform LegRight;
            public Transform LeftArm,RightArm;
            public float Distance;
            public float Lateral;
            public float Speed,Cruise,Pause;
            public float Phase;
            public float Yaw;
            public float Height;
            public int Direction;
            public bool Idle;
            public bool Waiting;
            public bool Riding;
            public int Side;
        }

        private static readonly Color[] CoatColours =
        {
            new Color(0.10f, 0.11f, 0.13f),   // black
            new Color(0.13f, 0.16f, 0.24f),   // navy
            new Color(0.26f, 0.24f, 0.21f),   // camel
            new Color(0.20f, 0.24f, 0.20f),   // olive
            new Color(0.34f, 0.13f, 0.14f),   // burgundy
            new Color(0.42f, 0.43f, 0.45f),   // grey
            new Color(0.52f, 0.30f, 0.12f),   // rust
        };

        private static readonly Color[] TrouserColours =
        {
            new Color(0.10f, 0.11f, 0.14f),   // dark denim
            new Color(0.06f, 0.06f, 0.07f),   // black
            new Color(0.22f, 0.21f, 0.20f),   // charcoal
            new Color(0.30f, 0.27f, 0.20f),   // khaki
        };

        private static readonly Color[] SkinColours =
        {
            new Color(0.72f, 0.55f, 0.42f),
            new Color(0.55f, 0.39f, 0.28f),
            new Color(0.38f, 0.26f, 0.19f),
            new Color(0.83f, 0.66f, 0.53f),
        };

        private readonly List<Walker> walkers = new();
        private readonly Walker[] crossing = new Walker[12];
        private readonly Walker[] cityPeople=new Walker[24];
        private readonly int[] cityFrame=new int[24];

        internal void CityPerson(int id,Vector3 position,Vector3 direction,bool walking)
        {
            if (!built || !On || direction.sqrMagnitude<.01f) return;
            var person=cityPeople[id] ?? (cityPeople[id]=NewWalker(PoolSize+crossing.Length+id));
            cityFrame[id]=Time.frameCount;
            if (!person.Root.gameObject.activeSelf) person.Root.gameObject.SetActive(true);
            var travel=Vector3.Distance(person.Root.position,position);
            person.Root.SetPositionAndRotation(position,Quaternion.LookRotation(direction));
            person.Idle=!walking;
            person.Speed=Time.deltaTime>0 && travel<.4f ? Mathf.Clamp(travel/Time.deltaTime,.55f,2f) : 1.35f;
            AnimateWalker(person,Time.deltaTime);
        }

        private Walker preview;
        internal bool Preview(Transform cam,bool zebra)
        {
            if(!visible) return false;
            if(preview==null || !preview.Root.gameObject.activeInHierarchy)
            {
                preview=null;
                float best=float.MaxValue;
                IReadOnlyList<Walker> candidates=zebra?(IReadOnlyList<Walker>)crossing:walkers;
                foreach(var w in candidates)
                {
                    if(w==null || w.Riding || !w.Root.gameObject.activeInHierarchy || (!zebra && (w.Side<0 || w.Idle))) continue;
                    float d=(w.Root.position-RoadPath.Center(lastPlayer)).sqrMagnitude;
                    if(d<best) {best=d;preview=w;}
                }
                if(preview==null) return false;
            }
            var target=preview.Root.position+Vector3.up*.98f;
            var f=RoadPath.Forward(lastPlayer);
            var r=RoadPath.Right(lastPlayer);
            var view=target-r*(zebra?3:1.05f)+f*(zebra?5:4)+Vector3.up*.84f;
            cam.SetPositionAndRotation(view,Quaternion.LookRotation(target-view));
            return true;
        }

        private void LateUpdate()
        {
            for(int i=0;i<cityPeople.Length;i++)
                if (cityPeople[i]!=null && cityFrame[i]!=Time.frameCount && cityPeople[i].Root.gameObject.activeSelf)
                    cityPeople[i].Root.gameObject.SetActive(false);
        }
        private Transform root;
        private Material[] coats;
        private Material[] trousers;
        private Material[] skins;
        private Mesh bodyMesh;
        private Mesh headMesh;
        private Mesh legMesh;
        private Mesh armMesh, hairMesh;
        private Mesh bike;
        private bool wasAvenue;
        private bool built;
        private bool visible;
        private float lastPlayer = float.NaN;

        internal bool InSideCrosswalk(float station,bool loop)
        {
            if (!On || !visible) return false;
            var centre = RoadPath.Center(station);
            var tangent = RoadPath.Forward(station);
            for (int i=8;i<crossing.Length;i++)
            {
                var w = crossing[i];
                if (w==null || w.Idle || !w.Root.gameObject.activeInHierarchy) continue;
                var delta = w.Root.position-centre;
                if (delta.sqrMagnitude<50*50 && Mathf.Abs(Vector3.Dot(delta,tangent))<(loop ? 6.5f : 11.5f))
                    return true;
            }
            foreach (var w in walkers)
            {
                if (loop && (w.Side<0 || w.Riding)) continue;
                if (w.Root.gameObject.activeInHierarchy &&
                    Mathf.Abs(w.Distance-station)<(loop ? 5.9f : 10.7f)) return true;
            }
            return false;
        }

        private void Update()
        {
            if (!On)
            {
                if (visible && root != null) root.gameObject.SetActive(false);
                visible = false;
                return;
            }
            if (Application.isMobilePlatform) return;

            Build();
            if (!built) return;
            if (!visible)
            {
                root.gameObject.SetActive(true);
                visible = true;
            }

            var player = TrafficCarController.PlayerDistance;
            var step = Time.deltaTime;
            // A biome switch or a -startkm jump moves the road distance by kilometres;
            // everyone is far behind then, so they are re-seeded rather than walked back.
            if (float.IsNaN(lastPlayer) || Mathf.Abs(player - lastPlayer) > 300f || wasAvenue!=RoadRageBootstrap.OnCityRun)
            {
                wasAvenue=RoadRageBootstrap.OnCityRun;
                foreach (var walker in walkers) Place(walker, player);
                if(wasAvenue) Debug.Log($"RR_CITY_WALKERS rigs={walkers.FindAll(w=>w.Figure!=null).Count} joggers={walkers.FindAll(w=>!w.Riding && w.Cruise>2).Count}");
            }
            lastPlayer = player;

            for (var i = 0; i < walkers.Count; i++)
            {
                var walker = walkers[i];
                if(RoadRageBootstrap.OnCityRun)
                {
                    if(walker.Distance<player-SpawnBehind || walker.Distance>player+SpawnAhead+40) Place(walker,player);
                    AvenueStep(walker,step);
                    Pose(walker,step);
                    continue;
                }
                walker.Waiting = !walker.Idle && RoadRageBootstrap.WaitAtSideStreet(walker.Distance,walker.Direction,
                    walker.Speed*step,walker.Speed,walker.Side<0 || walker.Riding);
                if (!walker.Idle && !walker.Waiting) walker.Distance += walker.Direction * walker.Speed * step;
                if (walker.Distance < player - SpawnBehind || walker.Distance > player + SpawnAhead + 40f)
                {
                    Place(walker, player);
                    walker.Waiting = false;
                    if (!walker.Idle) walker.Distance += walker.Direction * walker.Speed * step;
                }
                Pose(walker, step);
            }

            for (int i=0;i<crossing.Length;i++)
            {
                var person = crossing[i];
                if (!RoadRageBootstrap.CrossingWalker(player,i,out var point,out var facing,out var waiting))
                {
                    if (person != null) person.Root.gameObject.SetActive(false);
                    continue;
                }
                if (person == null) crossing[i] = person = NewWalker(PoolSize+i);
                bool resume=!person.Root.gameObject.activeSelf || (point-person.Root.position).sqrMagnitude>4;
                person.Root.gameObject.SetActive(true);
                var orientation=Quaternion.LookRotation(facing);
                if(waiting && !resume) orientation=Quaternion.RotateTowards(person.Root.rotation,orientation,step*275);
                person.Root.SetPositionAndRotation(point+Vector3.up*FootLift,orientation);
                person.Idle = waiting;
                person.Speed = i<8 ? 1.24f : RoadRageBootstrap.ServiceCrossingPace;
                AnimateWalker(person,step);
            }
        }

        /// Puts one walker ahead of the player, on the pavement, going either way.
        // Avenue pedestrians use two walking lines through the clear strip.
        // Queue at the ramp until the parallel signal changes, then clear the
        // crossing even if it changes again before reaching the opposite curb.
        private void AvenueStep(Walker w,float dt)
        {
            float gap=60-Mathf.Repeat(w.Distance,120);
            float ahead=gap*w.Direction;
            bool curb=ahead>=8.2f && ahead<10.3f;
            bool stop=curb && (TrafficCarController.SignalRed || TrafficCarController.SignalAmber);
            float speed=w.Cruise;
            float target=w.Riding?3.96f:w.Side*w.Direction>0?4.18f:4.92f;
            if(w.Idle)
            {
                w.Pause-=dt;
                if(w.Pause<=0) w.Idle=false;
                else target=4.97f;
            }
            if(stop) speed=Mathf.Min(speed,Mathf.Max(0,(ahead-8.55f)*2.8f));
            if(w.Idle) speed=0;
            for(int i=0;i<walkers.Count;i++)
            {
                var other=walkers[i];
                if(other==w || other.Side!=w.Side) continue;
                float delta=(other.Distance-w.Distance)*w.Direction;
                if(delta<-.65f || delta>4.8f) continue;
                if(other.Idle || other.Direction==w.Direction && other.Cruise<w.Cruise-.15f)
                {
                    if(!stop && Mathf.Abs(other.Lateral-target)<.65f)
                        target=other.Lateral>4.55f?4.08f:4.98f;
                }
                if(other.Direction!=w.Direction && w.Riding && !other.Riding && Mathf.Abs(other.Lateral-target)<.65f)
                    target=other.Lateral<4.52f?4.94f:3.96f;
                if(delta>0 && Mathf.Abs(other.Lateral-w.Lateral)<.62f && other.Direction==w.Direction)
                    speed=Mathf.Min(speed,Mathf.Max(0,(delta-(w.Riding?1.51f:.86f))*1.7f));
            }
            w.Lateral=Mathf.MoveTowards(w.Lateral,target,dt*1.05f);
            w.Speed=Mathf.MoveTowards(w.Speed,speed,dt*(speed<w.Speed?5:2.4f));
            if(stop) w.Speed=Mathf.Min(w.Speed,Mathf.Max(0,ahead-8.43f)/Mathf.Max(.001f,dt));
            w.Waiting=w.Speed<.04f;
            if(!w.Waiting) w.Distance+=w.Direction*w.Speed*dt;
            float turn=w.Idle?54:w.Waiting?-32:2*Mathf.Sin(Time.time*1.3f+w.Phase);
            w.Yaw=Mathf.MoveTowardsAngle(w.Yaw,w.Riding?0:w.Side*w.Direction*turn,dt*90);
        }

        private void Place(Walker walker, float player)
        {
            // Squared random keeps the far pavement populated while weighting the pool toward
            // the stretch the player is about to drive past.
            var t = Random.value * Random.value;
            walker.Distance = player + Mathf.Lerp(SpawnNear, SpawnAhead, t);
            for(int attempt=0;attempt<8;attempt++)
            {
                walker.Distance = RoadRageBootstrap.SidewalkSpawn(walker.Distance,walker.Side<0 || walker.Riding);
                bool clear=true;
                foreach(var other in walkers)
                    if(other!=walker && other.Side==walker.Side && Mathf.Abs(other.Distance-walker.Distance)<2.3f)
                    { clear=false; break; }
                if(clear) break;
                walker.Distance+=3.1f;
            }
            walker.Lateral = District ? (walker.Riding ? 3.48f : Random.Range(4.06f,4.67f))
                : walker.Riding ? .43f : Random.Range(WalkBandNear, WalkBandFar);
            walker.Direction = walker.Riding ? walker.Side : Random.value < 0.5f ? 1 : -1;
            walker.Speed = walker.Riding ? 5.2f : Random.Range(1.05f, 1.65f);
            walker.Phase = Random.Range(0f, Mathf.PI * 2f);
            walker.Yaw = walker.Riding ? 0 : Random.Range(-3f, 3f);
            walker.Height = Random.Range(0.94f, 1.06f);
            walker.Idle = !walker.Riding && Random.Range(0, IdleEvery) == 0 &&
                RoadRageBootstrap.PavementHeight(walker.Distance,SidewalkHeight)>=SidewalkHeight;
            walker.Cruise=walker.Speed;
            walker.Pause=3.2f+walker.Phase;
            if(RoadRageBootstrap.OnCityRun)
            {
                if(!walker.Riding && walker.Slot%9==4)
                {
                    walker.Idle=false;
                    walker.Cruise=2.52f+walker.Phase*.072f;
                }
                walker.Lateral=walker.Riding?3.92f:walker.Side*walker.Direction>0?4.14f:4.94f;
                walker.Speed=walker.Idle?0:walker.Cruise;
            }
            walker.Root.localScale = new Vector3(walker.Height, walker.Height, walker.Height);
        }

        private static void Pose(Walker walker, float step)
        {
            var d = walker.Distance;
            Vector3 position;
            bool visible;
            if (RoadRageBootstrap.ServiceAt(d))
            {
                visible = RoadRageBootstrap.ServiceWalk(d, walker.Side < 0 || walker.Riding,
                    walker.Riding ? 0 : walker.Lateral - 3.4f, walker.Idle, out position);
                position.y += FootLift;
            }
            else
            {
                var lateral = walker.Side*(RoadPath.HalfWidthAt(d) + walker.Lateral);
                position = RoadPath.Point(d, lateral, RoadRageBootstrap.PavementHeight(d,SidewalkHeight) + FootLift);
                visible = !RoadPath.Covered(d, 10f) && !(walker.Side>0 && RoadRageBootstrap.InExitGrid(d));
            }

            // Facing: a walker going the other way looks back down the road. Idle ones keep
            // the direction they were given and turn a little to the shopfront.
            var facing = RoadPath.Forward(d) * walker.Direction;
            // No pavement beside a tunnel: the walker is put away until it is out again.
            walker.Root.gameObject.SetActive(visible);
            walker.Root.position = position;
            walker.Root.rotation = Quaternion.LookRotation(facing, Vector3.up)
                * Quaternion.Euler(0f, walker.Yaw, 0f);

            if(visible) AnimateWalker(walker,step);
        }

        private static void AnimateWalker(Walker walker,float step)
        {
            if(walker.Figure!=null)
            {
                walker.Accumulated+=step;
                // Only throttle the skeleton. Crossing tests always see the current root.
                var cam=Camera.main;
                if(cam && (walker.Root.position-cam.transform.position).sqrMagnitude>70*70 &&
                    (Time.frameCount+walker.Slot)%3!=0 && walker.Accumulated<.08f) return;
                float dt=walker.Accumulated;
                walker.Accumulated=0;
                float pace=walker.Idle || walker.Waiting ? 0 : walker.Speed/walker.Root.localScale.y;
                if(walker.Riding) walker.Phase+=pace*dt*1.1f;
                if(RoadRageBootstrap.OnCityRun && !walker.Riding)
                {
                    float near=Mathf.Clamp01(1-Mathf.Abs(walker.Distance-TrafficCarController.PlayerDistance-6)/16);
                    float glance=walker.Side*walker.Direction*(walker.Waiting?-24:walker.Idle?17:-near*26);
                    walker.Figure.StreetStep(dt,pace,glance);
                }
                else walker.Figure.Step(dt,pace,walker.Riding,walker.Phase);
                return;
            }
            if (walker.Idle || walker.Waiting)
            {
                walker.LeftArm.localRotation=walker.RightArm.localRotation=Quaternion.identity;
                walker.LegLeft.localRotation = Quaternion.Euler(0f, 0f, 3f);
                walker.LegRight.localRotation = Quaternion.Euler(0f, 0f, -3f);
                return;
            }

            // Two steps per stride; the body rises on each one, which is what stops a
            // walker reading as a sliding statue.
            walker.Phase += walker.Speed * step * (walker.Riding ? 1.28f : 3.6f);
            if (walker.Riding)
            {
                var cycle=Mathf.Sin(walker.Phase)*20f;
                walker.LegLeft.localRotation=Quaternion.Euler(-17+cycle,0,0);
                walker.LegRight.localRotation=Quaternion.Euler(-17-cycle,0,0);
                return;
            }
            var swing = Mathf.Sin(walker.Phase) * 26f;
            walker.LegLeft.localRotation = Quaternion.Euler(swing, 0f, 0f);
            walker.LegRight.localRotation = Quaternion.Euler(-swing, 0f, 0f);
            walker.LeftArm.localRotation=Quaternion.Euler(-swing*.69f,0,-6);
            walker.RightArm.localRotation=Quaternion.Euler(swing*.69f,0,6);
            walker.Root.position += Vector3.up * Mathf.Abs(Mathf.Cos(walker.Phase)) * 0.022f;
        }

        private void Build()
        {
            if (built) return;
            var lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            if (lit == null) return;
            coats = Materials(lit, "Pedestrian Coat", CoatColours, 0f, 0.12f);
            trousers = Materials(lit, "Pedestrian Trousers", TrouserColours, 0f, 0.1f);
            skins = Materials(lit, "Pedestrian Skin", SkinColours, 0f, 0.25f);

            bodyMesh=Profile("Coat",(.79f,.19f,.14f,0),(.98f,.17f,.12f,0),(1.32f,.21f,.14f,0),
                (1.4f,.2f,.12f,0),(1.46f,.09f,.09f,0));
            headMesh=Profile("Head",(1.43f,.06f,.065f,0),(1.51f,.071f,.09f,.024f),
                (1.62f,.098f,.12f,.01f),(1.72f,.075f,.085f,0));
            hairMesh=Profile("Hair",(1.61f,.097f,.099f,-.027f),(1.68f,.111f,.135f,0),
                (1.74f,.088f,.104f,0),(1.77f,.001f,.001f,0));
            armMesh=Profile("Sleeve",(-.61f,.048f,.052f,.072f),(-.31f,.059f,.067f,0),
                (-.02f,.073f,.085f,0),(.046f,.02f,.03f,0));
            legMesh=Profile("Trousers",(-.86f,.067f,.125f,.04f),(-.79f,.064f,.089f,.013f),
                (-.44f,.071f,.081f,0),(-.14f,.091f,.106f,0),(.04f,.083f,.097f,0));

            root = new GameObject("Manhattan Street Life").transform;
            bike = BikeMesh();
            root.SetParent(transform, false);
            for (var i = 0; i < PoolSize; i++) walkers.Add(NewWalker(i));
            built = true;
        }

        private Walker NewWalker(int index)
        {
            var walker = new Walker { Riding=index<3, Side=index%2==0 ? 1 : -1 };
            walker.Root = new GameObject($"Pedestrian {index}").transform;
            walker.Root.SetParent(root, false);
            walker.Slot=index;
            walker.Figure=RoadRageBootstrap.CreateStreetFigure(index,walker.Root,coats[0],walker.Riding);
            if(walker.Figure!=null)
            {
                if(walker.Riding) Part(walker.Root,bike,trousers[0],Vector3.zero,"Bicycle",ShadowCastingMode.On);
                return walker;
            }

            var torso=new GameObject("Torso").transform;
            torso.SetParent(walker.Root,false);
            var coat=coats[index%coats.Length];
            Part(torso, bodyMesh, coat, Vector3.zero,
                "Coat", ShadowCastingMode.On);
            Part(torso, headMesh, skins[(index * 3) % skins.Length], Vector3.zero,
                "Head", ShadowCastingMode.On);
            Part(torso,hairMesh,trousers[index%trousers.Length],Vector3.zero,"Hair",ShadowCastingMode.Off);
            walker.LeftArm=Part(torso,armMesh,coat,new Vector3(-.207f,1.36f,0),"Left arm",ShadowCastingMode.Off).transform;
            walker.RightArm=Part(torso,armMesh,coat,new Vector3(.207f,1.36f,0),"Right arm",ShadowCastingMode.Off).transform;
            walker.LegLeft = Part(walker.Root, legMesh, trousers[(index * 5) % trousers.Length],
                new Vector3(-0.10f, HipHeight, 0f), "Leg Left", ShadowCastingMode.Off).transform;
            walker.LegRight = Part(walker.Root, legMesh, trousers[(index * 5 + 2) % trousers.Length],
                new Vector3(0.10f, HipHeight, 0f), "Leg Right", ShadowCastingMode.Off).transform;
            if(walker.Riding)
            {
                torso.localRotation=Quaternion.Euler(24,0,0);
                torso.localPosition=new Vector3(0,.86f,-.1f)-torso.localRotation*Vector3.up*.86f;
                walker.LeftArm.localRotation=walker.RightArm.localRotation=Quaternion.Euler(-59,0,0);
                Part(walker.Root,bike,trousers[0],Vector3.zero,"Bicycle",ShadowCastingMode.On);
                walker.LegLeft.localScale=walker.LegRight.localScale=new Vector3(.83f,.68f,.82f);
                walker.LegLeft.localPosition=new Vector3(-.14f,.86f,0);
                walker.LegRight.localPosition=new Vector3(.14f,.86f,0);
            }
            return walker;
        }

        private static Mesh BikeMesh()
        {
            var parts=new List<CombineInstance>();
            void Tube(Vector3 a,Vector3 b,float diameter)
            {
                parts.Add(new CombineInstance { mesh=CubeMesh(), transform=Matrix4x4.TRS((a+b)*.5f,
                    Quaternion.FromToRotation(Vector3.up,b-a),new Vector3(diameter,(b-a).magnitude,diameter)) });
            }
            var crank=new Vector3(0,.35f,0);
            var seat=new Vector3(0,.91f,-.205f);
            var stem=new Vector3(0,.82f,.38f);
            foreach(int side in new[]{-1,1})
            {
                var hub=new Vector3(0,.35f,side*.56f);
                Vector3 Rim(int j)=>hub+Quaternion.Euler(j*15f,0,0)*Vector3.up*.32f;
                for(int i=0;i<24;i++)
                {
                    Tube(Rim(i),Rim(i+1),.052f);
                    if(i%3==0)Tube(hub,Rim(i),.009f);
                }
                Tube(hub,side<0?seat:stem,.044f);
                if(side<0)Tube(hub,crank,.04f);
            }
            Tube(seat-Vector3.forward*.107f,seat+Vector3.forward*.107f,.099f);
            Tube(crank,seat,.05f);
            Tube(stem,seat,.04f);
            Tube(stem,crank,.05f);
            Tube(stem,stem+Vector3.up*.22f,.04f);
            Tube(stem+new Vector3(-.30f,.22f,0),stem+new Vector3(.30f,.22f,0),.045f);
            var mesh=new Mesh{name="Park bicycle"};
            mesh.CombineMeshes(parts.ToArray());
            return mesh;
        }

        private static Renderer Part(Transform parent, Mesh mesh, Material material,
            Vector3 localPosition, string name, ShadowCastingMode shadows)
        {
            var part = new GameObject(name);
            part.transform.SetParent(parent, false);
            part.transform.localPosition = localPosition;
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = part.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = shadows;
            renderer.receiveShadows = false;
            return renderer;
        }

        private static Material[] Materials(Shader shader, string name, Color[] colours,
            float metallic, float smoothness)
        {
            var made = new Material[colours.Length];
            for (var i = 0; i < colours.Length; i++)
            {
                var material = new Material(shader) { name = $"{name} {i}" };
                material.color = colours[i];
                if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", colours[i]);
                material.SetFloat("_Metallic", metallic);
                material.SetFloat("_Smoothness", smoothness);
                made[i] = material;
            }
            return made;
        }

        private static Mesh Profile(string name,params (float y,float width,float depth,float z)[] rings)
        {
            const int sides=10;
            var vertices=new Vector3[sides*rings.Length];
            var indices=new List<int>();
            for(int i=0;i<rings.Length;i++)
            for(int j=0;j<sides;j++)
            {
                var r=rings[i];
                float a=j*2*Mathf.PI/sides;
                int k=i*sides+j, next=i*sides+(j+1)%sides;
                vertices[k]=new Vector3(r.width*Mathf.Cos(a),r.y,r.z+r.depth*Mathf.Sin(a));
                if(i>0) indices.AddRange(new[]{k-sides,k,next,next,next-sides,k-sides});
            }
            var mesh=new Mesh{name=name,vertices=vertices,triangles=indices.ToArray()};
            mesh.RecalculateNormals();
            return mesh;
        }

        private static Mesh cube;

        private static Mesh CubeMesh()
        {
            if (cube != null) return cube;
            var temporary = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube = temporary.GetComponent<MeshFilter>().sharedMesh;
            // The mesh is a built-in asset and outlives the object that carried it.
            DestroyImmediate(temporary);
            return cube;
        }
    }
}
