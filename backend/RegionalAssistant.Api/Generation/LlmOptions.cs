namespace RegionalAssistant.Api.Generation;

public sealed class LlmOptions
{
    public string BaseUrl { get; set; } = "";
    public string Model { get; set; } = "";
    public string? ApiKey { get; set; }

    /// <summary>"Authorization" sends a bearer token. Azure OpenAI keys go in "api-key".</summary>
    public string ApiKeyHeader { get; set; } = "Authorization";

    public int MaxTokens { get; set; } = 2000;

    /// <summary>Some newer models accept only "max_completion_tokens".</summary>
    public string MaxTokensField { get; set; } = "max_tokens";

    /// <summary>Leave empty for models that reject it.</summary>
    public double? Temperature { get; set; }

    public int FirstTokenTimeoutSeconds { get; set; } = 90;
    public int IdleTimeoutSeconds { get; set; } = 30;
}
