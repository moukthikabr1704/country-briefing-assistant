namespace RegionalAssistant.Api.Api;

public static class RequestRules
{
    public const int MaxBriefing = 6000;
    public const int MaxPriorities = 10;
    public const int MaxPriorityText = 300;
    public const int MaxMessages = 40;
    public const int MaxMessageText = 12000;

    public static void CheckRunId(string? runId)
    {
        if (string.IsNullOrWhiteSpace(runId) || runId.Length > 100)
            throw RunException.Invalid("runId is required and must be at most 100 characters.");
    }

    public static string CheckBriefing(string? briefing)
    {
        if (string.IsNullOrWhiteSpace(briefing)) throw RunException.Invalid("Enter a briefing first.");
        if (briefing.Length > MaxBriefing)
            throw RunException.Invalid($"The briefing is too long. Keep it under {MaxBriefing} characters.");
        return briefing.Trim();
    }

    public static List<Priority> CheckPriorities(List<Priority>? priorities)
    {
        if (priorities is not { Count: > 0 } || priorities.Any(p => string.IsNullOrWhiteSpace(p?.Text)))
            throw RunException.Invalid("Approve at least one priority, and leave none of them blank.");
        if (priorities.Count > MaxPriorities || priorities.Any(p => p.Text.Length > MaxPriorityText))
            throw RunException.Invalid(
                $"Use at most {MaxPriorities} priorities of up to {MaxPriorityText} characters each.");
        return priorities;
    }

    public static List<Message> CheckMessages(List<Message>? messages)
    {
        if (messages is not { Count: > 0 }
            || messages.Any(m => m is null || string.IsNullOrWhiteSpace(m.Content) || m.Role is not ("user" or "assistant"))
            || messages[^1].Role != "user")
            throw RunException.Invalid("messages must be user or assistant turns, ending with a user message.");
        if (messages.Count > MaxMessages || messages.Any(m => m.Content.Length > MaxMessageText))
            throw RunException.Invalid("The conversation is too long. Start a new set of recommendations.");
        return messages;
    }
}
