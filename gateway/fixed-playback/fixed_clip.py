"""Single, owner-armed, transmit-only media. No networking, mic or text processing."""
import asyncio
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


async def play(manager, call):
    ring = call.ring
    def connected():
        return (manager.active is call and call.pc is not None
                and call.pc.connectionState == "connected" and not call.resuming)
    try:
        async with asyncio.timeout(45):
            # Let the receiver prime its audio route before the first sample.
            while True:
                while not connected():
                    await asyncio.sleep(.025)
                pc = call.pc
                await asyncio.sleep(2.0)
                if connected() and call.pc is pc:
                    break
            import datetime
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
            for report in stats.values():
                if (report.type == "remote-inbound-rtp" and report.kind == "audio"
                        and report.timestamp >= started and pc is call.pc):
                    ring.receiver_report = dict(lost=report.packetsLost,
                                                jitter_samples=report.jitter,
                                                seconds_into_clip=round((report.timestamp-started).total_seconds(), 2))
            ring.media_result = "sender_drained" if pc is call.pc else "drained_after_reconnect_unverified"
    except asyncio.CancelledError:
        raise
    except Exception:
        ring.media_result = "media_failed"
    finally:
        if manager.active is call:
            await manager.end(call.call_id, why=None if ring.media_result == "sender_drained" else "connection_lost")
