"""Edit recorded CC0 firearm reports for ZSR; offline source excerpts are bundled.

Run python -B Tools/Art/build_weapon_audio.py. Requires NumPy and ffmpeg.
No sine-wave or pitched laser layer is added. Source, authors, exact crop and
upstream/excerpt SHA-256 are in SourceAudio/Firearms/PROVENANCE.json.
"""

import hashlib
import json
from functools import lru_cache
from pathlib import Path
import subprocess

import numpy as np

from build_audio import RATE, ogg

SOURCE = Path(__file__).with_name("SourceAudio") / "Firearms"


@lru_cache(maxsize=4)
def load(name):
    manifest = json.loads((SOURCE / "PROVENANCE.json").read_text())
    row = next(row for row in manifest["files"] if row["name"] == name)
    path = SOURCE / row["excerpt"]
    assert hashlib.sha256(path.read_bytes()).hexdigest() == row["excerpt_sha256"], path
    pcm = subprocess.check_output(["ffmpeg", "-v", "error", "-i", str(path),
                                   "-f", "f32le", "-ac", "1", "-ar", str(RATE), "-"])
    return np.frombuffer(pcm, dtype="<f4").astype(float)


def report(source, duration, body_seconds, playback=1., reflection=.07, reflection_gain=.105):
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
    reflected[offset:] = sound[:-offset] * reflection_gain
    sound += reflected
    sound *= np.minimum(1., clock / .00035)
    sound *= np.minimum(1., (duration - clock) / .025)
    sound[0] = sound[-1] = 0
    sound *= .62 / max(.001, abs(sound).max())
    return sound


def main():
    # PPSh provides a real mechanical/ballistic report for a designed rotary-gun layer.
    # It remains one clip per actual game shot, not a pre-recorded burst implying extra hits.
    recipes = (("Pistol", "Pistol", .34, .095, 1., .057),
               ("Rifle", "Rifle", .27, .066, 1., .049),
               ("Shotgun", "Shotgun", .52, .15, 1., .083),
               ("Minigun", "MachineGun", .16, .038, .91, .037))
    for name, source, duration, body, playback, reflection in recipes:
        # Preserve the existing primary reports. Two subtle edits of that same
        # licensed shot break the exact waveform repetition of sustained fire.
        # Variation is baked offline; changing AudioSource.pitch during overlap
        # would also retune reports that are already playing.
        ogg(name, report(source, duration, body, playback=playback, reflection=reflection))
        for suffix, pitch, decay, echo, gain in (("B", .987, .96, .94, .093),
                                               ("C", 1.016, 1.035, 1.07, .117)):
            ogg(name + "_" + suffix, report(source, duration, body * decay,
                playback=playback * pitch, reflection=reflection * echo, reflection_gain=gain))
    ogg("Drone", report("Rifle", .18, .043, playback=1.19, reflection=.043) * .68)


if __name__ == "__main__":
    main()
