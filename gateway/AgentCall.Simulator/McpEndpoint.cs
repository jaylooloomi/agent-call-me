using System.Text.Json;

namespace AgentCall;

internal sealed class McpEndpoint(Func<string, Reply> request)
{
    private const string ProtocolVersion = "2025-06-18";
    private bool negotiating;
    private bool ready;

    private static readonly JsonElement Tools = JsonDocument.Parse("""
    {"tools":[
      {"name":"call_me","description":"Request one call to the owner's fixed paired device. Use only when authorized; do not retry an unknown outcome with a new ID.","inputSchema":{"type":"object","properties":{"request_id":{"type":"string","format":"uuid"},"expires_at":{"type":"string","format":"date-time"},"reason_code":{"enum":["build_complete","review_needed","urgent_update"]}},"required":["request_id","expires_at","reason_code"],"additionalProperties":false}},
      {"name":"call_status","description":"Look up your own request. Submission or provider response does not prove iPhone ringing.","inputSchema":{"type":"object","properties":{"request_id":{"type":"string","format":"uuid"}},"required":["request_id"],"additionalProperties":false}}
    ]}
    """).RootElement.Clone();

    internal string? Receive(string line)
    {
        JsonElement? id = null;
        try
        {
            using var document = JsonDocument.Parse(line, new JsonDocumentOptions { AllowDuplicateProperties = false, MaxDepth = 24 });
            var frame = document.RootElement;
            if (frame.ValueKind != JsonValueKind.Object) return Error(null, -32600, "Invalid request");
            if (frame.TryGetProperty("id", out var frameId))
            {
                if (frameId.ValueKind is not (JsonValueKind.String or JsonValueKind.Number))
                    return Error(null, -32600, "Invalid request ID");
                id = frameId;
            }
            if (!frame.TryGetProperty("jsonrpc", out var rpc) || rpc.ValueKind != JsonValueKind.String ||
                rpc.GetString() != "2.0" || !frame.TryGetProperty("method", out var method) ||
                method.ValueKind != JsonValueKind.String)
                return Error(id, -32600, "Invalid request");
            string? methodName = method.GetString();
            if (id is null)
            {
                if (methodName == "notifications/initialized" && negotiating) ready = true;
                return null; // Never execute a call without an RPC request ID.
            }
            if (methodName == "ping") return Success(id, new { });
            if (methodName == "initialize" && !negotiating &&
                frame.TryGetProperty("params", out var init) && init.ValueKind == JsonValueKind.Object &&
                init.TryGetProperty("protocolVersion", out var version) && version.ValueKind == JsonValueKind.String)
            {
                negotiating = true;
                return Success(id, new { protocolVersion = ProtocolVersion, capabilities = new { tools = new { } },
                    serverInfo = new { name = "agent-call-gateway", version = "0.1.0" } });
            }
            if (!ready) return Error(id, -32002, "Server not initialized");
            if (methodName == "tools/list") return Success(id, Tools);
            if (methodName != "tools/call") return Error(id, -32601, "Unknown method");

            if (!frame.TryGetProperty("params", out var parameters) || parameters.ValueKind != JsonValueKind.Object ||
                !parameters.TryGetProperty("name", out var tool) || tool.ValueKind != JsonValueKind.String ||
                !parameters.TryGetProperty("arguments", out var fields) || fields.ValueKind != JsonValueKind.Object)
                return Error(id, -32602, "Invalid tool parameters");

            var operation = tool.GetString() switch { "call_me" => "call_me", "call_status" => "status", _ => null };
            if (operation is null) return Error(id, -32602, "Unknown tool");
            var payload = new Dictionary<string, object> { ["operation"] = operation };
            foreach (var property in fields.EnumerateObject())
            {
                if (property.Name != "request_id" &&
                    !(operation == "call_me" && property.Name is "expires_at" or "reason_code"))
                    return Error(id, -32602, "Unrecognized tool field");
                if (property.Value.ValueKind != JsonValueKind.String || !payload.TryAdd(property.Name, property.Value))
                    return Error(id, -32602, "Invalid tool field");
            }
            if (payload.Count != (operation == "call_me" ? 4 : 2) ||
                !Guid.TryParse(((JsonElement)payload["request_id"]).GetString(), out var guid) || guid == Guid.Empty)
                return Error(id, -32602, "Missing or invalid tool field");

            var reply = request(JsonSerializer.Serialize(payload));
            return Success(id, new { content = new[] { new { type = "text", text = EntryPoint.Format(reply) } } });
        }
        catch (JsonException) { return Error(null, -32700, "Invalid JSON"); }
    }

    private static string Success(JsonElement? id, object value) => JsonSerializer.Serialize(
        new { jsonrpc = "2.0", id, result = value });
    private static string Error(JsonElement? id, int code, string message) => JsonSerializer.Serialize(
        new { jsonrpc = "2.0", id, error = new { code, message } });
}
