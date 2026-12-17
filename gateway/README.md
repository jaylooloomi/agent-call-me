# Agent Call Gateway: Windows local candidate

The first vertical slice implements the [reviewed B design](../docs/agent-call-design/implementation-spec.md). It has no public listener, background queue, destination field, credentials in source, automatic retry or device management. The iOS mockup is independent.

```powershell
dotnet run --project gateway/AgentCall.Simulator -- --self-test
```

Requires .NET 10. This test uses fake credentials, a temporary ledger, an in-memory HTTP handler, and a short-lived IPv4 loopback mock bound to a random port. It never targets a running Hermes process or device.

## Private Windows preflight


Before loading a deployment, run the non-dial readiness probe on the authorized Windows host (PowerShell 7):

```powershell
./gateway/Test-WindowsBridgeReadiness.ps1 -SelfTest
./gateway/Test-WindowsBridgeReadiness.ps1
```

It uses only a direct local `GET /healthz` to the previously verified bridge at `127.0.0.1:18765` and checks whether the gateway deployment file exists in the current Windows profile. HTTP `503` can coexist with `relay=reported_up`; that is not proof of a working ring or working audio. `present_not_validated` is only file presence, not verified ACLs, credential provenance or pairing. The probe sends no call, reads no secret values, and always leaves handset ringing untested.


The one-shot executable reads `%LOCALAPPDATA%\AgentCallGateway\deployment.json`. The folder and file must be owned by the current Windows SID, with inheritance disabled and no Allow ACE for any identity except that SID, local SYSTEM, and local Administrators. The folder is dedicated to this gateway, not the existing Hermes service. Do not re-use an unrelated directory, store deployment JSON in Git, write secrets into command arguments, or copy secret values into transcripts.

The deployment JSON contract uses these fields:

| Field | Meaning |
| --- | --- |
| `paused` | true blocks new calls |
| `sources` | object keyed by `dot`, `codex`, and/or `claude`; each entry is `{"key_sha256":"<64 hex chars>","enabled":true}` |
| `bridge_port` | verified existing bridge port on this Windows host, loopback only |
| `device_id` | ID of the one already-paired device, never `all` |
| `ring_token` | existing v0.7.2 non-admin bridge credential, for the trusted operator or isolated broker only; this credential is not ring-only |
| `quiet_start`, `quiet_end` | both omitted, or both 24-hour `HH:mm` times in Windows local timezone |

Use a different randomly generated secret for each authorized adapter; use the SHA-256 of the UTF-8 secret in JSON. The adapter supplies only its own raw secret to its child process via process-local `AGENT_CALL_SOURCE_KEY`. Raw keys are not logged or stored by the gateway. Callers with the same Windows security principal can read that principal's protected deployment files: this is a single-owner local design, not an isolation boundary against a compromised Windows account. Do not hand full desktop identity to an untrusted remote agent. The MCP protocol is tested synthetically; live direct STDIO is disabled in this candidate. A restricted Dot launcher is not set up by this branch; an approved connector can wrap the documented one-shot CLI.

```powershell
dotnet run --project gateway/AgentCall.Simulator -- --preflight
```

`config_verified` means the deployed file passed ACL, ownership and schema checks only. Confirm the real bridge independently uses the expected local port, documented v0.7.2 POST contract, the intended non-admin token (not a strictly ring-only token), and the existing pairing; do not enable new ports or restart anything for this step.

## One authorized acceptance call

With the phone locked and the owner expecting a call, the trusted Windows operator, not a third-party Agent process, writes a single JSON line to the built program's `--request` stdin. Generate one fresh GUID and expiry with enough room for setup and at most 120 seconds. Use a trusted process-local environment, not saved shell history, for the source key. Example protocol (placeholder values, not executable):

```json
{"operation":"call_me","request_id":"00000000-0000-0000-0000-000000000001","expires_at":"<live UTC timestamp within 120 seconds>","reason_code":"build_complete"}
```

Check `{"operation":"status","request_id":"<same request GUID>"}` using the same authenticated source. Never use a new ID to retry an ambiguous outcome. Same ID and identical payload returns the prior result without contacting Hermes; altered payload conflicts. Global cooldown is 60 seconds and per-source cooldown 5 minutes. A saved reservation without a conclusive result is `delivery_unknown`. Transport may return `answered`, `no_answer`, or `declined`, but none proves lock-screen display; compare the request timestamp to the owner's report. Answer and working audio are separate.

The ledger is bounded, file-locked and fails closed on invalid state; the acceptance simulates an interrupted dispatch by retaining a reservation and does not prove AC-loss recovery. To remove the candidate, stop invoking it and disable its source permissions; do not delete pending ledger entries or change the original Hermes service while any outcome is uncertain.

## Shared Agent release gate

Live direct `--mcp` returns unavailable before opening deployment files, reading an adapter credential, or accepting stdin. Do not configure Codex or Claude Code to run the owner-only `--request` command. MCP protocol fixtures remain part of the synthetic test suite.

The pinned Hermes v0.7.2 [authorization implementation](https://github.com/Quavon-dev/hermes-call/blob/v0.7.2/bridge/hermescall_bridge/api.py#L29-L45) allows the non-admin Hermes call token to invoke chat, phone queries, presentation and call routes. That token is **not** a ring-only or single-device credential; the adapter must never receive it. Pairing/admin APIs are not granted by the non-admin token. A release needs either upstream enforcement of a true one-device call-only credential or an isolated broker retaining the broader credential inside its own OS identity and exposing only the fixed-recipient call/status contract. The isolated broker host candidate implements the second path's server entry point. Installation and live credential/handset acceptance are still blocked until explicit operator provisioning.

See the [Windows broker release gate](../docs/agent-call-design/windows-broker-release-gate.md) before allowing unattended client access.

### Broker prototype (synthetic only)

```powershell
dotnet run --project gateway/AgentCall.Simulator -- --broker-self-test
```

This spawns a separate synthetic-only process using a random Windows pipe name and a temporary ledger. It verifies the kernel local-only pipe setup, a single server instance, bounded framing and peer SID screening. The fixture routes authenticated pipe JSON through the same wire parser, live policy checks, ledger and fixed-recipient Hermes HTTP request builder used by the gateway, but replaces the HTTP handler with an in-process fake that never opens a socket. It asserts the exact loopback POST path, synthetic credential and fixed device, rejects caller-supplied recipients and invalid operations, and records exactly one attempt after ambiguous upstream failure, replay and status lookup.

`--broker-serve` uses a real local pipe only after verifying a separate, non-admin account and protected deployment; no setup is inferred and no service is installed. The default checkout has neither the required account nor config and therefore refuses startup. Direct `--mcp` remains disabled. The hosted fixture uses disposable accounts, a separate mock pipe and no sockets, and does not validate iPhone ringing.

### Operator deployment boundary (not performed)

1. Provision a minimum-privilege local broker account on the Windows host. It must not be any Agent client's logon or any administrator. Give only that account, local SYSTEM and Administrators access to `%ProgramData%\AgentCallGateway`. The broker account owns the directory and both JSON files. Disable inheritance on the directory and JSON files, and grant matching child inheritance to those three principals in the directory so ledger files created by the broker stay protected.
2. In the protected directory, `broker-identity.json` maps `broker_sid` to that independently provisioned account's concrete SID and `clients` to an explicit source→SID map, e.g. `{"broker_sid":"<broker SID>","clients":{"dot":"<different client SID>"}}`. Sharing a SID between sources, mapping the broker's SID, built-in identities and unknown sources are refused. To change the map, stop and reprovision the broker first; an edited live mapping does not grant access.
3. Create the separate protected `deployment.json` using the previous schema, starting with `paused: true`. Use only the existing verified loopback bridge port `18765`, exactly one already-paired device and the upstream non-admin credential, available only to the broker account. Never use the admin credential, create a new pairing, copy the deployment to agents, or check it into Git.
4. An approved Windows supervisor can run the built executable under the broker account with `--broker-serve`. This is a console host, not a Windows Service Control Manager installer. There is no new inbound network listener: the fixed local-only pipe exposes call/status; there is no public or remote ingress. Only the protected broker calls the existing fixed loopback bridge. Use authenticated IPC clients that verify the server identity before shipping an adapter. Do not turn off `paused` or request an acceptance call until the user expects that one locked-iPhone trial. 


5. While still paused, run the built executable with `--broker-probe <verified broker SID>` as the intended authorized client. Use the SID independently confirmed during account provisioning, not one furnished by an IPC peer. The probe verifies the Windows pipe's owner before sending anything, then submits **only** a status lookup for a fresh UUID. Success prints `broker_status_verified_no_call`; this is proof of paused startup/authorized status, not handset delivery. A [disposable Windows CI run](https://github.com/jaylooloomi/call-agents-research/actions/runs/49962718969) verified protected startup and wrong-owner rejection without using Hermes or a call request.

**No-dial handoff.** A Windows administrator can perform the steps locally, or authorize that specific administrator execution through the agreed local permission flow. This is not a request to share the Hermes token, pairing code, device identifier or password in chat. Use the existing non-admin bridge credential only via the authorized local protected provisioning path; if it cannot be supplied with trusted provenance, leave the broker paused and stop. Do not run any command that re-pairs, rotates or restarts the existing Hermes service. A successful no-dial probe does not require the phone to be available.

**Rollback.** Stop only the new broker process and remove/disable only its startup registration if one was created. Keep its protected ledger and config in place while any prior request outcome is unknown. Do not change the original Hermes service or its pairing, and do not delete the ledger to force a retry.

**Next phone test window.** After paused startup and pinned-owner status pass, use the existing [single locked-iPhone acceptance procedure](../docs/agent-call-design/locked-iphone-acceptance.md) during a window when the owner explicitly expects one call. No delayed or duplicate attempt; correlate the single UUID/time with the owner's locked-screen observation and do not treat status or audio as handset proof.

**Reproducible paused setup for an existing broker account/vault.** On the trusted Windows host, an authorized local administrator can use `gateway/Initialize-WindowsBrokerPaused.ps1` from the reviewed commit. It checks the existing vault's owner and rights, generates only the two paused local config files, does not overwrite a nonmatching or partial setup, and does not start a process or contact Hermes. It accepts one Dot client SID for this initial acceptance. Obtain the already-paired device and upstream non-admin credential from independently verified local operator provenance. Never guess, use the admin credential, rotate the pair, or put credentials in Git/chat/history. If provenance is absent, stop. Pass the credential as a `SecureString` from the authorized local source (or a masked local `Read-Host -AsSecureString` prompt), not as a command-line literal. The device identifier should likewise stay local. Verify each SID independently; named accounts or guessed identities do not establish authority.

To avoid another CI artifact upload, build the exact reviewed source commit on an authorized Windows machine (the CI proves the same source builds). Publish with `dotnet publish gateway/AgentCall.Simulator -c Release -o <administrator-owned installation staging directory>`. Install the complete output in an administrator-owned directory under Program Files with broker and authorized client read/execute only, and ensure the application folder, its parent, DLLs, runtime configuration and launcher cannot be changed by either standard account or by unrelated SIDs. Verify build hash/configuration before launching; CI artifacts are not required. Run `--broker-serve` as the broker account through the approved local supervisor, then `--broker-probe <verified broker SID>` as the authorized client. Do not run a call command or unpause during this handoff. No automatic service registration is performed by the provisioning script.
