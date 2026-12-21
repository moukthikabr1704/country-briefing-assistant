using RegionalAssistant.Api.Analysis;
using RegionalAssistant.Api.Retrieval;

namespace RegionalAssistant.Api.Api;

public static class AnalyzeEndpoint
{
    public static Task HandleAsync(
        HttpContext context, BriefingAnalyzer analyzer, ContextSelector selector,
        IConfiguration configuration, ILoggerFactory loggers)
    {
        // The analysis is rule-based and instant. The delay only makes the two steps visible.
        var delay = TimeSpan.FromMilliseconds(configuration.GetValue("Analysis:StepDelayMs", 0));

        return RunEndpoint.ExecuteAsync<AnalyzeRequest>(
            context, loggers.CreateLogger("Analyze"), r => r.RunId, async (request, stream, ct) =>
            {
                var briefing = RequestRules.CheckBriefing(request.Briefing);

                await stream.StepStartedAsync("analyze", "Reading the briefing", ct);
                await Task.Delay(delay, ct);
                var analysis = analyzer.Analyze(briefing);
                await stream.StepCompletedAsync("analyze", analysis.Summary, ct);

                await stream.StepStartedAsync("references", "Looking up reference material", ct);
                await Task.Delay(delay, ct);
                var selection = selector.ForAnalysis(briefing);
                await stream.ReferencesAsync(selection.ToDtos(), ct);
                await stream.StepCompletedAsync("references", selection.Summary, ct);

                await stream.PrioritiesAsync(analysis.Priorities, ct);
            });
    }
}
