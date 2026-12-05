"""Decode the shipped reports and check edit integrity/headroom, not subjective sound quality.

Also checks the actual weapon rates/gains as a gun-only overlap mix. Unity's
AudioSource/mixer, device speakers and full game mix still require listening in PlayMode.
"""
import hashlib
import json
import argparse
from pathlib import Path
import re
import subprocess
import tempfile

import numpy as np
from check_toxic import block, expression

ROOT = Path(__file__).resolve().parents[2]
RATE = 32000
NAMES = ("Pistol", "Rifle", "Shotgun", "Minigun", "Drone")


def decode(path):
    # Vorbis packet decode can expose codec padding after the final granule.
    # Inspect container and PCM lengths separately instead of mistaking codec padding for a longer edit.
    seconds = float(subprocess.check_output(["ffprobe", "-v", "error", "-show_entries", "format=duration",
                                            "-of", "default=nw=1:nk=1", str(path)]))
    raw = subprocess.check_output(["ffmpeg", "-v", "error", "-i", str(path),
                                   "-f", "f32le", "-ac", "1", "-ar", str(RATE), "-"])
    return np.frombuffer(raw, dtype="<f4").astype(float), seconds


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--unity-data', type=Path, help='Also execute the actual C# report selector with clip observers')
    args = parser.parse_args()
    manifest_path = ROOT / "Tools/Art/SourceAudio/Firearms/PROVENANCE.json"
    manifest = json.loads(manifest_path.read_text())
    assert manifest["license"] == "CC0-1.0"
    assert len(manifest["authors"]) == 4
    for row in manifest["files"]:
        path = manifest_path.parent / row["excerpt"]
        assert hashlib.sha256(path.read_bytes()).hexdigest() == row["excerpt_sha256"]
        assert row["sha256"] and manifest["commit"] in row["url"]
    assert hashlib.sha256((manifest_path.parent / "CC0-1.0.txt").read_bytes()).hexdigest() == manifest["license_sha256"]
    lengths = (.34, .27, .52, .16, .18)
    decoded = {}
    metrics = {}
    takes = {}
    for family, length in zip(NAMES, lengths):
      takes[family] = []
      for suffix in ('', '_B', '_C') if family != 'Drone' else ('',):
        name = family + suffix
        path = ROOT / "Assets/Resources/Audio" / (name + ".ogg")
        signal, seconds = decode(path)
        decoded[name] = signal
        takes[family].append(signal)
        peak = float(abs(signal).max())
        dc = float(abs(signal.mean()))
        # A recorded broadband report must not regress to a dominant narrow sine/chirp.
        spectrum = abs(np.fft.rfft(signal[:round(.09*RATE)] * np.hanning(round(.09*RATE))))**2
        strongest_five = float(np.sort(spectrum)[-5:].sum() / spectrum.sum())
        onset = np.where(abs(signal) > peak * .12)[0][0] / RATE
        tail = float(np.sqrt(np.mean(signal[-round(.005*RATE):]**2)))
        assert abs(seconds-length) < .001, (name, seconds)
        assert abs(len(signal)/RATE-seconds) <= .032, (name, len(signal)/RATE, seconds)
        assert .28 < peak < .90 and np.isfinite(signal).all(), (name, peak)
        assert dc < .003 and abs(signal[-1]) < .001 and tail < .012, (name, dc, tail)
        assert onset < .015, (name, onset)
        assert strongest_five < .45, (name, strongest_five)
        meta = path.with_suffix(".ogg.meta").read_text()
        assert "loadType: 0" in meta and "preloadAudioData: 1" in meta
        metrics[name] = dict(seconds=seconds, decoded_packet_seconds=len(signal)/RATE, peak=peak, dc=dc, onset_ms=onset*1000,
                             end_5ms_rms=tail, strongest_five_bins=strongest_five,
                             sha256=hashlib.sha256(path.read_bytes()).hexdigest())
        print(f"AUDIO PASS {name}: clip {seconds:.3f}s (decoded packets {len(signal)/RATE:.3f}s), peak {peak:.4f}, DC {dc:.6f}, "
              f"onset {onset*1000:.2f}ms, tail RMS {tail:.5f}, strongest five bins {strongest_five:.3f}.")
    game = (ROOT / "Assets/Scripts/ZSRGame.cs").read_text()
    profiles = (ROOT / "Assets/Scripts/ZSRWeaponProfile.cs").read_text()
    intervals = [float(v) for v in re.findall(r'new\("[^"\n]*",\s*\d+,\s*[.\d]+f,\s*([.\d]+)f', profiles)]
    assert len(intervals) == 4
    rapid = float(re.search(r"RapidFireInterval = ([.\d]+)f", game)[1])
    volume = float(re.search(r"audioSource.volume = ([.\d]+)f", game)[1])
    gain = [float(re.search(r"WeaponType\." + n + r" => ([.\d]+)f", game)[1]) for n in NAMES[:3]]
    gain.append(float(re.search(r"WeaponType\.Shotgun => [.\d]+f, _ => ([.\d]+)f", game)[1]))
    worst = 0
    mix_cases = 0
    for name, interval, amplitude in zip(NAMES, intervals, gain):
        for hero_rate in (1., .9):
            for bonus_rate in (1., rapid):
              for initial in range(3):
                step = interval * hero_rate * bonus_rate
                mix = np.zeros(RATE*4)
                for shot, at in enumerate(np.arange(0, 3.2, step)):
                    sound = takes[name][(initial+shot) % 3] * amplitude * volume
                    i = round(at * RATE)
                    mix[i:i+len(sound)] += sound[:len(mix)-i]
                peak = float(abs(mix).max())
                assert peak < .85, (name, step, peak)
                worst = max(worst, peak)
                mix_cases += 1
    for family in NAMES[:4]:
        fingerprints = {metrics[family + suffix]['sha256'] for suffix in ('','_B','_C')}
        assert len(fingerprints) == 3, (family, 'repeated report waveform')
        assert max(abs(metrics[family+s]['onset_ms']-metrics[family]['onset_ms']) for s in ('_B','_C')) < 2., family
    print(f"GUN BUS PASS: {mix_cases} actual profile/hero/bonus-rate/initial-take overlap mixes, worst peak {worst:.4f}; "
          "other game sounds/mixer/device not included.")
    print("PROVENANCE PASS: four pinned/hash-verified CC0 source excerpts, license and authors retained.")
    if args.unity_data:
        check_selector(args.unity_data, game)
    print(json.dumps({"clips": metrics, "worst_gun_only_mix_peak": worst}, indent=2))


def check_selector(data, game):
    runtime = data / 'NetCoreRuntime'
    shared = max((runtime/'shared/Microsoft.NETCore.App').iterdir(),key=lambda p:tuple(map(int,p.name.split('.'))))
    actor=(ROOT/'Assets/Scripts/ZSRActors.cs').read_text()
    source=('using UnityEngine; namespace ZombieSurvivalRun {'+block(actor,'public enum WeaponType')+
        'partial class Reports {'+expression(game,'const int WeaponReportCount')+
        block(game,'AudioClip NextWeaponReport(')+'}}')
    with tempfile.TemporaryDirectory() as folder:
        folder=Path(folder);exe=folder/'Reports.dll';actual=folder/'Actual.cs';actual.write_text(source)
        exe.with_suffix('.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'framework':{
            'name':'Microsoft.NETCore.App','version':shared.name}}}))
        subprocess.run([runtime/'dotnet',data/'DotNetSdkRoslyn/csc.dll','-nologo','-noconfig','-nostdlib',
            '-langversion:10',f'-out:{exe}',*[f'-r:{p}' for p in shared.glob('*.dll')],
            actual,ROOT/'Tools/QA/WeaponAudioProbe.cs'],check=True)
        subprocess.run([runtime/'dotnet',exe],check=True)


if __name__ == "__main__":
    main()
