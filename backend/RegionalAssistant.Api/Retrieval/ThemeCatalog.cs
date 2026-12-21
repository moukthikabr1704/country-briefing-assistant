using RegionalAssistant.Api.Infrastructure;

namespace RegionalAssistant.Api.Retrieval;

/// <summary>
/// A subject the assistant knows about (data/themes.json).
/// Triggers recognise it, both in a briefing and in a search. Aliases are looser everyday words that
/// recognise it in a search only. Related words are added to a search once the theme is recognised.
/// Priority is what the analysis step proposes.
/// A theme without a Priority is a constraint, such as funding: looked up, but never proposed as a goal.
/// </summary>
public sealed record Theme(string Id, string[] Triggers, string[] Aliases, string[] Related, string? Priority);

public sealed class ThemeCatalog
{
    private readonly List<(Theme Theme, HashSet<string> Triggers, HashSet<string> Cues, HashSet<string> Related)> _themes;

    public ThemeCatalog(IEnumerable<Theme> themes) =>
        _themes = themes.Select(t => (t, Stems(t.Triggers), Stems([.. t.Triggers, .. t.Aliases]), Stems(t.Related))).ToList();

    public static ThemeCatalog Load(string path) => new(Json.ReadFile<List<Theme>>(path));

    /// <summary>Themes in the order the text mentions them.</summary>
    public List<Theme> Mentioned(string text)
    {
        var tokens = Tokenizer.Tokenize(text);
        return _themes
            .Select(t => (t.Theme, At: tokens.FindIndex(t.Triggers.Contains)))
            .Where(t => t.At >= 0)
            .OrderBy(t => t.At)
            .Select(t => t.Theme)
            .ToList();
    }

    /// <summary>Words related to the query that the query does not already contain.</summary>
    public HashSet<string> Expand(IReadOnlyCollection<string> tokens)
    {
        var extra = new HashSet<string>();
        foreach (var (_, triggers, cues, related) in _themes)
        {
            if (!tokens.Any(cues.Contains)) continue;
            extra.UnionWith(triggers);
            extra.UnionWith(related);
        }
        extra.ExceptWith(tokens);
        return extra;
    }

    private static HashSet<string> Stems(string[] words) => words.SelectMany(Tokenizer.Tokenize).ToHashSet();
}
