"""Local owner only. No network input or arbitrary destination."""
import base64
import json
import os
import sys
import tempfile
from pathlib import Path
from urllib.request import Request, build_opener, ProxyHandler

root = Path.home()/".local/share/dot-hermes-call-private"
if sys.prefix != str(root/"venv"):
    os.execv(root/"venv/bin/python", [str(root/"venv/bin/python"), *sys.argv])
sys.path.insert(0, str(root/"hermes-call/bridge"))
from hermescall_bridge import fixed_clip as clip

raw = base64.b64decode(sys.stdin.buffer.read().strip(), validate=True)
import io, wave
buf = io.BytesIO()
with wave.open(buf, "wb") as w:
    w.setparams((1, 2, 22050, 0, "NONE", "NONE"))
    import numpy as np
    x = np.frombuffer(raw, dtype="<i2").astype(float)
    gain = min(3.0, 30000 / max(1, np.max(np.abs(x))), 3600 / max(1, np.sqrt(np.mean(x*x))))
    w.writeframes((x * gain).astype("<i2").tobytes())
raw = buf.getvalue()
duration = len(clip.load_pcm(raw))/96000
print(json.dumps({"status":"ready","seconds":round(duration,2)}), flush=True)
if sys.argv[1:] == ["probe"]:
    import asyncio
    sys.path.insert(0, str(root/"hermes-call/common"))
    from probe_turn import probe
    asyncio.run(probe(clip.load_pcm(raw)))
if sys.argv[1:] != ["call"]:
    sys.exit(0)

client = build_opener(ProxyHandler({}))
token = (root/"secrets/api_token").read_text().strip()

def api(path, data=None):
    req = Request("http://127.0.0.1:18765/v1/"+path, data,
                  {"Authorization": "Bearer "+token, "Content-Type": "application/json"})
    with client.open(req, timeout=120) as response:
        return json.load(response)

status = api("status")
if not status["connected"] or status["in_call"] or status["devices"] != 1:
    sys.exit("Bridge unavailable, busy or pairing ambiguous")
device, = api("devices")["devices"]
with tempfile.NamedTemporaryFile(dir=clip.ARM.parent) as f:
    f.write(raw)
    f.flush()
    os.link(f.name, clip.ARM)
    try:
        result = api("calls/fixed-clip", json.dumps({"device":device["id"]}).encode())
        print(json.dumps({key:result.get(key) for key in ("status","media","receiver_report")}))
    finally:
        if clip.ARM.exists() and clip.ARM.samefile(f.name):
            clip.ARM.unlink()
