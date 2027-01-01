using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Forge.Core;

public sealed class OpenAiCardGenerator(HttpClient client, ProviderConfig config, Action<ProviderDiagnostics>? diagnostics = null) : IContentGenerator<CardBatch>
{
    public async Task<CardBatch> GenerateAsync(Prompt prompt, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(config.TimeoutSeconds));
        var body = new Dictionary<string, object>
        {
            ["model"] = config.Model,
            ["messages"] = new[] { new { role = "system", content = prompt.System }, new { role = "user", content = prompt.User } },
            [config.TokenLimitParameter] = config.MaxTokens
        };
        if (config.IncludeTemperature && config.Temperature is double temperature) body["temperature"] = temperature;
        if (config.ReasoningEffort is not null) body["reasoning_effort"] = config.ReasoningEffort;
        if (config.JsonMode) body["response_format"] = new { type = "json_object" };
        using var request = new HttpRequestMessage(HttpMethod.Post, config.BaseUrl.TrimEnd('/') + "/chat/completions");
        var key = config.ResolveKey();
        if (key.Length > 0) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        request.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
        // Provider error bodies may echo headers or keys: never include them in logs/exceptions.
        if (!response.IsSuccessStatusCode) throw new HttpRequestException($"LLM HTTP {(int)response.StatusCode}.", null, response.StatusCode);
        await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
        using var buffer = new MemoryStream();
        byte[] chunk = new byte[4096];
        int count;
        while ((count = await stream.ReadAsync(chunk, timeout.Token).ConfigureAwait(false)) > 0)
        {
            if (buffer.Length + count > config.MaxResponseBytes) throw new GenerationFailureException("response_byte_limit");
            buffer.Write(chunk, 0, count);
        }
        try
        {
            using var document = JsonDocument.Parse(buffer.ToArray());
            var choice = document.RootElement.GetProperty("choices")[0];
            var message = choice.TryGetProperty("message", out var responseMessage) ? responseMessage : default;
            string? reasoning = message.ValueKind == JsonValueKind.Object
                && message.TryGetProperty("reasoning_content", out var thinking) && thinking.ValueKind == JsonValueKind.String
                ? thinking.GetString() : null;
            string? rawContent = message.ValueKind == JsonValueKind.Object
                && message.TryGetProperty("content", out var output) && output.ValueKind == JsonValueKind.String
                ? output.GetString() : null;
            // Persist only explicit model output fields, never headers or an arbitrary response envelope.
            string? Redact(string? text)
            {
                foreach (string secret in new[] { key, config.ApiKey, config.BaseUrl }.Where(s => s.Length > 0).Distinct())
                    text = text?.Replace(secret, "[redacted]", StringComparison.Ordinal);
                return text;
            }
            string? finish = choice.TryGetProperty("finish_reason", out var finished) && finished.ValueKind == JsonValueKind.String
                ? finished.GetString() : null;
            var usage = document.RootElement.TryGetProperty("usage", out var tokenUsage) ? tokenUsage : default;
            var promptDetails = usage.ValueKind == JsonValueKind.Object && usage.TryGetProperty("prompt_tokens_details", out var details)
                ? details : default;
            diagnostics?.Invoke(new(prompt.Revision, Redact(reasoning), finish is "stop" or "length" or "content_filter" ? finish : null,
                ReadTokens(usage, "prompt_tokens"), ReadTokens(usage, "completion_tokens"), ReadTokens(usage, "total_tokens"),
                ReadTokens(usage, "prompt_cache_hit_tokens") ?? ReadTokens(promptDetails, "cached_tokens"),
                ReadTokens(usage, "prompt_cache_miss_tokens"), Redact(rawContent)));
            if (choice.TryGetProperty("finish_reason", out var reason) && reason.GetString() is "length" or "content_filter")
                throw new GenerationFailureException(reason.GetString() == "length" ? "completion_token_limit" : "content_filtered");
            string content = rawContent ?? throw new GenerationFailureException("missing_content");
            content = content.Trim();
            if (content.StartsWith("```", StringComparison.Ordinal))
            {
                int newline = content.IndexOf('\n');
                if (newline < 0 || !content.EndsWith("```", StringComparison.Ordinal)) throw new GenerationFailureException("invalid_json_fence");
                content = content[(newline + 1)..^3].Trim();
            }
            return DecodeResponse(content);
        }
        catch (JsonException) { throw new GenerationFailureException("invalid_response_json_or_schema"); }
        catch (Exception ex) when (ex is KeyNotFoundException or InvalidOperationException or IndexOutOfRangeException)
        { throw new GenerationFailureException("invalid_response_shape"); }
    }
    // Only provider output may repeat an exact copy of a base-form field.
    internal static CardBatch DecodeResponse(string content)
    {
        var root = JsonNode.Parse(content, documentOptions: new() { MaxDepth = Wire.Json.MaxDepth });
        if (root is JsonObject batch && batch["cards"] is JsonArray cards)
            foreach (var card in cards.OfType<JsonObject>())
            {
                if (card["forms"] is not JsonArray { Count: 2 } forms || forms[0] is not JsonObject basis) continue;
                foreach (string key in new[] { "cost", "keywords", "effects", "rules" })
                    if (card.TryGetPropertyValue(key, out var value) && basis.TryGetPropertyValue(key, out var original)
                        && JsonNode.DeepEquals(value, original))
                        card.Remove(key);
            }
        return root.Deserialize<CardBatch>(Wire.Json) ?? throw new JsonException("Missing card batch.");
    }

    private static int? ReadTokens(JsonElement usage, string name) => usage.ValueKind == JsonValueKind.Object
        && usage.TryGetProperty(name, out var count) && count.ValueKind == JsonValueKind.Number && count.TryGetInt32(out int value) ? value : null;
}
