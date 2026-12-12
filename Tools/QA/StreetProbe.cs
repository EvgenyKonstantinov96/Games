using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ZombieSurvivalRun
{
    // Observe the actual road/sky transforms and placement calls without a Unity scene.
    public class Transform
    {
        public Vector3 position, localPosition;
        public void SetParent(Transform parent, bool keep) {}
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
    class MaterialPropertyBlock { public void SetColor(string name, Color color) {} }
    static class ZSRVisuals
    {
        public static readonly Material Concrete = new(), ConcreteDeluxe = new(), ConcreteDark = new(),
            Gunmetal = new(), MetalWorn = new(), BlueGlow = new(), OrangeGlow = new(), Yellow = new();
        public static Transform Pivot(string name, Transform parent, Vector3 pos) => new() { localPosition = pos };
        public static GameObject CityPanorama(Transform parent, int chapter) => new("Panorama");
        public static void MeshPart(params object[] args) {}
        public static void Box(params object[] args) {}
    }
    static class ZSRTrackArt
    {
        public static Material Surface => null;
        public static Material FixtureSurface(int chapter) => null;
        public static void PlaceRoadDeck(params object[] args) {}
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
        public static void Place(Transform root, int chapter, int profile, int wear, Vector3 offset, Vector3 size)
        {
            if (profile < 0 || profile > 3 || wear < 0 || wear > 1 || size.y <= 0 ||
                Math.Abs(root.localPosition.x) - size.z * .56f < 4.85f)
                throw new Exception("Invalid facade or playable lane obstruction");
            Buildings.Add((root, profile, wear, size));
        }
    }
    partial class ZSRGame
    {
        public static readonly ZSRGame Instance = new();
        public bool IsRunning => true;
        public float FrameStep => .05f;
        public float PavementSpeed => 10f;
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

        void CheckRoutes()
        {
            var buildings = ZSRCityArchitecture.Buildings;
            var streets = new Dictionary<(int, int), string>();
            var skyline = new HashSet<string>();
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
                }
                Plan = next;
                RebuildRoad();
                Require(compatible == (previous == streetRoot), "Route replacement key");
                if (compatible) reused++;
                Require(road.Count == 4 && buildings.Count == 52, "Unexpected street density");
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
                    Require(Math.Abs(positions[i].z - buildings[i].root.localPosition.z - (i < 16 ? .09f : .03f)) < .00002f,
                        "Incorrect layer speed");
                if (level == 1)
                {
                    // Travel far enough to wrap every piece of both parallax layers.
                    for (int frame = 0; frame < 6200; frame++)
                    {
                        foreach (var chunk in road) chunk.Tick(.5f);
                        skyTick.Invoke(parallaxCity, null);
                        var deck = road.Select(chunk => chunk.transform.position.z).OrderBy(z => z).ToArray();
                        for (int i = 1; i < deck.Length; i++)
                            Require(deck[i] - deck[i - 1] == 46f, "Deck seam during wrap");
                        for (int i = 0; i < 36; i++)
                            Require(buildings[i].root.localPosition.z is >= -27f and < 153f, "Parallax wrap");
                    }
                }
                RebuildRoad();
                Require(GameObject.Created == created && atmosphereChanges == level * 2, "Retry rebuilt objects or skipped atmosphere");
                Require(ZSRTrackArt.Banks.Count == 4, "Retry rebuilt the bridge details");
                Require(ParticleSystem.Cleared - cleared == 4 && ParticleSystem.Played == ParticleSystem.Cleared, "Stale effects");
                Require(positions.SequenceEqual(buildings.Select(b => b.root.localPosition)), "Parallax did not reset");
                for (int i = 0; i < 4; i++)
                    Require(road[i].transform.position.z == 46f * (i - .5f), "Deck seam at restart");
            }
            Require(skyline.Count == 40 && streets.Values.Distinct().Count() == 120, "Missing district layouts");
            Console.WriteLine($"STREET PASS: 40 skylines, 120 district/theme streets, 1000 retries, {reused} compatible next levels. Managed placement observers only.");
        }
    }
}
