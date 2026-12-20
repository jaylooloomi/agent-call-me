"""One PJSIP transport, native on Linux and via Ubuntu WSL on Windows."""
import json
import os
from pathlib import Path
import subprocess
import sys


def notify(text, dry_run):
    if sys.platform == "linux":
        from .native import notify as send
        return send(text, dry_run)
    if sys.platform != "win32":
        return {"status": "unsupported_platform"}
    shell = Path(os.environ["WINDIR"]) / "System32/WindowsPowerShell/v1.0/powershell.exe"
    script = Path(__file__).with_name("Invoke-Pjsip.ps1")
    cmd = [str(shell), "-NoProfile", "-NonInteractive", "-File", str(script),
           "DryRun" if dry_run else "Call"]
    run = subprocess.run(cmd, input=text.encode(), capture_output=True, timeout=165)
    if not run.returncode:
        try:
            result = json.loads(run.stdout)
            if isinstance(result, dict) and "status" in result:
                return result
        except ValueError:
            pass
    return {"status": "validation_failed" if dry_run else "unknown",
            "stage": "wsl", "retry": False}
