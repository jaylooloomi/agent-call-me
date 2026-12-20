"""Linux-only Linphone backend. Keep PJ's global state and logs in a child."""
import base64
import importlib.util
import json
import subprocess
import sys
import tempfile
import wave
from pathlib import Path

from . import linux, speech


def notify(text, dry_run, *, profile=None):
    failure = {"status": "validation_failed", "retry": False}
    if sys.platform != "linux" or not importlib.util.find_spec("pjsua2"):
        return dict(failure, stage="pjsip")
    try:
        credentials = b""
        if not dry_run:
            credentials = linux._validate(profile) if profile is not None else linux._credentials()
    except Exception:
        return dict(failure, stage="credentials")
    try:
        audio = speech.prepare(text)
        if audio is None:
            audio = linux._speech(speech.PROMPT) + b"\n" + linux._speech(text)
        prompt, body = (base64.b64decode(line, validate=True) for line in audio.splitlines())
    except Exception:
        return dict(failure, stage="tts")
    with tempfile.TemporaryDirectory(dir="/dev/shm") as directory:
        path = Path(directory) / "speech.wav"
        with wave.open(str(path), "wb") as wav:
            wav.setparams((1, 2, 8000, 0, "NONE", ""))
            wav.writeframes(body + prompt)
        cmd = [sys.executable, "-I", "-m", "agent_sip.pjworker", str(path), str(len(body)//2),
               "local" if dry_run else "ring"]
        proc = subprocess.run(cmd, input=credentials, capture_output=True, timeout=110)
    for line in proc.stdout.splitlines():
        if line.startswith(b"RESULT "):
            result = json.loads(line[7:])
            if proc.returncode == 0:
                return result
    return failure if dry_run else {"status": "unknown", "retry": False}
