"""Two local WebRTC peers via the private TURN server. No phone or microphone."""
import asyncio
import base64
import hmac
import os
import time
from pathlib import Path
from types import SimpleNamespace as NS
import numpy as np
from aiortc import RTCSessionDescription
from hermescall_bridge import fixed_clip, webrtc, calls


async def probe(pcm):
    secret = Path(os.environ['AGENT_TURN_SECRET_FILE']).read_bytes().strip()
    user = str(int(time.time()) + 120)
    turn = dict(urls=[os.environ['AGENT_TURN_URL']], username=user,
                credential=base64.b64encode(hmac.digest(secret, user.encode(), 'sha1')).decode())
    peer = webrtc.peer_connection(turn)
    peer.addTransceiver('audio', direction='sendrecv')
    call = calls.ActiveCall('probe', NS(id='probe'), None, ring=NS(clip=pcm, receiver_report=None))
    async def end(*args, **kw):
        pass
    manager = NS(active=call, _turn_transport='auto', _resumed=lambda c:None, end=end)
    levels = []
    async def listen(track):
        while True:
            samples = (await track.recv()).to_ndarray().astype(float)
            levels.append(np.mean(samples**2))
    tasks = []
    @peer.on('track')
    def receive(track):
        tasks.append(asyncio.create_task(listen(track)))
    try:
        await peer.setLocalDescription(await peer.createOffer())
        answer = await calls.CallManager._connect(manager, call, turn, peer.localDescription.sdp)
        audio = next(line for line in answer.splitlines() if line.startswith("m=audio "))
        payload = audio.split()[3]
        print(next(line for line in answer.splitlines() if line.startswith("a=rtpmap:"+payload+" ")))
        await peer.setRemoteDescription(RTCSessionDescription(answer, 'answer'))
        await fixed_clip.play(manager, call)
        print(call.ring.media_result, call.ring.receiver_report, len(levels), 'frames', sum(x>10000 for x in levels),
              'audible', round(10*np.log10(max(1,np.mean(levels))/32768**2),1),'dBFS')
        assert levels and max(levels)>10000 and call.ring.media_result=='sender_drained'
    finally:
        manager.active=None
        for task in tasks:
            task.cancel()
        await asyncio.gather(*tasks, return_exceptions=True)
        await peer.close()
        if call.pc:
            await call.pc.close()
