using System;
using ZombieSurvivalRun;

namespace UnityEngine
{
    public class Component { public GameObject gameObject; }
    public sealed class Transform
    {
        public Transform Parent;
        public void SetParent(Transform parent, bool keepWorld) => Parent = parent;
    }
    public sealed class GameObject
    {
        public static int Created, Destroyed;
        public bool Active = true;
        public bool activeSelf => Active;
        public readonly Transform transform = new();
        public GameObject(string name) { Created++; }
        public void SetActive(bool active) => Active = active;
        public T AddComponent<T>() where T : Component
        {
            var item = (T)Activator.CreateInstance(typeof(T), true);
            item.gameObject = this;
            return item;
        }
    }
    public static class Object
    {
        public static void Destroy(GameObject obj)
        {
            if (obj.Active) throw new Exception("Active pooled object destroyed");
            GameObject.Destroyed++;
        }
    }
}

static class RunPoolProbe
{
    sealed class Prop : UnityEngine.Component { }

    static void Require(bool valid, string message)
    {
        if (!valid) throw new Exception(message);
    }

    static void Main()
    {
        var pool = new ZSRRunPool<Prop>(2, 2);
        var parent = new UnityEngine.Transform();
        var left = pool.Rent(0, parent, "left");
        var right = pool.Rent(1, parent, "right");
        Require(!left.gameObject.Active && left.gameObject.transform.Parent == parent, "Rent must allow reset before enabling");
        for (int run = 0; run < 200; run++)
        {
            left.gameObject.SetActive(true);
            right.gameObject.SetActive(true);
            pool.Return(left, 0);
            pool.Return(left, 0);
            pool.Return(right, 1);
            Require(pool.Active.Count == 0 && !left.gameObject.Active && !right.gameObject.Active,
                "Return hides each object and removes it exactly once");
            Require(pool.Rent(1, parent, "right") == right && pool.Rent(0, parent, "left") == left,
                "Keyed reuse changed the authored variant");
        }
        Require(UnityEngine.GameObject.Created == 2 && UnityEngine.GameObject.Destroyed == 0, "Repeated waves allocated objects");
        var spare = pool.Rent(0, parent, "left");
        var overflow = pool.Rent(0, parent, "left");
        pool.Return(left, 0);
        pool.Return(spare, 0);
        pool.Return(overflow, 0);
        Require(UnityEngine.GameObject.Destroyed == 1, "Inactive cache cap ignored");
        Require(pool.Rent(0, parent, "left") == spare && pool.Rent(0, parent, "left") == left,
            "A destroyed overflow object was retained");
        var extra = pool.Rent(0, parent, "left");
        Require(extra != left && extra != spare && extra != overflow && pool.Active.Count == 4,
            "Rent returned an active or discarded object twice");
        var galleryProp = new UnityEngine.GameObject("Gallery prop").AddComponent<Prop>();
        pool.Return(galleryProp, 0);
        Require(UnityEngine.GameObject.Destroyed == 2 && pool.Active.Count == 4 && !galleryProp.gameObject.Active,
            "Non-pooled gallery prop kept a live lifetime");
        var vehicles = new ZSRRunPool<Prop>(5,2);
        var sedan = vehicles.Rent(0,parent,"sedan");
        var wagon = vehicles.Rent(4,parent,"wagon");
        for(int i=0;i<200;i++)
        {
            vehicles.Return(sedan,0);
            vehicles.Return(wagon,4);
            Require(vehicles.Rent(4,parent,"wagon")==wagon && vehicles.Rent(0,parent,"sedan")==sedan,
                "Car body crossed pool keys");
        }
        Console.WriteLine("VEHICLE POOL PASS: slots 0 and 4 retain distinct instances through 200 cycles.");
        Console.WriteLine("RUN POOL PASS: 200 paired cycles reuse two objects, duplicate return ignored, per-key caps, overflow and untracked gallery retirement verified. Component lifecycle observers.");
    }
}
