"""Native Linux speech and Docker transport for Linphone."""
import base64
import json
import os
from pathlib import Path
import re
import stat
import subprocess


def _output(cmd, data=None):
    return subprocess.run(cmd, input=data, capture_output=True, check=True,
                          timeout=25).stdout


def _speech(text):
    wav = _output(["espeak-ng", "-v", "cmn", "--stdin", "--stdout"], text.encode())
    pcm = _output(["sox", "-t", "wav", "-", "-t", "raw", "-r", "8000",
                   "-c", "1", "-b", "16", "-e", "signed-integer", "-L", "-"], wav)
    if not 320 <= len(pcm) <= 560000 or len(pcm) % 2:
        raise ValueError("Speech must be within 35 seconds")
    return base64.b64encode(pcm)


def _credentials(native=False):
    path = Path(os.environ.get("CREDENTIALS_DIRECTORY") or
                Path.home() / ".config" / "agent-call-me") / "owner.json"
    fd = os.open(path, os.O_RDONLY | os.O_NOFOLLOW | os.O_NONBLOCK)
    with os.fdopen(fd, encoding="utf-8") as stream:
        info = os.fstat(fd)
        if (not stat.S_ISREG(info.st_mode) or info.st_uid != os.geteuid()
                or info.st_mode & 0o077):
            raise PermissionError("Expected private owner credentials")
        config = json.load(stream)
    return _validate(config, native)


def _validate(config, native=False):
    caller, owner = config["caller"], config["owner"]
    password, image = config["password"], None if native else config["image"]
    if (not all(re.fullmatch(r"[a-zA-Z0-9_.-]+", s) for s in (caller, owner))
            or caller.lower() == owner.lower()
            or not re.fullmatch(r"[A-Za-z0-9._+/@%=-]+", password)
            or (not native and not re.fullmatch(r"sha256:[0-9a-f]{64}", image))):
        raise ValueError("Invalid owner settings")
    return image, f"{caller}\n{owner}\n{password}\n".encode()


def _image(image):
    inspect = _output(["docker", "image", "inspect", image])
    metadata, = json.loads(inspect)
    if metadata["Config"]["Labels"].get("agentcall.ack") != "1":
        raise ValueError("Rebuild SIP image")
    return metadata["Id"]


def setup():
    import getpass
    import sys
    import tempfile

    if not sys.platform.startswith("linux") or not sys.stdin.isatty():
        sys.exit("Run setup in a Linux terminal.")
    if os.environ.get("CREDENTIALS_DIRECTORY"):
        sys.exit("Configure owner.json through your credentials provider.")
    directory = Path.home() / ".config" / "agent-call-me"
    directory.mkdir(mode=0o700, parents=True, exist_ok=True)
    info = directory.lstat()
    if (not stat.S_ISDIR(info.st_mode) or info.st_uid != os.geteuid()
            or info.st_mode & 0o077):
        sys.exit("Expected a private configuration directory (0700).")
    import argparse
    parser = argparse.ArgumentParser()
    backend = parser.add_mutually_exclusive_group()
    backend.add_argument("--pjsip", dest="pjsip", action="store_true", default=True,
                         help="Configure native PJSIP (default)")
    backend.add_argument("--asterisk", dest="pjsip", action="store_false",
                         help="Bind credentials to the Docker image for --backend sip")
    native = parser.parse_args().pjsip
    config = {"image": None if native else _image("agent-call-sip-lab:tts"),
              "caller": input("Caller username: ").strip(),
              "owner": input("Owner username: ").strip(),
              "password": getpass.getpass("Caller SIP password: ")}
    try:
        _validate(config, native)
    except ValueError:
        sys.exit("Invalid usernames, password characters or image ID.")
    with tempfile.NamedTemporaryFile(dir=directory, mode="w", delete=False) as f:
        json.dump(config, f)
    os.replace(f.name, directory / "owner.json")
    print("Saved private owner.json (0600, unencrypted). No call placed.")


def launch(text, dry_run, audio):
    image, prefix = ("agent-call-sip-lab:tts", b"") if dry_run else _credentials()
    image = _image(image)
    if audio is None:
        clip = _speech(text)
        prompt = _speech("收到通知，請按一確認。")
        audio = prompt + b"\n" + clip + b"\n"
    cmd = ["docker", "run", "--rm", "-i", "--tmpfs", "/tmp", "--tmpfs",
           "/etc/asterisk", "--pull=never", image,
           "local" if dry_run else "ring", "speech"]
    return subprocess.run(cmd, input=prefix + audio,
                          capture_output=True, timeout=150)


if __name__ == "__main__":
    setup()
