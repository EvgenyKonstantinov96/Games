using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ZombieSurvivalRun
{
    /// <summary>Run-owned pooled tracer and particle effects. All timings use the run clock.</summary>
    [DefaultExecutionOrder(40)]
    sealed class ZSRCombatEffects : MonoBehaviour
    {
        const int TraceCount = 24;
        // Hits are resolved by the shot, this is only its brief optical streak.
        // Keep a short optical segment, but retain it across several mobile frames.
        const float TraceSeconds = .11f;
        const float TraceLength = 2.2f;
        const float TracePixelFraction = 3f / 844f;
        const float TraceSpeed = 600f;
        const float TraceMaximumLength = 5.8f;
        const float TraceStrokeFraction = 7.2f / 844f;
        const int BlastCount = 4;
        static readonly Vector3[] Circle = BuildCircle();
        readonly TraceSlot[] traces = new TraceSlot[TraceCount];
        readonly List<BlastRing> blasts = new(BlastCount);
        readonly Stack<LineRenderer> blastLines = new(BlastCount);
        readonly SpitSlot[] spits = new SpitSlot[6];
        const float SpitSeconds = .48f;
        internal const float SpitHalfWidth = .83f;
        struct SpitSlot
        {
            public LineRenderer Line;
            public DangerZone Mark;
            public Vector3 From, Landing, Head;
            public float Age, Scroll, HalfDepth;
            public int LaunchFrame;
        }
        int nextTrace;
        Material lineMaterial, particleMaterial;
        Camera viewCamera;
        internal ZSRRoadBatch ground;
        ParticleSystem particles;
        float impactRoll;
        float particleSpeed = float.NaN;
        GameObject medkit;
        float medkitLeft;
        Transform medkitHand;
        bool medkitBound;
        Vector3 handToGrip;
        Quaternion handToKit;
        // Local centre of the handle bar in combat_medkit.obj, in metres.
        const float HandleHeight = .1475f;
        readonly LineRenderer[] shieldEdges = new LineRenderer[2];
        DangerZone bossWarning;
        bool shieldVisible;
        Vector3 shieldFeet;
        float shieldFlash, displayedFlash, displayedFade;
        internal const float PulseDuration = .42f;
        internal Color PulseTint { get; private set; }
        internal float PulseRemaining { get; private set; }

        struct TraceSlot
        {
            public LineRenderer Line;
            public Vector3 Start, End;
            public Transform Muzzle;
            public Color Color;
            public float Age, Width;
            public Camera View;
            public bool Active;
        }

        internal void BindCamera(Camera camera) => viewCamera = camera;

        struct BlastRing
        {
            public LineRenderer Line;
            public float Age, Radius, DepthRatio;
        }

        void Awake()
        {
            var shader = Resources.Load<Shader>("ProductionArt/ZSRCombatFX");
            if (shader == null || !shader.isSupported) shader = Shader.Find("Sprites/Default");
            if (shader == null) return;
            PrepareZones();
            lineMaterial = new Material(shader) { name = "Combat streaks and rings" };
            particleMaterial = new Material(shader) { name = "Combat particles" };
            var soft = Resources.Load<Texture2D>("ProductionArt/ParticleSoft");
            if (soft != null)
            {
                if (particleMaterial.HasProperty("_BaseMap")) particleMaterial.SetTexture("_BaseMap", soft);
                else particleMaterial.mainTexture = soft;
            }

            particles = ZSRVisuals.Pivot("Combat particles", transform, Vector3.zero).gameObject.AddComponent<ParticleSystem>();
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = particles.main;
            main.playOnAwake = false;
            main.loop = true;
            main.maxParticles = 192;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = .18f;
            var flow = particles.velocityOverLifetime;
            flow.enabled = true;
            flow.space = ParticleSystemSimulationSpace.World;
            var emission = particles.emission;
            emission.enabled = false;
            var shape = particles.shape;
            shape.enabled = false;
            var color = particles.colorOverLifetime;
            color.enabled = true;
            var fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(.57f, .52f), new GradientAlphaKey(0, 1) });
            color.color = fade;
            var renderer = particles.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = particleMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        // A single quad, material and scratch property block per run world.
        // SetPropertyBlock copies the values, so overlapping shots retain
        // their own charge. The eight possible slots are kept across retries.
        Mesh zoneMesh;
        Material zoneMaterial;
        MaterialPropertyBlock zoneProperties;

        void PrepareZones()
        {
            var shader = Resources.Load<Shader>("ProductionArt/ZSRDangerZone");
            if (shader == null || !shader.isSupported) return;
            zoneMaterial = new Material(shader) { name = "Road threat markers" };
            zoneProperties = new MaterialPropertyBlock();
            zoneMesh = new Mesh
            {
                name = "Road warning / local XZ",
                vertices = new[] { new Vector3(-1,0,-1), new Vector3(-1,0,1),
                    new Vector3(1,0,1), new Vector3(1,0,-1) },
                uv = new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right },
                triangles = new[] { 0,1,2, 0,2,3 }
            };
            zoneMesh.UploadMeshData(true);
        }

        DangerZone MakeZone(string name)
        {
            if (zoneMaterial == null)
            {
                var outline = MakeLine(name, 4);
                outline.loop = true;
                return new DangerZone(outline);
            }
            var node = ZSRVisuals.Pivot(name, transform, Vector3.zero);
            node.gameObject.AddComponent<MeshFilter>().sharedMesh = zoneMesh;
            var surface = node.gameObject.AddComponent<MeshRenderer>();
            surface.sharedMaterial = zoneMaterial;
            surface.shadowCastingMode = ShadowCastingMode.Off;
            surface.receiveShadows = false;
            surface.lightProbeUsage = LightProbeUsage.Off;
            surface.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return new DangerZone(surface, zoneProperties);
        }

        sealed class DangerZone
        {
            static readonly int Zone = Shader.PropertyToID("_Zone");
            static readonly int Ink = Shader.PropertyToID("_Ink");
            readonly Renderer surface;
            readonly MaterialPropertyBlock properties;
            readonly LineRenderer outline;
            readonly Transform node;

            internal DangerZone(LineRenderer line) { outline = line; surface = line; }
            internal DangerZone(MeshRenderer mesh, MaterialPropertyBlock block)
            {
                surface = mesh;
                node = mesh.transform;
                properties = block;
            }

            internal void Show(Vector3 center, float halfWidth, float halfDepth, float charge, bool acid, Color ink, int guide=0)
            {
                if (!surface.enabled) surface.enabled = true;
                if (outline != null)
                {
                    outline.SetPosition(0, center + new Vector3(-halfWidth, 0, -halfDepth));
                    outline.SetPosition(1, center + new Vector3(-halfWidth, 0, halfDepth));
                    outline.SetPosition(2, center + new Vector3(halfWidth, 0, halfDepth));
                    outline.SetPosition(3, center + new Vector3(halfWidth, 0, -halfDepth));
                    outline.widthMultiplier = Mathf.Lerp(.032f, .076f, charge);
                    ink.a = Mathf.Lerp(.45f, .92f, charge);
                    outline.startColor = outline.endColor = ink;
                    return;
                }
                node.position = center;
                node.localScale = new Vector3(halfWidth, 1f, halfDepth);
                properties.SetVector(Zone, new Vector4(charge, acid ? 1f : guide, 2f * halfWidth, 2f * halfDepth));
                properties.SetColor(Ink, ink);
                surface.SetPropertyBlock(properties);
            }

            internal void Hide() => surface.enabled = false;
        }

        LineRenderer MakeLine(string name, int count)
        {
            var line = ZSRVisuals.Pivot(name, transform, Vector3.zero).gameObject.AddComponent<LineRenderer>();
            line.sharedMaterial = lineMaterial;
            line.positionCount = count;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.alignment = LineAlignment.View;
            line.useWorldSpace = true;
            return line;
        }

        public void Streak(Vector3 from, Vector3 to, Color color, float width, Transform muzzle = null)
        {
            if (lineMaterial == null || (to - from).sqrMagnitude < .001f) return;
            ref var slot = ref traces[nextTrace];
            nextTrace = (nextTrace + 1) % traces.Length;
            if (slot.Line == null)
            {
                slot.Line = MakeLine("Pooled bullet tracer", 2);
                // A radial particle sprite attenuated both ends of an already
                // subpixel segment. The untextured line retains its full core.
                slot.Line.sharedMaterial = lineMaterial;
            }
            slot.Start = from;
            slot.Muzzle = muzzle;
            slot.End = to;
            slot.Width = Mathf.Clamp(width, .004f, .016f);
            slot.Color = color;
            slot.Age = 0;
            slot.View = viewCamera;
            slot.Active = true;
            slot.Line.enabled = true;
            UpdateTrace(ref slot);
        }

        static void UpdateTrace(ref TraceSlot slot)
        {
            float t = slot.Age / TraceSeconds;
            if (t >= 1f)
            {
                slot.Active = false;
                slot.Line.enabled = false;
                return;
            }
            Vector3 delta = slot.End - slot.Start;
            float distance = delta.magnitude;
            Vector3 direction = delta / Mathf.Max(distance, .0001f);
            // The head reaches the hit quickly. The remainder of its optical
            // lifetime is a tapered afterimage at the impact.
            float head = Mathf.Min(distance, Mathf.Min(TraceLength, distance * .4f) + slot.Age * TraceSpeed);
            float length = TraceLength;
            bool hasView = slot.View != null;
            Vector3 eye = default, forward = default;
            float tangent = 0f;
            if (hasView)
            {
                var view = slot.View.transform;
                eye = view.position;
                forward = view.forward;
                tangent = Mathf.Tan(slot.View.fieldOfView * Mathf.Deg2Rad * .5f);
                Vector3 localHead = slot.Start + direction * head - eye;
                Vector3 previous = localHead - direction;
                float depth = Vector3.Dot(localHead, forward);
                float previousDepth = Vector3.Dot(previous, forward);
                if (depth > .1f && previousDepth > .1f)
                {
                    // Preserve a short readable stroke at distant, nearly
                    // camera-aligned impacts as well as at the muzzle.
                    float projectedMetre = (localHead / depth - previous / previousDepth).magnitude;
                    float desired = 2f * tangent * TraceStrokeFraction;
                    length = Mathf.Clamp(desired / Mathf.Max(.0001f, projectedMetre), TraceLength, TraceMaximumLength);
                }
            }
            float tail = Mathf.Max(0f, head - Mathf.Min(length, distance * .55f));
            slot.Line.SetPosition(0, slot.Start + direction * tail);
            slot.Line.SetPosition(1, slot.Start + direction * head);
            float fade = 1f - Mathf.Clamp01((t - .55f) / .45f);
            slot.Line.startColor = new Color(slot.Color.r, slot.Color.g, slot.Color.b, .60f * fade);
            slot.Line.endColor = new Color(slot.Color.r, slot.Color.g, slot.Color.b, .94f * fade);
            // Retain the authored width difference on a phone where every
            // weapon would otherwise hit the same minimum screen width.
            float width = slot.Width;
            if (hasView)
            {
                Vector3 center = slot.Start + direction * ((tail + head) * .5f);
                float depth = Vector3.Dot(center - eye, forward);
                // This is an optical effect. Guarantee a small readable width
                // at the reference portrait size instead of shrinking below one
                // pixel at the same depths at which the game actually fires.
                float minimum = 2f * Mathf.Max(.1f, depth) * tangent * TracePixelFraction;
                width = Mathf.Max(width, minimum * Mathf.Clamp(slot.Width / .009f, 1f, 1.23f));
            }
            slot.Line.startWidth = width * .72f;
            slot.Line.endWidth = width;
        }

        internal static Vector3 ImpactVelocity(Vector3 incoming, int sample, bool armored, float roll = 0f)
        {
            Vector3 normal = incoming.sqrMagnitude > .0001f ? -incoming.normalized : Vector3.back;
            Vector3 right = Vector3.Cross(normal, Mathf.Abs(normal.y) > .9f ? Vector3.right : Vector3.up).normalized;
            Vector3 up = Vector3.Cross(right, normal);
            float angle = sample * 2.399963f + roll;
            float spread = .24f + .045f * (sample % 7);
            float speed = armored ? 2.2f + .24f * (sample % 7) : .62f + .055f * (sample % 4);
            return (normal * .82f + (right * Mathf.Cos(angle) + up * Mathf.Sin(angle)) * spread) * speed;
        }

        public void Discharge(Vector3 muzzle, Vector3 aim, bool shotgun, bool suppressed)
        {
            if(particles==null)return;
            Vector3 axis=(aim-muzzle).normalized;
            Vector3 side=Vector3.Cross(Vector3.up,axis).normalized;
            if(!particles.isPlaying)particles.Play();
            particles.Emit(new ParticleSystem.EmitParams
            {
                position=muzzle-axis*.23f+side*.045f, velocity=side*1.6f+Vector3.up*.68f,
                startColor=new Color(.97f,.66f,.28f,.93f), startSize=.029f, startLifetime=.17f
            },1);
            if(!suppressed) Burst(muzzle+axis*.08f,new Color(.68f,.73f,.78f,.21f),
                shotgun?4:2,shotgun?.094f:.059f,.58f,.13f);
        }

        public void Hit(Vector3 point, bool armored, Vector3 incoming = default)
        {
            if (particles == null) return;
            if (!particles.isPlaying) particles.Play();
            if (incoming.sqrMagnitude < .0001f && viewCamera != null)
                incoming = point - viewCamera.transform.position;
            // Rotate the cone around the incoming ray so bursts do not stamp
            // the same spark pattern onto a moving target every frame.
            impactRoll = Mathf.Repeat(impactRoll + 2.399963f, 2f * Mathf.PI);
            int count = armored ? 7 : 4;
            for (int i = 0; i < count; i++)
            {
                Vector3 velocity = ImpactVelocity(incoming, i, armored, impactRoll);
                particles.Emit(new ParticleSystem.EmitParams
                {
                    position = point + velocity.normalized * .012f,
                    velocity = velocity,
                    startColor = armored ? Color.Lerp(new Color(1f, .93f, .72f, .94f),
                        new Color(1f, .58f, .22f, .76f), i / 6f) : new Color(.36f, .105f, .075f, .68f),
                    startSize = armored ? .015f + i * .0011f : .024f + i * .003f,
                    startLifetime = armored ? .08f + i * .012f : .14f + i * .017f,
                    rotation = i * 79f + impactRoll * Mathf.Rad2Deg
                }, 1);
            }
            // A small, neutral contact puff makes cloth/stone readable without
            // a bright coloured orb hiding the struck character.
            Burst(point, new Color(.27f, .24f, .21f, armored ? .20f : .25f), 2, .072f, .34f, .24f);
        }

        public void CoinPickup(Vector3 at)
            => Burst(at, new Color(1f, .77f, .30f, .78f), 3, .035f, .72f, .21f);

        public void BonusPickup(Vector3 feet, Color tint)
        {
            PulseTint = tint;
            PulseRemaining = PulseDuration;
            tint.a = .72f;
            for (int side = -1; side <= 1; side += 2)
                Burst(feet + new Vector3(side * .52f, .12f, .32f), tint, 5, .048f, 1.25f, .44f);
        }

        public void Footstep(Vector3 ground)
            => Burst(ground, new Color(.69f, .81f, .95f, .42f), 2, .047f, .71f, .20f);

        public void ShieldImpact(Vector3 feet)
        {
            shieldFlash = .22f;
            BonusPickup(feet, new Color(.36f, .64f, 1f));
        }

        public void UpdateShield(float dt, float seconds, Vector3 feet)
        {
            shieldFlash = Mathf.Max(0f, shieldFlash - dt);
            if (seconds <= 0f)
            {
                if (!shieldVisible) return;
                foreach (var edge in shieldEdges)
                    if (edge != null) edge.enabled = false;
                shieldVisible = false;
                return;
            }
            if (lineMaterial == null) return;
            float fade = Mathf.Clamp01(seconds * 1.7f);
            bool moved = !shieldVisible || !shieldFeet.Equals(feet);
            bool changed = !shieldVisible || displayedFlash != shieldFlash || displayedFade != fade;
            if (!moved && !changed) return;
            for (int i = 0; i < shieldEdges.Length; i++)
            {
                var line = shieldEdges[i];
                if (line == null)
                {
                    // Like the blast rings, both arcs are rigid shapes under the unscaled world root.
                    const int count = 6;
                    shieldEdges[i] = line = MakeLine("Shield flank arc", count);
                    line.useWorldSpace = false;
                    line.endWidth = .012f;
                    float side = i == 0 ? -1f : 1f;
                    for (int j = 0; j < count; j++)
                    {
                        float t = j / (count - 1f);
                        line.SetPosition(j, new Vector3(side * (.65f + .23f * Mathf.Sin(t * Mathf.PI)),
                            .08f + t * .92f, .15f + t * .73f));
                    }
                    moved = changed = true;
                }
                if (!shieldVisible) line.enabled = true;
                if (moved) line.transform.position = feet;
                if (!changed) continue;
                line.startWidth = .038f + shieldFlash * .12f;
                line.startColor = new Color(.30f, .68f, 1f, fade * (.65f + shieldFlash));
                line.endColor = new Color(.47f, .77f, 1f, .08f * fade);
            }
            shieldVisible = true;
            shieldFeet = feet;
            displayedFlash = shieldFlash;
            displayedFade = fade;
        }

        public void WarnBossStrike(float center, float depth, float halfWidth, float charge, bool aimed)
        {
            if (lineMaterial == null) return;
            if (bossWarning == null) bossWarning = MakeZone("Boss strike");
            const float near = -.6f;
            float far = depth - .45f;
            // A strip locked at the road edge must not continue through the rail.
            float left = Mathf.Max(-ZSRRoadChunk.RailX, center - halfWidth);
            float right = Mathf.Min(ZSRRoadChunk.RailX, center + halfWidth);
            bossWarning.Show(new Vector3((left + right) * .5f, .026f, (near + far) * .5f),
                (right - left) * .5f, (far - near) * .5f, charge, false,
                aimed ? new Color(1f, .57f, .10f) : new Color(1f, .19f, .065f));
        }

        public void ClearBossWarning() => bossWarning?.Hide();

        // One pooled surface shares the material and mesh with boss/acid telegraphs.
        // Signalling direction does not depend on distinguishing red from green.
        DangerZone routeZone;
        internal void ShowRoute(Vector3 at,float halfWidth,float charge,int kind)
        {
            if(lineMaterial==null)return;
            if(routeZone==null)routeZone=MakeZone("Field objective");
            bool avoid=kind<=2;
            Color tint=avoid ? new Color(1f,.18f,.05f) : kind==5 ? new Color(.16f,1f,.48f) :
                kind==6 ? new Color(.18f,.8f,1f) : new Color(1f,.65f,.14f);
            // Broken shoulder markings leave the hole uncovered. The risk lane
            // has its own rear-facing trail and claw marks, distinct from rescue.
            int guide=kind==0 ? 4 : kind==9 ? 5 : avoid ? 2 : 3;
            routeZone.Show(at+Vector3.up*.048f,halfWidth,1.90f,charge,false,tint,guide);
        }
        internal void HideRoute()=>routeZone?.Hide();

        public void BossStrike(Vector3 at)
        {
            ClearBossWarning();
            Burst(at, new Color(1f, .46f, .18f, .8f), 14, .080f, 4.6f, .55f);
            Burst(at, new Color(.26f, .20f, .18f, .52f), 10, .48f, 2.3f, .70f);
        }

        internal void BlastRound(Vector3 at)
        {
            // Share the impact pool even during sustained rapid fire.
            Burst(at, new Color(1f, .81f, .36f, .96f), 3, .26f, 1.55f, .115f);
            Burst(at, new Color(1f, .36f, .09f, .80f), 5, .068f, 4.2f, .28f);
        }

        internal void Crumble(Vector3 at)
        {
            // Dust lifts from the sheared edges, not the empty centre.
            for (int side=-1;side<=1;side+=2)
            {
                var lip = at + new Vector3(.91f*side,.06f,side*.37f);
                Burst(lip, new Color(.53f,.46f,.40f,.60f), 9, .36f, 1.75f, .73f);
                Burst(lip, new Color(.18f,.18f,.21f,.87f), 6, .076f, 3.6f, .44f);
            }
        }

        public void Explode(Vector3 at, float radius, float depthRatio = 1f)
        {
            // The afterglow, curling smoke and ballistic sparks are batched
            // separately. Leave particle headroom for simultaneous air strikes.
            float size = Mathf.Clamp(radius*.29f,.70f,1.35f);
            Burst(at + Vector3.up*.27f, new Color(1f,.88f,.51f,.98f), 6, .69f*size, 3.8f, .145f);
            Burst(at + Vector3.up*.18f, new Color(1f,.32f,.048f,.86f), 11, .56f*size, 4.9f, .34f);
            Burst(at + Vector3.up*.23f, new Color(.26f,.22f,.21f,.56f), 12, .48f*size, 2.8f, .79f);
            Burst(at + Vector3.up*.31f, new Color(1f,.73f,.22f), 14, .065f, 9.6f, .49f);
            ground?.Blast(at,radius,depthRatio);
            if (lineMaterial == null) return;
            LineRenderer line;
            if (blasts.Count == BlastCount)
            {
                line = blasts[0].Line;
                blasts.RemoveAt(0);
            }
            else if (!blastLines.TryPop(out line))
            {
                line = MakeLine("Grenade shockwave", Circle.Length);
                line.loop = true;
                line.useWorldSpace = false;
                line.SetPositions(Circle);
            }
            // A grenade's pivot is above the floor, a mutant's may be higher.
            // Anchor the pressure front in the same XZ plane as its damage.
            line.transform.position = new Vector3(at.x, .014f, at.z);
            line.transform.localScale = new Vector3(.18f, 1f, .18f * depthRatio);
            line.widthMultiplier = .12f;
            line.startColor = line.endColor = new Color(1f, .64f, .19f, .86f);
            line.enabled = true;
            blasts.Add(new BlastRing { Line = line, Radius = radius, DepthRatio = depthRatio });
        }

        public void Heal(Vector3 hand, Vector3 body, bool showKit, Transform handBone = null)
        {
            if (showKit)
            {
                if (medkit == null)
                {
                    medkit = ZSRVisuals.MeshPart("combat_medkit", "Field medkit", transform,
                        Vector3.zero, Vector3.one, ZSRCombatArt.Surface);
                }
                medkit.SetActive(true);
                medkitLeft = .76f;
                medkitHand = handBone;
                medkitBound = handBone != null;
                if (medkitBound) BindMedkit();
                else medkit.transform.SetPositionAndRotation(hand, Quaternion.Euler(53f, 0, -18f));
            }
            Burst(body + new Vector3(-.39f, -.18f, .16f), new Color(.39f, .91f, .68f, .50f), 7, .055f, 1.25f, .61f);
            Burst(body + new Vector3(.38f, -.27f, .12f), new Color(.64f, 1f, .78f, .42f), 6, .047f, 1.16f, .51f);
        }

        void BindMedkit()
        {
            // Both bundled rigs have this knuckle. Calibrate in scene metres, so
            // a centimetre FBX rig or a differently scaled survivor cannot enlarge the kit.
            var knuckle = medkitHand.Find("Finger3L");
            Vector3 fingers = knuckle != null ? knuckle.position - medkitHand.position : medkitHand.forward * .09f;
            Quaternion inverseHand = Quaternion.Inverse(medkitHand.rotation);
            handToGrip = inverseHand * (fingers * .84f);
            Vector3 horizontal = Vector3.Cross(fingers, Vector3.up);
            Vector3 front = horizontal.sqrMagnitude > .000001f ? horizontal : Vector3.forward;
            handToKit = inverseHand * Quaternion.LookRotation(front, Vector3.up);
            PoseMedkit();
        }

        void PoseMedkit()
        {
            Quaternion wrist = medkitHand.rotation;
            Quaternion rotation = wrist * handToKit;
            Vector3 grip = medkitHand.position + wrist * handToGrip;
            medkit.transform.SetPositionAndRotation(grip - rotation * (Vector3.up * HandleHeight), rotation);
        }

        void ReleaseMedkit()
        {
            medkitLeft = 0f;
            medkitHand = null;
            medkitBound = false;
            if (medkit != null) medkit.SetActive(false);
        }

        void LateUpdate()
        {
            var game = ZSRGame.Instance;
            if (game == null || !game.IsRunning) return;
            if (medkitBound)
            {
                if (medkitHand == null || !medkitHand.gameObject.activeInHierarchy) ReleaseMedkit();
                else PoseMedkit();
            }
            for (int i = 0; i < traces.Length; i++)
            {
                ref var slot = ref traces[i];
                if (!slot.Active || slot.Muzzle == null) continue;
                if (slot.Muzzle.gameObject.activeInHierarchy) slot.Start = slot.Muzzle.position;
                slot.Muzzle = null; // Subsequent frames follow the fired shot, even when the barrel turns.
                UpdateTrace(ref slot);
            }
        }

        public LineRenderer GrenadeTrail(Transform grenade)
        {
            if (lineMaterial == null) return null;
            var trail = grenade.gameObject.AddComponent<LineRenderer>();
            trail.sharedMaterial = lineMaterial;
            trail.positionCount = 6;
            trail.useWorldSpace = true;
            trail.startWidth = .011f;
            trail.endWidth = .085f;
            trail.startColor = new Color(.76f, .24f, .07f, 0f);
            trail.endColor = new Color(1f, .73f, .32f, .83f);
            trail.shadowCastingMode = ShadowCastingMode.Off;
            trail.receiveShadows = false;
            trail.enabled = false;
            return trail;
        }

        internal bool SpitApproaching(float x)
        {
            for (int i = 0; i < spits.Length; i++)
            {
                ref var slot = ref spits[i];
                if (slot.Line != null && slot.Line.enabled && Mathf.Abs(slot.Landing.x - x) <= SpitHalfWidth)
                    return true;
            }
            return false;
        }

        public void LaunchSpit(Vector3 from, float lane, float speed, float depthRatio = 1f)
        {
            if (lineMaterial == null) return;
            for (int i = 0; i < spits.Length; i++)
            {
                ref var slot = ref spits[i];
                if (slot.Line != null && slot.Line.enabled) continue;
                if (slot.Line == null)
                {
                    slot.Line = MakeLine("Toxic spit", 2);
                    slot.Line.startWidth = .026f;
                    slot.Line.endWidth = .19f;
                    slot.Line.startColor = new Color(.49f, .60f, .16f, .12f);
                    slot.Line.endColor = new Color(.77f, .96f, .21f, .92f);
                    slot.Line.numCapVertices = 3;
                }
                if (slot.Mark == null) slot.Mark = MakeZone("Toxic landing");
                slot.From = slot.Head = from;
                slot.Landing = new Vector3(lane, .16f, SpitSeconds * speed);
                slot.Age = slot.Scroll = 0f;
                slot.HalfDepth = Mathf.Max(.001f, .95f * depthRatio);
                SetSpitMark(slot);
                slot.LaunchFrame = Time.frameCount;
                slot.Line.SetPosition(0, from);
                slot.Line.SetPosition(1, from);
                slot.Line.enabled = true;
                return;
            }
        }

        static void SetSpitMark(SpitSlot shot)
        {
            Vector3 ground = shot.Landing + Vector3.back * shot.Scroll;
            ground.y = .031f;
            shot.Mark.Show(ground, SpitHalfWidth, shot.HalfDepth, shot.Age / SpitSeconds, true,
                new Color(.65f, .97f, .085f));
        }

        public void TickSpits(float dt, float speed)
        {
            if (dt <= 0f) return;
            for (int i = 0; i < spits.Length; i++)
            {
                ref var shot = ref spits[i];
                if (shot.Line == null || !shot.Line.enabled || shot.LaunchFrame == Time.frameCount) continue;
                float step = Mathf.Min(dt, SpitSeconds - shot.Age);
                shot.Age += step;
                shot.Scroll += speed * step;
                float t = shot.Age / SpitSeconds;
                SetSpitMark(shot);
                Vector3 previous = shot.Head;
                shot.Head = Vector3.Lerp(shot.From, shot.Landing, t) + Vector3.back * shot.Scroll;
                shot.Head.y += 2.8f * t * (1f - t);
                Vector3 movement = shot.Head - previous;
                shot.Line.SetPosition(0, shot.Head - Vector3.ClampMagnitude(movement * (.055f / Mathf.Max(.001f, step)), .95f));
                shot.Line.SetPosition(1, shot.Head);
                if (shot.Age < SpitSeconds) continue;

                shot.Line.enabled = false;
                shot.Mark.Hide();
                ToxicBurst(shot.Head);
                var game = ZSRGame.Instance;
                // The projectile may land partway through this frame. Sample
                // the same swept player path as contact and gate resolution.
                var hero = game.Hero;
                float impactX = Mathf.Lerp(hero.PreviousX, hero.PositionX, step / dt);
                if (Mathf.Abs(shot.Head.x - impactX) <= SpitHalfWidth &&
                    Mathf.Abs(shot.Head.z - hero.transform.position.z) <= shot.HalfDepth)
                    game.HurtPlayer(16, ZSRDamageKind.Acid, shot.Head.x);
            }
        }

        public void PlayerHit(Vector3 feet, float sourceX, bool acid)
        {
            Color color = acid ? new Color(.67f, .91f, .21f, .8f) : new Color(.88f, .18f, .10f, .76f);
            float side = sourceX < feet.x ? -1f : 1f;
            Vector3 shoulder = feet + new Vector3(side * .3f, 1.4f, .16f);
            Burst(shoulder, color, acid ? 10 : 5, .06f, 1.5f, .33f);
            if (!acid) Streak(shoulder + new Vector3(side * .25f, .12f, .12f),
                shoulder + new Vector3(-side * .16f, -.14f, -.04f), color, .045f);
        }

        public void ToxicBurst(Vector3 at)
        {
            Burst(at, new Color(.60f, .81f, .20f, .70f), 8, .068f, 2.6f, .42f);
            Burst(at, new Color(.42f, .53f, .16f, .32f), 5, .27f, 1.2f, .56f);
        }

        void Burst(Vector3 at, Color color, int count, float size, float speed, float lifetime)
        {
            if (particles == null) return;
            if (!particles.isPlaying) particles.Play();
            for (int i = 0; i < count; i++)
            {
                float fraction = (i + .5f) / count;
                float angle = i * 2.399963f;
                var radial = new Vector3(Mathf.Cos(angle), .28f + fraction * .85f, Mathf.Sin(angle));
                particles.Emit(new ParticleSystem.EmitParams
                {
                    position = at + radial * size * .16f,
                    velocity = radial * (speed * (.55f + fraction * .65f)),
                    startColor = color,
                    startSize = size * (.67f + fraction * .75f),
                    startLifetime = lifetime * (.63f + fraction * .47f),
                    rotation = i * 79f
                }, 1);
            }
        }

        float particleClock = 1f;
        internal void SetClock(float dt, float elapsed)
        {
            if (particles == null || elapsed <= 0f) return;
            float ratio = Mathf.Clamp(dt / elapsed, 0f, 3f);
            if (Mathf.Abs(ratio - particleClock) < .001f) return;
            particleClock = ratio;
            var main = particles.main;
            main.simulationSpeed = ratio;
        }

        public void Tick(float dt, float speed, Vector3 hand)
        {
            if (particleSpeed != speed && particles != null)
            {
                // Give dust, fragments and impact smoke the same road-relative motion as their source.
                var flow = particles.velocityOverLifetime;
                flow.z = -speed;
                particleSpeed = speed;
            }
            for (int i = 0; i < traces.Length; i++)
            {
                ref var slot = ref traces[i];
                // The pool owns both visibility and expiry. Skip retired slots before crossing into Unity.
                if (!slot.Active || slot.Line == null || slot.Muzzle != null) continue;
                slot.Age += dt;
                UpdateTrace(ref slot);
            }

            if (PulseRemaining > 0f) PulseRemaining -= dt;
            for (int i = blasts.Count - 1; i >= 0; i--)
            {
                var blast = blasts[i];
                blast.Age += dt;
                float progress = blast.Age / .46f;
                if (progress >= 1f)
                {
                    blast.Line.enabled = false;
                    blastLines.Push(blast.Line);
                    blasts.RemoveAt(i);
                    continue;
                }
                blast.Line.transform.position += Vector3.back * (speed * dt);
                float expansion = Mathf.Clamp01(blast.Age / .24f);
                float radius = Mathf.Lerp(.18f, blast.Radius, expansion * (2f - expansion));
                blast.Line.transform.localScale = new Vector3(radius, 1f, radius * blast.DepthRatio);
                blast.Line.widthMultiplier = Mathf.Lerp(.16f, .028f, progress);
                blast.Line.startColor = blast.Line.endColor = new Color(1f, .64f, .19f, (1f - progress) * .86f);
                blasts[i] = blast;
            }

            if (medkitLeft > 0f)
            {
                medkitLeft -= dt;
                if (medkitLeft <= 0f) ReleaseMedkit();
                else if (!medkitBound) medkit.transform.position = hand;
            }
        }

        public void SetPaused(bool paused)
        {
            if (particles == null) return;
            if (paused) particles.Pause();
            else if (particles.isPaused) particles.Play();
        }

        public void Clear()
        {
            shieldFlash = PulseRemaining = 0f;
            UpdateShield(0f, 0f, Vector3.zero);
            ClearBossWarning();
            HideRoute();
            for (int i = 0; i < traces.Length; i++)
            {
                ref var slot = ref traces[i];
                slot.Muzzle = null;
                if (slot.Active && slot.Line != null) slot.Line.enabled = false;
                slot.Active = false;
            }
            foreach (var shot in spits)
            {
                if (shot.Line != null) shot.Line.enabled = false;
                shot.Mark?.Hide();
            }
            foreach (var blast in blasts)
            {
                blast.Line.enabled = false;
                blastLines.Push(blast.Line);
            }
            blasts.Clear();
            particleSpeed = float.NaN;
            if (particles != null) particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ReleaseMedkit();
        }

        static Vector3[] BuildCircle()
        {
            var points = new Vector3[36];
            for (int i = 0; i < points.Length; i++)
            {
                float angle = i * (2f * Mathf.PI / points.Length);
                points[i] = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
            }
            return points;
        }

        void OnDestroy()
        {
            if (lineMaterial != null) Destroy(lineMaterial);
            if (particleMaterial != null) Destroy(particleMaterial);
            if (zoneMaterial != null) Destroy(zoneMaterial);
            if (zoneMesh != null) Destroy(zoneMesh);
        }
    }
}
