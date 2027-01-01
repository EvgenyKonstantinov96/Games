using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ZombieSurvivalRun
{
    // Observe the actual road/sky transforms and placement calls without a Unity scene.
    public class Transform
    {
        public static int Reads, Writes;
        Transform parent;
        Vector3 local;
        // All street roots use translation only. Sample the hierarchy separately
        // so observing it in the probe does not count as game transform traffic.
        public Vector3 World => parent == null ? local : parent.World + local;
        public Vector3 position
        {
            get { Reads++; return World; }
            set { Writes++; local = parent == null ? value : value - parent.World; }
        }
        public Vector3 localPosition
        {
            get { Reads++; return local; }
            set { Writes++; local = value; }
        }
        public void SetParent(Transform next, bool keep)
        {
            var old = World;
            parent = next;
            if (keep) position = old;
        }
    }

    public class GameObject
    {
        public static int Created;
        public bool Active = true;
        public readonly Transform transform = new();
        public GameObject(string name) { Created++; }
        public void SetActive(bool active) => Active = active;
        public T AddComponent<T>() where T : MonoBehaviour, new() => new T { gameObject = this };
        public bool TryGetComponent<T>(out T component) where T : new() { component = new T(); return true; }
    }

    public class MonoBehaviour
    {
        public GameObject gameObject;
        public Transform transform => gameObject.transform;
        public T[] GetComponentsInChildren<T>(bool inactive) where T : new() => new[] { new T() };
    }

    public class ParticleSystem
    {
        public static int Cleared, Played;
        public void Stop(bool children, ParticleSystemStopBehavior mode)
        {
            if (mode == ParticleSystemStopBehavior.StopEmittingAndClear) Cleared++;
        }
        public void Play(bool children) { Played++; }
    }
    public enum ParticleSystemStopBehavior { StopEmittingAndClear }
    class Material { public bool HasProperty(string name) => true; }
    class Renderer
    {
        public Material sharedMaterial = new();
        public void SetPropertyBlock(MaterialPropertyBlock block) {}
    }
    class MaterialPropertyBlock
    {
        public static Vector4 afterglow;
        public void SetColor(string name, Color color) {}
        public void SetVector(string name, Vector4 value)
        {
            if (name == "_Afterglow") afterglow = value;
        }
    }
    static class ZSRVisuals
    {
        public static readonly Material Concrete = new(), ConcreteDeluxe = new(), ConcreteDark = new(),
            Gunmetal = new(), MetalWorn = new(), BlueGlow = new(), OrangeGlow = new(), Yellow = new();
        public static Transform Pivot(string name, Transform parent, Vector3 pos)
        {
            var pivot = new Transform { localPosition = pos };
            pivot.SetParent(parent, false);
            return pivot;
        }
        public static GameObject CityPanorama(Transform parent, int chapter) => new("Panorama");
        public static readonly List<float> Rigs=new();
        public static void MeshPart(params object[] args)
        {
            if((string)args[0]=="track_checkpoint")
                Rigs.Add(((Vector3)args[3]).z);
        }
        public static void Box(params object[] args) {}
    }
    static class ZSRTrackArt
    {
        public static Material Surface => null;
        public static Material FixtureSurface(int chapter) => null;
        public static MeshFilter PlaceRoadDeck(params object[] args) => null;
        public static void PlaceShoulderGlows(params object[] args) {}
        public static readonly List<int> Banks = new();
        public static void PlaceBridgeRepairs(Transform road, float length, float rail, int chapter, int variant)
        {
            if (length != 46f || rail != 4.98f || chapter < 0 || chapter >= 3 || variant < 0 || variant > 1)
                throw new Exception("Invalid shoulder geometry configuration");
            Banks.Add(variant);
        }
        public static void PlaceChapterLandmark(params object[] args) {}
        public static GameObject BuildDistantDeck(Transform parent) => new("Deck");
    }
    static class ZSRPolyforkWorld { public static bool TryBuilding(params object[] args) => false; }
    static class ZSRCityArchitecture
    {
        public static void PlaceWatchtower(Transform road, int chapter, int segment) {}
        public static readonly List<(Transform root, int profile, int wear, Vector3 size)> Buildings = new();
        public static void Place(Transform root, int chapter, int profile, int wear, Vector3 offset, Vector3 size,
            bool distant = false)
        {
            if (distant != (Buildings.Count < 36)) throw new Exception("Unexpected facade fade range");
            if (profile < 0 || profile > 3 || wear < 0 || wear > 1 || size.y <= 0 ||
                Math.Abs(root.localPosition.x) - size.z * .56f < 4.85f)
                throw new Exception("Invalid facade or playable lane obstruction");
            Buildings.Add((root, profile, wear, size));
        }
    }
    partial class ZSRGame
    {
        public static readonly ZSRGame Instance = new();
        public bool IsRunning { get; set; } = true;
        public float FrameStep { get; set; } = .05f;
        public float PavementSpeed { get; set; } = 10f;
        readonly GameObject worldRoot = new("World");
        GameObject streetRoot, distantDeck;
        readonly List<ZSRRoadChunk> road = new();
        ZSRLevelPlan Plan;
        int Chapter => Plan.Environment;
        int Level => Plan.Level;
        int atmosphereChanges;
        void ApplyChapterAtmosphere(ZSRCampaignStyle style) => atmosphereChanges++;
        static void Destroy(GameObject obj) => Require(!obj.Active, "Previous route still visible at retirement");
        static void Require(bool ok, string error) { if (!ok) throw new Exception(error); }

        static void Main() => Instance.CheckRoutes();

        void CheckParallax(Action tick)
        {
            var roots = ZSRCityArchitecture.Buildings.Take(36).Select(b => b.root).ToArray();
            var origins = roots.Select(root => root.World).ToArray();
            var steps = new[] { 1f / 120, 1f / 30, 1f / 90, .05f, 1f / 60, .011f };
            const int frames = 24000;
            double distance = 0, maxError = 0;
            int nearWraps = 0, farWraps = 0, seamErrors = 0;
            Transform.Reads = Transform.Writes = 0;
            for (int frame = 0; frame < frames; frame++)
            {
                FrameStep = steps[frame % steps.Length];
                PavementSpeed = (frame / 73 % 3) switch { 0 => 12f, 1 => 6.4f, _ => 17.5f };
                distance += FrameStep * PavementSpeed;
                tick();
                for (int i = 0; i < roots.Length; i++)
                {
                    var point = roots[i].World;
                    Require(point.x == origins[i].x && point.y == origins[i].y, "Skyline lateral drift");
                    Require(point.z >= -27f && point.z <= 153f, "Skyline outside loop");
                    double z = origins[i].z - distance * (i < 16 ? .18f : .06f);
                    int wraps = (int)Math.Ceiling((-27 - z) / 180);
                    if (i < 16) nearWraps = Math.Max(nearWraps, wraps);
                    else farWraps = Math.Max(farWraps, wraps);
                    double error = Math.Abs(point.z - (z + wraps * 180));
                    if (error > 90) seamErrors++;
                    maxError = Math.Max(maxError, Math.Min(error, 180 - error));
                }
            }
            Console.WriteLine($"PARALLAX: {frames} mixed steps, {nearWraps}/{farWraps} wraps, " +
                $"{Transform.Reads} position reads, {Transform.Writes} writes, " +
                $"{seamErrors} seam errors, max phase error {maxError:G4} m.");
            Require(nearWraps >= 5 && farWraps >= 2 && maxError < .00004 && seamErrors == 0, "Skyline phase or wrap error");
            Require(Transform.Reads == 0 && Transform.Writes <= 2.015 * frames, "Skyline transform budget");
            Transform.Reads = Transform.Writes = 0;
            IsRunning = false;
            tick();
            IsRunning = true;
            FrameStep = 0;
            tick();
            Require(Transform.Reads == 0 && Transform.Writes == 0, "Inactive skyline moved");
            FrameStep = .05f;
            PavementSpeed = 10f;
            parallaxCity.ResetLayout();
            Require(origins.SequenceEqual(roots.Select(root => root.World)), "Skyline retry lost phase");
        }

        void CheckRoadContinuity()
        {
            var steps = new[] { 1f / 120, 1f / 30, 1f / 90, .05f, 1f / 60, .011f };
            const int frames = 24000;
            float worst = 0;
            Transform.Reads = Transform.Writes = 0;
            for (int frame = 0; frame < frames; frame++)
            {
                float speed = (frame / 73 % 3) switch { 0 => 12f, 1 => 6.4f, _ => 17.5f };
                foreach (var chunk in road) chunk.Tick(speed * steps[frame % steps.Length]);
                for (int i = 0; i < 4; i++)
                {
                    float step = road[(i + 1) % 4].transform.World.z - road[i].transform.World.z;
                    float error = Math.Abs(step - (step < 0 ? -138f : 46f));
                    worst = Math.Max(error, worst);
                }
            }
            Console.WriteLine($"DECK: {frames} mixed steps, maximum seam {worst*1000:F5} mm, " +
                $"{Transform.Reads} reads and {Transform.Writes} writes.");
            Require(worst < .000017f, "Accumulating road joint error");
            Require(Transform.Reads == 0 && Transform.Writes == frames * 4, "Road transform budget");
        }

        void CheckRoutes()
        {
            var buildings = ZSRCityArchitecture.Buildings;
            var streets = new Dictionary<(int, int), string>();
            var skyline = new HashSet<string>();
            var skies = new Dictionary<int, (float x, float power)>();
            var skyTick = typeof(ZSRParallaxCity).GetMethod("Update",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            int reused = 0;
            for (int level = 1; level <= ZSRLevelPlan.Count; level++)
            {
                var previous = streetRoot;
                var next = new ZSRLevelPlan(level);
                bool compatible = previous != null && Plan.Sector == next.Sector &&
                    Plan.Environment == next.Environment && Plan.IsBoss == next.IsBoss;
                if (!compatible)
                {
                    buildings.Clear();
                    ZSRTrackArt.Banks.Clear();
                    ZSRVisuals.Rigs.Clear();
                }
                Plan = next;
                RebuildRoad();
                Require(ZSRVisuals.Rigs.SequenceEqual(new[]{-4f,4f}),"Checkpoint missing or duplicated");
                Require(compatible == (previous == streetRoot), "Route replacement key");
                var glow = MaterialPropertyBlock.afterglow;
                Require(Math.Abs(glow.x) <= .05f && glow.z >= .74f && glow.z <= 1.101f &&
                    glow.y == (Chapter == 0 ? .137f : .075f) && glow.w == (Chapter == 1 ? .075f : .18f),
                    "Backlight detached from its sky");
                if (skies.TryGetValue(Plan.Sector, out var previousGlow))
                    Require(previousGlow == (glow.x, glow.z), "District lost its sky");
                skies[Plan.Sector] = (glow.x, glow.z);
                if (compatible) reused++;
                Require(road.Count == 4 && buildings.Count == 52, "Unexpected street density");
                // Conservative footprint including the authored entrance canopy.
                (float near, float far) Strip(int start, int count)
                {
                    var group = buildings.Skip(start).Take(count);
                    return (group.Min(b => Math.Abs(b.root.World.x) - b.size.z * .56f),
                            group.Max(b => Math.Abs(b.root.World.x) + b.size.z * .56f));
                }
                Require(Strip(36, 16).far < Strip(0, 16).near && Strip(0, 16).far < Strip(16, 20).near,
                    "Overlapping parallax bands");
                foreach (int side in new[] { -1, 1 })
                {
                    var bank = buildings.Skip(36).Where(b => side * b.root.World.x > 0).ToArray();
                    Require(bank.Select(b => (b.profile, b.wear)).Distinct().Count() == 8,
                        "Repeated street facade");
                    Require(Enumerable.Range(0, 8).All(i => bank[i].profile != bank[(i + 1) % 8].profile),
                        "Consecutive identical street profiles");
                }
                Require(ZSRTrackArt.Banks.Count == 4 && ZSRTrackArt.Banks
                    .SequenceEqual(Enumerable.Range(0, 4).Select(i => (i + Plan.Sector) & 1)),
                    "Shoulder variants lost their 2-section stagger");
                var positions = buildings.Select(b => b.root.localPosition).ToArray();
                string Signature(int start, int count) => string.Join("/", buildings.Skip(start).Take(count)
                    .Select(b => $"{b.profile}-{b.wear}-{b.size.y:R}-{b.root.localPosition.z:R}"));
                string near = Signature(36, 16);
                if (streets.TryGetValue((Plan.Sector, Chapter), out var expected))
                    Require(near == expected, "District lost reproducibility");
                streets[(Plan.Sector, Chapter)] = near;
                skyline.Add(Signature(0, 36));
                int created = GameObject.Created, cleared = ParticleSystem.Cleared;
                foreach (var chunk in road) chunk.Tick(1f);
                skyTick.Invoke(parallaxCity, null);
                for (int i = 0; i < 36; i++)
                    Require(Math.Abs(positions[i].z - buildings[i].root.World.z - (i < 16 ? .09f : .03f)) < .00002f,
                        "Incorrect layer speed");
                if (level == 1)
                {
                    // Travel far enough to wrap every piece of both parallax layers.
                    for (int frame = 0; frame < 6200; frame++)
                    {
                        foreach (var chunk in road) chunk.Tick(.5f);
                        skyTick.Invoke(parallaxCity, null);
                        var deck = road.Select(chunk => chunk.transform.position.z).OrderBy(z => z).ToArray();
                        Require(deck[0] - 23f <= -14f && deck[^1] + 23f >= 124f,
                            "Road wrap visible or too close");
                        for (int i = 1; i < deck.Length; i++)
                            Require(deck[i] - deck[i - 1] == 46f, "Deck seam during wrap");
                        // A freshly wrapped depth just under 153 can round to
                        // exactly 153 in the float world transform.
                        for (int i = 0; i < 36; i++)
                            Require(buildings[i].root.World.z is >= -27f and <= 153f, "Parallax wrap");
                    }
                }
                if (level == 1) CheckRoadContinuity();
                RebuildRoad();
                Require(GameObject.Created == created && atmosphereChanges == level * 2, "Retry rebuilt objects or skipped atmosphere");
                Require(ZSRTrackArt.Banks.Count == 4, "Retry rebuilt the bridge details");
                Require(ParticleSystem.Cleared - cleared == 4 && ParticleSystem.Played == ParticleSystem.Cleared, "Stale effects");
                Require(positions.SequenceEqual(buildings.Select(b => b.root.localPosition)), "Parallax did not reset");
                if (level == 1) CheckParallax(skyTick.CreateDelegate<Action>(parallaxCity));
                for (int i = 0; i < 4; i++)
                    Require(road[i].transform.position.z == 46f * (i - .5f), "Deck seam at restart");
            }
            Require(skies.Values.Distinct().Count() == 40, "Repeated sky placement");
            Console.WriteLine("ATMOSPHERE PASS: 40 reproducible backlight placements across three painted themes.");
            Require(skyline.Count == 40 && streets.Values.Distinct().Count() == 120, "Missing district layouts");
            Console.WriteLine($"STREET PASS: 40 skylines, 120 district/theme streets, 1000 retries, {reused} compatible next levels. Separate depth strips, 8 unique facades per bank. Managed placement observers only.");
        }
    }
}
