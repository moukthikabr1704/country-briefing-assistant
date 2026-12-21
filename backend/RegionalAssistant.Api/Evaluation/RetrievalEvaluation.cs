using RegionalAssistant.Api.Api;
using RegionalAssistant.Api.Indexing;
using RegionalAssistant.Api.Infrastructure;
using RegionalAssistant.Api.Retrieval;

namespace RegionalAssistant.Api.Evaluation;

/// <summary>
/// One labelled request. With no priorities it runs as an analysis; with a question, as a follow-up.
/// Expect must be found, Acceptable may be, and anything returned that matches Forbid is a failure.
/// </summary>
public sealed record RetrievalCase(
    string Id, string Set, string Briefing, string[]? Priorities, string? Question,
    string[] Expect, string[]? Acceptable, string[]? Forbid);

public sealed record RetrievalScore(double Recall, double Precision, int Forbidden, List<string> Problems);

public static class RetrievalEvaluation
{
    private const string GuidancePrefix = "other-regions-and-guidance#general-guidance";

    public static int Run(DataPaths paths, TextWriter output)
    {
        var index = IndexStore.Load(paths);
        var themes = ThemeCatalog.Load(paths.Themes);
        var cases = Json.ReadFile<List<RetrievalCase>>(paths.RetrievalCases);

        (string Name, RetrievalOptions Options)[] variants =
        [
            ("As shipped", new()),
            ("Without region filter", new(FilterRegions: false)),
            ("Without dropping old and duplicate passages", new(OnlyActive: false)),
            ("Without related words", new(ExpandQueries: false)),
            ("None of the three", new(false, false, false)),
        ];

        foreach (var set in cases.GroupBy(c => c.Set))
        {
            output.WriteLine($"\n{set.Key} ({set.Count()} cases)");
            output.WriteLine($"{"",-46}{"recall",8}{"precision",11}{"forbidden",11}");
            foreach (var (name, options) in variants)
            {
                var s = Score(index, themes, options, set);
                output.WriteLine($"{name,-46}{s.Recall,8:P0}{s.Precision,11:P0}{s.Forbidden,11}");
            }
        }

        var shipped = Score(index, themes, new(), cases);
        output.WriteLine("\nProblems as shipped:");
        foreach (var problem in shipped.Problems.DefaultIfEmpty("none")) output.WriteLine($"  {problem}");
        return shipped.Forbidden == 0 ? 0 : 1;
    }

    public static RetrievalScore Score(
        ReferenceIndex index, ThemeCatalog themes, RetrievalOptions options, IEnumerable<RetrievalCase> cases)
    {
        var selector = new ContextSelector(new Retriever(index, themes, options), index, themes);
        int expected = 0, found = 0, returned = 0, relevant = 0, forbidden = 0;
        var problems = new List<string>();

        foreach (var c in cases)
        {
            // General guidance is always added by design, so it says nothing about ranking.
            var ids = Select(selector, c).Select(r => r.Id)
                .Where(id => !id.StartsWith(GuidancePrefix)).ToList();
            string[] wanted = [.. c.Expect, .. c.Acceptable ?? []];

            var missing = c.Expect.Where(e => !ids.Contains(e)).ToList();
            var banned = ids.Where(id => (c.Forbid ?? []).Any(id.StartsWith)).ToList();
            var extra = ids.Except(wanted).Except(banned).ToList();

            expected += c.Expect.Length;
            found += c.Expect.Length - missing.Count;
            returned += ids.Count;
            relevant += ids.Count(wanted.Contains);
            forbidden += banned.Count;
            problems.AddRange(missing.Select(m => $"{c.Id}: missed {m}"));
            problems.AddRange(banned.Select(b => $"{c.Id}: returned forbidden {b}"));
            problems.AddRange(extra.Select(x => $"{c.Id}: off topic {x}"));
        }

        return new RetrievalScore(
            expected == 0 ? 1 : (double)found / expected, returned == 0 ? 1 : (double)relevant / returned, forbidden, problems);
    }

    private static IReadOnlyList<Chunk> Select(ContextSelector selector, RetrievalCase c)
    {
        if (c.Priorities is null) return selector.ForAnalysis(c.Briefing).Chunks;

        var priorities = c.Priorities.Select((text, i) => new Priority($"p{i}", text)).ToList();
        List<Message> messages = c.Question is null
            ? [new("user", "Write recommendations for the approved priorities.")]
            : [new("user", "Write recommendations."), new("assistant", "..."), new("user", c.Question)];
        return selector.ForGeneration(c.Briefing, priorities, messages).Chunks;
    }
}
