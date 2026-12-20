"""One outgoing call, or a loopback peer for testing without a SIP account."""
import json
import ssl
import sys
import time

import pjsua2 as pj


class Call(pj.Call):
    digit = None
    listening = False
    status = 0

    def onCallState(self, event):
        self.status = self.getInfo().lastStatusCode

    def onDtmfDigit(self, event):
        if self.listening and self.digit is None:
            self.digit = event.digit

    def onCallRedirected(self, event):
        return pj.PJSIP_REDIRECT_STOP


class Account(pj.Account):
    peer = None

    def onIncomingCall(self, event):
        incoming = Call(self, event.callId)
        op = pj.CallOpParam()
        if self.local and self.peer is None:
            self.peer = incoming
            op.statusCode = 200
        else:
            op.statusCode = 486
        incoming.answer(op)


class Player(pj.AudioMediaPlayer):
    done = False

    def onEof2(self):
        self.done = True


def configure(ep, account, local):
    cfg = pj.EpConfig()
    cfg.uaConfig.threadCnt = 0
    cfg.uaConfig.mainThreadOnly = True
    cfg.logConfig.level = 0
    cfg.medConfig.clockRate = cfg.medConfig.sndClockRate = 8000
    cfg.medConfig.noVad = True
    ep.libInit(cfg)
    transport = pj.TransportConfig()
    transport.port = 0
    ac = pj.AccountConfig()
    ac.mediaConfig.transportConfig.port = 0
    ac.mediaConfig.srtpUse = pj.PJMEDIA_SRTP_MANDATORY
    account.local = local
    if local:
        ac.mediaConfig.srtpSecureSignaling = 0
        ac.mediaConfig.transportConfig.boundAddress = transport.boundAddress = "127.0.0.1"
        tid = ep.transportCreate(pj.PJSIP_TRANSPORT_UDP, transport)
        addr = ep.transportGetInfo(tid).localName
        ac.idUri = "sip:probe@" + addr
        target = "sip:peer@" + addr
    else:
        caller, owner, password = sys.stdin.read().splitlines()
        transport.tlsConfig.CaListFile = ssl.get_default_verify_paths().cafile
        transport.tlsConfig.verifyServer = True
        ep.transportCreate(pj.PJSIP_TRANSPORT_TLS, transport)
        ac.mediaConfig.srtpSecureSignaling = 1
        ac.idUri = f"sip:{caller}@sip.linphone.org"
        ac.sipConfig.authCreds.append(pj.AuthCredInfo("digest", "*", caller, 0, password))
        target = f"sip:{owner}@sip.linphone.org:5061;transport=tls"
    ep.libStart()
    ep.audDevManager().setNullDev()
    for codec in ep.codecEnum2():
        ep.codecSetPriority(codec.codecId, 255 if codec.codecId.startswith("PCMU/") else 0)
    account.create(ac)
    return target


def play(ep, account, call, player, body_samples, test_digit="1"):
    deadline = time.monotonic() + 40
    connected = started = finished = None
    voiced = sent = False
    while time.monotonic() < deadline:
        ep.libHandleEvents(20)
        if not call.isActive():
            break
        now = time.monotonic()
        if connected is None:
            if call.getInfo().state != pj.PJSIP_INV_STATE_CONFIRMED or not call.hasMedia():
                continue
            connected = now
            if account.local:
                account.peer.getAudioMedia(-1).startTransmit(ep.audDevManager().getPlaybackDevMedia())
            deadline = now + 82
        if now - connected < 2:
            continue
        if started is None:
            player.startTransmit(call.getAudioMedia(-1))
            started = now
        if not call.listening and (player.done or player.getPos() >= body_samples):
            call.listening = True
        if account.local:
            peer = account.peer
            voiced |= peer.getAudioMedia(-1).getTxLevel() > 0
            if player.done and not sent and test_digit:
                peer.dialDtmf(test_digit)
                sent = True
        if player.done and finished is None:
            finished = now
            deadline = now + 8
        if call.digit is not None:
            break
    if account.local:
        if voiced and finished and call.digit == test_digit:
            return {"status": "ready"}
        return {"status": "validation_failed", "retry": False}
    if call.listening:
        return {"status": "sent", "media": "playback_completed",
                "acknowledged": call.digit == "1", "audible_confirmed": False}
    return {"status": "unknown", "retry": False, "sip_status": call.status}


def run(path, samples, local, test_digit="1"):
    ep = pj.Endpoint()
    ep.libCreate()
    account = Account()
    player = call = None
    try:
        target = configure(ep, account, local)
        player = Player()
        player.createPlayer(path, pj.PJMEDIA_FILE_NO_LOOP)
        call = Call(account)
        op = pj.CallOpParam(True)
        op.opt.videoCount = 0
        call.makeCall(target, op)
        return play(ep, account, call, player, samples, test_digit)
    finally:
        ep.hangupAllCalls()
        ep.libHandleEvents(100)
        del player, call
        account.peer = None
        account.shutdown()
        ep.libDestroy()


if __name__ == "__main__":
    result = run(sys.argv[1], int(sys.argv[2]), sys.argv[3] == "local")
    print("\nRESULT " + json.dumps(result), flush=True)
