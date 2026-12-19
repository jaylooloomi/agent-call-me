from pathlib import Path
import hashlib,sys
p=Path(sys.argv[1])
out=Path(sys.argv[2])
def read(name,sha):
    b=(p/name).read_bytes()
    if hashlib.sha256(b).hexdigest()!=sha: raise ValueError(name)
    return b.decode()
def change(old,new):
    global s
    if s.count(old)!=1: raise ValueError(old)
    s=s.replace(old,new)
def save(name):
    compile(s,name,"exec")
    (out/name).write_text(s)
s=read('api.py','a9995388382dc4ca36824fd8af411050cd97daf5f797e8c0b7d2ee6146244680')
change('    ("POST", "/v1/calls"),','    ("POST", "/v1/calls"),\n    ("POST", "/v1/calls/fixed-clip"),')
change('    app.router.add_post("/v1/calls", start_call)', '''    async def fixed_clip(request: web.Request) -> web.Response:
        from . import fixed_clip as clip
        body = await json_body(request)
        target = body.get("device")
        if set(body) != {"device"} or not isinstance(target, str) or not target.strip() or target.lower() == "all":
            raise _error(web.HTTPBadRequest, "one named device required")
        if [d.id for d in devices.list()] != [target]:
            raise _error(web.HTTPConflict, "unique paired device required")
        armed = clip.consume_arm()
        if not armed:
            raise _error(web.HTTPForbidden, "owner authorization required")
        try:
            pcm = clip.load_pcm(armed)
        except Exception:
            raise _error(web.HTTPServiceUnavailable, "fixed media unavailable") from None
        return web.json_response(await calls.ring("Agent Call", "", target, clip=pcm))

    app.router.add_post("/v1/calls/fixed-clip", fixed_clip)
    app.router.add_post("/v1/calls", start_call)''')
save('api.py')
s=read('calls.py','f491a56b090808663412f7e704475f8012d1fcab985d4a2cc4ddbae59144afd2')
change('    first_message: str\n    outcome:', '''    first_message: str
    clip: bytes | None = field(default=None, repr=False, kw_only=True)
    playout_ready: asyncio.Event | None = field(default=None, init=False)
    receiver_report: dict | None = field(default=None, init=False)
    media_result: str = field(default="interrupted", init=False)
    finished: asyncio.Event = field(default_factory=asyncio.Event, init=False)
    outcome:''')
change('        self._rings: dict', '        self._fixed_ids = deque(maxlen=256)\n        self._rings: dict')
change('device: str = "all") -> dict[str, str]:','device: str = "all", *, clip: bytes | None = None) -> dict[str, str]:')
change('first_message[:MAX_FIRST_MESSAGE])','''first_message[:MAX_FIRST_MESSAGE], clip=clip)
        if clip is not None:
            self._fixed_ids.append(ring.call_id)''')
change('        if status in ("no_answer", "declined")', '''        if clip is not None:
            if status == "answered":
                try:
                    await asyncio.wait_for(ring.finished.wait(), 55)
                    result["media"] = ring.media_result
                    result["receiver_report"] = ring.receiver_report
                except TimeoutError:
                    await self.end(ring.call_id)
                    result["media"] = "media_timeout"
            return result
        if status in ("no_answer", "declined")''')
change('        if stale is not None and stale.device.id == device.id and stale.call_id != call_id:', '''        if ring is None and call_id in self._fixed_ids:
            await self._send(device.id, {"type": "cancel", "call_id": call_id, "why": "unknown_call"})
            return
        if stale is not None and stale.device.id == device.id and stale.call_id != call_id:''')
change('        call.inbound = InboundAudio(resumable, lambda: self._media_arrived(call))','''        if ring is not None and ring.clip is not None:
            if self._rings.get(call_id) is not ring or ring.outcome.done():
                return False
            call.device_stt = False
        else:
            call.inbound = InboundAudio(resumable, lambda: self._media_arrived(call))''')
change('        media = self._timeout("media", MEDIA_TIMEOUT)', '''        if ring is not None and ring.clip is not None:
            if self._rings.get(call_id) is not ring or self.active is not call or ring.outcome.done():
                await self.end(call_id)
                return False
            from .fixed_clip import play
            call.task = asyncio.create_task(play(self, call))
        media = self._timeout("media", MEDIA_TIMEOUT)''')
change('        pc.addTrack(ForwardTrack(call.out))','''        sender = pc.addTrack(ForwardTrack(call.out))
        fixed = call.ring is not None and call.ring.clip is not None
        if fixed:
            import os
            if os.getenv("AGENT_CLIP_PCMU") == "1":
                tx = next(t for t in pc.getTransceivers() if t.sender is sender)
                codecs = sender.getCapabilities("audio").codecs
                tx.setCodecPreferences(sorted(codecs, key=lambda c: c.mimeType.lower() != "audio/pcmu"))''')
change('            if pc.connectionState == "failed" and call.resumable:', '''            if fixed and pc.connectionState == "connected":
                self._resumed(call)
            if pc.connectionState == "failed" and call.resumable:''')
change('        await pc.setLocalDescription(await pc.createAnswer())','''        await pc.setLocalDescription(await pc.createAnswer())
        if fixed:
            # aiortc sets _enabled from the negotiated direction during setLocalDescription.
            # Keep the native wire direction but drop inbound RTP before decode.
            for t in pc.getTransceivers():
                if not hasattr(t.receiver, "_enabled"):
                    raise ProtocolError("receiver discard unavailable")
                t.receiver._enabled = False
            if not any(t.sender is sender and t.currentDirection == "sendrecv" for t in pc.getTransceivers()):
                raise ProtocolError("missing sendrecv audio")''')
change('        if self.active is call and not call.media:', '''        if call.ring is not None and call.ring.clip is not None:
            return  # bounded by play(), never wait for microphone audio
        if self.active is call and not call.media:''')
change('        log.info("call ended after', '''        if call.ring is not None and call.ring.clip is not None:
            call.ring.finished.set()
        log.info("call ended after''')
change('                "offer": self._on_offer,', '''                "offer": self._on_offer,
                "playout_ready": self._on_playout_ready,''')
change('    async def _on_ptt(', '''    async def _on_playout_ready(self, device: Device, body: dict) -> None:
        call = self.active
        if (call and call.device.id == device.id and call.call_id == body.get("call_id")
                and call.ring and call.ring.playout_ready is not None and not call.resuming):
            call.ring.playout_ready.set()

    async def _on_ptt(''')
change('        if not await self._start_call(device, call_id, sdp, ring, body.get("stt") == "device"):', '''        if ring is not None and ring.clip is not None:
            # Initial notification offer only. Re-offers already returned via _resume.
            await asyncio.sleep(2.0)
            if self._cancelled(call_id) or self._rings.get(call_id) is not ring or ring.outcome.done():
                return
            if body.get("playout") == "render-v1":
                ring.playout_ready = asyncio.Event()
        if not await self._start_call(device, call_id, sdp, ring, body.get("stt") == "device"):''')
change('        await self._send(device.id, {"type": "answer", "call_id": call_id, "sdp": answer})', '''        reply = {"type": "answer", "call_id": call_id, "sdp": answer}
        if ring is not None and ring.playout_ready is not None:
            reply["playout"] = "render-v1"
        await self._send(device.id, reply)''')
save('calls.py')
