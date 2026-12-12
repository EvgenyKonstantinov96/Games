using System.Collections.Generic;
using UnityEngine;

namespace ZombieSurvivalRun
{
    public enum BonusKind { DoubleDamage, RapidFire, Shield, Heal, Magnet, Turret }

    // Keep an authored visual with its key: pooled gates retain the correct
    // label and material, and obstacles retain their measured solid bounds.
    sealed class ZSRRunPool<T> where T : Component
    {
        readonly Stack<T>[] available;
        readonly int capacityPerKey;
        internal readonly List<T> Active = new();

        internal ZSRRunPool(int keys, int capacityPerKey)
        {
            available = new Stack<T>[keys];
            this.capacityPerKey = capacityPerKey;
        }

        internal T Rent(int key, Transform parent, string name)
        {
            var cache = available[key];
            T item = null;
            while (item == null && cache != null && cache.Count > 0) item = cache.Pop();
            if (item == null)
            {
                var obj = new GameObject(name);
                obj.transform.SetParent(parent, false);
                obj.SetActive(false);
                item = obj.AddComponent<T>();
            }
            Active.Add(item);
            return item;
        }

        internal void Return(T item, int key)
        {
            bool tracked = Active.Remove(item);
            if (item == null) return;
            if (!tracked)
            {
                // The visual gallery can build preview props directly. Keep
                // their original lifetime without adding them to a run pool.
                if (item.gameObject.activeSelf)
                {
                    item.gameObject.SetActive(false);
                    Object.Destroy(item.gameObject);
                }
                return;
            }
            item.gameObject.SetActive(false);
            var cache = available[key] ??= new Stack<T>(capacityPerKey);
            if (cache.Count < capacityPerKey) cache.Push(item);
            else Object.Destroy(item.gameObject);
        }
    }

    public sealed class ZSRRoadChunk : MonoBehaviour
    {
        const float Length = 46f;
        const float DeckWidth = 9.7f;
        const float RailX = 4.98f;
        int chapter;
        Vector3 origin;
        ParticleSystem[] landmarkEffects;

        public void Build(int index, int sourceLevel)
        {
            var plan = new ZSRLevelPlan(sourceLevel);
            var district = ZSRParallaxCity.DistrictSeed(plan.Sector);
            chapter = plan.Environment;
            origin = new Vector3(0, 0, Length * (index - .5f));
            transform.position = origin;
            ZSRTrackArt.PlaceRoadDeck(transform, DeckWidth, Length);
            ZSRTrackArt.PlaceShoulderGlows(transform, Length, RailX, ZSRCampaignStyle.For(chapter).Accent);
            for (int side = -1; side <= 1; side += 2)
            {
                ZSRVisuals.Box("cast concrete curb", transform, new Vector3(side * RailX, .055f, 0),
                    new Vector3(.27f, .11f, Length), ZSRVisuals.Concrete);
                ZSRVisuals.MeshPart("track_guardrail", "Weathered double bridge rail", transform,
                    new Vector3(side * RailX, 0, 0), Vector3.one, ZSRTrackArt.FixtureSurface(chapter));
                for (int b = 0; b < 2; b++) BuildBuilding(side, index, b, district);
                BuildLamp(side, side < 0 ? -10f : 12f);
            }

            // Distant skyline is authored once as a separately scrolling parallax layer.
            BuildSurfaceDetails(index, district);
            BuildStreetSetDressing();
            ZSRTrackArt.PlaceChapterLandmark(transform, chapter, index, plan.IsBoss);
            ZSRCityArchitecture.PlaceWatchtower(transform, chapter, index);
            landmarkEffects = GetComponentsInChildren<ParticleSystem>(true);
        }

        internal void ResetLayout()
        {
            transform.position = origin;
            foreach (var effect in landmarkEffects)
            {
                effect.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                effect.Play(false);
            }
        }

        void BuildBuilding(int side, int segment, int row, ZSRLevelPlan district)
        {
            int slot = segment * 4 + (side > 0 ? 2 : 0) + row;
            int variant = (int)(district.Roll(24, slot) * 8f);
            int profile = (variant / 2 + chapter) % 4;
            float h = (row == 0 ? 8f : 13f) + district.Roll(25, slot) * 10f + chapter * 1.6f;
            float width = (row == 0 ? 5.8f : 7.4f) + district.Roll(26, slot) * 1.6f;
            float depth = row == 0 ? 5.75f : 6.85f;
            float x = side * (row == 0 ? 9.9f : 13.35f);
            float z = (row == 0 ? -12.5f : 12.6f) + side * 2.45f + (district.Roll(27, slot) - .5f) * 3f;
            var root = ZSRVisuals.Pivot("Street-facing city block", transform, new Vector3(x, 0, z));
            if (ZSRPolyforkWorld.TryBuilding(root, variant, width, h))
            {
                DecorateImportedBuilding(root, side, variant);
                return;
            }

            ZSRCityArchitecture.Place(root, chapter, profile, variant % 2,
                Vector3.zero, new Vector3(width, h, depth));
        }

        /// <summary>Art-pass for GLB buildings: variation in street-level storytelling,
        /// instead of identical unmodified brownstone copies on every segment.</summary>
        void DecorateImportedBuilding(Transform root, int side, int index)
        {
            Material metal=ZSRVisuals.MetalWorn;
            Material dark=ZSRVisuals.Gunmetal;
            // Keep details around the pavement even when Polyfork model dimensions vary.
            ZSRVisuals.Box("collapsed street-side concrete",root,
                new Vector3(side*.70f,.12f,-1.65f),new Vector3(1.9f,.25f,.70f),
                ZSRVisuals.ConcreteDeluxe,new Vector3(0,10+index*17,0));
            for(int n=0;n<3;n++)
                ZSRVisuals.Box("broken masonry",root,
                    new Vector3(-1.1f+n*.42f,.15f,-2.10f+(n%2)*.39f),
                    new Vector3(.42f,.29f,.36f),ZSRVisuals.ConcreteDark,
                    new Vector3(n*15,12+n*18,n*11));
            if (index%2==0)
            {
                // Asymmetric temporary evacuation signage and pipes, kept off the road.
                ZSRVisuals.Box("evacuation notice bracket",root,new Vector3(0,3.75f,-2.25f),
                    new Vector3(1.15f,.12f,.10f),metal);
                ZSRVisuals.Box("faded emergency strip",root,new Vector3(0,3.62f,-2.32f),
                    new Vector3(1.08f,.36f,.045f),chapter==2?ZSRVisuals.BlueGlow:ZSRVisuals.OrangeGlow);
                ZSRVisuals.Box("exposed service pipe",root,new Vector3(-2.2f,2.2f,-2.02f),
                    new Vector3(.11f,4.1f,.11f),dark);
            }
            else
            {
                var crate=ZSRVisuals.Pivot("abandoned maintenance crates",root,new Vector3(.76f,0f,-2.15f));
                ZSRVisuals.Box("cracked supply crate",crate,new Vector3(0,.45f,0),
                    new Vector3(.82f,.90f,.80f),dark,new Vector3(0,index*21,0));
                ZSRVisuals.Box("danger stripe",crate,new Vector3(0,.75f,-.43f),
                    new Vector3(.77f,.09f,.025f),ZSRVisuals.Yellow);
            }
        }

        void BuildSurfaceDetails(int segment, ZSRLevelPlan district)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                for (int i = 0; i < 2; i++)
                {
                    int slot = segment * 4 + (side > 0 ? 2 : 0) + i;
                    float z = -17f + i * 25f + side * 2.2f + (district.Roll(28, slot) - .5f) * 2.4f;
                    ZSRVisuals.MeshPart("lux_rubble", "Broken shoulder masonry", transform,
                        new Vector3(side * (5.95f + i * .42f), 0, z), new Vector3(.33f, .25f, .34f),
                        ZSRVisuals.ConcreteDeluxe, new Vector3(0, side * (18f + i * 47f), 0));
                    ZSRVisuals.MeshPart("barrier_shell", "Abandoned shoulder barrier", transform,
                        new Vector3(side * 6.38f, .32f, z + 1.48f), new Vector3(.60f, .60f, .72f),
                        ZSRVisuals.ConcreteDark, new Vector3(0, side * 23f, 0));
                }
            }
        }
        void BuildStreetSetDressing()
        {
            // Roadside-only props: strictly outside playable lanes, zero gameplay collision.
            for(int side=-1;side<=1;side+=2)
            {
                float z=side<0 ? -8.5f : 13f;
                var area=ZSRVisuals.Pivot("crash debris scene",transform,
                    new Vector3(side*7.90f,0f,z));
                ZSRVisuals.MeshPart("track_maintenance", "Abandoned maintenance cases", area,
                    Vector3.zero, Vector3.one, ZSRTrackArt.Surface, new Vector3(0,side*11f,0));

            }
        }

        void BuildLamp(int side, float z)
        {
            ZSRVisuals.MeshPart("track_streetlamp","Weathered street fixture",transform,
                new Vector3(side*6.37f,0,z),Vector3.one,ZSRTrackArt.FixtureSurface(chapter),
                new Vector3(0,side<0?180f:0f,0));
        }

        public void Tick(float travel)
        {
            transform.position += Vector3.back * travel;
            if (transform.position.z < -Length * 1.5f) transform.position += Vector3.forward * (Length * 4f);
        }
    }

    public sealed class ZSRPickup : MonoBehaviour
    {
        public int Value = 25;
        const float TokenScale = .68f;
        const float TokenVisualOffsetY = -.24f;
        float courseZ;
        ZSRDepthMap depthMap;
        static Material brass;
        Transform token;
        float previousHeroX, phase, flightTime, flightDuration, pocketOffset;
        Vector3 launch;
        bool claimed;

        public void Build(float x, float z, int value)
        {
            Value = value;
            var game = ZSRGame.Instance;
            courseZ = z;
            depthMap = ZSRDepthMap.Surface(game != null ? game.Plan.Speed : 11.7f, 2.2f, .62f);
            transform.position = new Vector3(x, .97f, depthMap.ToMeters(z));
            previousHeroX = game != null && game.Hero != null ? game.Hero.PositionX : 0f;
            phase = z * .29f + x;
            claimed = false;
            flightTime = 0f;
            if (token != null)
            {
                token.localPosition = Vector3.up * TokenVisualOffsetY;
                token.localRotation = Quaternion.identity;
                token.localScale = Vector3.one * TokenScale;
                return;
            }
            if (brass == null)
            {
                brass = ZSRVisuals.MatWithTexture(Color.white, "ProductionArt/SalvageToken", .75f);
                if (brass.HasProperty("_Metallic")) brass.SetFloat("_Metallic", .56f);
                if (brass.HasProperty("_BumpScale")) brass.SetFloat("_BumpScale", .69f);
                if (brass.HasProperty("_EmissionColor"))
                {
                    brass.EnableKeyword("_EMISSION");
                    // Keep the die and rim legible even in the shadow of a bridge.
                    // Reuse the stamped albedo rather than filling the face with flat light.
                    bool stamped = brass.HasProperty("_EmissionMap") && brass.mainTexture != null;
                    if (stamped) brass.SetTexture("_EmissionMap", brass.mainTexture);
                    brass.SetColor("_EmissionColor", stamped
                        ? new Color(.84f, .72f, .34f)
                        : new Color(.49f, .28f, .05f));
                }
            }
            token = ZSRVisuals.MeshPart("salvage_token", "Stamped brass supply token", transform,
                Vector3.up * TokenVisualOffsetY, Vector3.one * TokenScale, brass).transform;
            var renderer = token.GetComponent<MeshRenderer>();
            if (renderer != null)
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        void LateUpdate()
        {
            var game = ZSRGame.Instance;
            if (game == null || !game.IsRunning || token == null) return;
            float dt = game.FrameStep;
            if (claimed)
            {
                flightTime += dt;
                float t = Mathf.Clamp01(flightTime / flightDuration);
                Vector3 pocket = game.Hero.VisualFeet + new Vector3(pocketOffset, .89f, .10f);
                transform.position = Vector3.Lerp(launch, pocket, t * (.35f + .65f * t)) +
                    Vector3.up * (.72f * t * (1f - t));
                token.localScale = Vector3.one * (TokenScale * (1f - .84f * t));
                if (t >= 1f) game.RecyclePickup(this);
                return;
            }

            // Only the collected token follows the displayed body. The pickup
            // test stays on the same gameplay path as obstacles and gates.
            Vector3 hero = game.Hero.transform.position;
            Vector3 from = transform.position;
            float previousZ = courseZ;
            courseZ -= game.RunSpeed * dt;
            Vector3 to = new Vector3(from.x, from.y, depthMap.ToMeters(courseZ));
            transform.position = to;
            float beat = game.Elapsed * 3.6f + phase;
            token.localPosition = Vector3.up * (TokenVisualOffsetY + .052f * Mathf.Sin(beat));
            token.localRotation = Quaternion.Euler(9f * Mathf.Sin(beat), 35f * Mathf.Sin(beat * .72f), -7f);
            float reach = game.MagnetActive ? ZSRGame.MagnetRadius : 1.1f;
            if (ZSRPickupContact.CoinTime(from.x - previousHeroX, to.x - hero.x, previousZ, courseZ,
                    reach, out float arrival))
            {
                claimed = true;
                launch = Vector3.Lerp(from, to, arrival) + token.localPosition;
                token.localPosition = Vector3.zero;
                transform.position = launch;
                pocketOffset = launch.x < Mathf.Lerp(previousHeroX, hero.x, arrival) ? -.25f : .25f;
                flightDuration = game.MagnetActive ? .27f : .14f;
                game.CollectCoin(Value, launch);
            }
            else if (to.z < hero.z - 5f) game.RecyclePickup(this);
            previousHeroX = hero.x;
        }
    }

    /// <summary>One choice per pair, determined at the actual crossing of the veil.</summary>
    public sealed class ZSRBonusGate : MonoBehaviour
    {
        public BonusKind Kind;
        public ZSRBonusGate Sister;
        internal float CourseZ { get; private set; }
        ZSRDepthMap depthMap;
        [SerializeField] ZSRVeilGateView view;
        float previousHeroX;
        bool resolved;

        internal Vector2 SceneDepthBounds => new Vector2(transform.position.z - .35f, transform.position.z + .35f);

        internal void MoveToCourseDepth(float z)
        {
            CourseZ = z;
            var position = transform.position;
            position.z = depthMap.ToMeters(z);
            transform.position = position;
        }

        public void Build(BonusKind kind, float x, float z)
        {
            Kind = kind;
            var game = ZSRGame.Instance;
            CourseZ = z;
            depthMap = ZSRDepthMap.Surface(game != null ? game.Plan.Speed : 11.7f);
            transform.position = new Vector3(x, 0f, depthMap.ToMeters(z));
            previousHeroX = game != null && game.Hero != null ? game.Hero.PositionX : 0f;
            resolved = false;
            if (view == null) view = ZSRVeilGateView.Build(transform, kind);
            else view.ResetPassage();
        }

        void LateUpdate()
        {
            var game = ZSRGame.Instance;
            if (game == null || !game.IsRunning || view == null) return;
            float previousZ = CourseZ;
            MoveToCourseDepth(CourseZ - game.RunSpeed * game.FrameStep);
            float gateX = transform.position.x;
            Vector3 hero = game.Hero.transform.position;
            float distance = transform.position.z - hero.z;
            if (!resolved && ZSRPickupContact.CrossedPlane(previousZ, CourseZ,
                    previousHeroX - gateX, hero.x - gateX, out float hitX))
            {
                bool crossed = ZSRPickupContact.InsideVeil(hitX);
                Resolve(crossed, hitX);
                if (crossed)
                {
                    if (Sister != null) Sister.Resolve(false, 0f);
                    game.ApplyBonus(Kind);
                }
            }
            view.Tick(game.Elapsed, distance, hero.x - gateX);
            previousHeroX = hero.x;
            if (distance < -7f) game.RecycleGate(this);
        }

        void Resolve(bool crossed, float hitX)
        {
            if (resolved) return;
            resolved = true;
            view.Resolve(crossed, hitX);
        }
    }

    public sealed class ZSRObstacle : MonoBehaviour
    {
        bool damaged;
        internal int ArtKind { get; private set; }
        bool built;
        ParticleSystem[] wreckEmitters;
        internal float CourseZ { get; private set; }
        ZSRDepthMap depthMap;
        float approachHalfWidth, frontReach, backReach;
        ZSRHazardFootprint footprint;
        float solidBaseY, solidRoofY;
        MeshRenderer approachMarker;
        MaterialPropertyBlock markerTint;
        const float RunnerHalfDepth = .20f;
        internal Vector2 SceneDepthBounds => new Vector2(transform.position.z - frontReach + RunnerHalfDepth,
            transform.position.z + backReach - RunnerHalfDepth);

        internal bool TraceShot(Vector3 from, Vector3 to, out float fraction)
        {
            Vector3 center = transform.position;
            return footprint.Shot(from - center, to - center, solidBaseY, solidRoofY, out fraction);
        }

        internal void MoveToCourseDepth(float z)
        {
            CourseZ = z;
            var position = transform.position;
            position.z = depthMap.ToMeters(z);
            transform.position = position;
        }

        /// <summary>Four clear obstacle silhouettes: wreck, barricade, spikes and rubble.</summary>
        public void Build(float x, float z, int chapter, int forcedKind = -1)
        {
            damaged = false;
            if (built)
            {
                PlaceAt(x, z);
                if (approachMarker != null) approachMarker.enabled = false;
                return;
            }
            CourseZ = z;
            transform.position = new Vector3(x, 0f, 0f);
            float yaw=Random.Range(-12f,12f);
            var root=ZSRVisuals.Pivot("obstacle detailed 3D prop",transform,Vector3.zero);
            root.localEulerAngles=new Vector3(0,yaw,0);
            int kind = forcedKind >= 0 ? Mathf.Clamp(forcedKind, 0, 3) : Random.Range(0, 4);
            ArtKind = kind;
            float fallbackHalfWidth = kind == 0 ? 1.42f : kind == 1 ? 1.58f : kind == 2 ? 1.54f : 1.61f;
            root.localScale = Vector3.one * (kind == 0 ? 1.14f : kind == 1 ? 1.18f : kind == 2 ? 1.13f : 1.19f);
            bool imported = ZSRPolyforkWorld.TryObstacle(root, kind);
            if (!imported)
            {
                string model = kind switch
                {
                    0 => "track_wreck",
                    1 => "track_barrier",
                    2 => "track_spikes",
                    _ => "track_rubble"
                };
                ZSRVisuals.MeshPart(model, "Weathered road hazard", root, Vector3.zero, Vector3.one,
                    ZSRTrackArt.Surface);
            }

            // Sample the yawed solid model before adding fire, work lights and the approach marker.
            // Keep its depth in scene metres; bring the actual front face to the runner at the
            // original course contact time rather than shortening the wreck or stretching a collider.
            bool measured = false;
            var localSolid = new Bounds();
            float front = 0f, back = 0f;
            float markerHalfWidth = 0f;
            var inverseYaw = Quaternion.Inverse(root.rotation);
            foreach (var shape in root.GetComponentsInChildren<Renderer>(true))
            {
                if (shape is ParticleSystemRenderer || !shape.enabled) continue;
                var bounds = shape.localBounds;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 corner = bounds.center + Vector3.Scale(bounds.extents,
                        new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));
                    Vector3 offset = shape.transform.TransformPoint(corner) - transform.position;
                    Vector3 local = inverseYaw * offset;
                    if (!measured) { localSolid = new Bounds(local, Vector3.zero); measured = true; }
                    else localSolid.Encapsulate(local);
                    front = Mathf.Max(front, -offset.z);
                    back = Mathf.Max(back, offset.z);
                    markerHalfWidth = Mathf.Max(markerHalfWidth, Mathf.Abs(offset.x));
                }
            }
            if (!measured)
            {
                localSolid = new Bounds(Vector3.zero, new Vector3(fallbackHalfWidth * 2f, 1f, 2.9f));
                front = back = 1.45f;
                markerHalfWidth = fallbackHalfWidth;
            }
            approachHalfWidth = markerHalfWidth;
            frontReach = front + RunnerHalfDepth;
            backReach = back + RunnerHalfDepth;
            footprint = new ZSRHazardFootprint(yaw * Mathf.Deg2Rad, localSolid.min.x, localSolid.max.x,
                localSolid.min.z, localSolid.max.z);
            solidBaseY = localSolid.min.y;
            solidRoofY = localSolid.max.y;
            PlaceAt(x, z);

            if (kind == 0)
            {
                ZSRVisuals.WreckFire(root, new Vector3(.28f, 1.04f, -.83f));
                wreckEmitters = root.GetComponentsInChildren<ParticleSystem>(true);
            }
            else if (kind == 1)
            {
                // Recessed amber markers distinguish the upper edges of the concrete.
                float height = imported ? 1.05f : 1.60f;
                for (int side = -1; side <= 1; side += 2)
                {
                    float xMarker = side * .63f;
                    ZSRVisuals.Box("Work-light housing", root, new Vector3(xMarker, height, -.18f),
                        new Vector3(.23f, .12f, .15f), ZSRVisuals.Gunmetal);
                    ZSRVisuals.Box("Work-light lens", root, new Vector3(xMarker, height + .009f, -.264f),
                        new Vector3(.166f, .060f, .023f), ZSRVisuals.OrangeGlow);
                }
            }
            else if (kind == 2)
            {
                for (int side = -1; side <= 1; side += 2)
                    ZSRVisuals.Box("Trap approach reflector", root, new Vector3(side * 1.03f, .106f, -1.143f),
                        new Vector3(.28f, .041f, .018f), ZSRVisuals.OrangeGlow);
            }
            approachMarker = ZSRTrackArt.PlaceHazardMark(transform, markerHalfWidth, front);
            if (approachMarker != null)
            {
                markerTint = new MaterialPropertyBlock();
                approachMarker.enabled = false;
            }
            built = true;
        }

        void PlaceAt(float x, float z)
        {
            CourseZ = z;
            var game = ZSRGame.Instance;
            depthMap = ZSRDepthMap.Surface(game != null ? game.Plan.Speed : 11.7f, 1.65f, frontReach);
            transform.position = new Vector3(x, 0f, depthMap.ToMeters(z));
        }

        void OnEnable()
        {
            if (wreckEmitters == null) return;
            foreach (var emitter in wreckEmitters) emitter.Play(false);
        }

        void OnDisable()
        {
            if (wreckEmitters == null) return;
            foreach (var emitter in wreckEmitters)
                emitter.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        }
        void LateUpdate()
        {
            var game = ZSRGame.Instance;
            if (game == null || !game.IsRunning) return;
            float previousDepth = transform.position.z;
            MoveToCourseDepth(CourseZ - game.RunSpeed * game.FrameStep);
            Vector3 position = transform.position;
            if (approachMarker != null)
            {
                bool inPath = Mathf.Abs(game.Hero.PositionX - position.x) <= approachHalfWidth + RunnerHalfDepth;
                Color tint = ZSRTrackArt.HazardGuideTint(position.z - frontReach, game.PavementSpeed, inPath, game.Elapsed);
                approachMarker.enabled = !damaged && tint.a > 0f;
                if (approachMarker.enabled)
                {
                    markerTint.SetColor("_Tint", tint);
                    approachMarker.SetPropertyBlock(markerTint);
                }
            }
            if (!damaged && footprint.Hit(game.Hero.PreviousX - position.x, game.Hero.PositionX - position.x,
                    previousDepth, position.z, RunnerHalfDepth))
            {
                damaged = true;
                if (approachMarker != null) approachMarker.enabled = false;
                game.HurtPlayer(20, ZSRDamageKind.Collision, transform.position.x);
                game.SpawnImpact(transform.position + Vector3.up, true);
            }
            if (position.z < -7f - backReach) game.RecycleObstacle(this);
        }
    }

    public sealed class ZSRLifetime : MonoBehaviour
    {
        public float Duration = .25f;
        public Vector3 Velocity;
        void Update()
        {
            transform.position += Velocity * Time.deltaTime;
            Duration -= Time.deltaTime;
            if (Duration <= 0) Destroy(gameObject);
        }
    }
}
