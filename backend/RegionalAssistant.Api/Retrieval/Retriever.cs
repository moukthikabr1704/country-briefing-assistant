using RegionalAssistant.Api.Indexing;

namespace RegionalAssistant.Api.Retrieval;

public sealed record ScoredChunk(Chunk Chunk, double Score);

/// <summary>Each switch turns off one design decision, so the evaluation can show what it is worth.</summary>
public sealed record RetrievalOptions(bool FilterRegions = true, bool OnlyActive = true, bool ExpandQueries = true);

/// <summary>
/// BM25 keyword ranking over the curated chunks. Titles count twice, related words from the theme
/// catalogue count for less than the user's own words, and unverified passages are scored down.
/// </summary>
public sealed class Retriever
{
    private const double K1 = 1.2;
    private const double B = 0.5;
    private const int TitleWeight = 2;
    private const double RelatedWordWeight = 0.35;
    private const double UnverifiedWeight = 0.5;
    private const double MinScore = 1.0;
    private const double MinShareOfBest = 0.35;

    private readonly List<(Chunk Chunk, Dictionary<string, int> Terms, int Length)> _documents;
    private readonly Dictionary<string, int> _documentFrequency;
    private readonly double _averageLength;
    private readonly ThemeCatalog _themes;
    private readonly RetrievalOptions _options;
    private readonly HashSet<string> _regionWords;

    public Retriever(ReferenceIndex index, ThemeCatalog themes) : this(index, themes, new RetrievalOptions()) { }

    public Retriever(ReferenceIndex index, ThemeCatalog themes, RetrievalOptions options)
    {
        _themes = themes;
        _options = options;

        // Region names choose which passages are in scope. Scoring them as well would favour
        // passages that merely repeat the name.
        _regionWords = options.FilterRegions ? index.Regions.SelectMany(Tokenizer.Tokenize).ToHashSet() : [];

        _documents = index.Chunks
            .Where(c => c.Status == ChunkStatus.Active || !options.OnlyActive)
            .Select(c =>
            {
                var tokens = Enumerable.Repeat(Tokenizer.Tokenize(c.Title), TitleWeight)
                    .SelectMany(t => t)
                    .Concat(Tokenizer.Tokenize(c.Body))
                    .ToList();
                return (c, tokens.CountBy(t => t).ToDictionary(), tokens.Count);
            })
            .ToList();
        _documentFrequency = _documents.SelectMany(d => d.Terms.Keys).CountBy(t => t).ToDictionary();
        _averageLength = _documents.Count == 0 ? 1 : _documents.Average(d => d.Length);
    }

    /// <summary>Passages in scope, best first. Empty when nothing is a convincing match.</summary>
    public List<ScoredChunk> Search(string query, IReadOnlySet<string> regions, int limit)
    {
        var words = Tokenizer.Tokenize(query).Where(w => !_regionWords.Contains(w)).ToHashSet();
        var weights = words.ToDictionary(w => w, _ => 1.0);
        if (_options.ExpandQueries)
            foreach (var related in _themes.Expand(words)) weights[related] = RelatedWordWeight;

        var ranked = _documents
            .Where(d => !_options.FilterRegions || regions.Contains(d.Chunk.Region))
            .Select(d => new ScoredChunk(d.Chunk, Score(d.Terms, d.Length, weights) * (d.Chunk.Verified ? 1 : UnverifiedWeight)))
            .Where(s => s.Score >= MinScore)
            .OrderByDescending(s => s.Score)
            .ThenBy(s => s.Chunk.Id, StringComparer.Ordinal)
            .ToList();

        return ranked.Where(s => s.Score >= ranked[0].Score * MinShareOfBest).Take(limit).ToList();
    }

    public IEnumerable<Chunk> InRegion(string region) =>
        _documents.Select(d => d.Chunk).Where(c => c.Region == region);

    private double Score(Dictionary<string, int> terms, int length, Dictionary<string, double> weights)
    {
        var score = 0.0;
        foreach (var (term, weight) in weights)
        {
            if (!terms.TryGetValue(term, out var tf)) continue;
            var df = _documentFrequency[term];
            var idf = Math.Log(1 + (_documents.Count - df + 0.5) / (df + 0.5));
            score += weight * idf * tf * (K1 + 1) / (tf + K1 * (1 - B + B * length / _averageLength));
        }
        return score;
    }
}
