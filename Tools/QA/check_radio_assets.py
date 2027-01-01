"""Measure the actual Vorbis decodes. Requires FFmpeg and NumPy, no sound device."""
from pathlib import Path
import subprocess
import numpy as np

source = Path(__file__).resolve().parents[2] / "Assets/Resources/Audio"
levels = []
for slot in range(11):
    for speaker in ("Max","Eva"):
        path = source / f"Radio{speaker}{slot}.ogg"
        assert path.with_suffix(".ogg.meta").is_file()
        info = subprocess.check_output(["ffprobe","-v","error","-select_streams","a:0",
            "-show_entries","stream=codec_name,sample_rate,channels","-of","csv=p=0",path],text=True)
        assert info.strip()=="vorbis,32000,1", (path, info)
        pcm = np.frombuffer(subprocess.check_output(["ffmpeg","-v","error","-i",path,
            "-f","f32le","-"]),dtype="<f4")
        db = 10*np.log10(np.mean(pcm**2))
        duration = len(pcm)/32000
        assert .5 < duration < (6.8 if slot==10 else 3), path
        assert abs(pcm).max()<.95 and -20 < db < -16, path
        assert abs(pcm[-300:]).max()<.02, path
        assert abs(pcm[:5600]).max()>.01, path
        levels.append(db)
        print(f"{path.name} {duration:.3f}s {db:.2f} dBFS RMS peak {abs(pcm).max():.3f}")
assert np.ptp(levels)<1.6
print(f"RADIO ASSETS PASS: 22 mono Vorbis clips, RMS spread {np.ptp(levels):.2f} dB.")
