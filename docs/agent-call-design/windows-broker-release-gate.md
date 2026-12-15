# Windows release gate: isolate the Agent Call broker

Status: design and release gate, not deployed. A controlled one-owner acceptance of the CLI is not proof the final command safely serves other Agent processes.

## Trust boundary

The current CLI holds the bridge ring credential and ledger under the interactive Windows owner. Any process with that same Windows SID can potentially read the files independently of the adapter's logical key; source keys do not create an OS security boundary. Never give an untrusted process that SID or install such a process under this preview's trust assumptions.

For release, run the broker under a separate minimally privileged Windows service SID or local service identity. Grant only this identity and local system administration access to its protected configuration, the existing ring-only credential, and the request ledger. Do not put the admin token, pairing controls, device registration or audio data there. Keep the broker binary deployment directory read-only to clients. Grant individual clients access only to the IPC entry and their own adapter credential. If two clients operate under the same Windows SID, do not advertise their secrets as isolated from each other; separate their OS principals if independent compromise containment is required.

Use a local-only named pipe with OS ACLs, remote clients explicitly rejected, and peer identity checked from the token supplied by Windows; do not treat a user name in the message as identity. A credential is an additional per-source policy binding, not a substitute for ACLs. Alternatively, use an OS-enforced launcher that elevates only a fixed, signed broker operation without exposing the account, grant, or credential to the client; prove a caller cannot substitute binary, configuration, environment, path, or arguments that change the bridge or device. No HTTP listener, firewall changes, network sharing or public route. The only outbound destination remains the existing verified loopback bridge.

## Required tests before unattended release

1. An allowed local adapter can issue a permitted one-shot request, with no access to broker files, and read only its own status. A disallowed local SID, remote pipe client, spoofed identity and arbitrary target are refused without any outbound call.
2. Revoke or pause during reservation and run an expiring request; both must be refused by the final pre-dispatch gate. Concurrent calls across clients share an atomic ledger and global cooldown. No duplicate dispatch after a process stop, response timeout or restart. A broker crash with an in-flight reservation conservatively retains an unknown result.
3. Use the protected config, one fixed already-paired device and the documented upstream ring-only credential. A test harness must not modify the original Hermes service or substitute an admin/pairing secret. Confirm actual locked iPhone ringing once with the owner; declined, no answer, audio readiness, and dual Chinese speech remain separate evidence.
4. Dot launcher, Codex STDIO and Claude Code STDIO each have acceptance and setup instructions. Fixtures and app builds cannot replace phone observation. Keep client binaries, phone and transport versions in the report; don't log credentials or real device IDs.

## Correlation and handset evidence

[Hermes Bridge v0.7.2](https://github.com/Quavon-dev/hermes-call/blob/v0.7.2/docs/bridge.md) documents an opaque `call_id` in `POST /v1/calls` responses. The request contract does not advertise a caller-supplied idempotency or correlation field. The gateway must reserve its own request UUID first, not rely on Hermes for deduplication. The current candidate intentionally does not persist the provider's call ID. A later broker can retain a bounded/hash-derived correlation from the verified response, when present, without deriving or saving a device ID; a timed-out response may never yield one. Do not claim a supported callback/API for iPhone ring proof without verifying it separately. For initial controlled acceptance, match the owned request UUID and time to the user's observation on the locked handset rather than treating provider `answered`/`no_answer`, a successful HTTP result, or APNs receipt as evidence of the actual screen state.
