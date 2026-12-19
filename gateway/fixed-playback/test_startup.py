"""Run with the bridge venv. No devices, calls or network."""
import asyncio
import datetime as dt
import sys
from pathlib import Path
from types import SimpleNamespace as NS
from unittest.mock import AsyncMock

pkg = Path(sys.argv[1]).resolve()
sys.path.insert(0, str(pkg.parent))
import hermescall_bridge
hermescall_bridge.__path__.insert(0, str(Path(__file__).resolve().parent))
from hermescall_bridge import fixed_clip as clip


async def test():
    loop = asyncio.get_running_loop()
    start = loop.time()
    queued = []
    def enqueue(data, rate):
        queued.append((loop.time() - start, data))

    async def stats():
        reports = {1: NS(type="outbound-rtp", kind="audio", packetsSent=int((loop.time()-start)*50))}
        if loop.time()-start >= 2.6:
            reports[2] = NS(type="remote-inbound-rtp", kind="audio",
                            timestamp=dt.datetime.now(dt.timezone.utc), packetsLost=0, jitter=0)
        return reports

    ring = NS(clip=b"\x12\x34"*12000, receiver_report=None)
    call = NS(call_id="test", ring=ring, resuming=False, pc=NS(connectionState="connected", getStats=stats),
              out=NS(enqueue_pcm=enqueue, drained=NS(wait=AsyncMock(), is_set=lambda:True)))
    manager = NS(active=call, end=AsyncMock())
    await clip.play(manager, call)
    speech = [t for t, data in queued if data == ring.clip]
    print("speech queued at", speech, "receiver available at 2.6")
    assert len(speech)==1 and speech[0]>=2.6
    assert len(queued)==2 and queued[0][0]>=2.6
    manager.end.assert_awaited_once()
    queued.clear()
    ring.playout_ready = asyncio.Event()
    await clip.play(manager, call)
    assert not queued and ring.media_result == 'playout_timeout'
    print('PASS RTP without render acknowledgement blocks playback')
    call.pc.getStats = AsyncMock(return_value={})
    await clip.play(manager, call)
    assert not queued and ring.media_result == 'media_failed'
    print('PASS missing feedback does not send speech')

asyncio.run(test())
