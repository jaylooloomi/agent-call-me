"""Run with Python -IB test_local.py PATH_TO_PATCHED_SOURCE [APPROVED_WAV]."""
import asyncio
import hashlib
import json
import sys
import tempfile
import wave
from pathlib import Path
from types import SimpleNamespace as NS
from unittest.mock import AsyncMock, patch

import numpy as np
from aiortc import RTCPeerConnection, RTCConfiguration, RTCSessionDescription
from aiohttp import web
from aiohttp.test_utils import make_mocked_request

if not __debug__ or len(sys.argv) not in (2, 3):
    raise SystemExit(__doc__)

repo = Path(sys.argv[1]).resolve()
here = Path(__file__).resolve().parent
sys.path[:0] = [str(repo / "bridge"), str(repo / "common")]
from hermescall_bridge import calls as c, api, fixed_clip as clip, webrtc

for module in (c, api, clip):
    assert Path(module.__file__).parent == repo / "bridge" / "hermescall_bridge"


def fixture(tmp):
    if len(sys.argv) == 3:
        return Path(sys.argv[2])
    path = tmp / "tone.wav"
    samples = np.arange(201130) / 22050
    with wave.open(str(path), "wb") as f:
        f.setparams((1, 2, 22050, 0, "NONE", ""))
        f.writeframes((8000 * np.sin(2 * np.pi * 440 * samples)).astype("<i2").tobytes())
    return path


dev=NS(id="fixture")


def manager():
    m=c.CallManager(NS(devices={dev.id:dev}),NS(request=AsyncMock(return_value={})),None,
        lambda *a,**kw: (_ for _ in ()).throw(AssertionError('conversation not expected')))
    m._send=AsyncMock(return_value=True)
    return m

async def request(m, body, fixed=True, auth=True):
    app=web.Application()
    api.add_call_routes(app,m,NS(list=lambda:[dev]),lambda:{},None)
    path='/v1/calls'+('/fixed-clip' if fixed else '')
    r=make_mocked_request('POST',path,headers={'Authorization':'Bearer fixture' if auth else ''},app=app)
    r.json=AsyncMock(return_value=body)
    handler=(await app.router.resolve(r)).handler
    try: response=await api._auth_middleware('other','fixture')(r,handler)
    except web.HTTPException as e: return e.status,{}
    return response.status,json.loads(response.text)
def arm():
    clip.ARM.touch(mode=0o600,exist_ok=False)

async def test(mode):
    m=manager()
    arm()
    begin=asyncio.create_task(request(m,{'device':dev.id}))
    await asyncio.sleep(.02)
    if begin.done(): raise AssertionError(begin.result())
    ring=next(iter(m._rings.values()))
    assert ring.clip==pcm and not m.active
    if mode=='decline':
        await m._on_decline(dev,{'call_id':ring.call_id})
        assert (await begin)[1]['status']=='declined'
        return
    receivers=[]
    n=[0,0]
    async def drain(track):
        while True:
            f=await track.recv()
            n[0]+=1
            if np.max(np.abs(f.to_ndarray().astype(np.int32)))>100: n[1]+=1
    async def offer():
        pc=RTCPeerConnection(RTCConfiguration(iceServers=[]))
        pc.addTransceiver("audio",direction="sendrecv")
        @pc.on('track')
        def on_track(t):
            receivers.append(asyncio.create_task(drain(t)))
        await pc.setLocalDescription(await pc.createOffer())
        await m._on_offer(dev,dict(call_id=ring.call_id,sdp=pc.localDescription.sdp,stt='device'))
        a=m._send.await_args.args[1]
        assert a['type']=='answer' and 'a=sendonly' in a['sdp'] and 'a=sendrecv' not in a['sdp']
        assert m.active.inbound is None and m.active.conversation is None and not m.active.device_stt
        await pc.setRemoteDescription(RTCSessionDescription(sdp=a['sdp'],type='answer'))
        return pc
    pc=await offer()
    await asyncio.sleep(1.6)
    call=m.active
    assert 0 < call.out.buffered_seconds < 9.12, (pc.connectionState,call.out.buffered_seconds)
    if mode=='cancel':
        await m._on_hangup(dev,{'call_id':ring.call_id})
    if mode=='resume':
        call.resumable=True
        old=pc
        before=call.out.buffered_seconds
        pc=await offer()
        await old.close()
        assert call is m.active and call.out.buffered_seconds <= before
    code,result=await asyncio.wait_for(begin,16)
    assert code==200 and result['status']=='answered' and m.active is None
    print(mode,result['media'],'receiver frames, non-silent',n,flush=True)
    if mode=='cancel': assert result['media']=='interrupted'
    else:
        assert result['media']==('sender_drained' if mode=='normal' else 'drained_after_reconnect_unverified')
        assert 440<n[0]<550 and n[1]>100 and call.out.drained.is_set()
        assert sum(a.args[1]['type']=='hangup' for a in m._send.await_args_list)==1
    await m._on_offer(dev,dict(call_id=ring.call_id,sdp='stale'))
    assert m.active is None
    await pc.close()
    for t in receivers: t.cancel()
    await asyncio.gather(*receivers,return_exceptions=True)

async def main():
    m=manager()
    m.ring=AsyncMock(return_value={'status':'fixture'})
    assert (await request(m,{'device':'fixture','first_message':'normal'},False))[0]==200
    m.ring.assert_awaited_once_with('', 'normal','fixture')
    for b,auth,code in [({'device':'fixture'},False,401),({'device':'all'},True,400),({'device':'other'},True,409),({'device':'fixture'},True,403)]:
        assert (await request(m,b,auth=auth))[0]==code
    arm()
    with patch.object(clip,'ASSET',Path(__file__)):
        assert (await request(m,{'device':'fixture'}))[0]==503
    assert not clip.ARM.exists() and m.ring.await_count==1
    print('PASS normal route, auth, unique target, one-shot, invalid asset, resampling',len(pcm)//2,flush=True)
    for mode in ['decline','cancel','normal','resume']:
        await test(mode)
    print('PASS local WebRTC')

# Local peers only. Never import this test harness into a running bridge.
with (
    tempfile.TemporaryDirectory() as tmp,
    patch.object(webrtc.rtcicetransport, "connection_kwargs", webrtc._connection_kwargs),
    patch("aioice.ice.get_host_addresses", return_value=["127.0.0.1"]),
    patch.object(c, "peer_connection", lambda *args: RTCPeerConnection(RTCConfiguration(iceServers=[]))),
):
    clip.ARM = Path(tmp) / "arm"
    clip.ASSET = fixture(Path(tmp))
    clip.DIGEST = hashlib.sha256(clip.ASSET.read_bytes()).hexdigest()
    pcm = clip.load_pcm()
    assert 437800 < len(pcm) // 2 < 437900
    asyncio.run(main())
