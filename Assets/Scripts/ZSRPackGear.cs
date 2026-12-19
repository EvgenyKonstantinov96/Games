using UnityEngine;
using UnityEngine.Rendering;

namespace ZombieSurvivalRun
{
    /// <summary>Rigid accessories sharing the character atlas and following the Pack or Pelvis bone.</summary>
    static class ZSRPackGear
    {
        // The marker in the authored bind pose is 40 cm forward of the pelvis.
        // Resolve axes here, before sampling the first clip. FBX import may
        // bake axis changes and unit conversion into the armature or its bones.
        internal static Renderer Attach(string hero, Transform pack, Transform pelvis,
            Transform marker, Transform head, Material atlas)
            => Bind(pack, pelvis, marker, head, atlas, hero == "Eva" ? "eva" : "max");

        internal static Renderer AttachWaist(Transform pelvis, Transform marker, Transform head, Material atlas)
            => Bind(pelvis, pelvis, marker, head, atlas, "waist");

        static Renderer Bind(Transform anchor, Transform pelvis, Transform marker, Transform head, Material atlas, string key)
        {
            string path = "Meshes/pack_" + key;
            var prefab = Resources.Load<GameObject>(path);
            var filter = prefab != null ? prefab.GetComponentInChildren<MeshFilter>(true) : null;
            var forward = marker.position - pelvis.position;
            if (anchor == null || filter == null || filter.sharedMesh == null || forward.sqrMagnitude < 1e-8f)
            {
                Debug.LogWarning("[ZSR ART] Missing gear anchor, calibration or detail model " + path);
                return null;
            }

            var gear = new GameObject("Field kit " + key);
            gear.transform.SetPositionAndRotation(anchor.position, Quaternion.LookRotation(forward, head.position - pelvis.position));
            gear.transform.localScale = Vector3.one * (forward.magnitude / .40f);
            gear.transform.SetParent(anchor, true);
            gear.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
            var renderer = gear.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = atlas;
            // The pack itself already casts a skinned shadow. Keep small trim
            // out of the shadow pass on mobile, but let it receive scene light.
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = true;
            return renderer;
        }
    }
}
