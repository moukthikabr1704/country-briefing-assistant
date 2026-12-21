using System.Text.Json;
using RegionalAssistant.Api.Infrastructure;

namespace RegionalAssistant.Api.Api;

/// <summary>
/// Writes one run as server-sent events. Owns the two rules every run must keep:
/// seq always increases, and nothing follows a terminal event.
/// </summary>
public sealed class RunStream(HttpResponse response, string runId)
{
    private int _seq;

    public bool Ended { get; private set; }

    public Task StepStartedAsync(string stepId, string label, CancellationToken ct) =>
        SendAsync("step.started", new StepStarted(stepId, label), ct);

    public Task StepCompletedAsync(string stepId, string summary, CancellationToken ct) =>
        SendAsync("step.completed", new StepCompleted(stepId, summary), ct);

    public Task ReferencesAsync(IReadOnlyList<ReferenceDto> references, CancellationToken ct) =>
        SendAsync("references.selected", new ReferencesSelected(references), ct);

    public Task PrioritiesAsync(IReadOnlyList<Priority> priorities, CancellationToken ct) =>
        SendAsync("priorities.proposed", new PrioritiesProposed(priorities), ct);

    public Task DeltaAsync(string text, CancellationToken ct) =>
        SendAsync("response.delta", new ResponseDelta(text), ct);

    public Task CompleteAsync(CancellationToken ct) => EndAsync("run.completed", new RunCompleted(), ct);

    public Task FailAsync(string code, string message, bool retryable, CancellationToken ct) =>
        EndAsync("run.failed", new RunFailed(code, message, retryable), ct);

    private async Task EndAsync(string type, object payload, CancellationToken ct)
    {
        await SendAsync(type, payload, ct);
        Ended = true;
    }

    private async Task SendAsync(string type, object payload, CancellationToken ct)
    {
        if (Ended) throw new InvalidOperationException($"Cannot send {type}: run {runId} has ended.");

        var json = JsonSerializer.Serialize(new RunEvent(runId, ++_seq, type, payload), Json.Web);
        await response.WriteAsync($"data: {json}\n\n", ct);
        await response.Body.FlushAsync(ct);
    }
}
