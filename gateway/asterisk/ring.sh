#!/bin/bash
# Interactive local operator only. No credentials in argv, Docker environment or source.
set -eu
read -rp 'Caller Linphone username (without domain): ' caller
read -rp 'Your iPhone Linphone username (without domain): ' owner
read -rsp 'Caller SIP password: ' password
echo
printf 'Calling %s@sip.linphone.org once. Lock the iPhone now.\n' "$owner"
read -rp 'Type RING to continue: ' answer
[ "$answer" = RING ] || exit 2
printf '%s\n' "$caller" "$owner" "$password" | docker run --rm -i --tmpfs /tmp --tmpfs /etc/asterisk agent-call-sip-lab:local ring
