# One locked-iPhone acceptance call

Operator-only procedure. Do not provision, restart, modify, or rotate the running Hermes bridge. Keep audio out of this experiment. There is no real phone action in the self-tests.

## Non-calling preflight

1. Build the reviewed Windows candidate; run `--self-test` and `--broker-self-test` using fixtures. The broker is synthetic and not the path to the live bridge.
2. Run `--preflight` with the protected owner-only Gateway deployment file. It reads local configuration only. Do not dump that file or identifiers. In the operator's summary, report booleans for: configured loopback URL/known bridge port; a dedicated non-admin bridge credential is available from its previously authorized deployment provenance; exactly one existing device is explicitly configured; authorized source secret available; no recent unresolved attempt in the Gateway's protected ledger. Mark unknown evidence as unknown instead of passing it. Presence and provenance do **not** mean the credential was accepted by Hermes.
3. HTTP `GET /healthz` on the previously verified loopback bridge is non-calling and can report reachability and relay. If media backend is unavailable, report media unready separately. Do not choose a different port/host, guess device/key values, or use the admin token to run health. The v0.7.2 credential also grants chat, phone query and presentation API access; it is not a device-scoped ring-only token. Do not use those other routes as a pairing or call preflight. There is no documented non-dial operation with this credential to prove that the target is still paired. Confirm the device and key provenance from the already verified owner deployment or mark the step blocked.
4. If any previous operation is ambiguous, wait for user observation and reconcile it before a new request. No delays or newly scheduled attempts if the user is not ready.

## Single call and correlation

Prepare a fresh UUID and UTC expiry at most 120 seconds in the future; keep the exact request for status lookup. When the user is actively expecting the call and the iPhone is locked, pass exactly one `call_me` JSON line to `--request` using the authorized Dot source. Do not retry on timeout, even if the user's phone may have stayed silent. Retrieve status with the same UUID, never a new ID to troubleshoot an unknown outcome. An identical replay, if validated after any uncertainty is reconciled, must not invoke the bridge again.

Record the UTC time, request UUID (or short local reference), status class and user's locked-screen observation. The upstream v0.7.2 POST response documents opaque `call_id`; it does not accept Gateway UUID as request metadata and has no documented ring receipt in that response. The current candidate does not retain `call_id`. Accordingly use the Gateway UUID/time and direct user observation for this single-call test. If later instrumented, keep only a bounded hash of a returned call ID in the protected ledger, never raw in logs or chat. A timeout may provide no call ID. An HTTP response, push accepted, `answered`, or `no_answer` does not alone establish locked-screen display; require the user's explicit observation. Do not claim media acceptance.

References: [Gateway preflight](../../gateway/README.md) · [v0.7.2 bridge contract](https://github.com/Quavon-dev/hermes-call/blob/v0.7.2/docs/bridge.md).
