"""Build ZSR's original, eight-triangle alpha muzzle plume in metres along +Z."""
from pathlib import Path
from uuid import NAMESPACE_URL, uuid5

ROOT = Path(__file__).resolve().parents[2]


def main():
    target = ROOT / "Assets/Resources/Meshes/combat_muzzle.obj"
    target.write_text("""# ZSR original crossed alpha muzzle plume, metres, +Z barrel axis.
o combat_muzzle
v -0.003 0 0
v 0.003 0 0
v 0.032 0 0.045
v -0.032 0 0.045
v 0.004 0 0.148
v -0.004 0 0.148
v 0 -0.003 0
v 0 0.003 0
v 0 0.025 0.039
v 0 -0.025 0.039
v 0 0.003 0.132
v 0 -0.003 0.132
vt 0.4 0
vt 0.6 0
vt 1 0.34
vt 0 0.34
vt 0.57 1
vt 0.43 1
s off
f 1/1 2/2 3/3
f 1/1 3/3 4/4
f 4/4 3/3 5/5
f 4/4 5/5 6/6
f 7/1 8/2 9/3
f 7/1 9/3 10/4
f 10/4 9/3 11/5
f 10/4 11/5 12/6
""")
    meta = (target.parent / "combat_grenade.obj.meta").read_text()
    old_guid = meta.split("guid: ", 1)[1].splitlines()[0]
    meta = meta.replace(old_guid, uuid5(NAMESPACE_URL, "ZSR/Meshes/combat_muzzle").hex)
    target.with_suffix(".obj.meta").write_text(meta)


if __name__ == "__main__":
    main()
