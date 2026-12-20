"""Read one Windows request from stdin. Never fall back to another profile."""
import json
import os
import sys

from .native import notify


def handle(request):
    dry = request["mode"] == "DryRun"
    if not dry and (request["mode"] != "Call" or not request.get("profile")):
        return {"status": "validation_failed", "stage": "credentials", "retry": False}
    os.environ["AGENT_CALL_TTS"] = request["tts"]
    return notify(request["text"], dry, profile=request.get("profile"))


if __name__ == "__main__":
    print(json.dumps(handle(json.load(sys.stdin.buffer))))
