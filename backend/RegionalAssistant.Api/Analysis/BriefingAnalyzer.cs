using RegionalAssistant.Api.Api;
using RegionalAssistant.Api.Retrieval;

namespace RegionalAssistant.Api.Analysis;

public sealed record BriefingAnalysis(IReadOnlyList<Priority> Priorities, string Summary);

/// <summary>
/// The mocked analysis: it spots known themes in the briefing instead of calling a model.
/// It reads the real text, so a different briefing gives different priorities.
/// </summary>
public sealed class BriefingAnalyzer(ThemeCatalog themes)
{
    private const int MaxPriorities = 4;

    public BriefingAnalysis Analyze(string briefing)
    {
        var priorities = themes.Mentioned(briefing)
            .Where(t => t.Priority is not null)
            .Take(MaxPriorities)
            .Select(t => new Priority(t.Id, t.Priority!))
            .ToList();

        return new BriefingAnalysis(priorities, priorities.Count switch
        {
            0 => "No familiar theme found in the briefing",
            1 => "Found 1 theme in the briefing",
            var n => $"Found {n} themes in the briefing",
        });
    }
}
