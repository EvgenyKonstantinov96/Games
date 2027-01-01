using UnityEngine;

namespace ZombieSurvivalRun
{
    public enum ZombieType { Walker, Runner, Armored, Brute, Toxic, Crawler, Boss }
    public enum WeaponType { Pistol, Rifle, Shotgun, Minigun }

    /// <summary>Art-direction v0.7: actual subdivided OBJ body parts and articulated, soft running motion.</summary>
    [DefaultExecutionOrder(-70)]
    public sealed class ZSRHero : MonoBehaviour
    {
        float lateralInput;
        ZSRRunnerPresentation presentation;
        internal float VisibleTravelX { get; private set; }
        // Cosmetic attachments must follow the rendered runner, not the hit test.
        internal ZSRBundledCharacter VisibleRig => production != null ? production.Bundled : null;
        internal Vector3 VisualFeet => model != null ? model.transform.position : transform.position;
        internal float PreviousX { get; private set; }
        public float PositionX => transform.position.x;
        public int MaxHealth { get; private set; } = ZSRLevelPlan.HeroHealth(0);
        public int Health { get; set; } = ZSRLevelPlan.HeroHealth(0);
        public int Selection { get; private set; }
        public Vector3 Muzzle => production != null && production.MuzzlePoint != null
            ? production.MuzzlePoint.position
            : weapon != null ? weapon.TransformPoint(new Vector3(0,.05f,.97f))
            : transform.position + Vector3.up * 1.6f + Vector3.forward;

        Transform body, hips, torso, head, leftHip, rightHip, leftKnee, rightKnee, leftShoulder, rightShoulder, leftElbow, rightElbow, weapon;
        GameObject flash, model;
        ZSRSkinnedArt rigged;
        ZSRProductionArt production;
        float stride, recoil, muzzleTime, velocityX, hitT, itemTime;
        ZSRSteeringPose fallbackSteering;
        public Transform ItemAnchor => production != null ? production.ItemHand : null;
        public Transform MuzzleAnchor => production != null ? production.MuzzlePoint : null;
        public bool IsUsingItem => itemTime > 0f;
        public Vector3 ItemOrigin => production != null && production.ItemHand != null
            ? production.ItemHand.position + transform.forward * .055f
            : transform.TransformPoint(new Vector3(-.32f, 1.30f, .23f));

        public void Build(int selection, WeaponType gun)
        {
            Selection = selection;
            if (model != null) { model.SetActive(false); Destroy(model); }
            bool female = selection == 1;
            model = new GameObject(female ? "EVA / skeletal character" : "MAX / skeletal character");
            model.transform.SetParent(transform,false);
            production = ZSRProductionArt.CreateHero(model.transform, selection, gun);
            if (production != null)
            {
                body = production.transform;
                weapon = production.WeaponAnchor;
                flash = null;
                rigged = null;
                return; // Genuine imported rigged model; old procedural mesh is not created.
            }
            rigged = ZSRSkinnedArt.CreateHero(model.transform, selection, gun);
            if (rigged != null && rigged.IsWorking)
            {
                body = rigged.transform;
                weapon = rigged.WeaponAnchor;
                flash = null;
                return; // FULL SKINNED RIG supersedes legacy segmented character.
            }
            model.transform.localScale = female ? new Vector3(.77f,.79f,.77f) : Vector3.one*.82f;
            body = ZSRVisuals.Pivot("animated waist origin",model.transform,Vector3.zero);
            hips = ZSRVisuals.Pivot("pelvis rig",body,Vector3.zero);
            torso = ZSRVisuals.Pivot("chest rig",body,Vector3.zero);
            var suit = female ? ZSRVisuals.RedClothTextured : ZSRVisuals.ClothTextured;
            var trousers = female ? ZSRVisuals.Gunmetal : ZSRVisuals.Olive;
            var flesh = female ? ZSRVisuals.EvaSkin : ZSRVisuals.Skin;

            // A high-resolution single, shaped, UV-mapped torso mesh. No torso cubes are used.
            ZSRVisuals.MeshPart(female ? "eva_jacket" : "max_vest", "fabric torso 3D", torso,
                new Vector3(0,1.49f,0),Vector3.one,suit);
            ZSRVisuals.MeshPart("lux_shoulder_armor","sculpted chest protection",torso,
                new Vector3(0,1.62f,.27f),new Vector3(.98f,1.03f,.90f),ZSRVisuals.Armor);
            ZSRVisuals.MeshPart("lux_survival_backpack","compact survival backpack",torso,
                new Vector3(0,1.43f,-.45f),new Vector3(.70f,.71f,.66f), female ? ZSRVisuals.RedJacket : ZSRVisuals.Olive);
            ZSRVisuals.Capsule("soft hip mass",hips,new Vector3(0,1.03f,0),new Vector3(.46f,.25f,.38f),trousers,new Vector3(0,0,90));
            ZSRVisuals.Capsule("neck",torso,new Vector3(0,2.08f,.02f),new Vector3(.18f,.23f,.18f),flesh);
            for(int side=-1;side<=1;side+=2)
            {
                ZSRVisuals.MeshPart("lux_shoulder_armor","fitted shoulder protection",torso,
                    new Vector3(side*.47f,1.84f,0),new Vector3(.64f,.66f,.78f),female?ZSRVisuals.RedJacket:ZSRVisuals.Armor);
                ZSRVisuals.Capsule("thigh cargo pocket",hips,
                    new Vector3(side*.34f,.87f,.11f),new Vector3(.13f,.23f,.12f),ZSRVisuals.Olive);
                ZSRVisuals.Capsule("vest utility webbing",torso,
                    new Vector3(side*.22f,1.55f,.30f),new Vector3(.12f,.27f,.10f),ZSRVisuals.Gunmetal);
            }
            head = ZSRVisuals.Pivot("neck and head bone",torso,new Vector3(0,2.20f,.03f));
            ZSRVisuals.MeshPart("survivor_face","sculpted human head",head,
                new Vector3(0,.08f,0),new Vector3(.86f,.87f,.87f),flesh);
            ZSRVisuals.MeshPart(female?"hair_pony":"hair_short","hair style",head,
                new Vector3(0,.06f,-.02f),new Vector3(.92f,.90f,.92f),ZSRVisuals.Hair);
            for(int s=-1;s<=1;s+=2)
            {
                ZSRVisuals.Sphere("dark pupil",head,new Vector3(s*.145f,.145f,.262f),new Vector3(.038f,.043f,.027f),ZSRVisuals.Black);
                ZSRVisuals.Capsule("brow",head,new Vector3(s*.145f,.221f,.256f),new Vector3(.10f,.031f,.03f),ZSRVisuals.Hair,new Vector3(0,0,90));
            }
            leftHip=Leg(-1,trousers,out leftKnee);rightHip=Leg(1,trousers,out rightKnee);
            leftShoulder=Arm(-1,suit,flesh,out leftElbow);rightShoulder=Arm(1,suit,flesh,out rightElbow);
            weapon=ZSRVisuals.Pivot("weapon rig",torso,new Vector3(.10f,1.48f,.52f));
            ZSRVisuals.Rifle(weapon,gun);
            flash=ZSRVisuals.Sphere("muzzle flash",weapon,new Vector3(0,.05f,.99f),new Vector3(.17f,.19f,.28f),ZSRVisuals.OrangeGlow);
            flash.SetActive(false);
            ResetPose();
        }

        Transform Leg(int side,Material trousers,out Transform knee)
        {
            Transform hip=ZSRVisuals.Pivot(side<0?"LEFT LEG hip":"RIGHT LEG hip",hips,new Vector3(side*.23f,1.02f,0));
            ZSRVisuals.MeshPart("thigh","sculpted trouser thigh",hip,new Vector3(0,-.30f,0),new Vector3(1.00f,1.04f,1.00f),trousers);
            knee=ZSRVisuals.Pivot("knee bone",hip,new Vector3(0,-.63f,0));
            ZSRVisuals.MeshPart("calf","sculpted calf",knee,new Vector3(0,-.29f,0),new Vector3(1.03f,.96f,1.02f),trousers);
            ZSRVisuals.MeshPart("tactical_boot","rounded tactical shoe",knee,new Vector3(0,-.65f,.065f),new Vector3(.78f,.67f,.78f),ZSRVisuals.Gunmetal);
            ZSRVisuals.Sphere("knee guard",knee,new Vector3(0,-.03f,.14f),new Vector3(.17f,.14f,.10f),ZSRVisuals.Armor);
            return hip;
        }
        Transform Arm(int side,Material suit,Material flesh,out Transform elbow)
        {
            Transform shoulder=ZSRVisuals.Pivot(side<0?"LEFT ARM shoulder":"RIGHT ARM shoulder",torso,new Vector3(side*.51f,1.88f,0));
            ZSRVisuals.MeshPart("upper_arm","anatomical upper arm",shoulder,new Vector3(0,-.31f,.02f),new Vector3(1.01f,.91f,.98f),suit);
            elbow=ZSRVisuals.Pivot("elbow bone",shoulder,new Vector3(0,-.58f,.04f));
            ZSRVisuals.MeshPart("forearm","forearm detailed",elbow,new Vector3(0,-.25f,.12f),new Vector3(1.03f,.93f,1.02f),flesh);
            ZSRVisuals.MeshPart("claw","gloved fingers",elbow,new Vector3(0,-.51f,.19f),new Vector3(.76f,.35f,.60f),ZSRVisuals.Black,new Vector3(180,0,0));
            return shoulder;
        }
        void ResetPose()
        {
            if(leftShoulder!=null) leftShoulder.localEulerAngles=new Vector3(-13,0,-9);
            if(rightShoulder!=null) rightShoulder.localEulerAngles=new Vector3(-13,0,9);
            if(leftElbow!=null) leftElbow.localEulerAngles=new Vector3(-22,0,0);
            if(rightElbow!=null) rightElbow.localEulerAngles=new Vector3(-22,0,0);
        }
        public void ResetHero(int selection,WeaponType weaponType)
        {
            Build(selection,weaponType);
            MaxHealth=ZSRLevelPlan.HeroHealth(selection);Health=MaxHealth;
            lateralInput=0;PreviousX=0;transform.position=Vector3.zero;velocityX=0;stride=0;recoil=0;hitT=0;itemTime=0;
            fallbackSteering = default;
            presentation.Reset(0f);
            VisibleTravelX = 0f;
        }
        internal void Fortify(int rank) { MaxHealth=ZSRLevelPlan.HeroHealth(Selection,rank);Health=MaxHealth; }
        internal void Steer(float direction)
        {
            lateralInput = Mathf.Clamp(direction, -1f, 1f);
            if (lateralInput == 0f) velocityX = 0f;
        }
        public void Fire(Vector3 aim)
        {
            recoil = .14f;
            muzzleTime = .066f;
            if (production != null) production.Fire(aim);
            else if (rigged != null) rigged.Fire();
            else if (flash != null) flash.SetActive(true);
        }
        public void TrackAim(Vector3 aim) { if (production != null) production.TrackAim(aim); }

        public void UseItem(bool medkit)
        {
            itemTime = medkit ? .8f : .6f;
            if (production != null) production.UseItem(medkit);
        }
        public void Hit(){hitT=.20f;if(production!=null)production.Hit();}
        public void Reload(float seconds) { if (production != null) production.Reload(seconds); }
        public void Die() { if (production != null) production.Die(); }

        void PresentRunner(float step)
        {
            float previous = presentation.X;
            float rootX = PositionX;
            float visible = presentation.Advance(rootX, step);
            if (previous != rootX || visible != rootX)
                model.transform.localPosition = Vector3.right * (visible - rootX);
            VisibleTravelX = visible - previous;
        }

        void Update()
        {
            PreviousX = PositionX;
            var g=ZSRGame.Instance;
            if (g == null || body == null || g.State == ZSRState.Paused) return;
            float dt=g.FrameStep;
            bool running=g.IsRunning;
            if (running && itemTime > 0f) itemTime = Mathf.Max(0f, itemTime - dt);
            // Switch the shoulders only when the legs start shortening the
            // stride. The button edge and the end of the timer both precede
            // the physical change in speed.
            bool walking = running && ZSRHeroGait.WalkBlend(g.PavementSpeed, true) > 0f;
            // An input sampled this frame cannot act during earlier frames
            // whose simulation time is being recovered after a render hitch.
            float inputStep = running ? g.SteeringStep : 0f;
            VisibleTravelX = 0f;
            if (running && inputStep > 0f)
            {
                Vector3 position = transform.position;
                float limit = ZSRHeroGait.LateralLimit(g.PaceScale)*ZSRHeroGait.SideScale(Selection);
                float startX = position.x;
                position.x = ZSRHeroGait.MoveHeldLaterally(position.x, lateralInput, ref velocityX, limit, inputStep,
                    ZSRGame.RunLaneLimit);
                if (position.x != startX) transform.position = position;
                PresentRunner(inputStep);
            }
            float sideways = inputStep > 0f ? VisibleTravelX / inputStep : 0f;
            float gaitRate = ZSRHeroGait.Cadence(Selection, g.Plan.Speed, g.PaceScale, walking);
            if (production != null)
            {
                production.Tick(running, gaitRate, walking);
                production.SetLateralLean(sideways, g.PavementSpeed, inputStep);
                hitT = Mathf.MoveTowards(hitT, 0, dt * 3.2f);
                return;
            }
            fallbackSteering.Advance(sideways, inputStep);
            float fallbackHeading = fallbackSteering.Heading(g.PavementSpeed);
            float fallbackBank = fallbackSteering.Bank;
            if (rigged != null)
            {
                rigged.transform.localEulerAngles = new Vector3(0, fallbackHeading, fallbackBank + hitT * 4f);
                if (running) rigged.SetRunningSpeed(gaitRate);
                hitT = Mathf.MoveTowards(hitT, 0, dt * 3.2f);
                return;
            }
            if (running)
                stride += 2f * Mathf.PI * ZSRHeroGait.PhaseAdvance(Selection, g.PavementSpeed,
                    ZSRHeroGait.WalkBlend(g.PavementSpeed, walking), dt);
            float gait=running?Mathf.Sin(stride):0f;
            float leftLift=running?Mathf.Max(0,-gait):0f;
            float rightLift=running?Mathf.Max(0,gait):0f;
            body.localPosition=new Vector3(0,running?(.022f+Mathf.Abs(gait)*.060f):0,0);
            float yaw=running?Mathf.Sin(stride*.5f)*2.6f:0f;
            body.localEulerAngles=new Vector3(running?5.4f:0,Mathf.Clamp(yaw + fallbackHeading, -8f, 8f),
                fallbackBank + hitT*7f);
            hips.localEulerAngles=new Vector3(0,0,gait*3f);
            torso.localEulerAngles=new Vector3(-2+Mathf.Abs(gait)*2,0,-gait*2.8f);
            leftHip.localEulerAngles=new Vector3(gait*35f,0,0);
            rightHip.localEulerAngles=new Vector3(-gait*35f,0,0);
            leftKnee.localEulerAngles=new Vector3(leftLift*51f,0,0);
            rightKnee.localEulerAngles=new Vector3(rightLift*51f,0,0);
            leftShoulder.localEulerAngles=new Vector3(-13f-gait*16f,0,-9);
            rightShoulder.localEulerAngles=new Vector3(-13f+gait*16f,0,9);
            leftElbow.localEulerAngles=new Vector3(-28f-leftLift*6,0,0);
            rightElbow.localEulerAngles=new Vector3(-28f-rightLift*6,0,0);
            head.localEulerAngles=new Vector3(-2f+Mathf.Abs(gait)*1.4f,Mathf.Sin(stride*.5f)*2f,0);
            recoil=Mathf.MoveTowards(recoil,0,dt*3.6f);
            weapon.localPosition=new Vector3(.10f,1.48f,.52f-recoil);
            muzzleTime-=dt;if(flash!=null && muzzleTime<=0 && flash.activeSelf)flash.SetActive(false);
            hitT=Mathf.MoveTowards(hitT,0,dt*3.2f);
        }
    }

    public sealed partial class ZSRZombie : MonoBehaviour
    {
        public ZombieType Kind { get; private set; }
        public bool Alive { get; private set; }
        public float HealthFraction => Mathf.Clamp01(hitPoints / maxHitPoints);
        public float DistanceZ => courseZ;
        public float X => transform.position.x;
        internal Vector3 TravelVelocity { get; private set; }
        internal float CrowdSteering { get; set; }
        internal ZSRBundledCharacter VisibleRig => production != null ? production.Bundled : null;
        internal float CrowdRadius => Kind switch
        {
            ZombieType.Boss => 1.12f,
            ZombieType.Brute => .61f,
            ZombieType.Armored => .47f,
            _ => .37f
        };
        public Vector3 AimPoint => transform.position + Vector3.up * (Kind == ZombieType.Boss ? 3.2f : Kind == ZombieType.Brute ? 2.05f : Kind==ZombieType.Crawler ? 0.85f:1.55f);

        Transform body, torso, armL, armR, legL, legR, head;
        ZSRSkinnedArt rigged;
        ZSRProductionArt production;
        float hitPoints, maxHitPoints, walkSpeed, phase, clock, stagger, deathTime, attackTimer;
        bool contacted, attackTelegraphed;
        float spitLane;
        ZSRLevelPlan levelPlan;
        ZSRInfectedMotion motion;
        internal ref readonly ZSRInfectedMotion Movement => ref motion;
        bool poseOnBones;
        ZSRDepthMap depthMap;
        float courseZ, physicalPursuit;
        ZSRBossStrike bossStrike;
        bool bossWarningLocked;
        internal bool ChargingSpitAt(float x) =>
            Kind == ZombieType.Toxic && Alive && attackTelegraphed && !contacted && courseZ > 1.25f &&
            Mathf.Abs(spitLane - x) <= ZSRCombatEffects.SpitHalfWidth;

        internal bool TryGetStrike(out ZSRBossStrike strike, out float seconds)
        {
            strike = bossStrike;
            seconds = attackTimer;
            return Alive && Kind == ZombieType.Boss && bossWarningLocked && seconds > 0f;
        }

        int bossAttacks;

        public void Construct(ZombieType type)
        {
            Kind=type;gameObject.name="INFECTED / "+type;
            float scale=type==ZombieType.Boss?2.60f:type==ZombieType.Brute?1.22f:type==ZombieType.Armored?1.14f:
                type==ZombieType.Runner?.97f:type==ZombieType.Crawler?.70f:type==ZombieType.Toxic?1.09f:1f;
            transform.localScale=Vector3.one*scale;
            production = ZSRProductionArt.CreateZombie(transform, type);
            if (production != null)
            {
                poseOnBones = production.GetComponent<ZSRBundledCharacter>() != null;
                body = production.transform;
                torso = body;
                rigged = null;
                phase = Random.Range(0f, 6.283f);
                return; // Imported full character mesh with native Avatar and Animator.
            }
            rigged = ZSRSkinnedArt.CreateZombie(transform, type);
            if (rigged != null && rigged.IsWorking)
            {
                body = rigged.transform;
                torso = body;
                phase=Random.Range(0f, 6.283f);
                return; // Entire infected body uses ONE skinned mesh and Animator.
            }
            body=ZSRVisuals.Pivot("zombie animated body",transform,Vector3.zero);
            torso=ZSRVisuals.Pivot("zombie chest bone",body,Vector3.zero);
            var skin=type==ZombieType.Toxic?ZSRVisuals.ToxicSkin: type==ZombieType.Boss || type==ZombieType.Brute ? ZSRVisuals.ZombieSkinTextured:ZSRVisuals.ZombieSkin;
            var cloth=type==ZombieType.Armored?ZSRVisuals.Olive:
                type==ZombieType.Boss || type==ZombieType.Brute ? ZSRVisuals.MutantBossMaterial:ZSRVisuals.ZombieCloth;
            string bodyMesh=type==ZombieType.Boss?"boss_core":type==ZombieType.Brute?"brute_chest":"walker_ribs";
            ZSRVisuals.MeshPart(bodyMesh,"sculpted infected chest",torso,new Vector3(0,1.50f,0),Vector3.one,cloth);
            ZSRVisuals.Capsule("torn waist",torso,new Vector3(0,1.08f,0),new Vector3(.43f,.22f,.34f),cloth,new Vector3(0,0,90));
            for(int side=-1;side<=1;side+=2)
            {
                if(type==ZombieType.Boss||type==ZombieType.Brute)
                {
                    ZSRVisuals.MeshPart("shoulder_shell","deformed bone shoulder",torso,new Vector3(side*.62f,1.89f,0),
                        new Vector3(1.18f,1.05f,1.1f),skin);
                    for(int spike=0;spike<3;spike++)
                        ZSRVisuals.MeshPart("mutant_spike","spinal protrusion",torso,
                            new Vector3(side*(.22f+spike*.13f),1.91f,-.26f),new Vector3(.30f,.42f,.27f),ZSRVisuals.Blood,
                            new Vector3(29+spike*11,0,side*20));
                }
                if(type==ZombieType.Armored)
                    ZSRVisuals.MeshPart("shoulder_shell","old riot armor",torso,new Vector3(side*.43f,1.78f,.02f),
                        new Vector3(.95f,.85f,.95f),ZSRVisuals.Armor);
                if(type==ZombieType.Toxic)
                    ZSRVisuals.Sphere("bioluminescent infection",torso,new Vector3(side*.21f,1.57f,.29f),
                        new Vector3(.16f,.20f,.09f),ZSRVisuals.ToxicGlow);
            }
            if(type==ZombieType.Armored)
            {
                ZSRVisuals.MeshPart("shoulder_shell","broken front breastplate",torso,new Vector3(0,1.52f,.35f),
                    new Vector3(1.20f,.60f,.50f),ZSRVisuals.MetalWorn);
            }
            if(type==ZombieType.Toxic)
            {
                ZSRVisuals.Sphere("pulsing toxin sack",torso,new Vector3(0,1.64f,-.30f),new Vector3(.31f,.38f,.21f),ZSRVisuals.ToxicGlow);
            }
            head=ZSRVisuals.Pivot("zombie cervical spine",torso,new Vector3(0,2.14f,.025f));
            ZSRVisuals.MeshPart("infected_face","anatomical infected skull",head,new Vector3(0,.04f,0),
                new Vector3(.86f,.86f,.86f),skin);
            for(int side=-1;side<=1;side+=2)
            {
                ZSRVisuals.Sphere("glowing eye",head,new Vector3(side*.12f,.11f,.255f),new Vector3(.055f,.046f,.031f),
                    type==ZombieType.Toxic?ZSRVisuals.ToxicGlow:ZSRVisuals.RedGlow);
            }
            if(type==ZombieType.Boss)
                ZSRVisuals.MeshPart("mutant_spike","crown mutant spike",head,new Vector3(0,.43f,-.08f),
                    new Vector3(.43f,.43f,.43f),ZSRVisuals.Blood);
            armL=ZombieArm(-1,skin);armR=ZombieArm(1,skin);
            legL=ZombieLeg(-1,cloth,skin);legR=ZombieLeg(1,cloth,skin);
            phase=Random.Range(0f,6.283f);
        }
        Transform ZombieArm(int side,Material skin)
        {
            var pivot=ZSRVisuals.Pivot(side<0?"left infected arm":"right infected arm",torso,new Vector3(side*.50f,1.88f,0));
            ZSRVisuals.MeshPart("infected_arm","rotting biceps and forearm",pivot,new Vector3(0,-.54f,.13f),
                Vector3.one,skin);
            ZSRVisuals.MeshPart("claw","infected fingers",pivot,new Vector3(0,-1.04f,.22f),new Vector3(.72f,.58f,.74f),skin,new Vector3(180,0,0));
            return pivot;
        }
        Transform ZombieLeg(int side,Material cloth,Material skin)
        {
            var pivot=ZSRVisuals.Pivot(side<0?"left infected leg":"right infected leg",body,new Vector3(side*.23f,1.03f,0));
            ZSRVisuals.MeshPart("infected_leg","tattered leg musculature",pivot,new Vector3(0,-.45f,0),Vector3.one,cloth);
            ZSRVisuals.MeshPart("tactical_boot","ragged shoe",pivot,new Vector3(0,-.91f,.08f),new Vector3(.68f,.50f,.65f),ZSRVisuals.ZombieDark);
            return pivot;
        }

        public void Activate(float x, float z, int level) => Activate(x, z, new ZSRLevelPlan(level));

        internal void Activate(float x, float z, ZSRLevelPlan plan)
        {
            // Change the starting foot on reuse without consuming gameplay RNG
            // or changing stride length, speed or the attack timeline.
            phase = Mathf.Repeat(phase + 2.399963f, 2f * Mathf.PI);
            levelPlan = plan;
            courseZ = z;
            transform.rotation = Quaternion.Euler(0, 180, 0);
            maxHitPoints = plan.EnemyHealth(Kind);
            hitPoints = maxHitPoints;
            walkSpeed = ZSRDepthMap.CoursePursuit(Kind, plan.EnemySpeedScale);
            float contact = Kind == ZombieType.Brute ? .86f : .62f;
            depthMap = ZSRDepthMap.Infected(plan.Speed, Kind, walkSpeed, plan.EnemySpeedScale,
                Kind == ZombieType.Boss ? 12f : contact, Kind == ZombieType.Boss ? 8f : contact);
            transform.position = new Vector3(x, 0f, depthMap.ToMeters(courseZ));
            var game = ZSRGame.Instance;
            physicalPursuit = game == null ? 0f : depthMap.Travel(Kind == ZombieType.Boss ? 2.5f : game.RunSpeed + walkSpeed) -
                game.PavementSpeed;
            motion.Reset(Kind);
            CrowdSteering = 0f;
            bossWarningLocked = false;
            bossAttacks = 0;
            TravelVelocity = game == null ? Vector3.zero : Vector3.back * (physicalPursuit + game.PavementSpeed);
            Alive = true; contacted = false; attackTelegraphed = false; stagger = 0; deathTime = 0; clock = phase; attackTimer = 2f;
            if(body!=null){body.localEulerAngles=Vector3.zero;body.localPosition=Vector3.zero;}
            if (rigged != null) {rigged.transform.localPosition = Vector3.zero;rigged.transform.localRotation = Quaternion.identity;}
            if(torso!=null)torso.localEulerAngles=Vector3.zero;
            gameObject.SetActive(true);
            if (rigged != null) rigged.PlayRun();
            if (production != null) production.PlayRun(phase / (2f * Mathf.PI));
        }

        // Approximate the surface of each animated torso in world metres.
        // Calibrate along the muzzle-to-aim ray so the visual terminates at the
        // same point at which the hit/cover decision was made.
        internal Vector3 ShotSurface(Vector3 from)
        {
            var aim = AimPoint;
            Vector3 offset = from - aim;
            float width = Kind == ZombieType.Boss ? .91f : Kind == ZombieType.Brute ? .57f : .32f;
            float height = Kind == ZombieType.Boss ? .83f : Kind == ZombieType.Crawler ? .31f : .42f;
            float depth = Kind == ZombieType.Boss ? .58f : Kind == ZombieType.Crawler ? .43f : width * .73f;
            float length = new Vector3(offset.x / width, offset.y / height, offset.z / depth).magnitude;
            return aim + offset / Mathf.Max(1f, length);
        }

        public void TakeHit(int damage, Vector3 source) => TakeHit(damage, source, AimPoint);

        internal void TakeBlast(int damage, Vector3 center, float pressure)
        {
            TakeHit(damage, center, AimPoint, Mathf.Clamp01(pressure));
        }

        internal void TakeHit(int damage, Vector3 source, Vector3 impact, float pressure = 0f)
        {
            if (!Alive || damage <= 0) return;
            hitPoints -= ZSRGame.Instance.Protect(this,damage);
            stagger = Mathf.Min(1f, stagger + .40f);
            Vector3 direction = transform.position - source;
            bool flinch = motion.Hit(new Vector2(direction.x, direction.z), damage, maxHitPoints, pressure);
            ZSRGame.Instance.SpawnImpact(impact, Kind == ZombieType.Armored, impact - source);
            if (hitPoints > 0 && flinch)
            {
                if (production != null) production.Hit();
                if (rigged != null) rigged.Hit();
            }
            if (hitPoints <= 0)
            {
                Fall();
                ZSRGame.Instance.OnZombieKilled(this);
            }
        }

        void Fall()
        {
            Alive = false;
            deathTime = .95f; // The authored collapse lasts 21 frames at 30 Hz.
            motion.Fall(physicalPursuit, depthMap.Ratio);
            if (rigged != null) rigged.Die();
            if (production != null) production.Die();
        }

        void FaceTravel()
        {
            // Only the legacy path has to bank the whole character about
            // the road. The shipped take absorbs hits above the planted hips.
            transform.rotation = Quaternion.Euler(poseOnBones ? 0f : motion.Pitch,
                180f - motion.Yaw, poseOnBones ? 0f : motion.Roll);
        }

        void Update()
        {
            if (ZSRGame.Instance == null || !ZSRGame.Instance.IsRunning || body == null) return;
            float dt = ZSRGame.Instance.FrameStep;
            if (dt <= 0f) return;
            if (!Alive)
            {
                deathTime -= dt;
                float t = 1 - Mathf.Clamp01(deathTime / .95f);
                if (rigged == null && production == null) body.localEulerAngles = new Vector3(t * 75, 0, t * 54);
                Vector2 slide = motion.Slide(ZSRGame.Instance.PavementSpeed, dt);
                Vector3 landing = transform.position + new Vector3(slide.x, 0, slide.y);
                landing.x = Mathf.Clamp(landing.x, -4.45f, 4.45f);
                transform.position = landing;
                FaceTravel();
                if (deathTime <= 0) ZSRGame.Instance.RecycleZombie(this);
                return;
            }

            var game = ZSRGame.Instance;
            Vector3 previous = transform.position;
            float heroX = game.Hero.PositionX;
            float aimX=heroX;
            float factor=Pursuit(game,dt,ref aimX);
            if(!Alive)return;
            float courseApproach = game.RunSpeed + walkSpeed*factor;
            physicalPursuit = factor <= 0f || Kind == ZombieType.Boss ? 0f : depthMap.Travel(courseApproach) - game.PavementSpeed;
            // A stunned enemy stands on the asphalt. Course units are different
            // for every enemy type. An anchored boss holds the standoff instead.
            Vector2 travel = factor <= 0f
                ? motion.FrozenStep(game.PavementSpeed, depthMap.Ratio, dt)
                : motion.Pursue(aimX - previous.x, physicalPursuit, courseApproach, dt, CrowdSteering, depthMap.Ratio);
            courseZ += travel.y;
            if (Kind == ZombieType.Boss) courseZ = Mathf.Max(12f, courseZ);
            float requestedX = previous.x + travel.x;
            Vector3 p = new Vector3(Mathf.Clamp(requestedX, -4.45f, 4.45f), Jump, depthMap.ToMeters(courseZ));
            if (p.x != requestedX) motion.BlockSide(requestedX - p.x);
            float dx = heroX - p.x;
            TravelVelocity = (p - previous) / dt;
            // Knockback moves the body but must not run the leg clip backwards.
            // Only the anchored boss deliberately backpedals on the moving road.
            if (Kind == ZombieType.Boss) physicalPursuit = -TravelVelocity.z - game.PavementSpeed;
            float signedCadence = ZSRHeroGait.InfectedCadence(Kind, physicalPursuit, motion.SideSpeed);
            transform.position = p;
            FaceTravel();
            if (production != null)
            {
                if (factor > 0f) production.Tick(true, signedCadence);
                production.SetZombieMovementStyle(Kind);
            }
            else if (rigged != null)
            {
                rigged.SetRunningSpeed(Mathf.Abs(signedCadence));
                if (Kind == ZombieType.Crawler)
                {
                    rigged.transform.localPosition = new Vector3(0, -.32f, 0);
                    rigged.transform.localEulerAngles = new Vector3(56f, 0, 0);
                }
            }
            else if (production == null)
            {
            clock += dt * (Kind == ZombieType.Runner ? 15f : Kind == ZombieType.Boss ? 3.8f : 8.5f);
            float gait = Mathf.Sin(clock);
            legL.localEulerAngles = new Vector3(gait * 32f, 0, 0);
            legR.localEulerAngles = new Vector3(-gait * 32f, 0, 0);
            // Relaxed, asymmetric infected arms instead of a permanent 'hands up' pose.
            float armSwing = Kind == ZombieType.Runner ? 27f : Kind == ZombieType.Brute ? 9f : 18f;
            armL.localEulerAngles = new Vector3(-9f + gait * armSwing, 0, -8);
            armR.localEulerAngles = new Vector3(-15f - gait * armSwing * .7f, 0, 11);
            head.localEulerAngles = new Vector3(-5, Mathf.Sin(clock * .4f) * 12, 0);
            stagger = Mathf.MoveTowards(stagger, 0, dt * 3.8f);
            body.localPosition = new Vector3(0, Mathf.Abs(gait) * .045f, 0);
            torso.localEulerAngles = Kind==ZombieType.Crawler?
                new Vector3(62f-stagger*16f,gait*7f,stagger*9f):
                new Vector3(6 - stagger * 35, gait * 5, stagger * 23);
            if(Kind==ZombieType.Crawler)body.localPosition=new Vector3(0,-.34f+Mathf.Abs(gait)*.04f,0);
            }

            if (factor <= 0f)
            {
                if (p.z <= 0f) contacted = true;
                if (Kind != ZombieType.Boss && p.z < -2.2f) game.RecycleZombie(this);
                return;
            }
            if (Kind == ZombieType.Toxic && !contacted && courseZ > 1.25f)
            {
                // Scale the approach distance with road speed so the wind-up remains visible.
                float approach = 5f + (game.RunSpeed + walkSpeed) * .9f;
                if (!attackTelegraphed && courseZ < approach && Mathf.Abs(dx) < 2.2f)
                {
                    attackTelegraphed = true;
                    spitLane = heroX;
                    attackTimer = .42f;
                    if (production != null) production.Attack();
                    game.ToxicBurst(production != null ? production.MouthPosition : AimPoint);
                }
                else if (attackTelegraphed)
                {
                    attackTimer -= dt;
                    if (attackTimer <= 0f)
                    {
                        contacted = true;
                        game.LaunchToxicSpit(production != null ? production.MouthPosition : AimPoint, spitLane);
                    }
                }
            }
            if (Kind == ZombieType.Boss && courseZ <= 12.1f)
                TickBossStrike(game, p, dt);
            float halfDepth = Kind == ZombieType.Brute ? .86f : .62f;
            // Course and scene metres coincide at the contact anchor. This
            // frame's LateUpdate already advances the reach by one step.
            if (Kind != ZombieType.Boss && Kind != ZombieType.Toxic && courseZ > 0f &&
                courseZ <= halfDepth + courseApproach * (motion.ReachTime - dt) &&
                Mathf.Abs(dx) < 1.25f && !attackTelegraphed)
            {
                attackTelegraphed = true;
                if (production != null) production.Attack();
            }
            // Test a swept body footprint against the runner's movement in this frame.
            // Matching the forward reach to the body removes damage from passing in another lane.
            var player = ZSRGame.Instance.Hero;
            float halfWidth = Kind == ZombieType.Brute ? 1.02f : .59f;
            var from = new Vector2((previous.x - player.PreviousX) / halfWidth, previous.z / halfDepth);
            var to = new Vector2((p.x - player.PositionX) / halfWidth, p.z / halfDepth);
            Vector2 path = to - from;
            float nearest = path.sqrMagnitude > .0001f ? Mathf.Clamp01(-Vector2.Dot(from, path) / path.sqrMagnitude) : 0f;
            if (Kind != ZombieType.Boss && !contacted && (from + path * nearest).sqrMagnitude <= 1f)
            {
                contacted = true;
                if (!attackTelegraphed && production != null) production.Attack();
                var kind = Kind == ZombieType.Walker || Kind == ZombieType.Crawler ? ZSRDamageKind.Bite : ZSRDamageKind.Claw;
                int before = player.Health;
                game.HurtPlayer(Kind == ZombieType.Brute ? 25 : Kind == ZombieType.Armored ? 16 :
                    Kind == ZombieType.Runner ? 12 : 8, kind, p.x);
                if (player.Health < before) AfterContact(game);
                // Let the authored strike finish before the actor leaves the road.
            }
            if (Kind != ZombieType.Boss && !contacted && previous.z > 0f && p.z <= 0f)
            {
                // Both bodies move. Evaluate the dodge on the same sweep as the strike.
                float crossing = previous.z / (previous.z - p.z);
                float at = Mathf.Lerp(previous.x, p.x, crossing);
                float gap = Mathf.Abs(Mathf.Lerp(player.PreviousX, player.PositionX, crossing) - at);
                if (gap > halfWidth && gap < halfWidth + .38f) game.NearMiss(at);
            }
            // Enemies that missed the player must leave the active list and return to the pool.
            // Without this, after a few waves the 44-enemy cap stopped all subsequent spawns.
            if (Kind != ZombieType.Boss && p.z < -2.2f)
                ZSRGame.Instance.RecycleZombie(this);
        }

        void TickBossStrike(ZSRGame game, Vector3 position, float dt)
        {
            attackTimer -= dt;
            if (!bossWarningLocked)
            {
                int pattern = game.Run.BossKind(levelPlan.Level);
                bool aimed = pattern != 0 && ((bossAttacks & 1) != 0 || (pattern == 3 && bossAttacks % 4 == 2));
                if (attackTimer > ZSRBossStrike.WarningSeconds(aimed)) return;
                bossStrike = new ZSRBossStrike(aimed, aimed ? game.Hero.PositionX : position.x);
                bossWarningLocked = true;
            }
            if (!attackTelegraphed && attackTimer <= .49f)
            {
                attackTelegraphed = true;
                if (production != null) production.Attack();
            }
            if (attackTimer > 0f)
            {
                game.WarnBossStrike(bossStrike.Center, position.z, bossStrike.HalfWidth,
                    1f - attackTimer / bossStrike.Windup, bossStrike.Aimed);
                return;
            }

            // Warning and damage share the same locked strip. Once a player
            // escapes it there is no late homing that cancels the dodge.
            attackTimer += levelPlan.BossAttackDelay;
            bossWarningLocked = attackTelegraphed = false;
            bossAttacks++;
            int kind = game.Run.BossKind(levelPlan.Level);
            if ((kind == 2 && bossAttacks % 3 == 2) || (kind == 3 && bossAttacks % 3 == 1))
                game.CallPack(position.x, ZombieType.Runner);
            game.BossStrike(bossStrike.Center, bossStrike.Aimed ? 1.15f : position.z - .72f);
            if (bossStrike.Hits(game.Hero.PositionX))
                game.HurtPlayer(levelPlan.Level >= 15 ? 18 : 15, ZSRDamageKind.Slam, bossStrike.Center);
            else { game.Notify("УДАР МУТАНТА МИМО", .9f); game.NearMiss(bossStrike.Center); }
        }
    }
}
