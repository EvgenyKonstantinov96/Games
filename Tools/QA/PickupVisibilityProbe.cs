extern alias engine;
global using Color = engine::UnityEngine.Color;
global using Mathf = engine::UnityEngine.Mathf;
global using Vector2 = engine::UnityEngine.Vector2;
global using Vector3 = engine::UnityEngine.Vector3;
global using Vector4 = engine::UnityEngine.Vector4;
using System;
using UnityEngine;

namespace UnityEngine
{
    [AttributeUsage(AttributeTargets.Field)] sealed class SerializeField : Attribute { }
    public class MonoBehaviour
    {
        public readonly Transform transform = new();
        public GameObject gameObject => transform.gameObject;
    }
    public sealed class GameObject
    {
        public bool activeSelf = true;
        public Transform transform;
        public void SetActive(bool active) => activeSelf = active;
    }
    public sealed class Transform
    {
        public readonly GameObject gameObject;
        public Transform() => gameObject = new GameObject { transform = this };
        public Vector3 position, localPosition, localScale = Vector3.one;
        public Quaternion localRotation;
        public T GetComponent<T>() where T : new() => new T();
    }
    public struct Quaternion
    {
        public static Quaternion identity => default;
        public static Quaternion Euler(float x, float y, float z) => default;
    }
    public sealed class Material
    {
        public float Opacity = 1f;
        public void SetFloat(string name, float value) { }
        public void SetFloat(int name, float value) => Opacity = value;
        public void SetColor(string name, Color value) { }
        public bool HasProperty(string name) => true;
        public void EnableKeyword(string name) { }
        public void SetVector(int name, Vector4 value) { }
    }
    public sealed class MeshRenderer
    {
        public UnityEngine.Rendering.ShadowCastingMode shadowCastingMode;
    }
}

namespace UnityEngine.Rendering
{
    public enum ShadowCastingMode { Off }
}

namespace ZombieSurvivalRun
{
    public enum BonusKind { Damage, Shield }

    readonly struct ZSRDepthMap
    {
        readonly float pivot, meters;
        ZSRDepthMap(float pivot, float meters) => (this.pivot, this.meters) = (pivot, meters);
        public static ZSRDepthMap Surface(float speed, float pivot = 0f, float meters = 0f) => new(pivot, meters);
        public float ToMeters(float depth) => (depth - pivot) * .78f + meters;
    }

    static class ZSRVisuals
    {
        public static Transform Token;
        public static Material MatWithTexture(Color tint, string texture, float smooth) => new();
        public static GameObject MeshPart(string resource, string name, Transform parent, Vector3 position, Vector3 scale,
            Material material)
        {
            Token = new Transform { localPosition = position, localScale = scale };
            return Token.gameObject;
        }
    }

    public sealed partial class ZSRVeilGateView
    {
        const int Visibility = 1, Drive = 2;
        bool resolved, selected;
        float passageStart, contactU;
        internal readonly Transform passage = new(), sign = new();
        internal Material signMaterial = new(), veilMaterial = new();
        public static ZSRVeilGateView Build(Transform parent, BonusKind kind) => new();
    }

    sealed class Runner
    {
        public Transform transform = new();
        public float PositionX => transform.position.x;
    }

    sealed class ZSRGame
    {
        public const float MagnetRadius = 4f;
        public static ZSRGame Instance;
        public Runner Hero = new();
        public (float Speed, int Index) Plan = (11.7f, 0);
        public bool IsRunning = true, MagnetActive;
        public float Elapsed, RunSpeed, FrameStep;
        public int Bonuses, Coins;
        public BonusKind Last;
        public void ApplyBonus(BonusKind kind) { Last = kind; Bonuses++; }
        public void CollectCoin(int value, Vector3 at) => Coins += value;
        public void RecyclePickup(ZSRPickup pickup) => pickup.gameObject.SetActive(false);
        public void RecycleGate(ZSRBonusGate gate) => gate.gameObject.SetActive(false);
    }

    partial class PickupVisibilityProbe
    {
        static void Require(bool pass, string condition)
        {
            if (!pass) throw new InvalidOperationException(condition);
        }

        static void CheckGateView()
        {
            ZSRGame.Instance = new ZSRGame();
            float horizontal = 2f * Mathf.Tan(RunCameraFov * Mathf.Deg2Rad * .5f) * RunCameraReferenceAspect;
            foreach (bool fullShader in new[] { false, true })
            foreach (bool selected in new[] { false, true })
            {
                var view = new ZSRVeilGateView();
                if (!fullShader) view.signMaterial = view.veilMaterial = null;
                view.ResetPassage();
                view.Tick(1f, 22f, 0f);
                Require(view.sign.gameObject.activeSelf && view.sign.localScale == Vector3.one, "Full-size label at first approach");
                float previousOpacity = 1f;
                for (float distance = 14f; distance >= 1.25f; distance -= .25f)
                {
                    view.Tick(1f, distance, 0f);
                    if (!view.sign.gameObject.activeSelf) continue;
                    if (fullShader)
                    {
                        Require(view.signMaterial.Opacity <= previousOpacity, "Label fades monotonically");
                        previousOpacity = view.signMaterial.Opacity;
                    }
                    float nearWidth = 2.42f * view.sign.localScale.x / ((distance - RunCameraDepth - .26f) * horizontal);
                    Require(nearWidth < .36f, "Approaching label stays within 36% of viewport width");
                }
                view.Resolve(selected, .1f);
                view.Tick(1.02f, 0f, 0f);
                Require(!view.sign.gameObject.activeSelf, "No label occlusion at crossing");
                view.Tick(1.08f, -.7f, 0f);
                Require(view.passage.localPosition.y < -.9f, "Pylons move below the field of view");
                view.Tick(1.2f, -1.3f, 0f);
                Require(!view.passage.gameObject.activeSelf, "Entire gate visual retires well before the camera");
                view.ResetPassage();
                Require(view.sign.gameObject.activeSelf && view.passage.gameObject.activeSelf
                    && view.passage.localPosition == Vector3.zero, "Pooled gate restores visuals");
            }
        }

        static void CheckCoin(int hz, bool magnetic)
        {
            var game = ZSRGame.Instance = new ZSRGame { FrameStep = 1f / hz, RunSpeed = 11.7f, MagnetActive = magnetic };
            var coin = new ZSRPickup();
            coin.Build(magnetic ? 3f : .45f, 8f, 25);
            Vector3 start = coin.transform.position;
            Require(ZSRVisuals.Token.localScale.x <= .70f && ZSRVisuals.Token.localPosition.y <= -.20f, "Coin is smaller and lower");
            for (int step = 0; step < hz * 2 && coin.gameObject.activeSelf; step++)
            {
                game.Elapsed += game.FrameStep;
                coin.LateUpdate();
                Require(coin.transform.position.y < 1.01f, "Pickup flight stays below the runner's upper body");
            }
            Require(game.Coins == 25 && !coin.gameObject.activeSelf, "Exactly one reward and original pool return");
            coin.Build(0f, 8f, 15);
            Require(coin.transform.position.y == start.y && ZSRVisuals.Token.localScale.x >= .65f,
                "Pooled coin restores size with invariant contact height");
        }

        static void CheckGatePair(int hz, float lane)
        {
            var game = ZSRGame.Instance = new ZSRGame { FrameStep = 1f / hz, RunSpeed = 11.7f };
            game.Hero.transform.position = new Vector3(lane, 0f, 0f);
            var left = new ZSRBonusGate();
            var right = new ZSRBonusGate();
            left.Sister = right;
            right.Sister = left;
            left.Build(BonusKind.Damage, -2.5f, 8f);
            right.Build(BonusKind.Shield, 2.5f, 8f);
            for (int step = 0; step < 2 * hz && left.gameObject.activeSelf; step++)
            {
                game.Elapsed += game.FrameStep;
                left.LateUpdate();
                right.LateUpdate();
                if (left.CourseZ > 0f) Require(game.Bonuses == 0, "No bonus before the original crossing plane");
            }
            Require(game.Bonuses == (lane == 0f ? 0 : 1) &&
                (lane == 0f || game.Last == (lane < 0f ? BonusKind.Damage : BonusKind.Shield)),
                "Original gate choice is applied once in the correct lane");
        }

        public static void Main()
        {
            CheckGateView();
            foreach (int hz in new[] { 20, 30, 60, 120 })
            {
                foreach (bool magnetic in new[] { false, true }) CheckCoin(hz, magnetic);
                foreach (float lane in new[] { -2.5f, 0f, 2.5f }) CheckGatePair(hz, lane);
            }
            Console.WriteLine("PICKUP VISIBILITY PASS: four gate shader/selection variants, eight coin routes and 12 gate choices; " +
                "label projection, passed-gate retirement, fallback, pooled reset and original rewards. Managed observers only.");
        }
    }
}
