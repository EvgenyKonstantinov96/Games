using UnityEngine;
using UnityEngine.Rendering;

namespace ZombieSurvivalRun
{
    /// <summary>Beveled pylons, a translucent veil and a short, readable bonus sign.</summary>
    public sealed class ZSRVeilGateView : MonoBehaviour
    {
        Material veilMaterial, signMaterial, accentMaterial;
        Mesh veilMesh, signMesh;
        Transform passage, sign;
        TextMesh price, fallback;
        string gateCode, gateLabel;
        float lastVisibility, lastOpacity, lastAlignment, lastScale;
        // A pooled gate may have been created before a language change.
        internal void RefreshLanguage()
        {
            if (gateCode==ZSRLocale.Code) return;
            gateCode=ZSRLocale.Code;
            if (signMaterial!=null)
                signMaterial.SetTexture("_BaseMap", Resources.Load<Texture2D>(ZSRLocale.GateAtlas)
                    ?? Resources.Load<Texture2D>("ProductionArt/TrackGateLabels"));
            if (fallback!=null) fallback.text=ZSRLocale.Text(gateLabel);
        }

        static readonly int Drive = Shader.PropertyToID("_Drive");
        static readonly int Visibility = Shader.PropertyToID("_Visibility");
        bool resolved, selected;
        float passageStart, contactU;

        public static ZSRVeilGateView Build(Transform parent, BonusKind kind)
        {
            var view = parent.gameObject.AddComponent<ZSRVeilGateView>();
            view.Construct(parent, kind);
            view.ResetPassage();
            return view;
        }

        internal static (int slot, string label, string texture, Color tint, string title) Appearance(BonusKind kind)
        {
            int extra=(int)kind-6;
            if((uint)extra<10)
                return (extra+6,Expedition.Gates[extra],"rapid",(Power)extra switch
                {
                    Power.Triple => new Color(1,.22f,.13f),
                    Power.Fire => new Color(1,.36f,.09f),
                    Power.Ice => new Color(.19f,.74f,1),
                    Power.Drain => new Color(.85f,.18f,.46f),
                    Power.Slow => new Color(.65f,.49f,1),
                    Power.Infinite or Power.Bounce => new Color(.25f,.91f,.89f),
                    _ => new Color(1,.71f,.22f)
                },Expedition.GateTips[extra]);
            return kind switch
            {
                BonusKind.DoubleDamage => (0, "×2", "damage", new Color(1f, .54f, .24f), "Двойной урон"),
                BonusKind.RapidFire => (1, "ТЕМП", "rapid", new Color(.34f, .83f, 1f), "Ускорение стрельбы"),
                BonusKind.Shield => (2, "ЩИТ", "shield", new Color(.47f, .64f, 1f), "Энергощит"),
                BonusKind.Heal => (3, "HP", "heal", new Color(.37f, .94f, .59f), "Восстановление здоровья"),
                BonusKind.Magnet => (4, "МАГНИТ", "magnet", new Color(1f, .79f, .29f), "Магнит монет"),
                _ => (5, "ДРОН", "drone", new Color(.78f, .58f, 1f), "Воздушная поддержка")
            };
        }

        void Construct(Transform parent, BonusKind kind)
        {
            var appearance = Appearance(kind);
            gateCode=ZSRLocale.Code;
            gateLabel=appearance.label;
            passage = ZSRVisuals.Pivot("Gate presentation", parent, Vector3.zero);
            sign = ZSRVisuals.Pivot("Gate label", passage, new Vector3(0f, 2.65f, -.26f));
            if (kind == BonusKind.Triple)
            {
                price = ZSRVisuals.WorldText("−15 HP",sign,new Vector3(0f,-.69f,-.06f),.34f,Color.white);
                price.fontStyle=FontStyle.Bold;
            }
            accentMaterial = ZSRVisuals.Mat(appearance.tint, .38f, 1.25f);
            for (int side = -1; side <= 1; side += 2)
            {
                var pillar = ZSRVisuals.Pivot(side < 0 ? "Gate pylon left" : "Gate pylon right",
                    passage, new Vector3(side * 1.33f, 0f, 0f));
                ZSRVisuals.MeshPart("track_gate_pylon", "Cast steel gate pylon", pillar,
                    Vector3.zero, Vector3.one, ZSRTrackArt.Surface);
                ZSRVisuals.Box("Recessed status light", pillar, new Vector3(-side * .082f, 1.40f, -.166f),
                    new Vector3(.055f, 1.53f, .021f), accentMaterial);
                ZSRVisuals.Box("Gate head light", pillar, new Vector3(0f, 2.43f, -.201f),
                    new Vector3(.218f, .074f, .025f), accentMaterial);
            }

            Shader displayShader = Resources.Load<Shader>("ProductionArt/ZSRBonusGate");
            if (displayShader == null || !displayShader.isSupported)
            {
                Debug.LogWarning("[ZSR ART] Bonus display shader unavailable for " + appearance.label);
                BuildFallbackSign(sign, appearance.label);
                return;
            }

            var veilTexture = Resources.Load<Texture2D>("Textures/Gates/veil_" + appearance.texture);
            veilMaterial = new Material(displayShader) { name = "Gate veil / " + appearance.texture };
            if (veilTexture != null) veilMaterial.SetTexture("_BaseMap", veilTexture);
            veilMaterial.SetColor("_Tint", appearance.tint);
            veilMaterial.SetFloat("_IsVeil", 1f);
            var reflection = Resources.Load<Texture2D>("ProductionArt/RoadReflection");
            if (reflection != null) veilMaterial.SetTexture("_ReflectionMap", reflection);
            veilMesh = PlacePanel("Translucent bonus veil", passage, new Vector3(0f, 1.26f, -.015f),
                new Vector2(2.38f, 2.28f), veilMaterial, new Rect(0f, 0f, 1f, 1f), reflection != null);

            var labels = Resources.Load<Texture2D>(ZSRLocale.GateAtlas);
            if (labels == null)
            {
                BuildFallbackSign(sign, appearance.label);
                return;
            }
            signMaterial = new Material(displayShader) { name = "Gate sign / " + appearance.label };
            signMaterial.SetTexture("_BaseMap", labels);
            signMaterial.SetColor("_Tint", appearance.tint);
            signMaterial.SetFloat("_LabelCenter", .25f + .5f * (appearance.slot % 2));
            signMaterial.renderQueue = (int)RenderQueue.Transparent + 1;
            var uv = new Rect(appearance.slot % 2 * .5f, .875f - appearance.slot / 2 * .125f, .5f, .125f);
            signMesh = PlacePanel("Bonus sign / " + appearance.label, sign, Vector3.zero,
                new Vector2(2.42f, 1.20f), signMaterial, uv);
        }

        internal void Resolve(bool crossed, float hitX)
        {
            resolved = true;
            selected = crossed;
            contactU = Mathf.Clamp01(.5f + hitX / 2.38f);
            passageStart = ZSRGame.Instance.Elapsed;
        }

        internal void ResetPassage()
        {
            resolved = selected = false;
            lastVisibility=lastOpacity=lastScale=1f;
            lastAlignment=-1f;
            passageStart = 0f;
            contactU = .5f;
            passage.localPosition = Vector3.zero;
            passage.gameObject.SetActive(true);
            sign.localScale = Vector3.one;
            sign.gameObject.SetActive(true);
            if (price != null) price.color=new Color(1f,.88f,.72f,1f);
            if (signMaterial != null)
            {
                signMaterial.SetFloat(Visibility, 1f);
                signMaterial.SetVector(Drive, Vector4.zero);
            }
            if (veilMaterial != null)
            {
                veilMaterial.SetFloat(Visibility, 1f);
                veilMaterial.SetVector(Drive, new Vector4(0f, .5f, 0f, 0f));
            }
        }

        internal void Tick(float elapsed, float distance, float runnerOffset)
        {
            // Pull only the presentation below the road after the choice. The
            // parent still owns the original crossing plane and pool lifetime.
            if (distance <= -1.30f)
            {
                if (passage.gameObject.activeSelf) passage.gameObject.SetActive(false);
                return;
            }
            if (distance < 0f)
                passage.localPosition = Vector3.down * Mathf.SmoothStep(0f, 2.55f, -distance / 1.30f);

            float labelOpacity = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.50f, 7f, distance));
            bool showLabel = labelOpacity > (signMaterial != null ? .02f : .20f);
            if (sign.gameObject.activeSelf != showLabel) sign.gameObject.SetActive(showLabel);
            if (showLabel)
            {
                float approach = Mathf.InverseLerp(20f,9f,distance);
                float aligned = approach * Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(1.48f,.86f,Mathf.Abs(runnerOffset)));
                float scale = Mathf.SmoothStep(.54f, 1f, Mathf.InverseLerp(3f, 14f, distance)) + .045f*aligned*Mathf.InverseLerp(7f,11f,distance);
                if (scale != lastScale)
                {
                    lastScale=scale;
                    sign.localScale=Vector3.one*scale;
                }
                if (labelOpacity != lastOpacity)
                {
                    lastOpacity=labelOpacity;
                    if (price != null) price.color=new Color(1f,.88f,.72f,labelOpacity);
                    if (signMaterial != null) signMaterial.SetFloat(Visibility, labelOpacity);
                }
                if (aligned != lastAlignment && signMaterial != null)
                {
                    lastAlignment=aligned;
                    signMaterial.SetVector(Drive, new Vector4(0f,.5f,aligned,0f));
                }
            }

            if (veilMaterial == null) return;
            float contact = resolved ? contactU : Mathf.Clamp01(.5f + runnerOffset / 2.38f);
            float pressure = Mathf.Clamp01(1f - distance / 3.2f) *
                             Mathf.Clamp01((1.72f - Mathf.Abs(runnerOffset)) / .45f);
            if (resolved) pressure = selected ? 1f : 0f;
            float release = selected ? Mathf.Clamp01((elapsed - passageStart) / .32f) : 0f;
            float visibility=resolved && !selected ? .25f : 1f;
            if (visibility!=lastVisibility)
            {
                lastVisibility=visibility;
                veilMaterial.SetFloat(Visibility,visibility);
            }
            veilMaterial.SetVector(Drive, new Vector4(Mathf.Repeat(elapsed * .18f, 1f), contact, pressure, release));
        }

        void BuildFallbackSign(Transform parent, string label)
        {
            ZSRVisuals.Box("Bonus sign backing", parent, new Vector3(0f, 0f, .04f),
                new Vector3(2.22f, .92f, .07f), ZSRVisuals.Gunmetal);
            fallback=ZSRVisuals.WorldText(ZSRLocale.Text(label),parent,new Vector3(0f,0f,-.01f),.52f,Color.white);
            fallback.fontStyle=FontStyle.Bold;
        }

        internal static (Vector3[] vertices, Vector2[] texcoords, int[] triangles) PanelData(
            Vector3 position, Vector2 size, Rect uv, bool reflectPylons)
        {
            int quads = reflectPylons ? 3 : 1;
            var vertices = new Vector3[quads * 4];
            var texcoords = new Vector2[quads * 4];
            var triangles = new int[quads * 6];
            vertices[0] = new Vector3(-size.x / 2, -size.y / 2, 0f);
            vertices[1] = new Vector3(size.x / 2, -size.y / 2, 0f);
            vertices[2] = new Vector3(size.x / 2, size.y / 2, 0f);
            vertices[3] = new Vector3(-size.x / 2, size.y / 2, 0f);
            texcoords[0] = uv.min;
            texcoords[1] = new Vector2(uv.xMax, uv.yMin);
            texcoords[2] = uv.max;
            texcoords[3] = new Vector2(uv.xMin, uv.yMax);

            // Two narrow pools of light on the wet road. They share the veil's
            // draw and lifetime. Negative V selects the road texture in the shader.
            for (int i = 1; i < quads; i++)
            {
                float y = -.014f - position.y;
                float x = i == 1 ? -1.17f : 1.17f;
                int a = i * 4;
                vertices[a] = new Vector3(x - .52f, y, -2.58f);
                vertices[a + 1] = new Vector3(x + .52f, y, -2.58f);
                vertices[a + 2] = new Vector3(x + .36f, y, .18f);
                vertices[a + 3] = new Vector3(x - .36f, y, .18f);
                float left = i == 1 ? 0f : 1f;
                texcoords[a] = new Vector2(left, -2f);
                texcoords[a + 1] = new Vector2(1f - left, -2f);
                texcoords[a + 2] = new Vector2(1f - left, -1f);
                texcoords[a + 3] = new Vector2(left, -1f);
            }
            for (int i = 0; i < quads; i++)
            {
                int v = i * 4, t = i * 6;
                triangles[t] = triangles[t + 3] = v;
                triangles[t + 1] = triangles[t + 5] = v + 2;
                triangles[t + 2] = v + 1;
                triangles[t + 4] = v + 3;
            }
            return (vertices, texcoords, triangles);
        }

        static Mesh PlacePanel(string name, Transform parent, Vector3 position, Vector2 size, Material material, Rect uv,
            bool reflectPylons = false)
        {
            var panel = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            panel.transform.SetParent(parent, false);
            panel.transform.localPosition = position;
            var mesh = new Mesh { name = name };
            var data = PanelData(position, size, uv, reflectPylons);
            mesh.vertices = data.vertices;
            mesh.uv = data.texcoords;
            mesh.triangles = data.triangles;
            mesh.RecalculateBounds();
            panel.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = panel.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return mesh;
        }

        void OnDestroy()
        {
            Release(veilMaterial);
            Release(signMaterial);
            Release(accentMaterial);
            Release(veilMesh);
            Release(signMesh);
        }

        static void Release(Object art)
        {
            if (art == null) return;
            if (Application.isPlaying) Destroy(art);
            else DestroyImmediate(art);
        }
    }
}
