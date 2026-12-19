"""Trusted local Windows owner only. Fixed destination from owner settings."""
import base64
import os
from pathlib import Path
import subprocess


def notify(text, dry_run):
    exe = Path(os.environ["WINDIR"]) / "System32/WindowsPowerShell/v1.0/powershell.exe"
    cmd = [str(exe), "-NoProfile", "-NonInteractive", "-File",
           str(Path(__file__).with_name("Speak-Linphone.ps1")), "-Stored"]
    if not dry_run:
        cmd.append("-Call")
    run = subprocess.run(cmd, input=base64.b64encode(text.encode()) + b"\n",
                         capture_output=True, timeout=150)
    marker = b"PASS SIPp" if dry_run else b"Asterisk playback completed."
    if run.returncode or marker not in run.stdout:
        return {"status": "validation_failed" if dry_run else "unknown", "retry": False}
    if dry_run:
        return {"status": "ready"}
    lines = run.stdout.splitlines()
    yes = b"ACK_CONFIRMED" in lines
    no = b"ACK_UNCONFIRMED" in lines
    if yes == no:
        return {"status": "unknown", "retry": False}
    return {"status": "sent", "media": "playback_completed",
            "acknowledged": yes, "audible_confirmed": False}
