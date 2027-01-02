// Unused scene fields are required by the extracted production methods.
#pragma warning disable 0649, 0414
using System;
using N = System.Numerics;

namespace UnityEngine
{
    public struct Quaternion
    {
        public N.Quaternion value;
        public static Quaternion Identity => new() { value = N.Quaternion.Identity };
        public static Quaternion AngleAxis(float degrees, N.Vector3 axis) =>
            new() { value = N.Quaternion.CreateFromAxisAngle(axis, degrees * MathF.PI / 180f) };
        public static Quaternion operator *(Quaternion a, Quaternion b) => new() { value = a.value * b.value };
        public static float Angle(Quaternion a, Quaternion b) =>
            2f * MathF.Acos(Math.Clamp(MathF.Abs(N.Quaternion.Dot(a.value, b.value)), 0f, 1f)) * 180f / MathF.PI;
    }
    public class Transform
    {
        public Transform parent;
        public Quaternion localRotation = Quaternion.Identity;
        public Quaternion rotation
        {
            get => parent == null ? localRotation : parent.rotation * localRotation;
            set => localRotation = parent == null ? value : new Quaternion
            { value = N.Quaternion.Inverse(parent.rotation.value) * value.value };
        }
        public bool IsChildOf(Transform ancestor)
        {
            for (var node = this; node != null; node = node.parent)
                if (node == ancestor) return true;
            return false;
        }
        public N.Vector3 up => N.Vector3.UnitY;
        public N.Vector3 forward => N.Vector3.UnitZ;
    }
    public static class Mathf
    {
        public static int CeilToInt(float x)=>(int)Math.Ceiling(x);

        public static float Clamp01(float value) => Math.Clamp(value, 0, 1);
        public static float Min(float a, float b) => Math.Min(a, b);
        public static float Abs(float a) => Math.Abs(a);
    }
}

namespace PoseCheck
{
    using UnityEngine;
    partial class Actor
    {
        const float Fps = 30f;
        readonly Transform spine = new(), head, transform = new();
        Quaternion sampledSpine, sampledHead, sampledChest, sampledClavicleLeft, sampledClavicleRight, sampledUpperRight, sampledForearmRight, sampledRightHand;
        Transform chest, clavicleLeft, clavicleRight, upperRight, forearmRight, weaponSocket;
        Transform supportUpper, supportLower, supportHand;
        Quaternion sampledSupportUpper, sampledSupportLower, sampledSupportHand;
        bool sampledSupport;
        bool sampledUpperBody;
        float steeringRoll, steeringHeading, aimTime = .19f, gaitPhase, age, blend, blendDuration = .1f;
        float walkBlend, legWeight;
        Motion motion = Motion.Move;
        Motion Locomotion => Motion.Move;
        bool hasWalkClips = true;
        Motion sampledMotion, outgoingMotion;
        readonly Graph graph;
        readonly Mixer mixer = new(), lowerBody = new(), heroLayers = new();
        readonly Clip currentPose = new(), previousPose = new(), legRun = new(), legWalk = new(), leftRun = new(), rightRun = new();
        object legMask = null;
        bool hero = true;
        readonly Quaternion restHead = Quaternion.AngleAxis(7f, N.Vector3.UnitX);
        class Clip { double time; public double GetTime() => time; public void SetTime(double t) => time = t; }
        class Mixer
        {
            public float layerOne;
            public void SetInputWeight(int index, float weight) { if (index == 1) layerOne = weight; }
        }
        class Graph
        {
            public bool IsValid() => true;
            public Action evaluate;
            public void Evaluate(float t) => evaluate();
        }
        public Actor(bool keyedHead)
        {
            head = new Transform { parent = spine, localRotation = restHead };
            graph = new Graph { evaluate = () =>
            {
                spine.localRotation = Quaternion.AngleAxis(MathF.Sin(gaitPhase)*3f, N.Vector3.UnitZ);
                if (keyedHead) head.localRotation = restHead;
            }};
        }
        public void CheckGaitBlends()
        {
            legMask = new object();
            var clips = new[] { Motion.Move, Motion.Walk, Motion.Fire, Motion.WalkFire };
            foreach (Motion from in clips)
            foreach (Motion to in clips)
            {
                if (from == to) continue;
                motion = from;
                blend = 0f;
                gaitPhase = .90f;
                Sample(.87f, .91f);
                Change(Motion.Reload);
                Change(to);
                foreach (float phase in new[] { .95f, .01f, .05f })
                {
                    gaitPhase = phase;
                    Sample(.28f, .62f);
                    Assert(Math.Abs(leftRun.GetTime()*Fps - Starts[(int)Motion.Move] - .28f * Durations[(int)Motion.Move]) < .00001 &&
                           Math.Abs(rightRun.GetTime()*Fps - Starts[(int)Motion.Move] - .62f * Durations[(int)Motion.Move]) < .00001,
                           "Individual leg phases lost on a gait transition");
                    int i = (int)from;
                    float expected = phase;
                    double lower = (legRun.GetTime()*Fps - Starts[(int)Motion.Move]) / Durations[(int)Motion.Move];
                    double upper = (currentPose.GetTime()*Fps - Starts[(int)to]) / Durations[(int)to];
                    Assert(Math.Abs(lower-phase)<.00001 && Math.Abs(upper-phase)<.00001,
                        "Spine swing is distributed over each stride, feet retain road timing");
                    double observed = (previousPose.GetTime()*Fps - Starts[i]) / Durations[i];
                    if (Math.Abs(observed - expected) > .00001)
                        throw new Exception($"Previous gait lost phase {from} -> {to}: {observed} vs {expected}");
                }
                Change(Motion.Hit);
                double hold = previousPose.GetTime();
                Sample(.12f, .12f);
                if (previousPose.GetTime() != hold) throw new Exception("Hit advanced the old stride");
            }
            Console.WriteLine("BLEND PASS: 12 gait transitions, simultaneous requests, loop wrap and hit hold.");
        }

        public void CheckInfectedLayer()
        {
            hero = false;
            legMask = new object();
            legWeight = 1f;
            foreach (var clip in new[] {
                (Motion.Attack, 0f, 1f), (Motion.Hit, .07f, 1f),
                (Motion.Move, .08f, 1f), (Motion.Move, 0f, 0f),
                (Motion.Death, .09f, 1f), (Motion.Idle, 0f, 0f) })
            {
                (motion, blend) = (clip.Item1, clip.Item2);
                Sample(gaitPhase, gaitPhase);
                Assert(heroLayers.layerOne == clip.Item3, "Infected action gait layer " + motion);
            }
            motion = Motion.Death;
            foreach (float remaining in new[] { .75f, .5f, .25f, 0f })
            {
                legWeight = remaining;
                Sample(gaitPhase, gaitPhase);
                Assert(heroLayers.layerOne == remaining, "Release the final step before landing");
            }
            var root = new Transform();
            var pelvis = new Transform { parent = root };
            var foot = new Transform { parent = new Transform { parent = pelvis } };
            var back = new Transform { parent = pelvis };
            var chest = new Transform { parent = back };
            var skull = new Transform { parent = chest };
            var left = new Transform { parent = chest };
            var frontPaw = new Transform { parent = new Transform { parent = left } };
            var attackPaw = new Transform { parent = new Transform { parent = chest } };
            foreach (Transform support in new[] { null, left })
            {
                bool crawl = support != null;
                foreach (var sample in new[] { (root,false), (pelvis,true), (foot,true), (back,crawl),
                    (chest,crawl), (skull,false), (left,crawl), (frontPaw,crawl), (attackPaw,false) })
                    Assert(IsStrideBone(sample.Item1, pelvis, back, support) == sample.Item2, "Infected support chain");
            }
        }
        public void Check()
        {
            for (int frame = 0; frame < 12000; frame++)
            {
                gaitPhase = frame / 40f;
                steeringRoll = 3.5f * MathF.Sin(frame * .019f);
                steeringHeading = 18f * MathF.Cos(frame * .023f);
                Sample(gaitPhase, gaitPhase);
                Assert(Quaternion.Angle(head.localRotation, restHead) < .08f, "head must recover sampled pose");
                Steer();
                var weightShift = Quaternion.AngleAxis(-steeringRoll * .75f, transform.up) *
                    Quaternion.AngleAxis(steeringRoll * .70f, transform.forward);
                Assert(Quaternion.Angle(spine.localRotation, weightShift * sampledSpine) < .10f,
                    "Lane change adds visible, bounded torso yaw and bank");
                Assert(Quaternion.Angle(head.localRotation, restHead) < 3.44f, "bounded neck compensation");
            }
            steeringRoll = steeringHeading = 0f;
            Sample(gaitPhase, gaitPhase);
            Steer();
            Assert(Quaternion.Angle(head.localRotation, restHead) < .08f, "head returns to neutral");
        }
        static void Assert(bool ok, string message) { if (!ok) throw new Exception(message); }
    }
}

namespace ZombieSurvivalRun
{
    class ZSRLevelPlan { public const int Count = 1000; }
    enum ItemType { Grenade, Medkit, Drone }
    enum WeaponType { Rifle }
    class ZSRWeaponProfile
    {
        public int Magazine = 30;
        public static ZSRWeaponProfile For(WeaponType gun) => new();
        public static WeaponType RestoreSelection(WeaponType gun,int unlocked,bool owned) => gun;
    }
    class Node { public void SetActive(bool active) {} }
    class HeroModel
    {
        public void Fortify(int rank){}

        public readonly Node gameObject = new();
        public void ResetHero(int selected, WeaponType weapon) {}
    }
    class Pace { public void Reset() {} }
    class Air { public void Pause() {} public void Play() {} }
    partial class ZSRGame
    {
        sealed class AdObserver { public int Starts; public void Start() => Starts++; }
        readonly AdObserver Ads = new();
        bool AdError = true;
        ExpeditionRun Run=new();
        void PrepareExpedition()=>Run=new();
        void SaveSightings(bool flush){}
        string Goal=>LevelTitle;
        void BeginField(){}

        public int Level = 1, UnlockedLevel = 1000, ClearedLevel;
        public int SelectedHero, Earned, Payout, Eliminated, Grenades, Medkits, Drones, Magazine, Ammo;
        int waveIndex, coinIndex, gateIndex, obstacleIndex, preparedSlots;
        float shootTimer, reloadTimer, waveTimer, coinTimer, gateTimer, carTimer, doubleTimer, rapidTimer;
        float shieldTimer, hitRecovery, DamageFlash, magnetTimer, droneTimer, noticeTimer;
        int runWeaponRank;
        public int WeaponLevel => 3;
        bool reloading, bossSpawned;
        object boss;
        readonly Pace pace = new();
        readonly Air chapterAir = new();
        readonly Node worldRoot = new();
        public readonly HeroModel Hero = new();
        public WeaponType Weapon;
        public bool WeaponOwned(WeaponType weapon) => true;
        public bool Replaying, HasStoryBeat;
        public ZSRStory.Beat StoryBeat, Briefing;
        public int DialogueIndex;
        public ZSRState State = ZSRState.Menu;
        public float Elapsed;
        public string LevelTitle => "Level";
        public bool IsRunning => State == ZSRState.Playing;
        public int Cancellations;
        void ClearRun() {}
        void RebuildRoad() {}
        void CancelGesture() => Cancellations++;
        void FrameRunCamera(float x) {}
        void Notify(string text, float duration) {}
        int ItemStartCount(ItemType item) => 1;
        void SelectLevel(int requested) => Level = requested;

        public static void Check()
        {
            foreach (int level in new[] { 1, 15, 999, 1000 })
            foreach (bool viaArsenal in new[] { false, true })
            foreach (bool replay in new[] { false, true })
            foreach (bool won in new[] { false, true })
            {
                var game = new ZSRGame { ClearedLevel = replay ? level : level - 1 };
                game.StartLevel(level);
                game.State = won ? ZSRState.Victory : ZSRState.Defeat;
                game.UnlockedLevel = Math.Min(1000, level + 1);
                if (won) game.ClearedLevel = level;
                if (viaArsenal)
                {
                    game.GoArsenal();
                    Assert(game.State == ZSRState.Arsenal, "result to arsenal");
                }
                game.GoMenu();
                int expected = won && !replay ? Math.Min(level + 1, 1000) : level;
                Assert(game.Level == expected && game.State == ZSRState.Menu, "result to home at " + level);
                game.SelectLevel(1);
                game.GoMenu();
                Assert(game.Level == 1, "explicit mission overridden after leaving results");
            }
            foreach (int level in new[] { 1, 15, 65, 990 })
            foreach (bool replay in new[] { false, true })
            {
                var game = new ZSRGame { ClearedLevel = replay ? level : level - 1 };
                game.StartLevel(level);
                game.SkipReplayDialogue();
                bool skip = replay && level != 990;
                Assert(game.IsRunning == skip && game.Elapsed == 0f && game.Cancellations == (skip ? 2 : 1),
                    "Preserve first view and final choice, reset input when skipping");
            }
            Console.WriteLine("BRIEFING PASS: 8 first/replay skip attempts, including the mandatory choice.");
            Console.WriteLine("CONTINUE PASS: 32 result routes, direct home or through arsenal, including replay and finale.");
            for (int level = 1; level <= 1000; level++)
            {
                var game = new ZSRGame();
                game.StartLevel(level);
                bool hasDialogue = ZSRStory.TryBriefing(level, out _);
                if (hasDialogue)
                {
                    Assert(!game.IsRunning && game.Elapsed == 0 && game.DialogueIndex == 0, "opening is stopped");
                    // Reading time must never advance a speaker or open the run.
                    for (int frame = 0; frame < 12000; frame++)
                        Assert(game.State == ZSRState.Briefing && game.DialogueIndex == 0, "manual dialogue");
                    game.AdvanceDialogue();
                    Assert(!game.IsRunning && game.DialogueIndex == 1 && game.Elapsed == 0, "second speaker");
                    game.AdvanceDialogue();
                    Assert(game.IsRunning && game.Elapsed == 0 && game.Cancellations == 2, "release input on start");
                    game.AdvanceDialogue();
                    Assert(game.IsRunning && game.Cancellations == 2, "button cannot restart run");
                    game.StartLevel(level);
                    game.GoMenu();
                    game.AdvanceDialogue();
                    Assert(game.State == ZSRState.Menu, "cancelled briefing stays in menu");
                }
                else Assert(game.IsRunning, "ordinary stage starts");
                Assert(game.Ads.Starts > 0 && !game.AdError, "run initializes ad state");
            }
        }
        static void Assert(bool ok, string message) { if (!ok) throw new Exception(message); }
    }
}

class ReviewProbe
{
    static void Main()
    {
        new PoseCheck.Actor(false).Check();
        new PoseCheck.Actor(true).Check();
        new PoseCheck.Actor(false).CheckGaitBlends();
        new PoseCheck.Actor(false).CheckInfectedLayer();
        Console.WriteLine("INFECTED MASK PASS: actual Sample weights across attacks, hits, exit blends, idle, death and support-bone membership.");
        ZombieSurvivalRun.ZSRGame.Check();
        Console.WriteLine("POSE PASS: 24000 frames, keyed and omitted head tracks, bounded steering and neutral recovery.");
        Console.WriteLine("BRIEFING PASS: 1000 level entries, manual speakers, blocked run clock, cancellation and clean final start. Managed scene stand-ins.");
    }
}
