#!/bin/sh
set -eu
umask 077
cd /tmp
cp -a /defaults/. /etc/asterisk/
cat >/etc/asterisk/extensions.conf <<'CONF'
[blocked]
exten => _.,1,Hangup()
[probe]
exten => s,1,NoOp(Agent Call answered)
 same => n,Wait(2)
 same => n,Hangup()
CONF
cat >/etc/asterisk/pjsip.conf <<'CONF'
[global]
type=global
endpoint_identifier_order=username
CONF
case "${1:-}" in
local)
cat >>/etc/asterisk/pjsip.conf <<'CONF'
[udp]
type=transport
protocol=udp
bind=127.0.0.1:5060
[owner]
type=endpoint
transport=udp
context=blocked
disallow=all
allow=ulaw
direct_media=no
CONF
target=sip:phone@127.0.0.1:5090
sipp -sn uas -i 127.0.0.1 -p 5090 -mp 16480 -m 1 -timeout 70s -timeout_error > /tmp/uas.log 2>&1 &
uas=$!
;;
check|ring)
# Only SIP usernames, no arbitrary domains, URIs or dialplan syntax.
IFS= read -r caller
IFS= read -r callee
IFS= read -r password
for name in "$caller" "$callee"; do
 case "$name" in ''|*[!a-zA-Z0-9_.-]*) exit 2;; esac
done
[ "$caller" != "$callee" ] || exit 2
case "$password" in ''|*[!A-Za-z0-9._+/@%=-]*) echo "Unsupported SIP password characters"; exit 2;; esac
cat >>/etc/asterisk/pjsip.conf <<CONF
[tls]
type=transport
protocol=tls
bind=0.0.0.0:5061
ca_list_file=/etc/ssl/cert.pem
verify_server=yes
method=tlsv1_2
[auth]
type=auth
auth_type=userpass
username=$caller
password=$password
[owner]
type=endpoint
context=blocked
transport=tls
outbound_auth=auth
from_user=$caller
from_domain=sip.linphone.org
disallow=all
allow=ulaw
direct_media=no
rtp_symmetric=yes
media_encryption=sdes
CONF
unset password
target="sip:$callee@sip.linphone.org:5061;transport=tls"
;;
*) exit 2;;
esac
if [ "${2:-}" = speech ]; then
 base64 -d > /tmp/notice.sln
 size=$(wc -c </tmp/notice.sln)
 [ "$size" -ge 320 ] && [ "$size" -le 560000 ] && [ $((size % 2)) = 0 ] || exit 2
 chown asterisk:asterisk /tmp/notice.sln
 sed -i '/Wait(2)/a\ same => n,Playback(/tmp/notice)\n same => n,NoOp(VOICE_RESULT_${PLAYBACKSTATUS})\n same => n,Wait(1)' /etc/asterisk/extensions.conf
 if [ "$1" = local ]; then
  python3 /receive.py &
  rx=$!
 fi
fi
chown asterisk:asterisk /etc/asterisk/pjsip.conf
chmod 600 /etc/asterisk/pjsip.conf
chown -R asterisk:asterisk /etc/asterisk
asterisk -U asterisk -G asterisk -f -n -vvv > /tmp/pbx.log 2>&1 &
pid=$!
trap 'kill "$pid" 2>/dev/null || true' EXIT
for i in $(seq 1 55); do
 if asterisk -rx 'pjsip show endpoint owner' 2>/dev/null | grep -q 'Endpoint: *owner'; then break; fi
 sleep .3
done
asterisk -rx 'pjsip show endpoint owner' | grep 'Endpoint: *owner' >/dev/null || { echo 'Endpoint unavailable'; exit 1; }
if [ "$1" != local ]; then
 asterisk -rx 'pjsip show transports' | grep -q 'Transport: *tls ' || { echo 'TLS unavailable'; exit 1; }
 if [ "$1" = check ]; then echo 'PASS TLS configuration only, no INVITE'; exit 0; fi
fi
asterisk -rx "channel originate PJSIP/owner/$target extension s@probe"
if [ "$1" = local ]; then
 wait "$uas" || { tail -20 /tmp/uas.log; tail -12 /tmp/pbx.log; exit 1; }
 grep -q 'Agent Call answered' /tmp/pbx.log
 if [ "${2:-}" = speech ]; then
  grep -q VOICE_RESULT_SUCCESS /tmp/pbx.log || { tail -15 /tmp/pbx.log; exit 1; }
  touch /tmp/done
  wait "$rx"
 fi
 echo 'PASS SIPp INVITE -> 180 -> 200 -> ACK -> BYE'
fi

if [ "$1" = ring ]; then
 for i in $(seq 1 38); do
  if grep -q 'Agent Call answered' /tmp/pbx.log; then
   echo 'SIP answered, verify lock screen separately'
   if [ "${2:-}" = speech ]; then
    for j in $(seq 1 42); do
     if grep -q VOICE_RESULT_SUCCESS /tmp/pbx.log; then
      echo 'Asterisk playback completed. Confirm audible speech on the handset.'
      sleep 2
      exit 0
     fi
     sleep 1
    done
    echo 'Playback unconfirmed. No retry.'
    exit 1
   fi
   sleep 3
   exit 0
  fi
  if grep -qi 'is ringing' /tmp/pbx.log && [ -z "${reported:-}" ]; then
   echo 'SIP ringing, awaiting answer'
   reported=1
  fi
  sleep 1
 done
 echo 'No confirmed answer. No automatic retry.'
 exit 1
fi
