using System.Text.RegularExpressions;
using RegionalAssistant.Api.Api;
using RegionalAssistant.Api.Indexing;

namespace RegionalAssistant.Api.Retrieval;

public sealed record Selection(IReadOnlyList<Chunk> Chunks, IReadOnlySet<string> Regions)
{
    public List<ReferenceDto> ToDtos() => Chunks.Select(c => new ReferenceDto(c.Id, c.Source, c.Text)).ToList();

    public string Summary
    {
        get
        {
            var named = Regions.Where(r => r != Chunk.AllRegions).ToList();
            if (named.Count == 0)
                return "The briefing doesn't name a region in the index, so only general guidance applies";
            var passages = Chunks.Count == 1 ? "1 passage" : $"{Chunks.Count} passages";
            return $"Found {passages} for {string.Join(" and ", named)}";
        }
    }
}

/// <summary>
/// Decides what to search for. Each need (a priority, a clause of the briefing) gets its own search, and
/// results are taken in turns, so one wordy subject can't push the others out of the prompt.
/// </summary>
public sealed partial class ContextSelector(Retriever retriever, ReferenceIndex index, ThemeCatalog themes)
{
    private const int MaxReferences = 8;
    private const int MaxFollowUpReferences = 6;

    public Selection ForAnalysis(string briefing)
    {
        var regions = RegionsNamedIn(briefing);
        var found = TakeTurns(Clauses(briefing).Select(c => retriever.Search(c, regions, 3)));
        return new Selection(WithGuidance(found), regions);
    }

    public Selection ForGeneration(string briefing, IReadOnlyList<Priority> priorities, IReadOnlyList<Message> messages)
    {
        var question = messages[^1].Content;
        var regions = RegionsNamedIn($"{briefing}\n{question}");
        var isFollowUp = messages.Any(m => m.Role == "assistant");
        var byPriority = priorities.Select(p => retriever.Search(p.Text, regions, 3)).ToList();

        if (isFollowUp)
        {
            // The question decides. The priorities only step in when it names no subject, as in "make it shorter".
            var answers = retriever.Search(question, regions, 4).Select(s => s.Chunk).ToList();
            var chunks = answers.Count > 0 ? answers : TakeTurns(byPriority).Take(MaxFollowUpReferences).ToList();
            return new Selection(chunks, regions);
        }

        // The approved priorities decide. From the briefing itself only constraints, such as funding, are added:
        // a subject the user removed from the priorities should not come back through the briefing.
        var constraints = themes.Mentioned(briefing)
            .Where(t => t.Priority is null)
            .Select(t => retriever.Search(string.Join(' ', t.Triggers), regions, 1));
        return new Selection(WithGuidance(TakeTurns(byPriority.Concat(constraints))), regions);
    }

    /// <summary>The regions named in the text, plus guidance that applies everywhere.</summary>
    public IReadOnlySet<string> RegionsNamedIn(string text) =>
        index.Regions
            .Where(r => Regex.IsMatch(text, $@"\b{Regex.Escape(r)}\b", RegexOptions.IgnoreCase))
            .Append(Chunk.AllRegions)
            .ToHashSet();

    /// <summary>General guidance sets rules for any recommendation, so it is always included.</summary>
    private List<Chunk> WithGuidance(IEnumerable<Chunk> found)
    {
        var guidance = retriever.InRegion(Chunk.AllRegions).Take(2).ToList();
        return found.Where(c => c.Region != Chunk.AllRegions)
            .Take(MaxReferences - guidance.Count)
            .Concat(guidance)
            .ToList();
    }

    private static IEnumerable<Chunk> TakeTurns(IEnumerable<List<ScoredChunk>> searches)
    {
        var lists = searches.ToList();
        var longest = lists.Select(l => l.Count).DefaultIfEmpty().Max();
        return Enumerable.Range(0, longest)
            .SelectMany(rank => lists.Where(l => l.Count > rank).Select(l => l[rank].Chunk))
            .DistinctBy(c => c.Id);
    }

    private static IEnumerable<string> Clauses(string briefing) =>
        ClauseBreak().Split(briefing).Where(c => Tokenizer.Tokenize(c).Count > 0);

    [GeneratedRegex(@"[.;:!?\n]+|,\s*(and\s+)?")]
    private static partial Regex ClauseBreak();
}
