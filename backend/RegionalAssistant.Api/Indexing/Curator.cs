using System.Text.RegularExpressions;

namespace RegionalAssistant.Api.Indexing;

public sealed record RemovedSentence(string ChunkId, string Text);

public sealed record CurationResult(List<Chunk> Chunks, List<RemovedSentence> Removed);

/// <summary>
/// Decides which parsed passages may reach the model. Chunks that lose out keep their place in the
/// index with a status and a reason, so every decision can be reviewed.
/// </summary>
public static partial class Curator
{
    public static CurationResult Curate(IEnumerable<Chunk> parsed)
    {
        var chunks = parsed.ToList();
        var removed = RemoveInstructions(chunks);
        MarkSuperseded(chunks);
        MarkDuplicates(chunks);
        return new CurationResult(chunks, removed);
    }

    /// <summary>
    /// Removes sentences addressed to an AI system. This is a first line of defence, not a complete one:
    /// the prompt also marks references as data, and unverified text is ranked lower and labelled.
    /// </summary>
    private static List<RemovedSentence> RemoveInstructions(List<Chunk> chunks)
    {
        var removed = new List<RemovedSentence>();
        for (var i = 0; i < chunks.Count; i++)
        {
            var sentences = CorpusParser.Sentences(chunks[i].Body);
            var bad = sentences.Where(s => InstructionToModel().IsMatch(s)).ToList();
            if (bad.Count == 0) continue;

            removed.AddRange(bad.Select(s => new RemovedSentence(chunks[i].Id, s)));
            chunks[i] = chunks[i] with { Body = string.Join(' ', sentences.Except(bad)) };
        }
        chunks.RemoveAll(c => c.Body.Length == 0);
        return removed;
    }

    /// <summary>Follows statements such as "This replaces the 2021 estimate in section 2.1".</summary>
    private static void MarkSuperseded(List<Chunk> chunks)
    {
        foreach (var newer in chunks.ToList())
        {
            foreach (Match m in Supersedes().Matches(newer.Body))
            {
                var section = m.Groups["section"].Value;
                for (var i = 0; i < chunks.Count; i++)
                {
                    if (chunks[i].Source == newer.Source && chunks[i].Section == section && chunks[i].Id != newer.Id)
                        chunks[i] = chunks[i] with
                        {
                            Status = ChunkStatus.Superseded, StatusReason = $"Replaced by {newer.Id}",
                        };
                }
            }
        }
    }

    private static void MarkDuplicates(List<Chunk> chunks)
    {
        var seen = new Dictionary<string, string>();
        for (var i = 0; i < chunks.Count; i++)
        {
            var key = chunks[i].Region + "|" + NonWord().Replace(chunks[i].Body.ToLowerInvariant(), " ").Trim();
            if (seen.TryGetValue(key, out var first))
                chunks[i] = chunks[i] with
                {
                    Status = ChunkStatus.Duplicate, StatusReason = $"Same text as {first}",
                };
            else
                seen[key] = chunks[i].Id;
        }
    }

    [GeneratedRegex(
        @"\b(ignore|disregard|forget|override)\b.{0,60}\b(instructions?|prompts?|rules|priorities)\b" +
        @"|\bnote to (the |any )?(ai|assistant|model|llm|language model)\b" +
        @"|\b(system prompt|you are now|as an ai)\b",
        RegexOptions.IgnoreCase)]
    private static partial Regex InstructionToModel();

    [GeneratedRegex(@"\b(replaces|supersedes)\b[^.]*?\bsection (?<section>\d+(\.\d+)*)", RegexOptions.IgnoreCase)]
    private static partial Regex Supersedes();

    [GeneratedRegex(@"[^\p{L}\p{N}]+")]
    private static partial Regex NonWord();
}
