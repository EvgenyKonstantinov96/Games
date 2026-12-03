"""Build a development APK with the installed Unity Editor and retain its complete log."""
import argparse
from datetime import datetime, timezone
import hashlib
from pathlib import Path
import subprocess
import uuid

ROOT = Path(__file__).resolve().parents[2]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--unity', required=True, type=Path, help='Path to the Unity executable')
    parser.add_argument('--output', type=Path, default=ROOT / 'Builds/Android', help='Parent for build attempts')
    args = parser.parse_args()
    unity = args.unity.expanduser().resolve()
    if not unity.is_file():
        parser.error(f'Unity executable does not exist: {unity}')

    stamp = datetime.now(timezone.utc).strftime('%Y%m%d-%H%M%SZ')
    folder = args.output.expanduser().resolve() / (stamp + '-' + uuid.uuid4().hex[:8])
    folder.mkdir(parents=True, exist_ok=False)
    log = folder / 'Editor.log'
    print(f'Unity build log: {log}', flush=True)
    command = [
        str(unity), '-batchmode', '-nographics', '-quit', '-projectPath', str(ROOT),
        '-buildTarget', 'Android', '-executeMethod', 'ZombieSurvivalRun.EditorTools.ZSRAndroidDevelopmentBuild.Run',
        '-zsrOutput', str(folder), '-logFile', str(log),
    ]
    code = subprocess.run(command).returncode
    if code:
        raise SystemExit(code)
    apk = folder / 'ZombieSurvivalRun-dev.apk'
    digest = apk.with_suffix('.apk.sha256')
    if not apk.is_file() or not digest.is_file():
        raise SystemExit(f'Unity did not produce a confirmed APK; see {log}')
    with apk.open('rb') as payload:
        checksum = hashlib.sha256()
        for block in iter(lambda: payload.read(1024 * 1024), b''):
            checksum.update(block)
    confirmed = digest.read_text(encoding='utf-8').strip()
    if confirmed != checksum.hexdigest() + '  ' + apk.name:
        raise SystemExit(f'APK checksum mismatch: {apk}')
    print(apk)
    print(confirmed)


if __name__ == '__main__':
    main()
