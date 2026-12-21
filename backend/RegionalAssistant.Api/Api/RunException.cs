namespace RegionalAssistant.Api.Api;

/// <summary>An expected failure. Its message is written for the user and is safe to send to the browser.</summary>
public sealed class RunException(string code, string message, bool retryable, Exception? inner = null)
    : Exception(message, inner)
{
    public string Code { get; } = code;
    public bool Retryable { get; } = retryable;

    public static RunException Invalid(string message) => new("invalid_request", message, retryable: false);
}
