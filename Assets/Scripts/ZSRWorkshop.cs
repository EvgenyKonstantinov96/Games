using UnityEngine;

namespace ZombieSurvivalRun
{
    // Dimensions in socket metres. Keep the end of the VFX 25 mm clear of the last part.
    internal readonly struct ZSRWorkshop
    {
        internal const float Brake = .54f;
        readonly WeaponType weapon;
        readonly Vector3 tip;
        readonly float size;
        internal ZSRWorkshop(WeaponType weapon, Vector3 tip)
        {
            this.weapon = weapon;
            this.tip = tip;
            size = weapon == WeaponType.Pistol ? .59f : weapon == WeaponType.Minigun ? 1.22f : 1f;
        }

        // The rotor has a ring of barrels. Fit a shared shroud around the ring,
        // never a single rifle-sized tube floating between the rotating bores.
        // Long receivers already take up most of the available two-arm
        // reach at contact range. Use shorter end caps on those weapons.
        float BarrelSize => weapon switch
        {
            WeaponType.Shotgun => .39f,
            WeaponType.Minigun => .48f,
            _ => size
        };

        // Shared by the orthographic workbench and its asset exporter.
        internal float DisplayWidth => weapon switch
        {
            WeaponType.Pistol => .72f,
            WeaponType.Minigun => 1.49f,
            WeaponType.Shotgun => 1.52f,
            _ => 1.38f
        };

        internal float Extension(int mods) => BarrelSize * (((mods & 16) != 0 ? .084f : 0f)
            + ((mods & 8) != 0 ? .044f : 0f) + ((mods & 4) != 0 ? .145f : 0f));

        internal float PreviewOffset(int id, int mods) =>
            Extension(mods & (id == 3 ? 16 : id == 2 ? 24 : 0));

        internal (Vector3 position, Vector3 scale) Part(int id, int mods)
        {
            bool pistol = weapon == WeaponType.Pistol;
            bool heavy = weapon == WeaponType.Minigun;
            bool rifle = weapon == WeaponType.Rifle;
            var scale = Vector3.one * size;
            if (id >= 2 && id <= 4)
            {
                var centre = tip + Vector3.forward * (PreviewOffset(id,mods) - .025f);
                scale.z = BarrelSize;
                if (heavy) scale.x = scale.y = 4.15f;
                return (centre, scale);
            }
            if (id == 0)
            {
                // The rifle already has an optical housing, the minigun a carry arch.
                var rail = weapon switch
                {
                    WeaponType.Pistol => new Vector3(0,.125f,.014f),
                    WeaponType.Rifle => new Vector3(0,.240f,-.044f),
                    WeaponType.Minigun => new Vector3(0,.288f,-.020f),
                    _ => new Vector3(0,.178f,.01f)
                };
                return (rail,scale);
            }
            if (id == 1)
            {
                var feed = weapon switch
                {
                    WeaponType.Pistol => new Vector3(0,-.041f,-.010f),
                    WeaponType.Rifle => new Vector3(0,-.098f,.130f),
                    WeaponType.Minigun => new Vector3(0,-.023f,.069f),
                    _ => new Vector3(0,.025f,.105f)
                };
                if (heavy) scale = new Vector3(2.5f,1.52f,1.48f);
                return (feed,scale);
            }
            if (id == 5)
                return (new Vector3(pistol ? .023f : heavy ? .094f : .039f,
                    tip.y-.018f*size,pistol ? .063f : heavy ? -.036f : .104f),scale);
            if (id == 6)
                return (new Vector3(0,.065f-.233f*(pistol ? .37f : heavy ? .60f : rifle ? .51f : .55f),
                    -.013f*size),scale);
            return (new Vector3(pistol ? .031f : heavy ? .114f : .057f,tip.y,
                pistol ? .132f : heavy ? .061f : rifle ? .30f : .29f),scale);
        }
    }
}
