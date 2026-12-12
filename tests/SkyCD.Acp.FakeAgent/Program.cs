using System.Text.Json;

var scenario = args.FirstOrDefault() ?? "normal";
var authenticated = scenario != "requires-login";
if (args.Length > 1) File.WriteAllText(args[1], Directory.GetCurrentDirectory());
while (await Console.In.ReadLineAsync() is { } line)
{
    using var document = JsonDocument.Parse(line);
    var request = document.RootElement;
    var method = request.GetProperty("method").GetString();
    if (!request.TryGetProperty("id", out var requestId)) continue;
    var id = requestId.GetInt32();
    if (method == "authenticate")
        authenticated = request.GetProperty("params").GetProperty("methodId").GetString() == "fake-login";
    if (method == "session/new" && !authenticated)
    {
        await Console.Out.WriteLineAsync(JsonSerializer.Serialize(new
        {
            jsonrpc = "2.0",
            id,
            error = new { code = -32000, message = "Authentication required" }
        }));
        await Console.Out.FlushAsync();
        continue;
    }
    object result = method switch
    {
        "initialize" => new { protocolVersion = 1, agentCapabilities = new { promptCapabilities = new { image = true, audio = false } }, agentInfo = new { name = "fake-acp", version = "1" }, authMethods = new[] { new { id = "fake-login", name = "Fake login" } } },
        "session/new" => new { sessionId = "fake-session", models = new { currentModelId = "fake-model", availableModels = new[] { new { modelId = "fake-model", name = "Fake" } } } },
        _ => new { }
    };
    if (method == "session/prompt")
    {
        if (scenario == "hang") { await Task.Delay(Timeout.Infinite); return; }
        if (scenario == "crash") return;
        if (scenario == "image-request")
        {
            var prompt = request.GetProperty("params").GetProperty("prompt");
            if (prompt.GetArrayLength() != 3 || prompt[2].GetProperty("type").GetString() != "image" ||
                prompt[2].GetProperty("mimeType").GetString() != "image/png" ||
                prompt[2].GetProperty("data").GetString() != "AQID")
            {
                return;
            }
        }
        await Console.Out.WriteLineAsync(JsonSerializer.Serialize(new
        {
            jsonrpc = "2.0",
            method = "session/update",
            @params = new { sessionId = "fake-session", update = new { sessionUpdate = "agent_message_chunk", content = new { type = "text", text = "A concise cached-content description." } } }
        }));
        result = new { stopReason = "end_turn" };
    }
    await Console.Out.WriteLineAsync(JsonSerializer.Serialize(new { jsonrpc = "2.0", id, result }));
    await Console.Out.FlushAsync();
}
