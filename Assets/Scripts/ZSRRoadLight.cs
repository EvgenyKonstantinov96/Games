using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ZombieSurvivalRun
{
    public sealed partial class ZSRGame
    {
        ZSRRoadLight roadLight;

        static void SetRoadReflection(ZSRCampaignStyle style, bool dark)
        {
            var surface = ZSRVisuals.AsphaltDeluxe;
            if (surface != null && surface.HasProperty("_EmissionColor"))
                surface.SetColor("_EmissionColor", dark ? Color.black : style.Accent * .62f);
        }

        internal void DrawRoadLight(ZSRRoadBatch layer)
        {
            layer.Begin();
            layer.Runner(Hero.VisualFeet);
            if (Run.linkLeft > 0f)
            {
                Color glow = Run.linkEffect switch
                {
                    LinkEffect.Escape => new Color(.26f, .97f, .86f),
                    LinkEffect.Salvage => new Color(1f, .78f, .19f),
                    _ => new Color(1f, .36f, .12f)
                };
                layer.Link(Hero.VisualFeet, glow, ExpeditionRun.LinkDuration - Run.linkLeft);
            }
            var rig = Hero.VisibleRig;
            if (rig != null && rig.LeftAnkle != null && rig.RightAnkle != null)
            {
                layer.Boot(rig.LeftAnkle.position);
                layer.Boot(rig.RightAnkle.position);
            }

            foreach (var actor in enemies)
            {
                if (actor == null || !actor.Alive || !actor.gameObject.activeInHierarchy) continue;
                layer.Infected(actor.transform.position, actor.CrowdRadius, actor.Kind == ZombieType.Crawler);
            }
            foreach (var pursuer in pursuing)
                if (pursuer != null && pursuer.gameObject.activeInHierarchy)
                    layer.Infected(pursuer.transform.position, .37f, false);

            foreach (var hazard in obstacles)
            {
                var root = hazard.ArtRoot;
                if (root == null) continue;
                layer.Hazard(root.position, root.right, root.forward, hazard.ArtKind, Elapsed);
            }
            layer.DrawSteps(ZSRCampaignStyle.For(Chapter).Accent);
            if (combatEffects.PulseRemaining > 0f)
                layer.Pickup(Hero.VisualFeet, combatEffects.PulseTint, combatEffects.PulseRemaining / ZSRCombatEffects.PulseDuration);
            if (rig != null && rig.FlashIntensity > 0f && rig.Muzzle != null && !Run.Has(2))
            {
                var tint = Run.Active(Power.Fire) ? new Color(1f, .29f, .055f)
                    : Run.Active(Power.Ice) ? new Color(.26f, .74f, 1f) : new Color(1f, .65f, .28f);
                float strength = Weapon == WeaponType.Shotgun ? 1f : Weapon == WeaponType.Minigun ? .42f : .68f;
                layer.Discharge(rig.Muzzle.position, tint, rig.FlashIntensity * strength);
            }
            foreach (var gate in gatePool.Active)
                layer.Pylons(gate.transform.position, ZSRVeilGateView.Appearance(gate.Kind).tint);
            layer.Surge(Hero.VisualFeet.x, SurgeStrength);
            layer.DrawBlasts(Application.targetFrameRate == 30);
            // The economy tier keeps the baked lens and original spill.
            if (Application.targetFrameRate == 30) return;
            foreach (var chunk in road) layer.Rail(chunk.transform.position.z);

            // Lowest priority in the existing mesh. Reserve both contact
            // patches together and never displace a shot, gate or warning.
            foreach (var actor in enemies)
            {
                if (!layer.RoomForContacts) break;
                if (actor == null || !actor.Alive || !actor.gameObject.activeInHierarchy) continue;
                float z = actor.transform.position.z;
                if (z <= -4f || z >= 10f) continue;
                var pose = actor.VisibleRig;
                if (pose == null || pose.LeftContact == null || pose.RightContact == null) continue;
                layer.ContactPair(pose.LeftContact.position, pose.RightContact.position, z,
                    actor.transform.localScale.y, actor.Kind == ZombieType.Crawler);
            }
        }
    }

    // One transparent draw after the poses. Keep light off the colliders,
    // particulates and hit markers, and freeze the mesh when paused.
    [DefaultExecutionOrder(45)]
    sealed class ZSRRoadLight : MonoBehaviour
    {
        ZSRGame game;
        Mesh mesh;
        Material material;
        internal readonly ZSRRoadBatch Steps = new();

        internal static ZSRRoadLight Create(ZSRGame owner, Transform parent)
        {
            var shader = Resources.Load<Shader>("ProductionArt/ZSRRoadLight");
            if (shader == null || !shader.isSupported)
            {
                Debug.LogWarning("[ZSR ART] Contact lighting unavailable. Retaining scene shadows.");
                return null;
            }
            var node = new GameObject("Wet pavement / contacts and local light");
            node.transform.SetParent(parent, false);
            var lighting = node.AddComponent<ZSRRoadLight>();
            lighting.game = owner;
            lighting.mesh = new Mesh { name = "Road light batch" };
            lighting.mesh.MarkDynamic();
            node.AddComponent<MeshFilter>().sharedMesh = lighting.mesh;
            var renderer = node.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = lighting.material = new Material(shader);
            renderer.receiveShadows = false;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            return lighting;
        }

        internal void ResetRun()
        {
            Steps.Reset();
            mesh.Clear();
        }

        void LateUpdate()
        {
            if (game == null || !game.IsRunning || game.FrameStep <= 0f) return;
            game.DrawRoadLight(Steps);
            Steps.Upload(mesh);
        }

        void OnDestroy()
        {
            if (mesh != null) Destroy(mesh);
            if (material != null) Destroy(material);
        }
    }

    // Keep geometry generation independent of Unity objects. Ground coordinates
    // are taken from the rendered scene, never from unscaled course distances.
    internal sealed class ZSRRoadBatch
    {
        const int Capacity = 128;
        const float Ground = -.009f;
        const float Lifetime = .34f;
        static readonly Color Ink = new(.024f, .036f, .067f);
        static readonly Color Amber = new(1f, .44f, .105f);
        readonly List<Vector3> vertices = new(Capacity * 4);
        readonly List<Vector4> shapes = new(Capacity * 4);
        readonly List<Color> colors = new(Capacity * 4);
        readonly int[] indices = new int[Capacity * 6];
        readonly Vector3[] strikes = new Vector3[4];
        readonly float[] life = new float[4];
        int next;
        float pavementPhase;
        struct Burn
        {
            public Vector3 center;
            public float age, size, ratio;
            public int seed;
        }
        readonly Burn[] burns = new Burn[4];
        int burnCursor;

        internal ZSRRoadBatch()
        {
            for (int i = 0; i < Capacity; ++i)
            {
                int k = i * 6, v = i * 4;
                indices[k] = indices[k + 3] = v;
                indices[k + 1] = v + 1;
                indices[k + 2] = indices[k + 4] = v + 2;
                indices[k + 5] = v + 3;
            }
        }

        internal void Begin()
        {
            vertices.Clear();
            shapes.Clear();
            colors.Clear();
        }

        internal void Reset()
        {
            next = 0;
            pavementPhase = 0f;
            burnCursor = 0;
            System.Array.Clear(burns,0,burns.Length);
            System.Array.Clear(life, 0, life.Length);
            Begin();
        }

        internal void Strike(Vector3 ankle)
        {
            strikes[next] = ankle;
            life[next] = Lifetime;
            next = (next + 1) % life.Length;
        }

        // Called with the same travel as ZSRRoadChunk, before this frame's
        // new foot lands. A sprint or a time dilation never slides the splash.
        internal void Advance(float dt, float travel)
        {
            pavementPhase = Mathf.Repeat(pavementPhase + travel, 4f);
            for (int i=0;i<burns.Length;i++)
            {
                ref var mark = ref burns[i];
                if (mark.size<=0f) continue;
                mark.center.z-=travel;
                mark.age+=dt;
                if(mark.age>=2.6f || mark.center.z < -5.2f) mark.size=0f;
            }
            for (int i = 0; i < life.Length; ++i)
            {
                if (life[i] <= 0f) continue;
                life[i] -= dt;
                strikes[i].z -= travel;
            }
        }

        // Elongated amber returns on wet pavement move at the actual road
        // speed. Fade at both ends before wrapping. Keep the centre clear.
        internal void Surge(float runnerX, float strength)
        {
            if (strength <= 0f) return;
            for (int side = -1; side <= 1; side += 2)
            for (int i = 0; i < 3; ++i)
            {
                float z = 8.5f - Mathf.Repeat(pavementPhase + i * 4f + (side < 0 ? 1f : 0f), 12f);
                float fade = Mathf.Clamp01((8.5f - z) * .6f) * Mathf.Clamp01((z + 3.5f) * .9f);
                float x = runnerX + side * 1.04f;
                Floor(new Vector3(x, 0f, z), .053f, 1.22f, Amber, strength * fade * .56f, 2);
            }
        }

        internal void DrawSteps(Color tint)
        {
            var reflected = Color.Lerp(new Color(.65f, .84f, 1f), tint, .28f);
            for (int i = 0; i < life.Length; ++i)
            {
                if (life[i] <= 0f) continue;
                float fade = life[i] / Lifetime;
                var p = strikes[i];
                p.y = Ground;
                Quad(p, Vector3.right * .39f, Vector3.forward * .44f,
                     reflected, fade * .56f, 1, 1f - fade);
            }
        }

        static float Range(float z) => Mathf.Clamp01((30f - z) * .10f) * Mathf.Clamp01((z + 4f) * .5f);

        internal void Runner(Vector3 p)
        {
            Floor(p, .84f, 1.28f, Ink, .42f, 0);
            Floor(p - Vector3.forward * .51f, .53f, 1.15f, Ink, .19f, 0);
        }

        internal void Boot(Vector3 ankle)
        {
            float weight = Mathf.Clamp01((.46f - ankle.y) * 3f);
            // Tight contact under a planted sole. Spread and soften as the
            // heel lifts, with zero rate at the contact and cutoff heights.
            weight = weight * weight * (3f - 2f * weight);
            Floor(ankle + Vector3.forward * .06f, .285f - .075f * weight,
                .425f - .065f * weight, Ink, weight * .68f, 0);
        }

        internal void Infected(Vector3 p, float radius, bool crawler)
        {
            float fade = Range(p.z);
            if (fade <= 0f) return;
            // Soften and spread the shadow as a leaper leaves the deck.
            float rise = Mathf.Clamp01(p.y / .8f);
            float width = radius * (1f + .27f * rise);
            Floor(p, 1.96f * width, (crawler ? 3.9f : 2.48f) * width, Ink, (.54f - .32f * rise) * fade, 0);
        }

        internal bool RoomForContacts => vertices.Count <= (Capacity - 2) * 4;

        internal void ContactPair(Vector3 a, Vector3 b, float z, float size, bool palms)
        {
            if (!RoomForContacts || size <= 0f) return;
            float fade = Mathf.Clamp01((10f - z) * .2f) * Mathf.Clamp01((z + 4f) * .5f);
            if (fade <= 0f) return;
            fade *= fade * (3f - 2f * fade);
            Contact(a, size, palms, fade);
            Contact(b, size, palms, fade);
        }

        void Contact(Vector3 point, float size, bool palm, float fade)
        {
            // Animated ankle or wrist height above the deck, in rig metres.
            // A passing foot must not leave a second dark patch under a leap.
            float t = Mathf.Clamp01((.39f - point.y / size) * 3.8f);
            t *= t * (3f - 2f * t);
            float width = size * (.255f - .075f * t);
            Floor(point, width, width * (palm ? 1.12f : 1.65f), Ink, fade * t * .63f, 0);
        }

        internal void Hazard(Vector3 p, Vector3 right, Vector3 forward, int kind, float seconds)
        {
            float fade = Range(p.z);
            if (fade <= 0f) return;
            Vector3 size = ZSRHazardFootprint.ModuleSize(kind);
            p.y = Ground;
            Quad(p, right * (size.x * ZSRHazardFootprint.ModuleCount(kind) * .81f),
                 forward * (size.z * .72f + .38f), Ink, fade * .72f, 0);
            if (kind == 0)
            {
                // Match WreckFire on the yawed bonnet, including pooled cars.
                Vector3 flame = p + right * .23f - forward * .86f;
                float light = fade * (.87f + .08f * Mathf.Sin(seconds * 12f) + .05f * Mathf.Sin(seconds * 21f));
                Halo(flame + Vector3.up * 1.34f, 1.34f, .98f, Amber, light * .69f);
                Floor(flame - forward * 1.36f, 1.61f, 1.83f, Amber, .31f * light, 2);
                Floor(flame - forward * 1.86f, .36f, 1.56f, Amber, .28f * light, 2);
            }
            else if (kind == 1 || kind == 2)
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector3 lens = p + right * (side * (kind == 1 ? .47f : .83f))
                        - forward * (kind == 1 ? .18f : size.z * .5f + .02f);
                    lens.y = kind == 1 ? size.y + .051f : .043f;
                    Halo(lens, .42f, .29f, Amber, fade * .78f);
                    Floor(lens - forward * .61f, .25f, .88f, Amber, .19f * fade, 2);
                }
            }
        }

        internal void Blast(Vector3 at,float radius,float ratio)
        {
            at.y=Ground;
            int index=burnCursor;
            burns[index]=new Burn { center=at, size=Mathf.Clamp(radius*.29f,.7f,1.35f),
                ratio=ratio, seed=index };
            burnCursor=(index+1)%burns.Length;
        }

        // Analytic flight and a single dissipative impact. Use time since
        // detonation so low frame rates cannot skip the ground collision.
        internal static bool Fragment(Vector3 velocity, float age, out Vector3 offset, out Vector3 tangent)
        {
            const float gravity=15f, height=.18f;
            float contactSpeed=Mathf.Sqrt(velocity.y*velocity.y+2f*gravity*height);
            float contact=(velocity.y+contactSpeed)/gravity;
            float time=age;
            offset=Vector3.up*height;
            tangent=velocity;
            if (age>=contact)
            {
                time=age-contact;
                offset=new Vector3(velocity.x*contact,0f,velocity.z*contact);
                tangent=new Vector3(velocity.x*.52f,contactSpeed*.28f,velocity.z*.52f);
                if (time>=2f*tangent.y/gravity) return false;
            }
            offset+=tangent*time-Vector3.up*(.5f*gravity*time*time);
            tangent.y-=gravity*time;
            return true;
        }

        internal void DrawBlasts(bool economy)
        {
            // Complete the ground flash and scar before spending any spare
            // capacity on smoke and sparks. The shockwave has its own pool.
            for(int i=0;i<burns.Length;i++)
            {
                ref var b=ref burns[i];
                if(b.size<=0f || b.center.z>30f) continue;
                float age=b.age;
                var p=b.center;
                float size=b.size;
                float fade=Mathf.Clamp01((2.6f-age)*.84f)*Mathf.Clamp01((p.z+5.2f)*.8f);
                float heat=Mathf.Clamp01(1f-age*2.35f);
                Quad(p,Vector3.right*(size*1.52f),Vector3.forward*(size*1.77f*b.ratio),
                    new Color(.035f,.023f,.019f),fade*.84f,4,heat);
                Floor(p,size*2.4f,size*2.7f*b.ratio,Amber,heat*.93f,2);
                Halo(p+Vector3.up*(.45f+age),size*1.68f,size*1.24f,
                    new Color(1f,.78f,.39f),Mathf.Clamp01(1f-age*5.2f));
            }
            for (int i=0;i<burns.Length;i++)
            {
                ref var b=ref burns[i];
                if (vertices.Count >= Capacity*4) return;
                if (b.size<=0f || b.center.z>30f || b.age>=1.35f) continue;
                float age=b.age, phase=age/1.35f;
                float fade=Mathf.Clamp01((b.center.z+5.2f)*.8f);
                var rise = b.center+Vector3.up*(.41f+age*(2.5f-.76f*age));
                float size=b.size*(.42f+.84f*Mathf.Sqrt(phase));
                int lobes=economy?2:4;
                for(int j=0;j<lobes;j++)
                {
                    float sign=j%2==0?1f:-1f;
                    float roll=(j+b.seed)*1.71f+sign*age*1.8f;
                    var axis=new Vector3(Mathf.Cos(roll),Mathf.Sin(roll),0f);
                    Vector3 drift=new Vector3(sign*(j<2?.37f:.76f)*size+.37f*age,
                        (j<2?.32f:-.25f)*size,.12f*sign)+axis*(.21f*size);
                    Quad(rise+drift,axis*size,new Vector3(-axis.y,axis.x,0f)*(size*1.11f),
                        new Color(.16f,.14f,.155f),.88f*(1f-phase)*fade,5,phase);
                }
                if(age>1.2f)continue;
                int count=economy?5:12;
                for (int j=0;j<count;j++)
                {
                    float angle=2.399963f*j+b.seed*1.8f;
                    float h=2.45f+((j*7+b.seed)%11)*.35f;
                    float speed=2.55f+((j*3+1)%7)*.51f;
                    Vector3 v=new Vector3(Mathf.Cos(angle)*speed,h,Mathf.Sin(angle)*speed*b.ratio);
                    if(!Fragment(v,age,out var offset,out var velocity))continue;
                    Vector3 head=b.center+offset;
                    Vector3 tail=velocity*.023f;
                    // During rebound the visible streak must end at the deck.
                    if(tail.y>0f) tail*=Mathf.Min(1f,offset.y/(2f*tail.y));
                    var width=new Vector3(tail.y,-tail.x,0f).normalized*(j%3==0?.034f:.017f);
                    if(j%3==0)
                        Quad(head,width,tail*.44f,new Color(.17f,.12f,.09f),fade*.94f,0);
                    else
                        Quad(head-tail,width,tail,new Color(1f,.62f,.16f),fade*(1f-age/1.2f),2);
                }
            }
        }

        internal void Link(Vector3 feet, Color tint, float age)
        {
            // A single paired glint sweeps inwards along the runner's sides.
            // Keep the crosshair and the centre of the road clear.
            float t=Mathf.Clamp01(age/.76f);
            if (t>=1f) return;
            float fade=(1f-t)*(1f-t);
            for (int sign=-1;sign<=1;sign+=2)
            {
                float x=sign*(.39f+.55f*fade);
                Vector3 p=feet+new Vector3(x,.13f+1.3f*t,-.06f);
                Halo(p,.24f,.43f,tint,fade);
                Quad(p,Vector3.right*.047f,new Vector3(-sign*.08f,.23f,.04f),tint,.94f*fade,2);
            }
        }

        internal void Pickup(Vector3 feet, Color tint, float remaining)
        {
            float t = Mathf.Clamp01(1f - remaining);
            feet.y = Ground;
            // A short expanding wave around the runner, not another lane marker.
            Quad(feet, Vector3.right * 1.53f, Vector3.forward * 1.53f, tint, .82f * (1f - t), 1, t);
            Floor(feet, 1.16f, 1.24f, tint, .24f * (1f - t), 2);
        }

        internal void Discharge(Vector3 muzzle, Color tint, float strength)
        {
            // The rig owns the flash timer. A ground reflection must never
            // advance independently or remain after a weapon change.
            Halo(muzzle, .52f, .35f, tint, strength * .76f);
            Floor(muzzle + Vector3.forward * .18f, .87f, 1.15f, tint, strength * .23f, 2);
        }

        internal void Pylons(Vector3 center, Color tint)
        {
            float fade = Range(center.z) * Mathf.Clamp01(center.z * .8f);
            if (fade <= 0f) return;
            for (int side = -1; side <= 1; side += 2)
                Halo(center + new Vector3(side * 1.33f, 2.43f, -.23f), .59f, .47f, tint, fade * .86f);
        }

        internal void Rail(float center)
        {
            const float half = ZSRRoadChunk.Length * .5f;
            if (center < -4f - half || center > 30f + half) return;
            for (int marker = 0; marker < 11; marker += 2)
            {
                float z = center + ZSRTrackArt.SillOffset(ZSRRoadChunk.Length, marker);
                float fade = Range(z);
                if (fade <= 0f) continue;
                for (int side = -1; side <= 1; side += 2)
                    Halo(new Vector3(side * (ZSRRoadChunk.RailX - .15f), .24f, z),
                        .71f, .53f, Amber, .60f * fade);
            }
        }

        void Floor(Vector3 p, float width, float depth, Color color, float alpha, int kind)
        {
            p.y = Ground;
            Quad(p, Vector3.right * width, Vector3.forward * depth, color, alpha, kind);
        }

        void Halo(Vector3 p, float width, float height, Color color, float alpha)
            => Quad(p, Vector3.right * width, Vector3.up * height, color, alpha, 3);

        void Quad(Vector3 p, Vector3 x, Vector3 y, Color color, float alpha, int kind, float phase = 0f)
        {
            if (alpha <= .002f || vertices.Count >= Capacity * 4) return;
            color.a = alpha;
            vertices.Add(p - x - y);
            vertices.Add(p - x + y);
            vertices.Add(p + x + y);
            vertices.Add(p + x - y);
            shapes.Add(new Vector4(-1, -1, kind, phase));
            shapes.Add(new Vector4(-1, 1, kind, phase));
            shapes.Add(new Vector4(1, 1, kind, phase));
            shapes.Add(new Vector4(1, -1, kind, phase));
            for (int i = 0; i < 4; i++) colors.Add(color);
        }

        internal void Upload(Mesh mesh)
        {
            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, shapes);
            mesh.SetColors(colors);
            mesh.SetTriangles(indices, 0, vertices.Count / 4 * 6, 0, false);
            mesh.bounds = new Bounds(new Vector3(0, 1.5f, 13f), new Vector3(18, 8, 44));
        }
    }
}
