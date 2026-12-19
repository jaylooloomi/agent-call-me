"""Fixed Linphone destination from local owner settings."""
import sys
import base64
import os
from pathlib import Path
import subprocess
from .speech import prepare


def notify(text, dry_run):
    if sys.platform == "linux":
        from .linux import launch
    elif sys.platform == "win32":
        launch = _windows
    else:
        return {"status": "unsupported_platform"}
    try:
        audio = prepare(text)
    except Exception:
        return {"status": "validation_failed", "stage": "tts", "retry": False}
    try:
        run = launch(text, dry_run, audio)
    except (OSError, ValueError, KeyError, TypeError, subprocess.CalledProcessError):
        if sys.platform != "linux":
            raise
        return {"status": "validation_failed", "retry": False}
    return _result(run, dry_run)


def _windows(text, dry_run, audio):
    exe = Path(os.environ["WINDIR"]) / "System32/WindowsPowerShell/v1.0/powershell.exe"
    cmd = [str(exe), "-NoProfile", "-NonInteractive", "-File",
           str(Path(__file__).with_name("Speak-Linphone.ps1")), "-Stored"]
    if not dry_run:
        cmd.append("-Call")
    if audio is not None:
        cmd.append("-Prepared")
    return subprocess.run(cmd, input=audio or base64.b64encode(text.encode()) + b"\n",
                          capture_output=True, timeout=150)


def _result(run, dry_run):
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
