# Agent Call Gateway: isolated simulator

This first slice implements the local policy, durable reservation and conservative dispatch boundaries in the [reviewed B design](../docs/agent-call-design/implementation-spec.md). It has no network listener, live credentials, configurable Agent destinations, or production dispatch command. Authentication is a fixture trust boundary: only tests instantiate a trusted source; real principal authentication is not implemented here.

```powershell
dotnet run --project gateway/AgentCall.Simulator -- --self-test
```

Requires .NET 10. The console program creates and removes its own temporary folder and tests against a synthetic clock and fake transport. No call or network request is made. A retained reservation or uncertain transport result is exposed as `delivery_unknown`. An acknowledgement is only `submitted`, never device ringing, answer or audio. The test ledger is bounded and fail-closed; unknown reservations are kept pending a future reconciliation feature. Duplicate or concurrent attempts do not redial. The filesystem fixture tests process-state reconstruction, not power-loss recovery, production data protection, or adversarial modification of the local ledger.

The Hermes v0.7.2 contract candidate is exercised through an in-memory HTTP handler: fixed loopback address/path, fixed device, one application send, a bounded deadline, rejects authentication failures and treats other unknown responses conservatively. It is not wired to a command and tests do not open a socket.

Still to ship: native authenticated entry point and deployment credentials, actual Agent adapters, iOS compile and PushKit/CallKit, true phone calls and media. Do not point the simulator at existing Hermes state.
