using System;
using System.Collections.Generic;
using UnityEngine;

namespace ZombieSurvivalRun
{
    internal static class CombatSpaceProbe
    {
        static void Require(bool valid, string message)
        {
            if (!valid) throw new InvalidOperationException(message);
        }

        static void Near(float left, float right, string message)
        {
            Require(Math.Abs(left - right) < .00004f, $"{message} ({left} vs {right})");
        }

        static void CheckShotgun(int level, float ratio, ZSRLevelPlan plan)
        {
            var muzzle = new Vector3(.3f, 1.4f, .8f);
            var bossMap = ZSRDepthMap.Infected(plan.Speed, ZombieType.Boss, 0f, plan.EnemySpeedScale, 12f, 8f);
            var walkerMap = ZSRDepthMap.Infected(plan.Speed, ZombieType.Walker, 1.48f * plan.EnemySpeedScale,
                plan.EnemySpeedScale, .62f, .62f);
            // The maps change with runner speed. The fixture must stay outside
            // the actual spread slab, rather than a fixed four-metre gap.
            const float commonSpawnDepth = 42f;
            var primary = new Vector3(.3f,1.4f,bossMap.ToMeters(commonSpawnDepth));
            var walker = new Vector3(.3f,1.4f,walkerMap.ToMeters(commonSpawnDepth));
            Require(Math.Abs(primary.z - walker.z) > 2.5f * ratio + .1f, $"Fixture is inside the spread slab at {level}");
            Require(!Spatial.InShotgunSpread(muzzle, primary, walker, ratio), $"Different maps, same course {level}");
            Require(Spatial.InShotgunSpread(muzzle, primary, primary + Vector3.right, ratio), "Neighbouring body");
            float longitudinal = 2.5f * ratio;
            foreach (var direction in new[] { Vector3.forward, Vector3.right, new Vector3(1,.36f,1).normalized })
            {
                var aim = muzzle + direction * 5f;
                var side = Vector3.Cross(direction, Vector3.up).normalized;
                Require(Spatial.InShotgunSpread(muzzle, aim, aim+direction*(longitudinal-.0002f), ratio), "Just inside near plane");
                Require(!Spatial.InShotgunSpread(muzzle, aim, aim-direction*(longitudinal+.0002f), ratio), "Beyond far plane");
                Require(Spatial.InShotgunSpread(muzzle, aim, aim+side*1.699f, ratio), "Inside transverse edge");
                Require(!Spatial.InShotgunSpread(muzzle, aim, aim+side*1.701f, ratio), "Beyond transverse edge");
                var closeAim = muzzle + direction * .10f;
                Require(!Spatial.InShotgunSpread(muzzle, closeAim, muzzle-direction*.01f, ratio), "Behind muzzle");
            }
            Require(!Spatial.InShotgunSpread(muzzle,muzzle,muzzle,ratio), "Undefined axis");
        }

        static void CheckExplosion(float ratio, int rank)
        {
            var center = new Vector3(-2.2f,.99f,5.1f);
            float radius = Spatial.GrenadeRadius(rank);
            Near(Spatial.ExplosionDistance(center, center, ratio), 0f, "Epicentre");
            for (int angle = 0; angle < 360; angle += 15)
            {
                double theta = Math.PI * angle / 180;
                var rim = new Vector3((float)Math.Cos(theta) * radius, 0f, (float)Math.Sin(theta) * radius * ratio);
                Near(Spatial.ExplosionDistance(center+rim, center, ratio), radius, "Ground ring and damage boundary");
                Require(Spatial.ExplosionDistance(center+rim*1.01f,center,ratio) > radius, "Outside rim");
                Require(Spatial.ExplosionDistance(center+rim*.99f,center,ratio) < radius, "Inside rim");
            }
            Near(Spatial.ExplosionDistance(center+Vector3.up*radius,center,ratio),radius,"Uncompressed vertical reach");
        }

        static void CheckPhysicalSpacing(float ratio)
        {
            const float initial = 39f;
            float sceneStart = initial * ratio;
            var bounds = new Vector2(sceneStart-.20f,sceneStart+4.4f);
            var obstacles = new List<Vector2>
            {
                new Vector2(sceneStart+5.9f,sceneStart+6.6f),
                new Vector2(sceneStart+2.6f,sceneStart+3.3f),
                new Vector2(sceneStart-1.6f,sceneStart-.65f)
            };
            float next = Spatial.SpaceTrafficMeters(initial,ratio,bounds,obstacles);
            float displacement = (next-initial)*ratio;
            foreach (var other in obstacles)
                Require(bounds.x+displacement >= other.y+.44995f || bounds.y+displacement <= other.x-.44995f,
                        "Shifted interval still overlaps a previous physical envelope");
            obstacles.Reverse();
            Near(Spatial.SpaceTrafficMeters(initial,ratio,bounds,obstacles), next, "Reordered existing physical envelopes");
            Near(Spatial.SpaceTrafficMeters(initial,ratio,bounds,new List<Vector2>()),initial,"Unobstructed placement");
        }

        static float CheckScheduled(float desired, float clearance, float ratio, Vector2 bounds,
            List<float> courses, List<Vector2> spans)
        {
            float result = Spatial.SpaceTrafficLayout(desired,clearance,ratio,bounds,new List<float>(courses),spans);
            Require(result >= desired, "Reaction time shortened");
            foreach (float course in courses)
                Require(Math.Abs(result-course) >= clearance-.0001f, "Course buffer violated after world shift");
            float shift = (result-desired)*ratio;
            foreach (var span in spans)
                Require(bounds.x+shift >= span.y+.44995f || bounds.y+shift <= span.x-.44995f,
                        "Physical clearance lost after course shift");

            // Independent oracle: each old reservation forbids an interval of new
            // course centres. Sweeping their sorted boundaries yields the first free centre.
            var forbidden = new List<(double lo,double hi)>();
            foreach (float course in courses) forbidden.Add((course-clearance,course+clearance));
            foreach (var span in spans)
                forbidden.Add((desired + (span.x-.45d-bounds.y)/ratio,
                               desired + (span.y+.45d-bounds.x)/ratio));
            forbidden.Sort((a,b) => a.lo.CompareTo(b.lo));
            double firstFree = desired;
            foreach (var interval in forbidden)
                if (firstFree > interval.lo && firstFree < interval.hi) firstFree = interval.hi;
            Require(Math.Abs(firstFree-result) < .001, $"Unnecessary wait ({result} vs {firstFree})");
            return result;
        }

        static void CheckCombinedSpacing()
        {
            // Moving a long wreck past a physically overlapping gate once leaves too
            // little reaction time. Resolving both intervals must reach course 84.
            float result = CheckScheduled(39f,20f,.16f,new Vector2(6.1f,11f),
                new List<float> { 64f },new List<Vector2> { new Vector2(9.89f,10.59f) });
            Near(result,84f,"Earlier single-pass regression");
            var random = new System.Random(27183);
            float Range(float lo,float hi) => lo + (hi-lo)*(float)random.NextDouble();
            for (int i = 0; i < 3000; i++)
            {
                float desired = Range(18f,65f), ratio = Range(.11f,.86f), clearance = Range(12f,34f);
                var courses = new List<float>();
                var spans = new List<Vector2>();
                var bounds = new Vector2(desired*ratio-Range(.1f,.5f),desired*ratio+Range(.35f,5.9f));
                int occupied = random.Next(0,12);
                for (int j = 0; j < occupied; j++)
                {
                    float depth = Range(2f,140f);
                    courses.Add(depth);
                    spans.Add(new Vector2(depth*ratio-Range(.1f,.6f),depth*ratio+Range(.35f,5.9f)));
                }
                float first = CheckScheduled(desired,clearance,ratio,bounds,courses,spans);
                courses.Reverse();
                spans.Reverse();
                Near(CheckScheduled(desired,clearance,ratio,bounds,courses,spans),first,"Placement differs by previous ordering");
            }
        }

        static void Main()
        {
            for (int level = 1; level <= ZSRLevelPlan.Count; level++)
            {
                var plan = new ZSRLevelPlan(level);
                float ratio = ZSRDepthMap.Surface(plan.Speed).Ratio;
                CheckShotgun(level, ratio, plan);
                CheckPhysicalSpacing(ratio);
                // Both orderings: a field warning after a gate/wreck and a
                // new gate/wreck behind an active warning on the same road.
                float field=plan.Speed*3f;
                float clearance=plan.Speed*ZSRRunPace.SurgeScale*1.30f;
                foreach(float halfLength in new[]{.35f,2.04f})
                {
                    float traffic=halfLength<1 ? plan.GateDepth(ZSRRunPace.SurgeScale) :
                        plan.HazardDepth(ZSRRunPace.SurgeScale);
                    var opening=new Vector2(field*ratio-2.2f,field*ratio+2.2f);
                    var span=new Vector2(traffic*ratio-halfLength,traffic*ratio+halfLength);
                    CheckScheduled(field,clearance,ratio,opening,new(){traffic},new(){span});
                    CheckScheduled(traffic,clearance,ratio,span,new(){field},new(){opening});
                }
                CheckExplosion(ratio, 1 + level % 20);
            }
            Console.WriteLine("FIELD SPACING PASS: 4000 danger and gate/wreck permutations over all levels, first free placement versus interval oracle.");
            CheckCombinedSpacing();
            foreach (float ratio in new[] { .11f, .17f, .45f, 1f })
                for (int rank = 0; rank <= 20; rank++) CheckExplosion(ratio, rank);
            var unit = Vector3.forward;
            Require(!Spatial.InShotgunSpread(Vector3.zero,unit,unit+Vector3.right*1.7f,1f),"Strict radial boundary");
            Require(!Spatial.InShotgunSpread(Vector3.zero,unit,unit*3.5f,1f),"Strict axial boundary");
            Console.WriteLine("COMBAT SPACE PASS: 1,000 level ratios, target-oriented shotgun spread, crossed actor maps, muzzle half-space, 3,000 randomized combined traffic layouts in both orders against an independent interval oracle, and 26,016 ellipse-boundary samples with rank 0–20 endpoint checks. Unity managed Vector3/Mathf, no scene execution.");
        }
    }
}
