using UnityEngine;

namespace ZombieSurvivalRun
{
    /// <summary>Shared material for the reference field kit and white quadcopter.</summary>
    static class ZSRCombatArt
    {
        static Material surface;
        static Material muzzleMaterial;

        internal static void MuzzlePlume(Transform root, WeaponType weapon)
        {
            if (muzzleMaterial == null)
            {
                var shader = Resources.Load<Shader>("ProductionArt/ZSRCombatFX");
                if (shader == null || !shader.isSupported) shader = Shader.Find("Sprites/Default");
                if (shader == null) return;
                muzzleMaterial = new Material(shader) { name = "Soft muzzle plume" };
                var soft = Resources.Load<Texture2D>("ProductionArt/ParticleSoft");
                if (soft != null)
                {
                    if (muzzleMaterial.HasProperty("_BaseMap")) muzzleMaterial.SetTexture("_BaseMap", soft);
                    else muzzleMaterial.mainTexture = soft;
                }
                if (muzzleMaterial.HasProperty("_Tint"))
                    muzzleMaterial.SetColor("_Tint", new Color(1f, .81f, .45f, .88f));
            }
            // Two crossed, tapered alpha planes, not a solid ball or rectangular slab.
            var plume = ZSRVisuals.MeshPart("combat_muzzle", "Soft muzzle plume", root,
                Vector3.zero, Vector3.one, muzzleMaterial);
            var renderer = plume.GetComponent<MeshRenderer>();
            if (renderer != null)
            {
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
            float scale = weapon == WeaponType.Shotgun ? 1.22f : weapon == WeaponType.Pistol ? .72f : .90f;
            root.localScale = Vector3.one * scale;
        }

        internal static Material Surface
        {
            get
            {
                if (surface != null) return surface;
                surface = ZSRVisuals.MatWithTexture(Color.white,"ProductionArt/CombatAtlas",.4f);
                var packed = Resources.Load<Texture2D>("ProductionArt/CombatAtlas_surface");
                if (packed != null && surface.HasProperty("_MetallicGlossMap"))
                {
                    surface.SetTexture("_MetallicGlossMap",packed);
                    surface.SetFloat("_Smoothness",1f);
                    surface.EnableKeyword("_METALLICSPECGLOSSMAP");
                }
                return surface;
            }
        }
    }
}
