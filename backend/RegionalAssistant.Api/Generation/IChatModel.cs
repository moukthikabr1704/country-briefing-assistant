namespace RegionalAssistant.Api.Generation;

public sealed record ChatMessage(string Role, string Content);

/// <summary>
/// The only thing the rest of the app knows about a model provider. Implementations throw
/// <see cref="Api.RunException"/> for failures the user should hear about.
/// </summary>
public interface IChatModel
{
    IAsyncEnumerable<string> StreamAsync(IReadOnlyList<ChatMessage> messages, CancellationToken ct);
}
