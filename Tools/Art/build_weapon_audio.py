"""Edit recorded CC0 firearm reports for ZSR; offline source excerpts are bundled.

Run python -B Tools/Art/build_weapon_audio.py. Requires NumPy and ffmpeg.
No sine-wave or pitched laser layer is added. Source, authors, exact crop and
upstream/excerpt SHA-256 are in SourceAudio/Firearms/PROVENANCE.json.
"""

import hashlib
import json
from pathlib import Path
import subprocess

import numpy as np

from build_audio import RATE, ogg

SOURCE = Path(__file__).with_name("SourceAudio") / "Firearms"


def load(name):
    manifest = json.loads((SOURCE / "PROVENANCE.json").read_text())
    row = next(row for row in manifest["files"] if row["name"] == name)
    path = SOURCE / row["excerpt"]
    assert hashlib.sha256(path.read_bytes()).hexdigest() == row["excerpt_sha256"], path
    pcm = subprocess.check_output(["ffmpeg", "-v", "error", "-i", str(path),
                                   "-f", "f32le", "-ac", "1", "-ar", str(RATE), "-"])
    return np.frombuffer(pcm, dtype="<f4").astype(float)


def report(source, duration, body_seconds, playback=1., reflection=.07):
    """Keep the recorded attack; shape ambience to avoid a tail accumulating at full-auto rate."""
    take = load(source)
    clock = np.arange(round(duration * RATE)) / RATE
    sound = np.interp(np.arange(clock.size) * playback, np.arange(take.size), take,
                      left=0, right=0)
    sound -= sound.mean()
    # Broad recorded report, an outdoor early reflection, and a quiet real mechanical tail.
    # No oscillator/tonal kick: those made the previous effects read as electronic blips.
    sound *= np.exp(-clock / body_seconds)
    offset = round(reflection * RATE)
    reflected = np.zeros_like(sound)
    reflected[offset:] = sound[:-offset] * .105
    sound += reflected
    sound *= np.minimum(1., clock / .00035)
    sound *= np.minimum(1., (duration - clock) / .025)
    sound[0] = sound[-1] = 0
    sound *= .62 / max(.001, abs(sound).max())
    return sound


def main():
    ogg("Pistol", report("Pistol", .34, .095, reflection=.057))
    ogg("Rifle", report("Rifle", .27, .066, reflection=.049))
    ogg("Shotgun", report("Shotgun", .52, .15, reflection=.083))
    # PPSh provides a real mechanical/ballistic report for a designed rotary-gun layer.
    # It remains one clip per actual game shot, not a pre-recorded burst implying extra hits.
    ogg("Minigun", report("MachineGun", .16, .038, playback=.91, reflection=.037))
    ogg("Drone", report("Rifle", .18, .043, playback=1.19, reflection=.043) * .68)


if __name__ == "__main__":
    main()
