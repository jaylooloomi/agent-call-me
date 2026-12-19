FROM alpine:3.22
RUN apk add --no-cache asterisk asterisk-sample-config asterisk-srtp sipp ca-certificates && cp -a /etc/asterisk /defaults
COPY lab.sh /lab.sh
ENTRYPOINT ["/bin/sh", "/lab.sh"]
