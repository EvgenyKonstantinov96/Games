using System;
using UnityEngine;
using ZombieSurvivalRun;

// Runs against the game's ZSRInfectedMotion and Unity's managed vector math.
static class InfectedMotionProbe
{
    static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
    }

    static Vector2 Pursuit(ZombieType type, int hz, float sign)
    {
        var state = new ZSRInfectedMotion();
        state.Reset(type);
        var p = Vector2.zero;
        for (int i = 0; i < 2 * hz; i++)
        {
            float target = i < hz ? 3f * sign : -2f * sign;
            p += state.Pursue(target - p.x, 1.5f, 14.5f, 1f / hz);
            Check(!float.IsNaN(state.Yaw) && Mathf.Abs(state.Yaw) <= 32.001f, "heading");
        }
        return p;
    }

    static Vector2 Turn(ZombieType type, int hz, float sign)
    {
        var state = new ZSRInfectedMotion();
        state.Reset(type);
        float dt = 1f / hz;
        for (int i = 0; i < 3 * hz; i++) state.Pursue(sign, 3f, 16f, dt);
        Check(Mathf.Abs(state.Roll) < .001f && sign * state.Yaw > 0f, "upright at steady speed");
        float yaw = state.Yaw;
        for (int i = 0; i < hz / 10; i++)
        {
            state.Pursue(-sign, 3f, 16f, dt);
            Check(sign * state.Roll < 0f && Mathf.Abs(state.Roll) < 4f, "bounded weight transfer");
            if (i == 0) Check(state.Yaw * yaw > 0f, "no instant reversal");
        }
        return new Vector2(state.Yaw, state.Roll);
    }

    static Vector2 ImpulseTravel(ZombieType type, int hz, float direction)
    {
        var state = new ZSRInfectedMotion();
        state.Reset(type);
        Check(state.Hit(new Vector2(direction, 0f), 100, 100f), "first flinch");
        Check(!state.Hit(new Vector2(direction, 0f), 18, 100f), "overlapping flinch");
        Vector2 travel = Vector2.zero;
        for (int i = 0; i < hz; i++)
        {
            travel += state.Pursue(0f, 1.5f, 14.5f, 1f / hz);
            if (i == hz / 10)
            {
                Check(state.Roll * direction > .2f, "directional hit");
                float roll = state.Roll, yaw = state.Yaw;
                Check(state.Pursue(0f, 1.5f, 14.5f, 0f) == Vector2.zero &&
                      state.Yaw == yaw && state.Roll == roll, "frozen movement");
                Check(state.Slide(13f, 0f) == Vector2.zero && state.Roll == roll, "frozen slide");
            }
        }
        Check(state.Hit(Vector2.zero, 15, 100f), "flinch release");
        state.Reset(type);
        Check(state.Yaw == 0f && state.SideSpeed == 0f && state.Roll == 0f && state.Pitch == 0f,
            "pooled pose");
        var clean = state.Pursue(0f, 1.5f, 14.5f, 1f / hz);
        Check(Mathf.Abs(clean.x) < .00001f, "pooled drift");
        Check(state.Hit(Vector2.zero, 10, 100f), "pooled flinch cooldown");
        return travel;
    }

    static Vector2 Corpse(ZombieType type, int hz, float road)
    {
        var state = new ZSRInfectedMotion();
        state.Reset(type);
        for (int i = 0; i < hz; i++) state.Pursue(-3f, 3f, road + 3f, 1f / hz);
        state.Hit(new Vector2(.8f, .6f), 70, 95f);
        state.Fall(3f);
        var p = Vector2.zero;
        for (int i = 0; i < hz; i++) p += state.Slide(road, 1f / hz);
        var last = state.Slide(road, 1f / hz) * hz;
        Check(Mathf.Abs(last.x) < .012f && Mathf.Abs(last.y + road) < .012f, "ground lock");
        return p;
    }

    static float Deflection(ZombieType type, int hz, float sign)
    {
        var state = new ZSRInfectedMotion();
        state.Reset(type);
        for(int i=0;i<101;i++)
        {
            var load=state.Transfer(i*.005f,i*.011f);
            var opposite=state.Transfer(-i*.005f,-i*.011f);
            Check(Mathf.Abs(load.x-opposite.x)<.001f && Mathf.Abs(load.y+opposite.y)<.001f,"Mirrored load");
            Check(load.magnitude<4.8f && load.y>=0,"Stance tilt bound and side");
            if(type==ZombieType.Crawler) Check(load==Vector2.zero,"Palm contact compensation");
        }
        var lead = state.CounterSwing(.5f);
        Check((lead + state.CounterSwing(-.5f)).magnitude < .001f, "opposing stride");
        Check(type == ZombieType.Crawler ? lead == Vector2.zero : lead.x > 0f && lead.y > 0f,
            "crawler palm / biped shoulders");
        var extreme = state.CounterSwing(2f);
        Check(extreme.x <= 14.41f && extreme.y <= 23.21f, "arm limits");
        state.Hit(new Vector2(sign, .7f), 80, 80f);
        state.Fall(1.5f);
        float earlier = 0f;
        for (int i = 0; i < hz; i++)
        {
            state.Slide(9f, 1f / hz);
            Check(sign * state.Yaw >= sign * earlier && Mathf.Abs(state.Yaw) <= 24f, "deflection");
            if (i >= hz / 2) Check(state.Yaw == earlier, "no spinning on the ground");
            earlier = state.Yaw;
        }
        Check(sign * earlier > 0f, "impact side");
        state.Reset(type);
        Check(state.Yaw == 0f, "pooled fall");
        return earlier;
    }

    static void Main()
    {
        foreach (var kind in Enum.GetValues<ZombieType>())
        foreach(float side in new[]{-1f,1f})
        {
            var state = new ZSRInfectedMotion();
            state.Reset(kind);
            state.Pursue(side,1f,12f,.1f);
            state.BlockSide(side);
            Check(state.SideSpeed==0f, "Sliding at rail");
            state.Pursue(-side,1f,12f,.01f);
            state.BlockSide(side);
            Check(side*state.SideSpeed<0f, "Rail blocked escape");
            foreach(float dt in new[]{.008f,.032f,.064f,.14f})
            {
                float a=state.FollowArm(10f,10f,-10f,dt);
                float mid=state.FollowArm(10f,10f,0f,dt*.5f);
                float b=state.FollowArm(mid,0f,-10f,dt*.5f);
                Check(Math.Abs(a-b)<.0001f,"Frame partition changed shoulder response");
                Check(kind==ZombieType.Crawler ? a==10f : a>-10f && a<10f,"Arm jumped to target");
            }
        }
        Console.WriteLine("RAIL AND ARM PASS: both sides, seven classes, 8/32/64/140 ms shoulder sweep vs two half steps.");
        foreach (int hz in new[] {20, 30, 60, 120})
        foreach (float ratio in new[] {.3f, .75f})
        foreach (float sign in new[] {-1f, 1f})
        foreach (ZombieType type in new[] { ZombieType.Runner, ZombieType.Brute })
        {
            var actor = new ZSRInfectedMotion();
            actor.Reset(type);
            var ray = new Vector2(.6f * sign, .8f);
            actor.Hit(ray, 100, 500, 1f);
            var frozen = actor;
            var fallen = actor;
            fallen.Fall(0, ratio);
            var moving = Vector2.zero;
            var stopped = Vector2.zero;
            var slide = Vector2.zero;
            float dt = 1f / hz;
            for (int i=0; i<hz; i++)
            {
                moving += actor.Pursue(0, 0, 0, dt, 0, ratio);
                stopped += frozen.FrozenStep(0, ratio, dt);
                slide += fallen.Slide(0,dt);
                Check(Math.Abs(actor.Pitch) <= 13 && Math.Abs(actor.Roll) <= 16, "unsafe blast pose");
            }
            Check((moving - stopped).magnitude < .0001f, "stored impulse on thaw");
            moving.y *= ratio;
            float scale = type == ZombieType.Runner ? 1.08f : .42f;
            var expected = ray * (scale * 6.6f * (1f - Mathf.Exp(-7f)) / 7f);
            Check((moving - expected).magnitude < .0001f && (slide - expected).magnitude < .0001f,
                "physical blast distance changed with state or frame rate");
            actor.Reset(type);
            Check(actor.FrozenStep(0,ratio,dt).sqrMagnitude == 0f, "stale pooled blast");
        }
        Console.WriteLine("BLAST PASS: pursuit, death, freeze and reuse at 20/30/60/120 Hz, two depth scales and masses.");
        float worst = 0f;
        foreach (ZombieType type in Enum.GetValues(typeof(ZombieType)))
        {
            var reference = Pursuit(type, 120, 1f);
            foreach (int hz in new[] { 20, 30, 60, 120 })
            {
                var travel = Pursuit(type, hz, 1f);
                var turn = Turn(type, hz, 1f);
                Check((turn + Turn(type, hz, -1f)).magnitude < .001f, "mirrored lean and yaw");
                Check((turn - Turn(type, 120, 1f)).magnitude < .001f, "turn time step");
                var mirror = Pursuit(type, hz, -1f);
                worst = Mathf.Max(worst, (reference - travel).magnitude);
                Check(Mathf.Abs(travel.x + mirror.x) < .0001f, "mirrored steering");
                var right = ImpulseTravel(type, hz, 1f);
                var left = ImpulseTravel(type, hz, -1f);
                if (type == ZombieType.Boss) Check(right.x == 0f, "boss anchoring");
                else Check(right.x > .05f && right.x < .52f, "continuous bounded displacement");
                Check(Mathf.Abs(right.x + left.x) < .0001f, "mirrored impulse");
                Check((right - ImpulseTravel(type, 120, 1f)).magnitude < .001f, "impulse time step");
                var dry = Corpse(type, hz, 0f);
                var moving = Corpse(type, hz, 17f);
                Check((moving - dry + new Vector2(0f, 17f)).magnitude < .001f, "road displacement");
                Check((dry - Corpse(type, 120, 0f)).magnitude < .001f, "fall step invariance");
                Check(Mathf.Abs(Deflection(type, hz, 1f) + Deflection(type, 120, -1f)) < .001f,
                    "mirrored fall heading across time steps");
            }
        }
        float walker = ImpulseTravel(ZombieType.Walker, 60, 1f).x;
        float brute = ImpulseTravel(ZombieType.Brute, 60, 1f).x;
        Check(brute < walker * .6f, "heavy enemies resist impact");
        Check(worst < .004f, "pursuit time step");
        Console.WriteLine($"7 infected x 4 time steps (20/30/60/120 Hz). Max pursuit deviation {worst:F4} m.");
        Console.WriteLine($"Lateral hit travel Walker {walker:F3} m, Brute {brute:F3} m. Boss held its anchor.");
        Console.WriteLine("Verified turn and lean within .001 degrees across rates, bounded impulses, flinch recovery, reset and ground lock.");
        Console.WriteLine("Verified opposing shoulder swing, crawler exclusion and directional falls settled before ground contact.");
    }
}
