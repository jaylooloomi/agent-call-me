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
| `ring_token` | existing bridge's ring-only credential; not its admin/API token |
| `quiet_start`, `quiet_end` | both omitted, or both 24-hour `HH:mm` times in Windows local timezone |

Use a different randomly generated secret for each authorized adapter; use the SHA-256 of the UTF-8 secret in JSON. The adapter supplies only its own raw secret to its child process via process-local `AGENT_CALL_SOURCE_KEY`. Raw keys are not logged or stored by the gateway. Callers with the same Windows security principal can read that principal's protected deployment files: this is a single-owner local design, not an isolation boundary against a compromised Windows account. Do not hand full desktop identity to an untrusted remote agent. The native-style STDIO endpoint is present, but did not alter installed Codex or Claude settings. A restricted Dot launcher is not set up by this branch; an approved connector can wrap the documented one-shot CLI.

```powershell
dotnet run --project gateway/AgentCall.Simulator -- --preflight
```

`config_verified` means the deployed file passed ACL, ownership and schema checks only. Confirm the real bridge independently uses the expected local port, documented v0.7.2 POST contract, valid ring-only token, and the existing pairing; do not enable new ports or restart anything for this step.

## One authorized acceptance call

With the phone locked and the owner expecting a call, the authorized local launcher writes a single JSON line to the built program's `--request` stdin. Generate one fresh GUID and expiry with enough room for setup and at most 120 seconds. Use a trusted process-local environment, not saved shell history, for the source key. Example protocol (placeholder values, not executable):

```json
{"operation":"call_me","request_id":"00000000-0000-0000-0000-000000000001","expires_at":"<live UTC timestamp within 120 seconds>","reason_code":"build_complete"}
```

Check `{"operation":"status","request_id":"<same request GUID>"}` using the same authenticated source. Never use a new ID to retry an ambiguous outcome. Same ID and identical payload returns the prior result without contacting Hermes; altered payload conflicts. Global cooldown is 60 seconds and per-source cooldown 5 minutes. A saved reservation without a conclusive result is `delivery_unknown`. Transport may return `answered`, `no_answer`, or `declined`, but none proves lock-screen display; compare the request timestamp to the owner's report. Answer and working audio are separate.

The ledger is bounded, file-locked and fails closed on invalid state; the acceptance simulates an interrupted dispatch by retaining a reservation and does not prove AC-loss recovery. To remove the candidate, stop invoking it and disable its source permissions; do not delete pending ledger entries or change the original Hermes service while any outcome is uncertain.

## Local MCP adapter (Codex / Claude Code)

Use the full path to the prebuilt .NET executable as the command with sole argument `--mcp` in a trusted client launcher; give each client its own process-local key. This implementation advertises [MCP 2025-06-18](https://modelcontextprotocol.io/specification/2025-06-18/basic/lifecycle) with `call_me` and `call_status`. It uses UTF-8, newline-framed JSON-RPC and no listener of its own. The launcher's UI should require an explicit owner decision for a real test call. Startup and tool calls are verified with a synthetic protocol harness, not live installations of Codex / Claude Code. Do not place real keys in version control or broad environment profiles.

See the [Windows broker release gate](../docs/agent-call-design/windows-broker-release-gate.md) before allowing unattended client access.

### Broker prototype (synthetic only)

```powershell
dotnet run --project gateway/AgentCall.Simulator -- --broker-self-test
```

This spawns a separate synthetic-only process using a random Windows pipe name and temporary ledger. It verifies the kernel local-only pipe setup, a single server instance, bounded framing, peer SID screening and same-key replay with no second fake dispatch. Release separation of different operating-system principal accounts, actual client launcher and Hermes credential provisioning are not configured or tested by this fixture. There is no real Hermes transport routed through the broker. See the release gate for what still needs to pass.
