"""Local SIPp peer: check PCMU frame count and energy, never save packets."""
import os
import struct
import socket
import time
from pathlib import Path

expected = Path('/tmp/notice.sln').stat().st_size // 320
with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as sock:
    sock.bind(('127.0.0.1', 16480))
    sock.settimeout(0.5)
    total = voiced = 0
    deadline = time.monotonic() + 60
    while time.monotonic() < deadline:
        try:
            packet, peer = sock.recvfrom(2048)
        except socket.timeout:
            if total and Path('/tmp/done').exists():
                break
            continue
        if len(packet) < 172 or packet[1] & 127:
            continue
        total += 1
        digit = os.getenv("TEST_DIGIT", "1")
        if total == expected + 15 and digit != "none":
            # Send a single RFC 4733 key from the simulated phone during Read.
            for i in range(12):
                end = i >= 9
                event = struct.pack("!BBHIIBBH", 128, 229 if i == 0 else 101,
                                    100+i, 8000, 12345, int(digit),
                                    138 if end else 10, min(i+1, 10)*160)
                sock.sendto(event, peer)
                time.sleep(.02)
        if total <= expected and any((v & 127) < 90 for v in packet[-160:]):
            voiced += 1
    print(f'PCMU frames received: {total}, expected: {expected}, above threshold: {voiced}')
    if total < expected * .95 or voiced < 3:
        raise SystemExit('Missing or silent RTP')
