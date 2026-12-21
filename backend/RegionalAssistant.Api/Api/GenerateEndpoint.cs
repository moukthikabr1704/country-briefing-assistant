using RegionalAssistant.Api.Generation;
using RegionalAssistant.Api.Retrieval;

namespace RegionalAssistant.Api.Api;

public static class GenerateEndpoint
{
    public static Task HandleAsync(
        HttpContext context, ContextSelector selector, IChatModel model, ILoggerFactory loggers) =>
        RunEndpoint.ExecuteAsync<GenerateRequest>(
            context, loggers.CreateLogger("Generate"), r => r.RunId, async (request, stream, ct) =>
            {
                var briefing = RequestRules.CheckBriefing(request.Briefing);
                var priorities = RequestRules.CheckPriorities(request.Priorities);
                var messages = RequestRules.CheckMessages(request.Messages);

                var selection = selector.ForGeneration(briefing, priorities, messages);
                await stream.ReferencesAsync(selection.ToDtos(), ct);

                var prompt = PromptBuilder.Build(briefing, priorities, messages, selection.Chunks);
                var hasText = false;
                await foreach (var text in model.StreamAsync(prompt, ct))
                {
                    hasText |= !string.IsNullOrWhiteSpace(text);
                    await stream.DeltaAsync(text, ct);
                }

                if (!hasText)
                    throw new RunException("empty_response", "The model returned no text. Try again.", retryable: true);
            });
}
