namespace RegionalAssistant.Api.Api;

public sealed record Priority(string Id, string Text);

public sealed record Message(string Role, string Content);

public sealed record AnalyzeRequest(string? RunId, string? Briefing);

public sealed record GenerateRequest(
    string? RunId, string? Briefing, List<Priority>? Priorities, List<Message>? Messages);

public sealed record RunEvent(string RunId, int Seq, string Type, object Payload);

public sealed record ReferenceDto(string Id, string Source, string Text);

public sealed record StepStarted(string StepId, string Label);
public sealed record StepCompleted(string StepId, string Summary);
public sealed record ReferencesSelected(IReadOnlyList<ReferenceDto> References);
public sealed record PrioritiesProposed(IReadOnlyList<Priority> Priorities);
public sealed record ResponseDelta(string Text);
public sealed record RunCompleted;
public sealed record RunFailed(string Code, string Message, bool Retryable);
