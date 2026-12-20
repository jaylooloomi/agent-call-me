"""Native Linux speech and credentials for Linphone."""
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


def _credentials():
    path = Path(os.environ.get("CREDENTIALS_DIRECTORY") or
                Path.home() / ".config" / "agent-call-me") / "owner.json"
    fd = os.open(path, os.O_RDONLY | os.O_NOFOLLOW | os.O_NONBLOCK)
    with os.fdopen(fd, encoding="utf-8") as stream:
        info = os.fstat(fd)
        if (not stat.S_ISREG(info.st_mode) or info.st_uid != os.geteuid()
                or info.st_mode & 0o077):
            raise PermissionError("Expected private owner credentials")
        config = json.load(stream)
    return _validate(config)


def _validate(config):
    caller, owner = config["caller"], config["owner"]
    password = config["password"]
    if (not all(re.fullmatch(r"[a-zA-Z0-9_.-]+", s) for s in (caller, owner))
            or caller.lower() == owner.lower()
            or not re.fullmatch(r"[A-Za-z0-9._+/@%=-]+", password)):
        raise ValueError("Invalid owner settings")
    return f"{caller}\n{owner}\n{password}\n".encode()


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
    parser.parse_args()
    config = {"caller": input("Caller username: ").strip(),
              "owner": input("Owner username: ").strip(),
              "password": getpass.getpass("Caller SIP password: ")}
    try:
        _validate(config)
    except ValueError:
        sys.exit("Invalid usernames, password characters.")
    with tempfile.NamedTemporaryFile(dir=directory, mode="w", delete=False) as f:
        json.dump(config, f)
    os.replace(f.name, directory / "owner.json")
    print("Saved private owner.json (0600, unencrypted). No call placed.")


if __name__ == "__main__":
    setup()
