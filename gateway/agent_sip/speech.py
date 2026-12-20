"""Prepare the two base64 PCM lines for the PJSIP worker."""
import asyncio
import base64
import os

VOICE = "zh-TW-HsiaoChenNeural"
PROMPT = "收到通知，請按一確認。"


async def _clip(text):
    import edge_tts
    import miniaudio

    mp3 = bytearray()
    async for part in edge_tts.Communicate(text, VOICE).stream():
        if part["type"] == "audio":
            mp3.extend(part["data"])
            if len(mp3) > 1024 * 1024:
                raise ValueError("Audio too long")
    if not mp3:
        raise ValueError("Empty audio")
    samples = miniaudio.decode(bytes(mp3), output_format=miniaudio.SampleFormat.SIGNED16,
                               nchannels=1, sample_rate=8000).samples
    if not 160 <= len(samples) <= 280000 or not any(samples):
        raise ValueError("Expected non-silent speech within 35 seconds")
    return base64.b64encode(samples.tobytes())


async def _pair(text):
    return await asyncio.wait_for(asyncio.gather(_clip(PROMPT), _clip(text)), 30)


def prepare(text):
    engine = os.environ.get("AGENT_CALL_TTS", "edge")
    if engine == "offline":
        return None
    if engine != "edge":
        raise ValueError("Unsupported TTS engine")
    return b"\n".join(asyncio.run(_pair(text))) + b"\n"
