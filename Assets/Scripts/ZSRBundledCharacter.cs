using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace ZombieSurvivalRun
{
    /// <summary>Plays the authored timeline shipped inside each character FBX.</summary>
    public sealed class ZSRBundledCharacter : MonoBehaviour
    {
        enum Motion { Idle, Move, Fire, Reload, Hit, Attack, Death, Medkit, Throw, Walk, WalkFire }
        const float Fps = 30f;
        const string ResourceRoot = "ProductionArt/";
        static readonly int[] Starts = { 0, 32, 58, 84, 116, 126, 146, 170, 198, 218, 254 };
        static readonly int[] Durations = { 30, 24, 24, 30, 8, 18, 21, 24, 18, 34, 34 };
        static Material atlasMaterial;
        static readonly Dictionary<string, AnimationClip> Takes = new();

        PlayableGraph graph;
        AnimationMixerPlayable mixer;
        AnimationClipPlayable currentPose, previousPose;
        AnimationLayerMixerPlayable heroLayers;
        AnimationMixerPlayable lowerBody;
        AnimationClipPlayable legRun, legWalk;
        AvatarMask legMask, leftMask, rightMask;
        AnimationClipPlayable leftRun, rightRun;
        float walkBlend, legWeight, surgeLean;
        Motion motion, sampledMotion, outgoingMotion;
        float age, gaitPhase, blend, blendDuration = .09f, rate = 1f, actionSpeed = 1f, steeringRoll;
        float desiredRate = 1f;
        bool moving, hero, firing, walking, hasItemClips, hasWalkClips, shotPending;
        Motion Locomotion => walking ? Motion.Walk : Motion.Move;
        Motion Shooting => walking ? Motion.WalkFire : Motion.Fire;
        static bool IsShooting(Motion value) => value == Motion.Fire || value == Motion.WalkFire;
        static bool IsGait(Motion value) => value == Motion.Move || value == Motion.Walk || IsShooting(value);
        ZSRStrideContacts strideContacts;
        Transform muzzleFlash, weaponSocket, barrelRotor, spine, head, footLeft, footRight;
        float barrelSpeed, barrelAngle;
        float flashTime, recoil, aimTime, kick;
        Vector3 aimPoint;
        Quaternion socketRest;
        Vector3 socketPosition;
        Transform supportUpper, supportLower, supportHand;
        Vector3 supportPoint;
        Quaternion supportRotation, sampledSupportUpper, sampledSupportLower, sampledSupportHand;
        float supportWeight;
        bool sampledSupport;
        Transform chest, clavicleLeft, clavicleRight, upperRight, forearmRight;
        Quaternion sampledSpine, sampledHead, sampledChest, sampledClavicleLeft, sampledClavicleRight, sampledUpperRight, sampledForearmRight, sampledRightHand;
        bool sampledUpperBody;
        ZSRZombie infected;
        const float FlashDuration = .045f;
        internal float FlashIntensity => firing ? Mathf.Clamp01(flashTime / FlashDuration) : 0f;
        internal Transform LeftAnkle => footLeft;
        internal Transform RightAnkle => footRight;
        internal Transform LeftContact { get; private set; }
        internal Transform RightContact { get; private set; }
        internal Transform ReliefAnchor {get; private set;}
        float swingWeight, leftSide;
        float trailingArm, lastArmTarget;
        bool armSampled;
        readonly ZSRUpperBodyAim upperAim = new();
        float breathPhase, retractedDistance;

        void RestoreSampledPose()
        {
            // Constant animation tracks can be omitted by the FBX importer.
            // Undo the previous frame's steering before evaluating that sparse take.
            if (!sampledUpperBody) return;
            spine.localRotation = sampledSpine;
            head.localRotation = sampledHead;
            if (chest != null) chest.localRotation = sampledChest;
            if (clavicleLeft != null) clavicleLeft.localRotation = sampledClavicleLeft;
            if (clavicleRight != null) clavicleRight.localRotation = sampledClavicleRight;
            if (upperRight != null) upperRight.localRotation = sampledUpperRight;
            if (!hero && supportUpper != null) supportUpper.localRotation = sampledSupportUpper;
            if (forearmRight != null && weaponSocket != null)
            {
                forearmRight.localRotation = sampledForearmRight;
                weaponSocket.parent.localRotation = sampledRightHand;
            }
        }

        public SkinnedMeshRenderer PrimarySkin { get; private set; }
        public Transform Mouth { get; private set; }
        public Transform Muzzle { get; private set; }
        public Transform ItemHand => supportHand;

        public static ZSRBundledCharacter Create(Transform parent, string name, bool hero, WeaponType weapon)
        {
            string path = ResourceRoot + name;
            var model = Resources.Load<GameObject>(path);
            if (!Takes.TryGetValue(path, out var take))
            {
                foreach (var clip in Resources.LoadAll<AnimationClip>(path))
                {
                    if (clip.legacy || clip.name.StartsWith("__preview__") || clip.length < 5.5f) continue;
                    take = clip;
                    Takes.Add(path, take);
                    break;
                }
            }
            if (model == null || take == null)
            {
                Debug.LogWarning("[ZSR ART] Shipped rig or motion take missing for " + name + ".");
                return null;
            }

            var root = new GameObject(name + " / skinned character");
            root.transform.SetParent(parent, false);
            var placement = ZSRVisuals.Pivot("Model alignment", root.transform, Vector3.zero);
            var instance = Instantiate(model, placement, false);
            var skins = instance.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            SkinnedMeshRenderer skin = null;
            foreach (var candidate in skins)
                if (skin == null || candidate.name.EndsWith("_LOD0")) skin = candidate;
            // Capture the authored hierarchy before adding runtime effects or equipment.
            var hierarchy = instance.GetComponentsInChildren<Transform>(true);
            var bones = IndexBones(hierarchy);
            var pelvis = bones.GetValueOrDefault("Pelvis");
            var forward = bones.GetValueOrDefault("ForwardMarker");
            var grip = hero ? bones.GetValueOrDefault("WeaponGrip") : null;
            var barrel = hero ? bones.GetValueOrDefault("WeaponForward") : null;
            var gripHand = hero ? bones.GetValueOrDefault("HandR") : null;
            var head = bones.GetValueOrDefault("Head");
            var leftAnkle = bones.GetValueOrDefault("FootL");
            var rightAnkle = bones.GetValueOrDefault("FootR");
            if (skin == null || pelvis == null || forward == null || head == null ||
                leftAnkle == null || rightAnkle == null || (hero && (grip == null || barrel == null || gripHand == null)) ||
                !AlignRig(placement, name, pelvis, forward, head, leftAnkle, rightAnkle))
            {
                Debug.LogError("[ZSR ART] Invalid rig hierarchy in " + name + ".");
                if (Application.isPlaying) Destroy(root);
                else DestroyImmediate(root);
                return null;
            }

            if (atlasMaterial == null)
            {
                var characterShader = Resources.Load<Shader>(ResourceRoot + "ZSRCharacter");
                if (characterShader == null || !characterShader.isSupported)
                    Debug.LogWarning("[ZSR ART] Character shader unavailable. Using the project Lit material.");
                atlasMaterial = ZSRVisuals.MatWithTexture(Color.white, ResourceRoot + "CharacterAtlas", .17f,
                    missingTextureColor: new Color(.23f, .26f, .29f), customShader: characterShader);
                if (atlasMaterial.HasProperty("_BumpScale")) atlasMaterial.SetFloat("_BumpScale", .56f);
                atlasMaterial.name = "ZSR Character Atlas / shared";
                var surface = Resources.Load<Texture2D>(ResourceRoot + "CharacterAtlas_surface");
                if (surface != null && atlasMaterial.HasProperty("_MetallicGlossMap"))
                {
                    atlasMaterial.SetTexture("_MetallicGlossMap", surface);
                    atlasMaterial.SetFloat("_Smoothness", 1f);
                    atlasMaterial.EnableKeyword("_METALLICSPECGLOSSMAP");
                }
                var emission = Resources.Load<Texture2D>(ResourceRoot + "CharacterAtlas_emission");
                if (emission != null && atlasMaterial.HasProperty("_EmissionMap"))
                {
                    atlasMaterial.SetTexture("_EmissionMap", emission);
                    atlasMaterial.SetColor("_EmissionColor", new Color(1.25f, .54f, .28f));
                    atlasMaterial.EnableKeyword("_EMISSION");
                }
            }
            foreach (var renderer in skins) renderer.sharedMaterial = atlasMaterial;
            if (hero && ZSRGame.Instance != null)
            {
                int id = name == "Max" ? 0 : 1;
                if (ZSRGame.Instance.Read("skin"+id)==1 && ZSRGame.Instance.Read("hero"+id)>=10)
                {
                    var palette = new MaterialPropertyBlock();
                    palette.SetColor("_BaseColor",id==0 ? new Color(.73f,1.08f,1.23f) : new Color(1.25f,.93f,.69f));
                    foreach (var renderer in skins) renderer.SetPropertyBlock(palette);
                }
            }
            // Both packs, their fittings and Eva's yoke are part of the FBX skin.
            var gear = hero ? MountRescueKit(name,bones) : ZSRInfectedRelief.Attach(name, root.transform, bones, atlasMaterial);
            ConfigureDistanceModels(instance, skins, gear, name == "Boss" || name == "Toxic" ? 1 : 0);

            var animator = instance.GetComponent<Animator>();
            if (animator == null) animator = instance.AddComponent<Animator>();
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;

            var actor = root.AddComponent<ZSRBundledCharacter>();
            actor.hero = hero;
            actor.ReliefAnchor = gear != null ? gear.transform : null;
            actor.PrimarySkin = skin;
            var mouth = new GameObject("Mouth / attack origin").transform;
            mouth.SetParent(head,false);
            mouth.position = head.position + root.transform.TransformVector(new Vector3(0,.10f,.115f));
            actor.Mouth = mouth;
            actor.spine = bones.GetValueOrDefault("Spine");
            actor.head = head;
            actor.chest = bones.GetValueOrDefault("Chest");
            actor.upperRight = bones.GetValueOrDefault("UpperArmR");
            actor.footLeft = leftAnkle;
            actor.footRight = rightAnkle;
            // The stance side is fixed at bind time even as ankles cross.
            actor.leftSide = Mathf.Sign(root.transform.InverseTransformVector(
                leftAnkle.position - rightAnkle.position).x);
            if (hero)
            {
                actor.clavicleLeft = bones.GetValueOrDefault("ClavicleL");
                actor.clavicleRight = bones.GetValueOrDefault("ClavicleR");
                actor.forearmRight = bones.GetValueOrDefault("ForearmR");
                actor.strideContacts = new ZSRStrideContacts(leftAnkle, rightAnkle, pelvis, root.transform);
                ZSRSecondaryMotion.Attach(root.transform, head,
                    bones.GetValueOrDefault("HairTie"), bones.GetValueOrDefault("HairTail"));
            }
            else
            {
                actor.infected = parent.GetComponent<ZSRZombie>();
                bool crawling = actor.infected != null && actor.infected.Kind == ZombieType.Crawler;
                actor.LeftContact = crawling ? bones.GetValueOrDefault("HandL") : leftAnkle;
                actor.RightContact = crawling ? bones.GetValueOrDefault("HandR") : rightAnkle;
                actor.supportUpper = bones.GetValueOrDefault("UpperArmL");
            }
            actor.hasItemClips = hero && take.length >= 7.16f;
            actor.hasWalkClips = hero && take.length >= 9.59f;
            // Calibrate from the first authored pose, not the imported bind pose.
            // The runtime gun follows the deforming wrist directly; auxiliary
            // aim markers must not cancel the hand's running rotation.
            var culling = animator.cullingMode;
            if (Application.isPlaying)
            {
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                actor.CreateGraph(animator, take, hierarchy, actor.spine,
                    name == "Crawler" ? bones.GetValueOrDefault("ClavicleL") : null);
            }
            if (hero) actor.AttachWeapon(grip, barrel, gripHand, weapon, bones);
            animator.cullingMode = culling;
            return actor;
        }

        static void ConfigureDistanceModels(GameObject model, SkinnedMeshRenderer[] skins, Renderer gear,
            int gearLastLOD)
        {
            if (skins.Length < 3) return;
            var levels = new LOD[3];
            float[] coverage = { .12f, .045f, .007f };
            for (int index = 0; index < levels.Length; index++)
            {
                SkinnedMeshRenderer renderer = null;
                foreach (var candidate in skins)
                    if (candidate.name.EndsWith("_LOD" + index)) renderer = candidate;
                if (renderer == null) return;
                // Keep elbow, hip and knee weights close up, even on Android Medium (two bones).
                renderer.quality = index == 0 ? SkinQuality.Bone4 : SkinQuality.Auto;
                bool hasGear = gear != null && index <= gearLastLOD;
                var parts = new Renderer[hasGear ? 2 : 1];
                parts[0] = renderer;
                if (hasGear) parts[1] = gear;
                levels[index] = new LOD(coverage[index], parts);
            }
            var group = model.GetComponent<LODGroup>();
            if (group == null) group = model.AddComponent<LODGroup>();
            group.SetLODs(levels);
            group.RecalculateBounds();
        }

        internal static bool AlignRig(Transform placement, string name, Transform pelvis, Transform marker,
            Transform head, Transform leftAnkle, Transform rightAnkle)
        {
            // Work in the actor's local units. The enemy class scale and the
            // imported FBX root's axis/unit transforms both remain intact.
            var actor = placement.parent;
            Vector3 ankles = (leftAnkle.position + rightAnkle.position) * .5f;
            var rise = actor.InverseTransformVector(head.position - ankles);
            var forward = actor.InverseTransformVector(marker.position - pelvis.position);
            if (rise.sqrMagnitude < .00000001f) return false;
            Vector3 up = rise.normalized;
            forward = Vector3.ProjectOnPlane(forward, up);
            if (forward.sqrMagnitude < .00000001f) return false;

            float height = name switch
            {
                "Eva" => 1.81f, "Max" => 1.94f, "Walker" => 1.89f, "Runner" => 1.86f,
                "Armored" => 1.98f, "Brute" => 2.10f, "Toxic" => 1.84f,
                "Crawler" => 1.72f, "Boss" => 2.14f, _ => 1.90f
            };
            const float ankleHeight = .095f;
            float rigToGameUnits = (height * .86f - ankleHeight) / rise.magnitude;
            if (float.IsNaN(rigToGameUnits) || rigToGameUnits < .0001f || rigToGameUnits > 1000f)
                return false;

            placement.localRotation = Quaternion.Inverse(Quaternion.LookRotation(forward, up));
            placement.localScale = Vector3.one * rigToGameUnits;
            var planted = actor.InverseTransformPoint((leftAnkle.position + rightAnkle.position) * .5f);
            placement.localPosition = new Vector3(-planted.x, ankleHeight - planted.y, -planted.z);
            return true;
        }

        static Dictionary<string, Transform> IndexBones(Transform[] hierarchy)
        {
            var bones = new Dictionary<string, Transform>(hierarchy.Length);
            // Preserve the first depth-first match when an FBX repeats a name.
            foreach (var bone in hierarchy) bones.TryAdd(bone.name, bone);
            return bones;
        }

        void AttachWeapon(Transform grip, Transform barrel, Transform hand, WeaponType weapon,
            Dictionary<string, Transform> bones)
        {
            var socket = new GameObject("Weapon grip").transform;
            socket.SetParent(hand, false);
            socket.localPosition = hand.InverseTransformPoint(grip.position);
            socketPosition = socket.localPosition;
            weaponSocket = socket;
            socket.rotation = Quaternion.LookRotation(barrel.position - grip.position, transform.up);
            socketRest = socket.localRotation;
            if (forearmRight != null)
            {
                sampledForearmRight = forearmRight.localRotation;
                sampledRightHand = hand.localRotation;
            }
            Vector3 referenceScale = transform.lossyScale;
            Vector3 socketScale = socket.lossyScale;
            socket.localScale = new Vector3(
                referenceScale.x / Mathf.Max(.0001f, Mathf.Abs(socketScale.x)),
                referenceScale.y / Mathf.Max(.0001f, Mathf.Abs(socketScale.y)),
                referenceScale.z / Mathf.Max(.0001f, Mathf.Abs(socketScale.z)));
            supportUpper = bones.GetValueOrDefault("UpperArmL");
            supportLower = bones.GetValueOrDefault("ForearmL");
            supportHand = bones.GetValueOrDefault("HandL");
            if (supportHand != null)
            {
                supportPoint = socket.InverseTransformPoint(supportHand.position);
                supportRotation = Quaternion.Inverse(socket.rotation)*supportHand.rotation;
                // Each weapon has its own support location. A pistol is held
                // with joined hands; its support hand must not reach past the muzzle.
                if (weapon == WeaponType.Pistol)
                {
                    supportPoint += new Vector3(.035f,-.015f,-.250f);
                    supportRotation = Quaternion.LookRotation(new Vector3(.03f,-1f,.22f),new Vector3(1f,.03f,0f)) *
                        Quaternion.Inverse(Quaternion.LookRotation(new Vector3(1f,.08f,.12f),new Vector3(-.08f,1f,0f))) * supportRotation;
                }
                else if (weapon == WeaponType.Shotgun) supportPoint += new Vector3(0f,0f,.030f);
                else if (weapon == WeaponType.Minigun) supportPoint += new Vector3(-.010f,0f,.040f);
            }
            kick = weapon switch
            {
                WeaponType.Pistol => .043f, WeaponType.Shotgun => .105f,
                WeaponType.Minigun => .025f, _ => .057f
            };
            var gun = ZSRVisuals.Rifle(socket, weapon);
            float weaponScale = weapon switch
            {
                WeaponType.Pistol => .37f, WeaponType.Rifle => .51f,
                WeaponType.Shotgun => .55f, WeaponType.Minigun => .60f, _ => .51f
            };
            gun.localScale = Vector3.one * weaponScale;
            gun.localPosition = Vector3.up * .065f;
            if (weapon == WeaponType.Minigun)
            {
                foreach (var part in gun.GetComponentsInChildren<MeshFilter>())
                {
                    if (part.name != "detailed steel barrel") continue;
                    barrelRotor = ZSRVisuals.Pivot("Barrel rotor",gun,new Vector3(0,.04f,0));
                    part.transform.SetParent(barrelRotor,false);
                    part.transform.localPosition = new Vector3(0,-.04f,0);
                    break;
                }
            }
            var muzzle = new Vector3(0f, .04f, .65f);
            float maxZ = float.NegativeInfinity;
            foreach (var filter in gun.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh == null) continue;
                Bounds bounds = filter.sharedMesh.bounds;
                // The rifle's tip sits on the axis authored into both barrel rings.
                float axisY = .04f;
                Vector3 end = filter.transform.TransformPoint(new Vector3(bounds.center.x, axisY, bounds.max.z));
                Vector3 tip = socket.InverseTransformPoint(end);
                if (tip.z <= maxZ) continue;
                maxZ = tip.z;
                muzzle = tip + Vector3.forward * .025f;
            }
            if (ZSRGame.Instance != null)
                MountMods(socket, weapon, ZSRGame.Instance.Run, ref muzzle);
            Muzzle = ZSRVisuals.Pivot("Muzzle", socket, muzzle);
            muzzleFlash = ZSRVisuals.Pivot("Muzzle flash", Muzzle, Vector3.zero);
            if (ZSRGame.Instance == null || !ZSRGame.Instance.Run.Has(2))
                ZSRCombatArt.MuzzlePlume(muzzleFlash, weapon);
            muzzleFlash.gameObject.SetActive(false);
        }

        // Fit to the authored Pack bone in bind space. A 40 cm forward marker
        // supplies both unit conversion and handedness through FBX import.
        static MeshRenderer MountRescueKit(string actor, Dictionary<string, Transform> bones)
        {
            if (!bones.TryGetValue("Pack",out var pack)) return null;
            Vector3 forward=pack.InverseTransformPoint(bones["ForwardMarker"].position)
                          -pack.InverseTransformPoint(bones["Pelvis"].position);
            Vector3 up=pack.InverseTransformPoint(bones["Head"].position)
                      -pack.InverseTransformPoint(bones["Chest"].position);
            up=Vector3.ProjectOnPlane(up,forward);
            if (forward.sqrMagnitude<1e-8f || up.sqrMagnitude<1e-8f) return null;
            var kit=ZSRVisuals.MeshPart("relic_"+actor,"Rescue lantern and folded map",pack,
                Vector3.zero,Vector3.one*(forward.magnitude/.40f),atlasMaterial);
            kit.transform.localRotation=Quaternion.LookRotation(forward,up);
            var renderer=kit.GetComponent<MeshRenderer>();
            if (renderer!=null) renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            return renderer;
        }

        // All anchors use grip space, including the tracer and the flash. Only
        // build a module once, when this weapon is mounted for a new run.
        void MountMods(Transform socket, WeaponType weapon, ExpeditionRun run, ref Vector3 tip)
        {
            if (run.mods==0) return;
            var mounts=new ZSRWorkshop(weapon,tip);
            for (int id=0;id<8;id++)
            {
                if (!run.Has(id)) continue;
                var pose=mounts.Part(id,run.mods);
                var part=ZSRVisuals.MeshPart("mod_"+id,Expedition.Mods[id],socket,pose.position,
                    pose.scale,atlasMaterial);
                var renderer=part.GetComponent<MeshRenderer>();
                if (renderer!=null) renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            if (run.Has(3)) kick*=1f-Expedition.Bonus(run.mods,3);
            tip.z+=mounts.Extension(run.mods);
        }

        void CreateGraph(Animator animator, AnimationClip take, Transform[] hierarchy, Transform spineBone,
            Transform supportClavicle)
        {
            graph = PlayableGraph.Create(name);
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            mixer = AnimationMixerPlayable.Create(graph, 2);
            currentPose = AnimationClipPlayable.Create(graph, take);
            previousPose = AnimationClipPlayable.Create(graph, take);
            currentPose.SetApplyFootIK(false);
            previousPose.SetApplyFootIK(false);
            graph.Connect(currentPose, 0, mixer, 0);
            graph.Connect(previousPose, 0, mixer, 1);
            var output = AnimationPlayableOutput.Create(graph, "Skin", animator);
            if (spineBone != null)
            {
                heroLayers = AnimationLayerMixerPlayable.Create(graph, 2);
                legRun = AnimationClipPlayable.Create(graph, take);
                legRun.SetApplyFootIK(false);
                graph.Connect(mixer, 0, heroLayers, 0);
                if (hero)
                {
                    lowerBody = AnimationMixerPlayable.Create(graph, 2);
                    legWalk = AnimationClipPlayable.Create(graph, take);
                    legWalk.SetApplyFootIK(false);
                    // The pelvis keeps an even clock. Each airborne leg has
                    // its own time warp, unaffected by the other heel strike.
                    // Mix in the short stride only after both legs are sampled.
                    var run = AnimationLayerMixerPlayable.Create(graph, 3);
                    graph.Connect(legRun, 0, run, 0);
                    run.SetInputWeight(0, 1f);
                    leftRun = AddLegClock(run, 1, take, animator.transform, hierarchy,
                        footLeft.parent.parent, out leftMask);
                    rightRun = AddLegClock(run, 2, take, animator.transform, hierarchy,
                        footRight.parent.parent, out rightMask);
                    graph.Connect(run, 0, lowerBody, 0);
                    graph.Connect(legWalk, 0, lowerBody, 1);
                    graph.Connect(lowerBody, 0, heroLayers, 1);
                }
                else graph.Connect(legRun, 0, heroLayers, 1);
                heroLayers.SetInputWeight(0, 1f);
                legMask = CreateLegMask(animator.transform, hierarchy, spineBone, supportClavicle);
                heroLayers.SetLayerMaskFromAvatarMask(1, legMask);
                output.SetSourcePlayable(heroLayers);
            }
            else output.SetSourcePlayable(mixer);
            graph.Play();
            Sample(gaitPhase, gaitPhase);
        }

        AnimationClipPlayable AddLegClock(AnimationLayerMixerPlayable layer, int index, AnimationClip take,
            Transform root, Transform[] bones, Transform thigh, out AvatarMask mask)
        {
            var clock = AnimationClipPlayable.Create(graph, take);
            clock.SetApplyFootIK(false);
            graph.Connect(clock, 0, layer, index);
            mask = CreateLegMask(root, bones, null, null, thigh);
            layer.SetLayerMaskFromAvatarMask((uint)index, mask);
            layer.SetInputWeight(index, 1f);
            return clock;
        }

        static AvatarMask CreateLegMask(Transform root, Transform[] bones, Transform spine, Transform supportClavicle,
            Transform thigh = null)
        {
            var mask = new AvatarMask();
            // These shipped FBXs use generic transform bindings relative to the Animator.
            // In particular the pelvis moves, while the entire Spine branch belongs to the action.
            Transform pelvis = thigh == null ? spine.parent : null;
            mask.transformCount = bones.Length;
            for (int i = 0; i < bones.Length; i++)
            {
                Transform bone = bones[i];
                string path = "";
                for (var child = bone; child != root; child = child.parent)
                    path = path.Length == 0 ? child.name : child.name + "/" + path;
                mask.SetTransformPath(i, path);
                mask.SetTransformActive(i, thigh != null ? bone.IsChildOf(thigh) : IsStrideBone(bone, pelvis, spine, supportClavicle));
            }
            return mask;
        }

        static bool IsStrideBone(Transform bone, Transform pelvis, Transform spine, Transform supportClavicle)
        {
            if (!bone.IsChildOf(pelvis)) return false;
            if (!bone.IsChildOf(spine)) return true;
            return supportClavicle != null &&
                (bone.IsChildOf(supportClavicle) || supportClavicle.IsChildOf(bone));
        }

        public void ResetMotion(float stridePhase)
        {
            // A recycled infected can still hold the last death sample. Start
            // directly on its own stride instead of fading up from the ground.
            motion = hero ? Motion.Idle : Motion.Move;
            age = 0f;
            gaitPhase = Mathf.Repeat(stridePhase, 1f);
            walking = false;
            blend = 0f;
            walkBlend = legWeight = steeringRoll = surgeLean = 0f;
            moving = !hero;
            armSampled = false;
            if (!hero) swingWeight = legWeight = 1f;
            strideContacts?.Reset();
            recoil = 0f;
            aimTime = 0f;
            upperAim.Reset();
            breathPhase = retractedDistance = 0f;
            rate = desiredRate = 1f;
            supportWeight = 0f;
            HideFlash();
            if (!hero && graph.IsValid()) Sample(gaitPhase, gaitPhase);
        }

        public void Tick(bool run, float speed, bool walk = false)
        {
            moving = run;
            walking = run && walk && hasWalkClips;
            desiredRate = Mathf.Clamp(speed, hero ? .55f : -1.75f, hero ? 2.1f : 1.75f);
            if (IsShooting(motion) && run && aimTime > 0f)
                Change(Shooting);
            else if (motion == Motion.Idle || IsGait(motion))
                Change(run ? Locomotion : Motion.Idle);
        }

        public void SetSteering(float roll) => steeringRoll = roll;

        public void TrackAim(Vector3 target)
        {
            if (!hero || motion == Motion.Death || motion == Motion.Medkit || motion == Motion.Throw || motion == Motion.Reload) return;
            aimPoint = target;
            aimTime = Mathf.Max(aimTime, .14f);
        }

        public void Fire(Vector3 target)
        {
            firing = true;
            shotPending = true;
            flashTime = FlashDuration;
            if (barrelRotor != null) barrelSpeed = 1800f;
            aimPoint = target;
            aimTime = .70f;
            // The hitscan origin is read immediately after Fire. Use the same
            // calibrated bones here and after this frame's animation sample.
            PoseForRelease();
            recoil = kick;
            if (muzzleFlash != null) muzzleFlash.gameObject.SetActive(true);
            if (IsGait(motion) || motion == Motion.Idle)
                Change(Shooting);
        }

        public void UseItem(bool medkit)
        {
            aimTime = 0f;
            if (hasItemClips) Change(medkit ? Motion.Medkit : Motion.Throw, true);
        }

        public void Reload(float seconds)
        {
            actionSpeed = 1f / Mathf.Max(.1f, seconds);
            Change(Motion.Reload, true);
        }

        public void Attack() => Change(Motion.Attack, true);
        public void Hit()
        {
            if (motion != Motion.Reload && motion != Motion.Attack && motion != Motion.Medkit && motion != Motion.Throw)
                Change(Motion.Hit, true);
        }

        public void Die()
        {
            HideFlash();
            aimTime = 0f;
            Change(Motion.Death, true);
        }

        void Change(Motion next, bool restart = false)
        {
            if (motion == Motion.Death || (motion == next && !restart)) return;
            // Fire, release and a pace change can be requested in one Update.
            // Only the last sampled clip has actually contributed to the pose.
            outgoingMotion = sampledMotion;
            if (graph.IsValid()) previousPose.SetTime(currentPose.GetTime());
            motion = next;
            age = 0f;
            // Infected hit recoil peaks less than two frames into the take.
            blend = blendDuration = !hero && next == Motion.Hit ? .04f : IsShooting(next) ? .06f : .10f;
        }

        void LateUpdate()
        {
            if (!graph.IsValid()) return;
            var game = ZSRGame.Instance;
            if (game != null && game.State == ZSRState.Paused) return;
            float dt = game != null && game.IsRunning ? game.FrameStep : Mathf.Min(Time.deltaTime, .05f);
            // Fire runs during Update. Keep its first flash until the frame can
            // render, even when this step is longer than the flash lifetime.
            if (firing && !shotPending && (flashTime -= dt) <= 0f) HideFlash();
            if (weaponSocket != null)
            {
                aimTime = Mathf.Max(0f, aimTime - dt);
            }
            if (!hero && motion != Motion.Death && game != null && !game.IsRunning) return;
            if (infected != null && infected.Alive && infected.Frozen) return;
            if (barrelRotor != null)
            {
                barrelSpeed = Mathf.MoveTowards(barrelSpeed,0f,dt*2600f);
                barrelAngle = Mathf.Repeat(barrelAngle+barrelSpeed*dt,360f);
                barrelRotor.localRotation = Quaternion.AngleAxis(barrelAngle,Vector3.forward);
            }
            float previousStep = gaitPhase;
            bool striding = moving && motion != Motion.Death;
            float pavement = game != null ? game.PavementSpeed : 0f;
            bool playerStride = hero && game != null && game.IsRunning && game.Hero != null;
            // Sample once for both the release ray and the presentation pose.
            // Pitch the spine from the hips and let head compensation steady the gaze.
            surgeLean = playerStride ? 6f * game.SurgeStrength : 0f;
            float targetWalkBlend = playerStride ? ZSRHeroGait.WalkBlend(pavement, walking) : 0f;
            walkBlend = Mathf.MoveTowards(walkBlend, targetWalkBlend, dt / .14f);
            float release = !hero && motion == Motion.Death ? .16f : .10f;
            legWeight = Mathf.MoveTowards(legWeight, striding ? 1f : 0f, dt / release);
            float phaseTravel = 0f;
            if (striding)
            {
                rate = hero ? ZSRHeroGait.SettleCadence(rate, desiredRate, dt) : desiredRate;
                phaseTravel = playerStride
                    ? ZSRHeroGait.PhaseAdvance(game.Hero.Selection, pavement, walkBlend, dt)
                    : dt * rate * Fps / Durations[(int)Locomotion];
                gaitPhase = Mathf.Repeat(gaitPhase + phaseTravel, 1f);
            }
            int index = (int)motion;
            float speed = motion == Motion.Reload ? actionSpeed : 1f;
            age += dt * speed;
            float duration = Durations[index] / Fps;
            if (age >= duration && motion != Motion.Death)
            {
                if (motion == Motion.Idle || motion == Locomotion) age %= duration;
                else if (!IsShooting(motion) || aimTime <= 0f)
                {
                    Change(moving ? Locomotion : Motion.Idle);
                }
            }
            blend = Mathf.Max(0f, blend - dt);
            strideContacts?.Restore();
            float leftPhase = playerStride ? ZSRHeroGait.RunPosePhase(game.Hero.Selection, gaitPhase, pavement) : gaitPhase;
            float rightPhase = playerStride ? ZSRHeroGait.RightPosePhase(game.Hero.Selection, gaitPhase, pavement) : gaitPhase;
            Sample(leftPhase, rightPhase);
            if (infected != null) ApplyInfectedPose(dt);
            if (playerStride && striding)
            {
                float stance = ZSRHeroGait.ContactStance(game.Hero.Selection, walkBlend, pavement);
                float lateralTravel = game.Hero.VisibleTravelX;
                strideContacts?.Apply(game.Hero.Selection, gaitPhase, stance, pavement,
                    lateralTravel, phaseTravel, dt, game.SteeringStep);
            }
            else strideContacts?.Reset();
            ApplySteering();
            ApplyUpperBodyAim(dt);
            if (hero && striding && game != null && game.IsRunning)
            {
                if (gaitPhase < previousStep && previousStep >= .5f) game.Footstep(footLeft.position);
                else if (previousStep < .5f && gaitPhase >= .5f) game.Footstep(footRight.position);
            }
            ApplyAim();
            ApplySupportGrip(dt);
            // Sample a new impulse before aging it; otherwise a 30 Hz step
            // consumes the minigun's entire kick before any pose sees it.
            recoil = Mathf.MoveTowards(recoil, 0f, ZSRUpperBodyAim.ReturnStep(recoil,dt));
            shotPending = false;
        }

        void ApplyInfectedPose(float dt)
        {
            if (spine == null || head == null || chest == null) return;
            // The foot gap follows the actual sampled stride, including
            // reverse playback. Ease out for authored reaches and falls.
            swingWeight = Mathf.MoveTowards(swingWeight, motion == Motion.Move ? 1f : 0f, dt / .12f);
            float weight = motion == Motion.Death ? 1f - Mathf.SmoothStep(0f, 1f, age / .29f) : 1f;
            if (weight <= 0f) return;
            ref readonly var movement = ref infected.Movement;
            var basis = transform.rotation;
            var right = basis * Vector3.right;
            var forward = basis * Vector3.forward;
            float pitch = movement.Pitch * weight;
            float roll = movement.Roll * weight;
            if (infected.Kind == ZombieType.Crawler)
            {
                // Its left palm supports the body through the entire spine chain.
                head.rotation = Quaternion.AngleAxis(pitch, right) * Quaternion.AngleAxis(roll, forward) * head.rotation;
                return;
            }
            var gap = transform.InverseTransformVector(footLeft.position - footRight.position);
            var swing = movement.CounterSwing(gap.z);
            // Sampled arms lag behind the rib cage, including an uneven
            // frame during a turn. Reset only on a fresh spawn or reach.
            bool restart = !armSampled || swingWeight <= 0f;
            trailingArm = restart ? swing.y
                : movement.FollowArm(trailingArm, lastArmTarget, swing.y, dt);
            lastArmTarget = swing.y;
            armSampled = true;
            float fade = swingWeight * swingWeight * (3f - 2f * swingWeight);
            // Shift weight toward the planted foot. Foot height includes the
            // asymmetric limp, so it remains in phase when the clip reverses.
            Vector2 support = movement.Transfer(gap.y, gap.z);
            float rate = infected.Kind switch
            {
                ZombieType.Runner => 38f,
                ZombieType.Boss or ZombieType.Armored or ZombieType.Brute => 21f,
                _ => 29f
            };
            // Fade after filtering so a reach or a fall gets the authored pose.
            var load = upperAim.FollowLoad(new Vector3(support.x, support.y, swing.x), dt, rate, restart) * fade;
            float turn = load.z * leftSide;
            pitch += load.x;
            roll += load.y * leftSide;
            var lean = Quaternion.AngleAxis(pitch, right) * Quaternion.AngleAxis(roll, forward);
            spine.rotation = lean * spine.rotation;
            chest.rotation = Quaternion.AngleAxis(turn, Vector3.up) * chest.rotation;
            // The neck steadies the gaze as the shoulders alternate.
            head.rotation = Quaternion.AngleAxis(-turn * .78f, Vector3.up) *
                Quaternion.AngleAxis(-roll * .38f, forward) *
                Quaternion.AngleAxis(-load.x * .64f, right) * head.rotation;
            if (supportUpper == null || upperRight == null || swingWeight <= 0f) return;
            var swingRotation = Quaternion.AngleAxis(trailingArm * fade, right);
            supportUpper.rotation = swingRotation * supportUpper.rotation;
            upperRight.rotation = Quaternion.Inverse(swingRotation) * upperRight.rotation;
        }

        void RestoreSupportPose()
        {
            if (!sampledSupport) return;
            supportUpper.localRotation = sampledSupportUpper;
            supportLower.localRotation = sampledSupportLower;
            supportHand.localRotation = sampledSupportHand;
        }

        void ApplySupportGrip(float dt)
        {
            if (supportUpper == null || supportLower == null || supportHand == null || weaponSocket == null) return;
            if (motion == Motion.Death) { supportWeight = 0f; return; }
            bool carry = motion == Motion.Idle || IsGait(motion) || (shotPending && motion == Motion.Reload);
            supportWeight = Mathf.MoveTowards(supportWeight,carry ? 1f : 0f,dt/.12f);
            if (supportWeight <= 0f) return;
            RelaxCollar(clavicleLeft, supportUpper.position, weaponSocket.TransformPoint(supportPoint),
                Vector3.Distance(supportUpper.position, supportLower.position) + Vector3.Distance(supportLower.position, supportHand.position), supportWeight);
            Vector3 shoulder = supportUpper.position, elbow = supportLower.position, wrist = supportHand.position;
            Vector3 target = Vector3.Lerp(wrist,weaponSocket.TransformPoint(supportPoint),supportWeight);
            Quaternion rotation = Quaternion.Slerp(supportHand.rotation,weaponSocket.rotation*supportRotation,supportWeight);
            if (!ZSRArmReach.Solve(shoulder,elbow,wrist,target,out var joint,out var end)) return;
            supportUpper.rotation = Quaternion.FromToRotation(elbow-shoulder,joint-shoulder)*supportUpper.rotation;
            supportLower.rotation = Quaternion.FromToRotation(supportHand.position-supportLower.position,
                end-supportLower.position)*supportLower.rotation;
            supportHand.rotation = rotation;
        }

        static void RelaxCollar(Transform joint, Vector3 shoulder, Vector3 target, float reach, float weight)
        {
            if (joint == null) return;
            float angle = ZSRUpperBodyAim.CollarReach(joint.position, shoulder, target, reach * .99f);
            if (angle <= 0f) return;
            var toward = Quaternion.FromToRotation(shoulder - joint.position, target - joint.position);
            joint.rotation = Quaternion.RotateTowards(Quaternion.identity, toward, angle * weight) * joint.rotation;
        }

        void ShortenHold(Vector3 target, bool active, float dt)
        {
            if (forearmRight == null || upperRight == null || Muzzle == null) return;
            float reach = Vector3.Dot(target - Muzzle.position, weaponSocket.forward);
            float clearance = .065f * transform.lossyScale.y;
            float requested = active ? Mathf.Max(0f, clearance - reach) : 0f;
            if (shotPending) retractedDistance = Mathf.Max(requested, retractedDistance);
            retractedDistance = Mathf.MoveTowards(retractedDistance, requested, dt * 3.5f * transform.lossyScale.y);
            if (retractedDistance <= 0f) return;
            // The target has entered the length of the gun. Fold the firing
            // elbow and bring the wrist back while keeping the bore on line.
            var hand = weaponSocket.parent;
            var rest = hand.rotation;
            Vector3 desired = hand.position - weaponSocket.forward * retractedDistance;
            // Retract the shoulder girdle on a long gun before the elbow reaches
            // full extension behind the chest at contact range.
            RelaxCollar(clavicleRight, upperRight.position, desired,
                Vector3.Distance(upperRight.position, forearmRight.position) + Vector3.Distance(forearmRight.position, hand.position), 1f);
            if (!ZSRArmReach.Solve(upperRight.position, forearmRight.position, hand.position, desired, out var elbow, out var wrist)) return;
            upperRight.rotation = Quaternion.FromToRotation(forearmRight.position - upperRight.position, elbow - upperRight.position) * upperRight.rotation;
            forearmRight.rotation = Quaternion.FromToRotation(hand.position - forearmRight.position, wrist - forearmRight.position) * forearmRight.rotation;
            hand.rotation = rest;
        }

        void PoseForRelease()
        {
            if (!sampledUpperBody || Muzzle == null || chest == null) return;
            RestoreSupportPose();
            RestoreSampledPose();
            ApplySteering();
            recoil = 0f;
            ApplyUpperBodyAim(0f);
            ApplyAim();
            ApplySupportGrip(0f);
        }

        void ApplySteering()
        {
            if (motion == Motion.Death || Mathf.Abs(steeringRoll) <= .01f) return;
            // The hips follow the steps. Transfer more weight through the
            // shoulders so the cut reads from behind without disturbing the feet.
            if (spine != null)
                spine.rotation = Quaternion.AngleAxis(-steeringRoll * .75f, transform.up) *
                    Quaternion.AngleAxis(steeringRoll * .70f, transform.forward) * spine.rotation;
            if (head != null)
                head.rotation = Quaternion.AngleAxis(-steeringRoll * .65f, transform.forward) * head.rotation;
        }

        void ApplyAim()
        {
            if (weaponSocket == null) return;
            weaponSocket.localPosition = socketPosition;
            weaponSocket.localRotation = socketRest;
            if (aimTime > 0f && (IsGait(motion) || motion == Motion.Idle || shotPending))
                TurnToward(weaponSocket, aimPoint, Mathf.Clamp01(aimTime * 19f), 1f);
        }

        Quaternion TurnToward(Transform joint, Vector3 target, float share, float limit)
        {
            if (joint == null) return Quaternion.identity;
            Vector3 offset = target - joint.position;
            Vector3 muzzle = Muzzle != null ? Muzzle.position : weaponSocket.position;
            Vector3 bore = ZSRUpperBodyAim.BorePoint(muzzle - joint.position, weaponSocket.forward, offset.magnitude);
            if (bore.sqrMagnitude < .000001f || offset.sqrMagnitude < .000001f) return Quaternion.identity;
            var delta = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(bore, offset), share);
            delta = Quaternion.RotateTowards(Quaternion.identity, delta, limit);
            joint.rotation = delta * joint.rotation;
            return delta;
        }

        void ApplyUpperBodyAim(float dt)
        {
            if (!hero || spine == null || weaponSocket == null || motion == Motion.Death) return;
            weaponSocket.localPosition = socketPosition;
            weaponSocket.localRotation = socketRest;
            // Use the two sampled ankles, not a second animation clock. Apply
            // to both release and display poses before solving the firing arm.
            if (moving && footLeft != null && footRight != null && head != null)
            {
                Vector3 stride = transform.InverseTransformVector(footLeft.position - footRight.position);
                var load = upperAim.FollowStep(stride, legWeight, walkBlend, dt);
                // Make space to tuck a long gun when a target gets inside
                // its length. Use horizontal range so a low target and a
                // tall one get the same clearance during the same charge.
                float pitch = surgeLean * legWeight;
                if (pitch > 0f && aimTime > 0f)
                {
                    float distance = Vector3.ProjectOnPlane(aimPoint - transform.position, transform.up).magnitude;
                    float room = Mathf.InverseLerp(.95f, 2.4f, distance);
                    float brace = shotPending ? 1f : Mathf.Clamp01(aimTime / .14f);
                    pitch *= Mathf.Lerp(1f, room * room * (3f - 2f * room), brace);
                }
                var response = Quaternion.AngleAxis(load.x + pitch, transform.rotation * Vector3.right) *
                    Quaternion.AngleAxis(load.y * leftSide,transform.forward);
                spine.rotation = response * spine.rotation;
                head.rotation = Quaternion.Slerp(Quaternion.identity,Quaternion.Inverse(response),.82f) * head.rotation;
            }
            Quaternion reference = weaponSocket.rotation;
            Vector3 muzzle = Muzzle != null ? Muzzle.position : weaponSocket.position;
            Vector3 targetOffset = aimPoint - spine.position;
            float radius = Mathf.Max(targetOffset.magnitude, .025f * transform.lossyScale.y);
            Vector3 neutral = ZSRUpperBodyAim.BorePoint(muzzle - spine.position, weaponSocket.forward, radius);
            var aimFrame = neutral.sqrMagnitude > .000001f ? Quaternion.LookRotation(neutral, transform.up) : reference;
            bool active = aimTime > 0f && (IsGait(motion) || motion == Motion.Idle || shotPending);
            Vector2 angles = upperAim.Tick(Quaternion.Inverse(aimFrame) * targetOffset, active, dt);
            Vector3 goal = spine.position + aimFrame * ZSRUpperBodyAim.Direction(angles) * radius;
            Vector3 firingGoal = shotPending && active ? aimPoint : goal;
            // The firing arm can acquire a new target for this shot while the
            // trunk keeps its filtered aim and reads as a lateral weight transfer.
            float bodyAim = 1f - .30f * Mathf.Clamp01(Mathf.Abs(steeringRoll) / 3.5f);
            if (shotPending && active)
            {
                // A close target far across the lane can exceed the firing
                // arm's reach. In that case the torso shares the remaining turn.
                float swing = Vector3.Angle(goal - spine.position, targetOffset);
                float close = 1f - Mathf.InverseLerp(3.2f, 4.8f, targetOffset.magnitude);
                float assist = Mathf.Max(close, Mathf.InverseLerp(6f, 19f, swing));
                goal = Vector3.Lerp(goal, firingGoal, assist);
                bodyAim = Mathf.Lerp(bodyAim, 1f, assist);
            }
            TurnToward(spine, goal, .40f * bodyAim, 38f);
            var thoraxTurn = TurnToward(chest, goal, .62f * bodyAim, 42f);
            var collarTurn = TurnToward(clavicleRight, goal, .45f, 18f);
            if (clavicleLeft != null) clavicleLeft.rotation = collarTurn * clavicleLeft.rotation;
            TurnToward(upperRight, firingGoal, 1f, 76f);
            ShortenHold(firingGoal, active, dt);
            float kick = ZSRUpperBodyAim.RecoilPitch(recoil);
            breathPhase = Mathf.Repeat(breathPhase + dt * (moving ? 2.4f : 1.43f), Mathf.PI * 2f);
            // Keep breathing continuous between shots. Blend the brace out with
            // aim time instead of snapping the spine to neutral for one frame.
            float braceWeight = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(aimTime / .14f));
            float amplitude = Mathf.Lerp(.28f, .10f, legWeight);
            float breath = Mathf.Sin(breathPhase) * amplitude * (1f - .85f * braceWeight);
            Vector3 right = weaponSocket.rotation * Vector3.right;
            spine.rotation = Quaternion.AngleAxis(kick + breath, right) * spine.rotation;
            // The tracer and flash share the first rendered pose. Absorb the
            // initial stock impulse with the arm while the trunk still recoils.
            if (shotPending && active) TurnToward(upperRight, firingGoal, 1f, 12f);
            if (head != null)
                head.rotation = Quaternion.AngleAxis(-kick * .60f, right) *
                    Quaternion.Slerp(Quaternion.identity, Quaternion.Inverse(thoraxTurn), .24f) * head.rotation;
        }

        void Sample(float leftPhase, float rightPhase)
        {
            int index = (int)motion;
            // Pelvis, shoulders and weapon follow a steady clock, including
            // during crossfades. Only the two leg branches retime contact.
            float time = IsGait(motion) ? gaitPhase * Durations[index] / Fps : age;
            currentPose.SetTime((Starts[index] + Mathf.Min(time * Fps, Durations[index])) / Fps);
            sampledMotion = motion;
            // Keep the outgoing torso and its weapon on the same footfall
            // as the legs through run / walk / shooting crossfades.
            if (blend > 0f && IsGait(motion) && IsGait(outgoingMotion))
            {
                int from = (int)outgoingMotion;
                previousPose.SetTime((Starts[from] + gaitPhase * Durations[from]) / Fps);
            }
            float linear = Mathf.Clamp01(blend / blendDuration);
            float outgoing = linear * linear * (3f - 2f * linear);
            mixer.SetInputWeight(0, 1f - outgoing);
            mixer.SetInputWeight(1, outgoing);
            if (legMask != null)
            {
                legRun.SetTime((Starts[(int)Motion.Move] + gaitPhase * Durations[(int)Motion.Move]) / Fps);
                if (hero)
                {
                    leftRun.SetTime((Starts[(int)Motion.Move] + leftPhase * Durations[(int)Motion.Move]) / Fps);
                    rightRun.SetTime((Starts[(int)Motion.Move] + rightPhase * Durations[(int)Motion.Move]) / Fps);
                    Motion walk = hasWalkClips ? Motion.Walk : Motion.Move;
                    legWalk.SetTime((Starts[(int)walk] + gaitPhase * Durations[(int)walk]) / Fps);
                    lowerBody.SetInputWeight(0, 1f - walkBlend);
                    lowerBody.SetInputWeight(1, walkBlend);
                }
                bool retainInfectedStride = motion == Motion.Attack || motion == Motion.Hit ||
                    (motion == Motion.Move && blend > 0f) || (motion == Motion.Death && legWeight > 0f);
                heroLayers.SetInputWeight(1, hero || retainInfectedStride ? legWeight : 0f);
            }
            RestoreSupportPose();
            RestoreSampledPose();
            graph.Evaluate(0f);
            if (supportUpper != null && supportLower != null && supportHand != null)
            {
                sampledSupportUpper = supportUpper.localRotation;
                sampledSupportLower = supportLower.localRotation;
                sampledSupportHand = supportHand.localRotation;
                sampledSupport = true;
            }
            if (spine != null && head != null)
            {
                sampledSpine = spine.localRotation;
                sampledHead = head.localRotation;
                if (chest != null) sampledChest = chest.localRotation;
                if (clavicleLeft != null) sampledClavicleLeft = clavicleLeft.localRotation;
                if (clavicleRight != null) sampledClavicleRight = clavicleRight.localRotation;
                if (upperRight != null) sampledUpperRight = upperRight.localRotation;
                if (!hero && supportUpper != null) sampledSupportUpper = supportUpper.localRotation;
                if (forearmRight != null && weaponSocket != null)
                {
                    sampledForearmRight = forearmRight.localRotation;
                    sampledRightHand = weaponSocket.parent.localRotation;
                }
                sampledUpperBody = true;
            }
        }

        void HideFlash()
        {
            firing = false;
            shotPending = false;
            if (muzzleFlash != null) muzzleFlash.gameObject.SetActive(false);
        }

        void OnDisable()
        {
            strideContacts?.Reset();
            RestoreSupportPose();
            RestoreSampledPose();
            HideFlash();
        }

        void OnDestroy()
        {
            if (graph.IsValid()) graph.Destroy();
            if (legMask != null) Destroy(legMask);
            if (leftMask != null) Destroy(leftMask);
            if (rightMask != null) Destroy(rightMask);
        }
    }
}
