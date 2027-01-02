using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Globalization;
using UnityEngine;
using ZombieSurvivalRun;

// Minimal value types for executing the shared campaign math without booting Unity.
namespace UnityEngine
{
    public struct Color
    {
        public Color(float r, float g, float b) { }
    }

    public readonly struct Vector2
    {
        public readonly float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 operator -(Vector2 a, Vector2 b) => new Vector2(a.x - b.x, a.y - b.y);
    }

    public readonly struct Vector3
    {
        public readonly float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
    }

    public static class Mathf
    {
        public static float Clamp01(float x) => Math.Clamp(x,0f,1f);
        public static float Abs(float x) => Math.Abs(x);
        public static float Min(float a, float b) => Math.Min(a, b);
        public static float Max(float a, float b) => Math.Max(a, b);
        public static float Lerp(float a, float b, float t) => a + (b - a) * Math.Clamp(t, 0f, 1f);
        public static float InverseLerp(float a, float b, float point) =>
            a == b ? 0f : Math.Clamp((point - a) / (b - a), 0f, 1f);
        public static float SmoothStep(float a, float b, float t)
        {
            t = Math.Clamp(t, 0f, 1f);
            return Lerp(a, b, t * t * (3f - 2f * t));
        }
        public static int RoundToInt(float x) => (int)MathF.Round(x);
        public static float MoveTowards(float a, float b, float d) =>
            Math.Abs(a - b) <= d ? b : a + Math.Sign(b - a) * d;
    }
}

static class CampaignProbe
{
    // Independent acceptance values. A stale or accidentally changed gameplay
    // multiplier must not change the expected speed of every test with it.
    const float ExpectedWalk = .31f;
    const float ExpectedSurge = 1.4f;

    static void Require(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    static void CheckPickupContact()
    {
        int checks = 0;
        foreach (int fps in new[] { 20, 30, 60, 120 })
        foreach (float speed in new[] { new ZSRLevelPlan(1).Speed * ExpectedWalk, 4.4f, 9f, 16.5f,
            new ZSRLevelPlan(ZSRLevelPlan.Count).Speed * ExpectedSurge })
        foreach (float steering in new[] { -8.7f, 0f, 8.7f })
        foreach (float crossingX in new[] { -2.5f, -1.23f, 0f, 1.23f, 2.5f })
        {
            const float start = 5.73f;
            int left = 0, right = 0;
            for (int i = 0; i <= (int)MathF.Ceiling(start * fps / speed); i++)
            {
                float z0 = start - speed*i/fps, z1 = start - speed*(i+1)/fps;
                float x0 = crossingX - steering*z0/speed, x1 = crossingX - steering*z1/speed;
                foreach (float gate in new[] { -2.5f, 2.5f })
                {
                    if (!ZSRPickupContact.CrossedPlane(z0,z1,x0-gate,x1-gate,out float at)) continue;
                    Require(Math.Abs(at - (crossingX - gate)) < .0001f, "Lane at instant of contact");
                    if (ZSRPickupContact.InsideVeil(at))
                    {
                        if (gate < 0f) left++; else right++;
                    }
                }
            }
            Require(left == (crossingX < 0 ? 1 : 0) && right == (crossingX > 0 ? 1 : 0),
                "Gate pair must grant exactly its chosen side or no bonus");
            checks++;
        }

        Require(ZSRPickupContact.CoinTime(0f,0f,6f,-5f,1.1f,out float first) &&
                Math.Abs(first - 3.8f/11f) < .00001f, "Swept coin pickup at entry");
        Require(!ZSRPickupContact.CoinTime(6f,0f,3f,-7f,1.1f,out _), "Depth and lateral intervals miss");
        Require(ZSRPickupContact.CoinTime(3.5f,3.5f,3f,0f,3.6f,out _) &&
               !ZSRPickupContact.CoinTime(3.5f,3.5f,3f,0f,1.1f,out _), "Magnet reach differs from ordinary reach");
        Require(!ZSRPickupContact.CoinTime(3.61f,3.61f,3f,0f,3.6f,out _) &&
               !ZSRPickupContact.CoinTime(0f,0f,-1.21f,-3f,3.6f,out _), "Outside magnet and behind runner");
        Console.WriteLine($"PICKUPS PASS: {checks} paired crossings from 20 to 120 Hz, lane changes, central gap, coin/magnet sweep.");
    }

    static IEnumerable<int> ExpectedStory()
    {
        for (int level = 5; level <= 15; level += 5) yield return level;
        for (int level = 25; level <= 65; level += 10) yield return level;
        for (int level = 90; level <= 1000; level += 25) yield return level;
    }

    static float SustainedDamage(WeaponType weapon, int rank)
    {
        var profile = ZSRWeaponProfile.For(weapon);
        // Use Max, the slower of the two shooters, throughout the budget.
        return profile.Damage(rank) * profile.Magazine /
            (profile.Magazine * profile.ShotInterval(0) + profile.Reload);
    }

    static float CheckHazardFootprints(string meshDirectory)
    {
        float widest = 0f;
        int poses = 0;
        string[] names = { "wreck", "barrier", "spikes", "rubble", "wagon" };
        var slots = new HashSet<int>();
        for(int level=1;level<=ZSRLevelPlan.Count;level++)
        {
            var plan = new ZSRLevelPlan(level);
            for(int i=0;i<16;i++)
            {
                int slot=plan.ObstacleSlot(i);
                Require(slot>=0 && slot<names.Length && slot==new ZSRLevelPlan(level).ObstacleSlot(i),"Stable obstacle slot");
                Require((slot==ZSRLevelPlan.WagonSlot?0:slot)==plan.ObstacleKind(i),"Vehicle changed hazard type");
                slots.Add(slot);
            }
        }
        Require(slots.Count==names.Length,"Every obstacle mesh should spawn");
        for (int slot = 0; slot < names.Length; slot++)
        {
            int kind = slot==ZSRLevelPlan.WagonSlot?0:slot;
            string name = names[slot];
            var points = File.ReadLines(Path.Combine(meshDirectory,"track_" + name + ".obj"))
                .Where(line => line.StartsWith("v ",StringComparison.Ordinal)).Select(line =>
                {
                    var fields = line.Split(' ',StringSplitOptions.RemoveEmptyEntries);
                    return new Vector3(float.Parse(fields[1],CultureInfo.InvariantCulture),
                                       float.Parse(fields[2],CultureInfo.InvariantCulture),
                                       float.Parse(fields[3],CultureInfo.InvariantCulture));
                }).ToArray();
            var source = new Vector3(points.Max(p=>p.x)-points.Min(p=>p.x), points.Max(p=>p.y)-points.Min(p=>p.y),
                                     points.Max(p=>p.z)-points.Min(p=>p.z));
            var size = ZSRHazardFootprint.ModuleSize(kind);
            var scale = ZSRHazardFootprint.FitScale(size,source);
            int modules = ZSRHazardFootprint.ModuleCount(kind);
            float maxX = source.x * scale.x * modules * .5f, minX = -maxX;
            float maxZ = source.z * scale.z * .5f, minZ = -maxZ;
            float height = source.y * scale.y;
            Require(modules == (kind == 2 ? 2 : 1) && maxX >= .9f && maxX <= 1.11f, "Lane coverage");
            Require(height > .3f && height <= new[] {1.5f,1f,.5f,.9f}[kind], "Height vs 1.81 m runner");
            Require(Math.Abs(maxX*2-size.x*modules)<.0001f && Math.Abs(maxZ*2-size.z)<.0001f &&
                    Math.Abs(height-size.y)<.0001f, "Mesh and damage extent mismatch");
            Console.WriteLine($"HAZARD {name} x{modules}: {maxX*2:F2} x {height:F2} x {maxZ*2:F2} m");
            foreach (int yaw in new[] { -12,-6,0,6,12 })
            {
                float angle = yaw * MathF.PI / 180f, c = MathF.Cos(angle), s = MathF.Sin(angle);
                var shape = new ZSRHazardFootprint(angle,minX,maxX,minZ,maxZ);
                Require(shape.Hit(0,0,5,-5,.2f), "Centre seam must remain solid");
                bool Shoot(float y) => shape.Shot(new Vector3(0,y,-5),new Vector3(0,y,5),0,height,out _);
                Require(Shoot(height-.01f) && !Shoot(height+.01f), "Shot clipping at visible roof");
                // Runner-relative X, and obstacle-relative +Z as consumed by the scene sweep.
                (float x,float depth) Place(float x,float z) => (c*x+s*z,s*x-c*z);
                bool Sweep((float x,float depth) a,(float x,float depth) b) => shape.Hit(a.x,b.x,a.depth,b.depth,.2f);
                foreach (float side in new[] {-1f,1f})
                foreach (float end in new[] {-1f,1f})
                {
                    float edge=side<0 ? minX : maxX, tip=end<0 ? minZ : maxZ;
                    var graze=Place(edge+side*.16f,(minZ+maxZ)*.5f);
                    var clear=Place(edge+side*.25f,(minZ+maxZ)*.5f);
                    var diagonal=Place(edge+side*.16f,tip+end*.16f);
                    var corner=Place(edge+side*.12f,tip+end*.12f);
                    Require(Sweep(graze,graze) && !Sweep(clear,clear) && Sweep(clear,graze),"Yawed swept side");
                    Require(!Sweep(diagonal,diagonal) && Sweep(corner,corner),"Rounded corner clearance");
                    Require(!shape.Hit(side*2.9f,side*2.9f,-20f,20f,.2f),"Adjacent lane remains open");
                    widest=Math.Max(widest,Math.Abs(Place(edge,tip).x)+.20f);
                }
                poses++;
            }
        }
        Console.WriteLine($"HAZARD PASS: five shipped mesh bounds, 16000 slot selections, {poses} yaw poses, swept edges, rounded corners and neighbouring lanes; greatest lateral reach {widest:F3}m.");
        return widest;
    }

    static void CheckPaceInput()
    {
        float peakJoinRate = 0f;
        foreach (var requested in new[] { ZSRPace.Walk, ZSRPace.Surge })
        {
            bool walk = requested == ZSRPace.Walk;
            float target = walk ? ExpectedWalk : ExpectedSurge;
            float entry = walk ? .4f : .21f, exit = walk ? .4f : .24f;
            float Sample(float t)
            {
                var action = new ZSRRunPace();
                Require(action.TryChange(requested), "Pace test setup");
                action.Advance(t);
                return action.Scale;
            }
            // A linear ramp also passes a speed cap. Check that movement actually
            // eases at each join, and still reaches the midpoint on time.
            const float slice = .005f;
            foreach (float t in new[] { 0f, entry, 2f, 2f + exit })
            {
                float rate = Math.Max(Math.Abs(Sample(t) - Sample(Math.Max(0f, t - slice))),
                    Math.Abs(Sample(t + slice) - Sample(t))) / slice;
                peakJoinRate = Math.Max(peakJoinRate, rate);
                Require(rate < .21f, $"Abrupt {requested} speed change at {t}s ({rate}/s)");
            }
            float midpoint = (1f + target) * .5f;
            Require(Math.Abs(Sample(.5f * entry) - midpoint) < .00001f &&
                Math.Abs(Sample(2f + .5f * exit) - midpoint) < .00001f &&
                Sample(entry) == target && Sample(2f + exit) == 1f, "Pace entry and exit timing");

            // Cross both ramp boundaries on uneven frames, then restart in
            // recovery. No stale interpolation should survive the restart.
            var mixed = new ZSRRunPace();
            Require(mixed.TryChange(requested), "Uneven pace start");
            float[] steps = { .033f, .008f, .05f, .016f, .011f };
            float elapsed = 0f;
            for (int frame = 0; elapsed < 2f + .5f * exit; frame++)
            {
                float step = steps[frame % steps.Length];
                mixed.Advance(step);
                elapsed += step;
                float beforePause = mixed.Scale, recharge = mixed.Recharge;
                mixed.Advance(0f);
                Require(mixed.Scale == beforePause && mixed.Recharge == recharge &&
                    Math.Abs(mixed.Scale - Sample(elapsed)) < .00001f, "Pace depends on frame subdivision or pause");
            }
            mixed.Reset();
            mixed.Advance(.02f);
            Require(mixed.Scale == 1f && mixed.Mode == ZSRPace.Run && mixed.Recharge == 0f, "Reset during pace recovery");
        }
        foreach (int frequency in new[] {20,30,60,120})
        foreach (var requested in new[] {ZSRPace.Walk,ZSRPace.Surge})
        {
            float dt = 1f/frequency;
            float target = requested == ZSRPace.Walk ? ExpectedWalk : ExpectedSurge;
            float duration = 2f;
            var pace = new ZSRRunPace();
            Require(pace.TryChange(requested) && !pace.TryChange(requested), "Start once and honour cooldown");
            pace.Advance(0f);
            Require(pace.Mode == requested && pace.Scale == 1f && pace.Recharge == 4.2f, "Paused pace");
            int ticks=0;
            while (pace.Mode == requested && ticks < 3*frequency)
            {
                float before = pace.Scale;
                pace.Advance(dt);
                ticks++;
                float entryRate = requested == ZSRPace.Walk ? 2.4f : 2.5f;
                Require(Math.Abs(pace.Scale-before) <= entryRate*dt+.00001f,"Bounded pace entry");
                if (pace.Mode == requested && ticks*dt >= (requested == ZSRPace.Walk ? .40f : .21f))
                    Require(Math.Abs(pace.Scale-target)<.00001f,"Steady pace duration");
            }
            Require(Math.Abs(ticks*dt-duration)<=dt+.00001f && pace.Mode==ZSRPace.Run,"Timed pace exit");
            float first = pace.Scale;
            pace.Advance(dt);
            Require(Math.Abs(pace.Scale-first)<=2.401f*dt &&
                (first==1f ? pace.Scale==1f : Math.Abs(pace.Scale-1f)<Math.Abs(first-1f)),
                "Smooth return");
            for (int i=0; i<frequency; i++)
            {
                float before = pace.Scale;
                pace.Advance(dt);
                Require(Math.Abs(pace.Scale - before) <= 2.401f * dt &&
                    Math.Abs(pace.Scale - 1f) <= Math.Abs(before - 1f), "Continuous pace recovery");
            }
            Require(pace.Scale==1f && !pace.TryChange(requested), "Running again while control recharges");
            pace.Advance(4.2f);
            Require(pace.TryChange(requested), "Ready after recharge");
            pace.Reset();
            Require(pace.Scale==1f && pace.Mode==ZSRPace.Run && pace.Recharge==0f,"Fresh level pace");
        }
        Console.WriteLine($"PACE PASS: timed walk/surge, pause, reset, recovery and cooldown on uneven frames and at 20/30/60/120 Hz. Peak 5 ms endpoint rate {peakJoinRate:F3} scale/s.");
    }

    static void CheckHeroSteering(float widest)
    {
        foreach(int hz in new[]{20,30,60,120})
        {
            float rate=1f;
            for(int step=0;step<hz;step++)
            {
                float next=ZSRHeroGait.SettleCadence(rate,1.75f,1f/hz);
                Require(next>=rate && next<1.75f,"No cadence overshoot");rate=next;
            }
            Require(Math.Abs(rate-1.75f)<.001f,"Frame-rate independent cadence settling");
            Require(ZSRHeroGait.SettleCadence(rate,.55f,0f)==rate,"Pause holds cadence");
        }
        float minimumRunSteps = float.MaxValue, maximumRunSteps = 0f, maximumSurgeSteps = 0f;
        foreach (int level in new[] { 1, 5, 15, 90, 1000 })
        foreach (int hero in new[] { 0, 1 })
        {
            float road = new ZSRLevelPlan(level).Speed;
            float straight = ZSRHeroGait.Cadence(hero, road, 1f, false);
            foreach (float sideways in new[] { 0f, 2f, 8f, 21f })
            {
                float heading = ZSRHeroGait.Heading(sideways, ZSRHeroGait.SurfaceSpeed(road));
                Require(heading >= 0 && heading <= 5.5f && heading == -ZSRHeroGait.Heading(-sideways, ZSRHeroGait.SurfaceSpeed(road)),
                    "Subtle symmetric whole-body heading");
            }
            float surge = ZSRHeroGait.Cadence(hero, road, ZSRRunPace.SurgeScale, false);
            float surface = ZSRHeroGait.SurfaceSpeed(road), slow = surface * ZSRRunPace.WalkScale;
            float weight = ZSRHeroGait.WalkBlend(slow, true);
            float slowSteps = 120f * ZSRHeroGait.PhaseAdvance(hero, slow, weight, 1f);
            float runSteps = 120f * ZSRHeroGait.PhaseAdvance(hero, surface, 0f, 1f);
            float surgeSurface = surface * ZSRRunPace.SurgeScale;
            float surgeSteps = 120f * ZSRHeroGait.PhaseAdvance(hero, surgeSurface, 0f, 1f);
            Require(surge > straight && surge <= 2.1f && weight > 0f && weight < 1f && slow < surface &&
                slowSteps >= 150f && slowSteps < 192f && slowSteps < runSteps && slow / slowSteps < surface / runSteps,
                "Distinct shorter jog stride at recovery speed");
            Require(runSteps >= 210f && runSteps <= 255f && surgeSteps > runSteps && surgeSteps <= 264.001f,
                $"Bounded physical sprint cadence at level {level}, hero {hero}: {runSteps:F1} regular, {surgeSteps:F1} surge");
            minimumRunSteps = Math.Min(minimumRunSteps, runSteps);
            maximumRunSteps = Math.Max(maximumRunSteps, runSteps);
            maximumSurgeSteps = Math.Max(maximumSurgeSteps, surgeSteps);
        }
        Require(ZSRHeroGait.Bank(4f) < ZSRHeroGait.Bank(1f) && ZSRHeroGait.Bank(1f) < 0f &&
                ZSRHeroGait.Bank(4f) == -ZSRHeroGait.Bank(-4f) &&
                Math.Abs(ZSRHeroGait.Bank(8f)) <= 3.5f && ZSRHeroGait.Bank(0f) == 0f,
                "Bounded, symmetric bank during a cut and neutral bank at rest");
        float latestRunClear = 0f, latestWalkClear = 0f, maxError = 0f;
        float leastWalkWeight = 1f, mostWalkWeight = 0f;
        int cases = 0;
        foreach (int level in Enumerable.Range(1, ZSRLevelPlan.Count))
        {
            var plan = new ZSRLevelPlan(level);
            var road = ZSRDepthMap.Surface(plan.Speed);
            float normal = road.Travel(plan.Speed), slow = road.Travel(plan.Speed * ZSRRunPace.WalkScale);
            float surge = road.Travel(plan.Speed * ZSRRunPace.SurgeScale);
            float runKmh = 35f + 5f * Math.Clamp((plan.Speed - 11.7f) / 9.98f, 0f, 1f);
            float walkWeight = ZSRHeroGait.WalkBlend(slow, true);
            Require(walkWeight > .30f && walkWeight < .5f, $"Level {level}: jog contribution {walkWeight:F3}");
            leastWalkWeight = Math.Min(leastWalkWeight, walkWeight);
            mostWalkWeight = Math.Max(mostWalkWeight, walkWeight);
            Require(Math.Abs(normal * 3.6f - runKmh) < .0001f &&
                Math.Abs(slow * 3.6f - runKmh * ExpectedWalk) < .0001f &&
                Math.Abs(surge * 3.6f - runKmh * ExpectedSurge) < .0001f,
                $"Level {level}: steady run, recovery jog and surge 40% above run");
            foreach (float pace in new[] { ZSRRunPace.WalkScale, 1f, ZSRRunPace.SurgeScale })
            {
                float surface = ZSRHeroGait.SurfaceSpeed(plan.Speed) * pace;
                Require(Math.Abs(road.Travel(plan.Speed * pace) - surface) < .00001f, "Consistent pavement speed");
                foreach (var kind in Enum.GetValues<ZombieType>())
                {
                    float chase = ZSRDepthMap.CoursePursuit(kind, plan.EnemySpeedScale);
                    bool boss = kind == ZombieType.Boss;
                    float anchor = boss ? 12f : kind == ZombieType.Brute ? .86f : .62f;
                    var map = ZSRDepthMap.Infected(plan.Speed, kind, chase, plan.EnemySpeedScale, anchor, boss ? 8f : anchor);
                    float speed = boss ? 2.5f : plan.Speed * pace + chase;
                    float gap = 43f - anchor;
                    float contactSeconds = (map.ToMeters(43f) - map.ToMeters(anchor)) / map.Travel(speed);
                    maxError = Math.Max(maxError, Math.Abs(contactSeconds - gap / speed));
                    Require(Math.Abs(map.ToCourse(map.ToMeters(43f)) - 43f) < .00002f &&
                        contactSeconds > 0 && maxError < .00001f, "Course/physical contact and round trip");
                    float pursuit = map.Travel(speed) - surface;
                    float cadence = ZSRHeroGait.InfectedCadence(kind, pursuit, 0f);
                    Require(Math.Sign(pursuit) == Math.Sign(cadence), "Signed pavement-relative stride");
                    if (boss) Require(ZSRHeroGait.InfectedCadence(kind, -surface, 0f) < 0 && map.ToMeters(12f)==8f, "Boss backpedal");
                    cases++;
                }
                bool walking = pace == ZSRRunPace.WalkScale;
                float lateral = ZSRHeroGait.LateralLimit(pace);
                Require(Math.Abs(lateral - (walking ? 4.4f : 8.7f)) < .0001f,
                    "Expected lateral speed at each steady campaign pace");
                foreach (int hz in new[] { 20, 30, 60, 120 })
                {
                    float x = 2.9f, velocity = 0f;
                    int ticks = 0;
                    while (x >= 2.9f - widest && ticks < 2 * hz)
                    {
                        x = ZSRHeroGait.MoveHeldLaterally(x, -1f, ref velocity, lateral, 1f / hz, 4.3f);
                        ticks++;
                    }
                    float elapsed = (float)ticks / hz;
                    if (walking) latestWalkClear = Math.Max(latestWalkClear, elapsed);
                    else latestRunClear = Math.Max(latestRunClear, elapsed);
                    float released = x;
                    x = ZSRHeroGait.MoveHeldLaterally(x, 0f, ref velocity, lateral, 1f / hz, 4.3f);
                    Require(x == released && velocity == 0f, "No residual movement on release across every level, pace and frequency");
                }
            }
        }
        Require(latestRunClear <= .3f && latestWalkClear <= .55f, "A timely sidestep clears the widest shipped hazard at each pace");
        Console.WriteLine($"STRIDE MAP PASS: {cases} class/pace/level mappings, worst contact-time error {maxError:F6}s. Widest obstacle cleared in {latestRunClear:F3}s at run/surge and {latestWalkClear:F3}s at walk.");
        Console.WriteLine($"HERO PASS: jog 10.85–12.4, run 35–40 and surge 49–56 km/h across 1000 levels. Walk weight {leastWalkWeight:F3}–{mostWalkWeight:F3}. Both heroes: {minimumRunSteps:F1}–{maximumRunSteps:F1} run steps/min, up to {maximumSurgeSteps:F1} surge, bounded heading and bank.");
    }

    static void Main(string[] args)
    {
        Require(new[]{WeaponType.Pistol,WeaponType.Rifle,WeaponType.Shotgun,WeaponType.Minigun}
            .Select(w=>ZSRWeaponProfile.For(w).UnlockLevel).SequenceEqual(new[]{1,25,150,500}),
            "Campaign arsenal milestones");
        foreach (WeaponType weapon in Enum.GetValues(typeof(WeaponType)))
        for (int unlocked=1;unlocked<=1000;unlocked++)
        foreach (bool owned in new[]{false,true})
        {
            WeaponType restored=ZSRWeaponProfile.RestoreSelection(weapon,unlocked,owned);
            Require(restored==(owned && unlocked>=ZSRWeaponProfile.For(weapon).UnlockLevel ? weapon : WeaponType.Pistol),
                $"Legacy equipped weapon at {unlocked}/{weapon}/{owned}");
        }
        Console.WriteLine("ARSENAL PASS: levels 1/25/150/500; 8000 owned/unowned saved selections across the campaign.");
        float widest = CheckHazardFootprints(args[0]);
        CheckPaceInput();
        CheckHeroSteering(widest);
        CheckPickupContact();
        for (int level = 1; level <= ZSRLevelPlan.Count; level++)
        {
            var route = new ZSRLevelPlan(level);
            if (level > 15)
            {
                for (int block = 0; block < 60; block += 6)
                {
                    int seen = 0;
                    for (int i = block; i < block + 6; ++i)
                    {
                        var formation = route.Formation(i);
                        if (i > 0) Require(formation != route.Formation(i - 1), "Repeated adjacent formation");
                        seen |= 1 << (int)formation;
                    }
                    Require(seen == 63, "Missing formation from six-wave block");
                }
            }
            foreach (int hp in new[] { 132, 94, 45 })
            for (int mask = 0; mask < 4; ++mask)
            for (int index = 0; index < 6; ++index)
            {
                var pair = Traffic.GateChoices(level, index, hp, 132, (mask & 1) != 0, (mask & 2) != 0);
                Require(pair.left != pair.right, "Duplicate offer");
                Require(hp != 132 || pair.left != BonusKind.Heal, "Heal at full health");
                Require(hp != 45 || pair.left == BonusKind.Heal, "Critical health needs aid");
                Require(pair.right != BonusKind.Turret || (level >= 5 && (mask & 2) == 0), "Drone unavailable");
                Require(pair.right != BonusKind.Shield || (level >= 2 && (mask & 1) == 0), "Shield unavailable");
            }
        }
        for(int chapter=0; chapter<3; chapter++)
        {
            float gap = Traffic.GateInterval(1,chapter);
            Require(gap>=7f && gap<10f && gap+Traffic.GateInterval(2,chapter)==32f+4f*chapter,
                "Gates must allow a short overlap without doubling reward frequency");
        }
        for(int level=1;level<=1000;level++)
        for(int mask=0;mask<32;mask++)
        foreach(int hp in new[]{40,110,132})
        {
            var pair = Traffic.GateChoices(level, mask%5, hp, 132, (mask&1)!=0, (mask&2)!=0, mask&4,mask&8,mask&16);
            if(pair.left==pair.right || (hp==40 && pair.left!=BonusKind.Heal) ||
               (hp==132 && (pair.left==BonusKind.Heal || pair.right==BonusKind.Heal)))
                throw new Exception("Invalid active bonus choice");
        }
        Console.WriteLine("GATE PAIRS PASS: 96000 offers with existing bonuses over 1000 levels.");
        var initial = Traffic.GateChoices(24, 0, 132, 132, false, false);
        var middle = Traffic.GateChoices(24, 1, 94, 132, false, false);
        var finalPair = Traffic.GateChoices(24, 2, 132, 132, false, true);
        Require(initial == (BonusKind.DoubleDamage, BonusKind.Shield) &&
            middle == (BonusKind.Heal, BonusKind.RapidFire) && finalPair.right != BonusKind.Turret, "Recorded level 24");
        Console.WriteLine("FILM PASS: 9850 six-wave blocks, 72000 bonus contexts and recorded level 24 choices.");
        Require(ZSRLevelPlan.RestoreProgress(1, -1) == (1, 0), "New player");
        Require(ZSRLevelPlan.RestoreProgress(12, -1) == (12, 11), "Save before the story key");
        Require(ZSRLevelPlan.RestoreProgress(15, 15) == (16, 15), "Original campaign completed");
        Require(ZSRLevelPlan.RestoreProgress(623, 622) == (623, 622), "Campaign resume");
        Require(ZSRLevelPlan.RestoreProgress(1000, 1000) == (1000, 1000), "Campaign complete");
        Console.WriteLine("SAVE PASS: new, legacy, original finale, mid-campaign and completed saves.");
        var story = new List<int>();
        var titles = new HashSet<string>();
        var encounters = new HashSet<string>();
        var formations = new HashSet<ZSRFormation>();
        var sectorNames = new HashSet<string>();
        var roster = (ZombieType[])Enum.GetValues(typeof(ZombieType));
        var weapons = (WeaponType[])Enum.GetValues(typeof(WeaponType));
        int AvailableRank(WeaponType gun, int level)
        {
            int rank = 1, unlock = ZSRWeaponProfile.For(gun).UnlockLevel;
            while (rank < 20 && level >= ZSRLevelPlan.WeaponRankLevel(unlock, rank+1)) rank++;
            return rank;
        }
        float worstBossMargin = float.PositiveInfinity;
        int worstBoss = 0, bossCount = 0, unitCount = 0, hazardCount = 0;
        var samples = new Dictionary<int, float>();
        float trafficMargin = float.PositiveInfinity, gateLead = float.PositiveInfinity, hazardLead = float.PositiveInfinity;
        int slowedTraffic = 0;

        for (int level = 1; level <= ZSRLevelPlan.Count; level++)
        {
            var plan = new ZSRLevelPlan(level);
            var previous = new ZSRLevelPlan(level - 1);
            int rank = ZSRLevelPlan.UpgradeCap(level);
            if(level<=12)
            {
                var unlock = new[]{1,2,4,8,6,3};
                for(int i=0;i<unlock.Length;i++)
                    Require(plan.CampaignEnemy((ZombieType)i)==(level<unlock[i]?ZombieType.Walker:(ZombieType)i),"Packs and pursuit");
                for(int wave=0;wave<32;wave++)
                for(int slot=0;slot<plan.WaveSize(wave);slot++)
                {
                    var kind=plan.WaveUnit(wave,slot).kind;
                    Require(level>=unlock[(int)kind],"Early encounter "+kind);
                }
                for(int kind=1;kind<unlock.Length;kind++)
                    if(level==unlock[kind]) Require((int)plan.WaveUnit(1,1).kind==kind,"Guaranteed debut");
                if(level==12) Console.WriteLine("ROSTER PASS: 12 levels, 32 waves each, 5 guaranteed introductions.");
            }
            sectorNames.Add(plan.District);
            foreach (int amount in new[]{8,12,15,16,18,25})
            {
                int hit = plan.HitDamage(amount,true,0f);
                Require(hit > plan.HitDamage(amount,false,0f) && hit >= previous.HitDamage(amount,true,0f), $"Infected hit at {level}");
                Require(plan.HitDamage(amount,false,0f)==(int)MathF.Round(amount*plan.IncomingDamage), "Hazard changed");
                Require(plan.HitDamage(amount,true,.24f)<hit && hit < ZSRLevelPlan.HeroHealth(1)
                    && 2*plan.HitDamage(amount,true,.42f)<ZSRLevelPlan.HeroHealth(1), "Survive one heavy strike or two at full armor");
            }
            if (level is 1 or 15 or 500 or 1000)
                Console.WriteLine($"PRESSURE {level}: bite {plan.HitDamage(8,true,0)}, runner {plan.HitDamage(12,true,0)}, brute {plan.HitDamage(25,true,0)}");
            Require(plan.Environment >= 0 && plan.Environment <= 2, $"Environment at {level}");
            Require(plan.Duration >= 66f && plan.Duration < 112f, $"Duration at {level}");
            Require(plan.Speed >= previous.Speed && plan.Speed < 22f, $"Road speed at {level}");
            Require(plan.IncomingDamage >= previous.IncomingDamage && plan.IncomingDamage < 1.43f, $"Incoming damage at {level}");
            Require(roster.All(kind => plan.EnemyHealth(kind) >= previous.EnemyHealth(kind)), $"Health at {level}");
            Require(rank >= ZSRLevelPlan.UpgradeCap(level - 1) && rank <= 20, $"Rank at {level}");
            if (level >= 40 && rank > ZSRLevelPlan.UpgradeCap(level - 1))
                Require(ZSRLevelPlan.UnlockForRank(rank) == level, $"Unlock message at {level}");

            if (ZSRStory.TryGet(level, out var beat))
            {
                Require(titles.Add(beat.Title) && beat.Line(0) != beat.Line(1) && beat.After.Length > 20, $"Story at {level}");
                story.Add(level);
            }
            Require(plan.IsBoss == (story.Contains(level) || level == 1000), $"Boss cadence at {level}");

            float time = .8f, healthBudget = 0f;
            var signature = new List<string>();
            for (int wave = 0; time < plan.Duration - (plan.IsBoss ? 18f : 5f); wave++)
            {
                int count = plan.WaveSize(wave);
                Require(count >= 3 && count <= 6, $"Wave size at {level}/{wave}");
                formations.Add(plan.Formation(wave));
                for (int slot = 0; slot < count; slot++)
                {
                    var unit = plan.WaveUnit(wave, slot);
                    Require(unit == new ZSRLevelPlan(level).WaveUnit(wave, slot), "Deterministic retry");
                    Require(Math.Abs(unit.x) <= 3.95f && unit.z >= 31f && unit.z < 65f && unit.kind != ZombieType.Boss,
                        $"Wave geometry at {level}/{wave}/{slot}");
                    if (wave < 3) signature.Add($"{(int)unit.kind}/{unit.x:F3}/{unit.z:F3}");
                    unitCount++;
                    healthBudget += plan.EnemyHealth(unit.kind);
                }
                time += plan.WaveDelay(time);
            }
            Require(encounters.Add(string.Join(",", signature)), $"Duplicate opening at {level}");
            if (level is 16 or 65 or 250 or 500 or 750 or 999)
                samples[level] = healthBudget / time / weapons
                    .Where(w=>ZSRWeaponProfile.For(w).UnlockLevel<=level).Max(w=>SustainedDamage(w,AvailableRank(w,level)));

            // Simulate the live depth reservation with the fastest allowed speed.
            // Duplicates model the two obstacles of a split in a single traffic window.
            var occupied = new List<float>();
            float roadSpeed = plan.Speed * ZSRRunPace.SurgeScale;
            // Earliest possible contact. Traffic reservations can only move a
            // spawn farther away. The front of a hazard reaches us at 1.65
            // course units, whereas a gate activates on crossing zero.
            gateLead = Math.Min(gateLead, plan.GateDepth(ZSRRunPace.SurgeScale) / roadSpeed);
            hazardLead = Math.Min(hazardLead, (plan.HazardDepth(ZSRRunPace.SurgeScale) - 1.65f) / roadSpeed);
            float at = 0f, obstacleAt = 9f, gateAt = 8.5f;
            int obstacle = 0;
            while (Math.Min(obstacleAt, gateAt) < plan.Duration - 10f)
            {
                bool gate = gateAt < obstacleAt;
                float next = Math.Min(obstacleAt, gateAt);
                float travel = (next - at) * roadSpeed;
                for (int i = 0; i < occupied.Count; i++) occupied[i] -= travel;
                occupied.RemoveAll(depth => depth <= 0f);
                at = next;
                if (!gate || at < plan.Duration - 13f)
                {
                    float desired = gate ? plan.GateDepth(ZSRRunPace.SurgeScale) : plan.HazardDepth(ZSRRunPace.SurgeScale);
                    float placed = Traffic.SpaceTraffic(desired, roadSpeed * 1.30f, occupied);
                    if (placed > desired + .01f) slowedTraffic++;
                    foreach (float other in occupied)
                        trafficMargin = Math.Min(trafficMargin, Math.Abs(other - placed) / roadSpeed);
                    occupied.Add(placed);
                    if (!gate)
                    {
                        int kind = plan.ObstacleKind(obstacle);
                        Require(kind >= 0 && kind <= 3, "Obstacle style");
                        Require(plan.HazardDelay(obstacle) >= 6f, "Obstacle recovery");
                        if (plan.SplitHazard(obstacle))
                        {
                            Require(2.9f - widest > .75f, "Split hazards leave 1.5m of clear runner-centre paths");
                            occupied.Add(placed);
                        }
                        hazardCount++;
                    }
                }
                if (gate) gateAt += 16f + plan.Environment * 2f;
                else obstacleAt += plan.HazardDelay(++obstacle);
            }
            Require(plan.Payout(0, true, false, 1f) > 0 && plan.Payout(1800, true, false, 1f) < plan.Payout(1800, true, true, 1f),
                $"Replay reward at {level}");
            Require(plan.Payout(1800, false, false, .19f) == 0 && plan.Payout(1800, false, false, .3f) == 450,
                $"Defeat reward at {level}");

            if (!plan.IsBoss) continue;
            bossCount++;
            float frontLineHealth = plan.EnemyHealth(ZombieType.Boss) + (level >= 10 ? 2 * plan.EnemyHealth(ZombieType.Brute) : 0f);
            foreach (WeaponType weapon in weapons.Where(w => ZSRWeaponProfile.For(w).UnlockLevel <= level))
            {
                // Discount uptime for steering, waves still on approach, item animations and misses.
                int weaponRank = AvailableRank(weapon, level);
                float seconds = frontLineHealth / (SustainedDamage(weapon, weaponRank) * .57f);
                float margin = 18f + plan.BossOvertime - seconds;
                Require(margin > 4f, $"Boss budget {level}/{weapon}: {margin:F1} s");
                int affordableRank = Math.Max(1, weaponRank - 1);
                float modestUpgradeTime = frontLineHealth / (SustainedDamage(weapon, affordableRank) * .57f);
                Require(modestUpgradeTime < 18f + plan.BossOvertime, $"Boss with one rank missing at {level}/{weapon}");
                if (margin < worstBossMargin) { worstBossMargin = margin; worstBoss = level; }
            }
        }

        Require(ZSRStory.TryBriefing(1, out var intro) && intro.Line(0).Contains("Ева") &&
            intro.Line(1).Contains("по рации") && intro.Line(1).Contains("папину"), "Prologue");
        for (int level = 2; level <= ZSRLevelPlan.Count; level++)
            Require(ZSRStory.TryBriefing(level, out _) == (ZSRStory.IndexForLevel(level) >= 0),
                "Briefing cadence at " + level);
        Require(story.SequenceEqual(ExpectedStory()) && story.Count == 45 && !ZSRStory.TryGet(1001, out _), "Precisely 45 story levels");
        Require(Enumerable.Range(1,1000).Select(ZSRChronicle.Title).Distinct().Count()==40, "40 named sequences");
        for (int path=0; path<=2; path++)
        {
            var notes=new HashSet<string>();
            for(int level=1;level<=1000;level++)
            {
                string note=ZSRChronicle.After(level,path);
                Require(!string.IsNullOrWhiteSpace(note) && notes.Add(note), $"Unique entry {level} for path {path}");
                if(ZSRStory.TryGet(level,out var scene))
                    Require(note==scene.After,"Consistent radio entries");
                if(level>990 && path>0)
                    Require(note!=ZSRChronicle.After(level,0) && note!=ZSRChronicle.After(level,3-path),"Final branch");
            }
        }
        Require(ZSRChronicle.After(0,0)=="" && ZSRChronicle.After(1001,1)=="","Log bounds");
        var signals=new HashSet<string>();
        int incidents=0;
        for(int level=1;level<=1000;level++)
        {
            var signal=ZSRStory.Partner(level,0);
            if(signal!=null)
                Require(signal.Length<=40 && signals.Add(signal) && !ZSRStory.TryBriefing(level,out _),"Signal at "+level);
            int k=ZSRStory.Incident(level,0);
            Require(k>=-1 && k<10,"Incident id");
            if(k>=0) incidents++;
            if(level<=990)
                Require(ZSRStory.Partner(level,1)==ZSRStory.Partner(level,2) && ZSRStory.Incident(level,1)==ZSRStory.Incident(level,2),"No premature fork");
            else Require(ZSRStory.Incident(level,1)!=ZSRStory.Incident(level,2),"Different playable routes");
        }
        Require(ZSRStory.Warning(25,0,5).Contains("ЛИДА") && ZSRStory.Warning(115,0,5).Contains("СЕМЁН")
            && ZSRStory.Warning(991,1,5).Contains("ЛОДКА") && ZSRStory.Warning(991,2,6).Contains("РЫВОК")
            && ZSRStory.Warning(992,2,8)==null,"Story objectives");
        Require(incidents==50 && signals.Count==201 && ZSRStory.Partner(1000,1)!=ZSRStory.Partner(1000,2),"Signal coverage");
        Console.WriteLine($"SIGNAL PASS: {signals.Count} distinct captions, {incidents} authored incidents, ten playable branch differences.");
        var exchanges=new HashSet<string>();
        foreach(bool doctor in new[]{true,false})
        {
            int previous=0;
            for(int cleared=0;cleared<=1000;cleared++)
            {
                int count=ZSRChronicle.MemoryCount(doctor,cleared);
                Require(count>=previous && count-previous<=1,"Conversation order");
                Require((count>0)==(cleared>=(doctor?25:115)),"Companion not yet rescued");
                Require(ZSRChronicle.Conversation(doctor,count,cleared,0).Level==0,"No future conversation");
                if(count>previous)
                {
                    for(int choice=0;choice<=(cleared==1000?2:0);choice++)
                    {
                        var pair=ZSRChronicle.Conversation(doctor,count-1,cleared,choice);
                        Require(pair.Level==cleared && exchanges.Add(pair.Title) && pair.Voice.Length<=148 &&
                            pair.Reply.Length<=148 && pair.Voice!=pair.Reply,"Companion dialogue at "+cleared);
                    }
                }
                previous=count;
            }
        }
        Require(exchanges.Count==23,"17 conversations plus both companions' three endings");
        Console.WriteLine("COMPANIONS PASS: 2002 progression states, 17 conversations and 6 ending variants");
        Console.WriteLine("Chronicle: 40 sequences, 1000 distinct entries per path, choice and legacy endings");
        Require(sectorNames.Count == 40 && formations.Count == 6 && bossCount == 46, "Sector and encounter coverage");
        Require(trafficMargin >= 1.299f && slowedTraffic > 1000, $"Traffic clearance {trafficMargin:F3} s");
        Require(gateLead >= 1.88f && hazardLead >= 2f, "Insufficient reaction time at the new maximum speed");
        Console.WriteLine($"APPROACH PASS: 1000 levels, minimum theoretical spawn-to-contact time at continuous surge {gateLead:F3}s for gates, {hazardLead:F3}s for hazards.");
        Require(samples[999] > samples[16] && samples[999] > 1.35f, "Final waves demand more than maximum continuous fire");
        for (int rank = 1; rank < 20; rank++)
        {
            Require(ZSRLevelPlan.UpgradeCost(750, rank) < ZSRLevelPlan.UpgradeCost(750, rank + 1), $"Upgrade pricing at rank {rank}");
            Require(ZSRLevelPlan.WeaponRankCost(rank) > ZSRLevelPlan.UpgradeCost(750,rank)
                && ZSRLevelPlan.WeaponRankCost(rank) < ZSRLevelPlan.WeaponRankCost(rank+1), "Weapon prices");
            Require(weapons.All(w => ZSRWeaponProfile.For(w).Damage(rank) < ZSRWeaponProfile.For(w).Damage(rank + 1)),
                $"Damage improvement at rank {rank}");
        }

        foreach (var example in new[] { (40, 5, 1500), (300, 9, 4000), (950, 19, 16000) })
        {
            var zone = new ZSRLevelPlan(example.Item1 - 1);
            int cost = ZSRLevelPlan.WeaponRankCost(example.Item2);
            int income = zone.Payout(example.Item1 * 4 + 2200, true, false, 1f);
            int needed = (cost - example.Item3 + income - 1) / income;
            Require(needed >= 1 && needed <= 8, $"Replay shortfall at level {example.Item1}: {needed} clears");
            Console.WriteLine($"ECONOMY lv {example.Item1}: {needed} replay(s) with sample wallet {example.Item3} and payout {income}.");
        }

        Console.WriteLine($"CAMPAIGN PASS: {encounters.Count} distinct openings, {unitCount} wave units, {sectorNames.Count} sectors and {formations.Count} formations.");
        Console.WriteLine($"STORY PASS: {story.Count} beats, first {story[0]}, final {story[story.Count - 1]}. {bossCount} boss encounters including level 1000.");
        Console.WriteLine($"BALANCE PASS: worst boss budget {worstBossMargin:F2} s at level {worstBoss}. Math model at 57% firing uptime.");
        Console.WriteLine($"PRESSURE: {string.Join(", ", samples.Select(c => $"{c.Key}={c.Value:F2}×"))} enemy HP/s vs. best unlocked sustained single-target DPS.");
        Console.WriteLine($"TRAFFIC PASS: {hazardCount} obstacle windows, {slowedTraffic} moves, {trafficMargin:F3} s minimum clearance at sprint speed.");
    }
}
