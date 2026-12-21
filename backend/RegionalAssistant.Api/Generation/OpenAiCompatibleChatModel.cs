using System.Net;
using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;
using RegionalAssistant.Api.Api;

namespace RegionalAssistant.Api.Generation;

/// <summary>
/// Streams from any service that speaks the OpenAI chat completions format: Groq, Ollama,
/// LM Studio, OpenAI, and Azure OpenAI through its /openai/v1 endpoint.
/// </summary>
public sealed class OpenAiCompatibleChatModel(
    HttpClient http, IOptions<LlmOptions> options, ILogger<OpenAiCompatibleChatModel> logger) : IChatModel
{
    private readonly LlmOptions _options = options.Value;

    public async IAsyncEnumerable<string> StreamAsync(
        IReadOnlyList<ChatMessage> messages, [EnumeratorCancellation] CancellationToken ct)
    {
        // One timer covers the wait for the first token, then each gap between tokens.
        using var timer = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timer.CancelAfter(TimeSpan.FromSeconds(_options.FirstTokenTimeoutSeconds));

        using var response = await Guard(() => SendAsync(messages, timer.Token), ct);
        await using var body = await Guard(() => response.Content.ReadAsStreamAsync(timer.Token), ct);
        await using var events = SseParser.Create(body).EnumerateAsync(timer.Token).GetAsyncEnumerator(timer.Token);

        string? finishReason = null;
        while (await Guard(() => events.MoveNextAsync().AsTask(), ct))
        {
            var data = events.Current.Data;
            if (data == "[DONE]") break;

            var (text, finish) = Parse(data);
            finishReason = finish ?? finishReason;
            if (string.IsNullOrEmpty(text)) continue;

            timer.CancelAfter(TimeSpan.FromSeconds(_options.IdleTimeoutSeconds));
            yield return text;
        }

        // Without a finish reason the answer may be cut off, however complete it looks.
        ThrowIfIncomplete(finishReason);
    }

    private static void ThrowIfIncomplete(string? finishReason)
    {
        switch (finishReason)
        {
            case "stop":
                return;
            case "length":
                throw new RunException("output_truncated",
                    "The answer reached the length limit and stopped early. Try again with fewer priorities.", true);
            case "content_filter":
                throw new RunException("content_filtered",
                    "The model provider's content filter stopped this answer.", false);
            default:
                throw new RunException("provider_interrupted",
                    "The model stopped before finishing its answer. Try again.", true);
        }
    }

    private async Task<HttpResponseMessage> SendAsync(IReadOnlyList<ChatMessage> messages, CancellationToken ct)
    {
        var payload = new JsonObject
        {
            ["model"] = _options.Model,
            ["stream"] = true,
            ["messages"] = new JsonArray(messages
                .Select(m => (JsonNode)new JsonObject { ["role"] = m.Role, ["content"] = m.Content }).ToArray()),
            [_options.MaxTokensField] = _options.MaxTokens,
        };
        if (_options.Temperature is { } temperature) payload["temperature"] = temperature;

        using var request = new HttpRequestMessage(HttpMethod.Post, $"{_options.BaseUrl.TrimEnd('/')}/chat/completions")
        {
            Content = JsonContent.Create(payload),
        };
        if (!string.IsNullOrEmpty(_options.ApiKey))
        {
            var isBearer = _options.ApiKeyHeader.Equals("Authorization", StringComparison.OrdinalIgnoreCase);
            request.Headers.TryAddWithoutValidation(
                _options.ApiKeyHeader, isBearer ? $"Bearer {_options.ApiKey}" : _options.ApiKey);
        }

        var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        if (response.IsSuccessStatusCode) return response;

        using (response)
        {
            // Provider errors can contain account details: log them, never forward them.
            var detail = await response.Content.ReadAsStringAsync(ct);
            logger.LogError("Model provider returned {Status}: {Detail}",
                (int)response.StatusCode, detail[..Math.Min(detail.Length, 500)]);
            throw ToRunException(response.StatusCode);
        }
    }

    private static RunException ToRunException(HttpStatusCode status) => status switch
    {
        HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => new("provider_auth",
            "The model provider rejected the server's API key. Check Llm__ApiKey in .env.", false),
        HttpStatusCode.TooManyRequests => new("rate_limited",
            "The model provider is limiting requests. Wait a minute, then try again.", true),
        >= HttpStatusCode.InternalServerError => new("provider_unavailable",
            "The model provider is having problems. Try again shortly.", true),
        _ => new("provider_rejected",
            "The model provider rejected the request. Check the model name and address in .env.", false),
    };

    private static (string? Text, string? FinishReason) Parse(string data)
    {
        try
        {
            using var json = JsonDocument.Parse(data);
            if (json.RootElement.TryGetProperty("error", out _))
                throw new RunException("provider_unavailable", "The model provider reported an error. Try again.", true);

            // Azure and others send chunks with no choices, for usage or filter results.
            if (!json.RootElement.TryGetProperty("choices", out var choices) || choices.GetArrayLength() == 0)
                return (null, null);

            var choice = choices[0];
            var text = choice.TryGetProperty("delta", out var delta) && delta.ValueKind == JsonValueKind.Object
                && delta.TryGetProperty("content", out var content) ? content.GetString() : null;
            var finish = choice.TryGetProperty("finish_reason", out var reason) ? reason.GetString() : null;
            return (text, finish);
        }
        catch (JsonException e)
        {
            throw new RunException("provider_interrupted", "The model sent a reply that could not be read. Try again.", true, e);
        }
    }

    /// <summary>Turns timeouts and network failures into messages for the user. A user's own cancel passes through.</summary>
    private static async Task<T> Guard<T>(Func<Task<T>> action, CancellationToken userToken)
    {
        try
        {
            return await action();
        }
        catch (OperationCanceledException e) when (!userToken.IsCancellationRequested)
        {
            throw new RunException("provider_timeout", "The model took too long to respond. Try again.", true, e);
        }
        catch (HttpRequestException e)
        {
            throw new RunException("provider_unreachable",
                "The server could not reach the model provider. Check that it is running, then try again.", true, e);
        }
        catch (IOException e) when (!userToken.IsCancellationRequested)
        {
            throw new RunException("provider_interrupted",
                "The connection to the model dropped before the answer was finished. Try again.", true, e);
        }
    }
}
