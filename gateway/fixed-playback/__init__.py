"""Hermes adapter: Windows TTS, WSL owner bridge, no shell interpolation."""
import base64
import json
import os
from pathlib import Path
import subprocess


def notify(text, dry_run):
    ps = Path(os.environ["WINDIR"]) / "System32/WindowsPowerShell/v1.0/powershell.exe"
    cmd = [str(ps), "-NoProfile", "-NonInteractive", "-File",
           str(Path(__file__).with_name("Speak-Call.ps1")), "-EncodedInput"]
    if not dry_run:
        cmd.append("-Call")
    run = subprocess.run(cmd, input=base64.b64encode(text.encode()) + b"\n",
                         capture_output=True, timeout=150)
    if run.returncode:
        return {"status": "validation_failed" if dry_run else "unknown", "retry": False}
    data = json.loads(run.stdout.splitlines()[-1])
    if not dry_run and data["status"] == "answered":
        data["status"] = "sent" if data.get("media") == "sender_drained" else "unverified"
    return data
