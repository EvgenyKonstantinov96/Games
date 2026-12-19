"""Run the committed scene in a clean, disposable Unity Editor project on Windows or Linux."""
import argparse
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tempfile
import uuid
import xml.etree.ElementTree as ET


CASE_NAME = "MainScene_KeyboardPaceTraceDefeatAndRetry"


def isolated_copy(source, dest, identity):
    for folder in ("Assets", "Packages", "ProjectSettings"):
        shutil.copytree(source / folder, dest / folder)
    settings = dest / "ProjectSettings/ProjectSettings.asset"
    text = settings.read_text(encoding="utf-8")
    for key, value in (("companyName", "ZSR Native Smoke"), ("productName", "Smoke-" + identity)):
        text, count = re.subn(rf"^  {key}:.*$", f"  {key}: {value}", text, flags=re.MULTILINE)
        if count != 1:
            raise ValueError(f"Cannot isolate PlayerPrefs: expected one {key} in ProjectSettings.asset")
    settings.write_text(text, encoding="utf-8")


def run(args):
    source = Path(__file__).resolve().parents[2]
    unity = args.unity.resolve(strict=True)
    output = args.output.resolve()
    inputs = [source / folder for folder in ("Assets", "Packages", "ProjectSettings")]
    if any(folder == output or folder in output.parents for folder in inputs):
        raise ValueError("Choose an output directory outside the project inputs.")
    output.mkdir(parents=True, exist_ok=True)
    result = output / "PlayMode-smoke.xml"
    logfile = output / "Editor.log"
    if logfile.exists() or result.exists():
        raise ValueError("Use a new output directory for this attempt; it already contains evidence.")
    with tempfile.TemporaryDirectory(prefix="zsr-native-smoke-") as sandbox:
        project = Path(sandbox).resolve() / "Project"
        if any(folder == project or folder in project.parents for folder in inputs):
            raise ValueError("The temporary directory may not be inside the project inputs.")
        identity = uuid.uuid4().hex
        isolated_copy(source, project, identity)
        env = dict(os.environ, ZSR_SMOKE_ID=identity, ZSR_SMOKE_PROJECT=str(project),
                   ZSR_SMOKE_RESULT=str(result))
        command = [str(unity), "-batchmode", "-projectPath", str(project), "-logFile", str(logfile),
                   "-executeMethod", "ZombieSurvivalRun.EditorTools.ZSRNativeSmoke.Run"]
        if args.nographics:
            command.append("-nographics")
        # No -quit: the driver exits only once native player frames have run.
        try:
            completed = subprocess.run(command, env=env, timeout=args.timeout)
        except subprocess.TimeoutExpired:
            print(f"No completed native run before timeout. See {logfile}", file=sys.stderr)
            return 2
    if not result.is_file():
        print(f"No native Play Mode result (Unity exit {completed.returncode}). See {logfile}", file=sys.stderr)
        return 2
    try:
        report = ET.parse(result).getroot()
    except ET.ParseError as exc:
        print(f"Invalid native smoke XML ({exc}). See {result} and {logfile}", file=sys.stderr)
        return 1
    cases = report.findall("testcase")
    if (completed.returncode != 0 or report.tag != "testsuite" or report.get("tests") != "1" or
            report.get("failures") != "0" or report.get("errors", "0") != "0" or len(cases) != 1 or
            cases[0].get("name") != CASE_NAME or
            any(cases[0].find(tag) is not None for tag in ("failure", "error", "skipped"))):
        print(f"Native smoke failed. See {result} and {logfile}", file=sys.stderr)
        return 1
    print(f"Native Editor Play Mode PASS. {result}")
    return 0


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--unity", required=True, type=Path, help="Path to the licensed Unity 6000.3.28f1 executable")
    parser.add_argument("--output", required=True, type=Path, help="Directory for fresh Editor.log and JUnit XML")
    parser.add_argument("--timeout", type=int, default=1800, help="Editor process timeout in seconds (including clean import)")
    parser.add_argument("--nographics", action="store_true", help="Run the state/UI callback smoke without a graphics device")
    sys.exit(run(parser.parse_args()))
