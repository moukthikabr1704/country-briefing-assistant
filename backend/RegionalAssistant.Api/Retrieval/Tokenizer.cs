using System.Text.RegularExpressions;

namespace RegionalAssistant.Api.Retrieval;

/// <summary>Lowercases, drops filler words and strips common endings, so "flooding" matches "floods".</summary>
public static partial class Tokenizer
{
    private static readonly HashSet<string> StopWords = new((
        "a about above after again all also an and any are as at be because been before being below between both but " +
        "by can could did do does doing down during each enough few for from further get had has have having he her here him " +
        "his how i if in into is it its just like make many may me might more most much must my need no nor not now of " +
        "off on once one only or other our out over own per please same she should so some such tell than that the " +
        "their them then there these they this those through to too two three under until up us very was we were what " +
        "when where which while who whom why will with would you your " +
        // Words that describe the task or appear everywhere in this kind of material
        "region regional area country local approved priority recommendation recommend briefing practical next give " +
        "explain suggest improve reduce increase increasing support high low main")
        .Split(' ').Select(Stem));

    public static List<string> Tokenize(string text) =>
        Word().Matches(text.ToLowerInvariant())
            .Select(m => Stem(m.Value))
            .Where(t => t.Length > 1 && !StopWords.Contains(t))
            .ToList();

    internal static string Stem(string word)
    {
        var w = word;
        if (w.EndsWith("'s") || w.EndsWith("’s")) w = w[..^2];
        if (w.Length > 4 && w.EndsWith("ies")) w = w[..^3] + "y";
        else if (w.Length > 3 && w.EndsWith('s') && !w.EndsWith("ss") && !w.EndsWith("us")) w = w[..^1];

        foreach (var suffix in new[] { "ment", "ing", "ed", "er" })
        {
            if (w.Length - suffix.Length < 4 || !w.EndsWith(suffix)) continue;
            w = w[..^suffix.Length];
            if (w[^1] == w[^2] && w[^1] is not ('l' or 's')) w = w[..^1]; // planning -> plan
            break;
        }
        return w.Length > 4 && w.EndsWith('e') ? w[..^1] : w;
    }

    [GeneratedRegex(@"[\p{L}\p{N}]+(['’]\p{L}+)?")]
    private static partial Regex Word();
}
