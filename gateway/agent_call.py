"""Local one-way notification CLI. Backends implement notify(text, dry_run)."""
import argparse
import json
import sys


def main(argv=None, backends=None):
    if backends is None:
        from agent_sip import notify as sip_notify
        from agent_sip.native import notify as native_notify
        backends = {"sip": sip_notify, "pjsip": native_notify}
    parser = argparse.ArgumentParser(prog="agent-call-me", description="Call the configured Linphone owner once")
    parser.add_argument("message", nargs="?", help="message, or - to read UTF-8 stdin")
    parser.add_argument("--dry-run", action="store_true", help="validate speech without dialing")
    parser.add_argument("--backend", default="pjsip" if sys.platform == "linux" else "sip",
                        help="Linphone via sip (Asterisk) or pjsip (Linux), default: %(default)s")
    args = parser.parse_args(argv)
    backend = backends.get(args.backend)
    if backend is None or args.message is None:
        print(json.dumps({"status": "invalid_arguments"}))
        return 2
    try:
        text = (sys.stdin.buffer.read(8193).decode("utf-8-sig")
                if args.message == "-" else args.message).strip()
        if not text or len(text.encode()) > 8192 or "\0" in text:
            raise ValueError
    except ValueError:
        print(json.dumps({"status": "invalid_message"}))
        return 2
    try:
        result = backend(text, args.dry_run)
        status = result["status"]
    except Exception:
        result = {"status": "unknown", "retry": False}
        status = "unknown"
    print(json.dumps(dict(result, backend=args.backend)))
    return 0 if status == ("ready" if args.dry_run else "sent") else 1


if __name__ == "__main__":
    sys.exit(main())
