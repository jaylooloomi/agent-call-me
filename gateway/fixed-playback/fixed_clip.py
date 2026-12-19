"""Single, owner-armed, transmit-only media. No networking, mic or text processing."""
import asyncio
import datetime
import hashlib
import io
import os
import stat
import time
import wave
from pathlib import Path

import av
import numpy as np

from .audio import OUT_RATE, FRAME_SAMPLES

ASSET = Path(__file__).with_name("mechanical-zh.wav")
ARM = ASSET.with_name(".owner-clip-once")
DIGEST = "437f49db044cb6c3d194da5301898f99d876e123d4a7149a83bf93b12c0c9edc"


def consume_arm():
    try:
        info = ARM.lstat()
        if not (stat.S_ISREG(info.st_mode) and info.st_uid == os.getuid()
                and stat.S_IMODE(info.st_mode) == 0o600 and info.st_size <= 1600000
                and 0 <= time.time() - info.st_mtime <= 90):
            return False
        with ARM.open("rb") as f:
            if not os.path.samestat(info, os.fstat(f.fileno())):
                return False
            ARM.unlink()
            return f.read() if info.st_size else True
    except OSError:
        return False


def load_pcm(armed=True):
    raw = ASSET.read_bytes() if armed is True else armed
    if armed is True and (len(raw) != 402304 or hashlib.sha256(raw).hexdigest() != DIGEST):
        raise ValueError("clip integrity")
    with wave.open(io.BytesIO(raw), "rb") as f:
        if (f.getnchannels(), f.getsampwidth(), f.getframerate(), f.getcomptype()) != (1, 2, 22050, "NONE"):
            raise ValueError("clip format")
        if not 1 <= f.getnframes() <= 35 * 22050:
            raise ValueError("clip duration")
        pcm = f.readframes(f.getnframes())
        if len(pcm) != 2 * f.getnframes() or not any(pcm):
            raise ValueError("empty or incomplete clip")
    frame = av.AudioFrame.from_ndarray(np.frombuffer(pcm, dtype="<i2").reshape(1,-1), format="s16", layout="mono")
    frame.sample_rate = 22050
    resampler = av.AudioResampler(format="s16", layout="mono", rate=OUT_RATE)
    frames = resampler.resample(frame) + resampler.resample(None)
    data = b"".join(x.to_ndarray().tobytes() for x in frames)
    if OUT_RATE != 48000 or FRAME_SAMPLES != 960 or abs(len(data)//2 - len(pcm)/2*OUT_RATE/22050) > 1:
        raise ValueError("clip timing")
    return data


def prompt():
    # Two short ramped tones exercise playout before the message, without a loud click.
    t = np.arange(OUT_RATE // 5) / OUT_RATE
    envelope = np.sin(np.pi * t * 5)**2
    def tone(hz):
        return (3500 * envelope * np.sin(2*np.pi*hz*t)).astype("<i2").tobytes()
    return tone(520) + bytes(OUT_RATE // 2) + tone(660) + bytes(OUT_RATE)


def feedback(stats, since):
    return next((r for r in stats.values()
                 if r.type == "remote-inbound-rtp" and r.kind == "audio"
                 and r.timestamp >= since), None)


async def play(manager, call):
    ring = call.ring
    def connected():
        return (manager.active is call and call.pc is not None
                and call.pc.connectionState == "connected" and not call.resuming)
    try:
        async with asyncio.timeout(52):
            ready = getattr(ring, "playout_ready", None)
            # RTP feedback establishes transport only. Never request microphone media.
            while True:
                while not connected():
                    await asyncio.sleep(.025)
                pc = call.pc
                opened = datetime.datetime.now(datetime.timezone.utc)
                await asyncio.sleep(1.5)
                async with asyncio.timeout(7):
                    while connected() and call.pc is pc:
                        stats = await pc.getStats()
                        if feedback(stats, opened):
                            break
                        await asyncio.sleep(.1)
                if connected() and call.pc is pc:
                    if ready is not None:
                        try:
                            await asyncio.wait_for(ready.wait(), timeout=5)
                        except TimeoutError:
                            ring.media_result = "playout_timeout"
                            return
                        if not connected() or call.pc is not pc:
                            ring.media_result = "playout_interrupted"
                            return
                    call.out.enqueue_pcm(prompt(), OUT_RATE)
                    await call.out.drained.wait()
                    if connected() and call.pc is pc:
                        break
            started = datetime.datetime.now(datetime.timezone.utc)
            call.out.enqueue_pcm(ring.clip, OUT_RATE)
            await call.out.drained.wait()
            # Drain includes the final padded packet, encoder and jitter margin.
            await asyncio.sleep(.65)
            if not connected() or not call.out.drained.is_set():
                raise RuntimeError("disconnected")
            stats = await call.pc.getStats()
            if not any(s.type == "outbound-rtp" and s.kind == "audio" and s.packetsSent > 0
                       for s in stats.values()):
                raise RuntimeError("no outbound RTP")
            # A remote report indicates RTP feedback, never audible playout.
            report = feedback(stats, started)
            if pc is call.pc and report is None:
                # Short messages can drain before the next RTCP interval.
                for _ in range(25):
                    await asyncio.sleep(.1)
                    if not connected() or call.pc is not pc:
                        break
                    report = feedback(await pc.getStats(), started)
                    if report:
                        break
                if report is None:
                    ring.media_result = "feedback_missing"
                    return
            if report and pc is call.pc:
                sdp = getattr(getattr(pc, "localDescription", None), "sdp", "")
                payload = next((line.split()[3] for line in sdp.splitlines()
                                if line.startswith("m=audio ") and len(line.split()) > 3), "")
                codec = next((line.split()[1] for line in sdp.splitlines()
                              if line.startswith(f"a=rtpmap:{payload} ")), "unknown")
                ring.receiver_report = dict(
                    lost=report.packetsLost, jitter_samples=report.jitter,
                    render_confirmed=ready is not None and ready.is_set(),
                    selected_codec=codec, startup_seconds=round((started-opened).total_seconds(), 2),
                    seconds_into_clip=round((report.timestamp-started).total_seconds(), 2))
            ring.media_result = "sender_drained" if pc is call.pc else "drained_after_reconnect_unverified"
    except asyncio.CancelledError:
        raise
    except Exception:
        ring.media_result = "media_failed"
    finally:
        if manager.active is call:
            await manager.end(call.call_id, why=None if ring.media_result == "sender_drained" else "connection_lost")
