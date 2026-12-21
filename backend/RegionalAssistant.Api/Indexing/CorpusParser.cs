using System.Text;
using System.Text.RegularExpressions;

namespace RegionalAssistant.Api.Indexing;

/// <summary>
/// Turns one plain-text or Markdown document into chunks, one per passage that makes sense on its own.
/// It only reads structure. Deciding what to trust or drop is <see cref="Curator"/>'s job.
/// </summary>
public static partial class CorpusParser
{
    private const int MergeUpToWords = 120;
    private const int SplitAboveWords = 220;
    private const string Months =
        "January|February|March|April|May|June|July|August|September|October|November|December";

    public static List<Chunk> Parse(string file, string text, string? defaultRegion)
    {
        var chunks = new List<Chunk>();
        var section = new Section { Region = defaultRegion };
        var ids = new HashSet<string>();

        foreach (var block in SplitBlocks(RemovePageFurniture(text)))
        {
            var lines = block;

            // A block can open with one or more headings before its text.
            while (lines.Count > 0 && ReadHeading(lines, section, defaultRegion) is { } next)
            {
                section = next;
                lines = lines[1..];
            }
            if (lines.Count == 0 || !section.Started) continue; // front matter above the first heading

            // "Regional Council, December 2024" alone under a heading covers the whole section.
            if (ProvenanceLine().Match(lines[0]) is { Success: true } p)
            {
                section.Publisher = p.Groups["who"].Value;
                section.Date = p.Groups["date"].Value;
                lines = lines[1..];
                if (lines.Count == 0) continue;
            }

            var body = string.Join(' ', lines);

            // "Received through the public form, March 2025. Not verified." describes the section; it isn't content.
            if (UnverifiedNotice().IsMatch(body))
            {
                section.Verified = false;
                section.Date = AnyDate().Match(body) is { Success: true } d ? d.Value : section.Date;
                continue;
            }

            foreach (var part in SplitLong(body))
                AddChunk(part);
        }
        return chunks;

        void AddChunk(string body)
        {
            var title = section.Title;
            var publisher = section.Publisher;
            var date = section.Date;
            string? label = null;

            if (LeadWithProvenance().Match(body) is { Success: true } lead)
            {
                // "Market access survey (Farmers' Cooperative, June 2023). Smallholder farmers ..."
                label = title = lead.Groups["title"].Value;
                (publisher, date) = (lead.Groups["who"].Value, lead.Groups["date"].Value);
                body = body[lead.Length..];
            }
            else if (LeadLabel().Match(body) is { Success: true } plan)
            {
                // "Transport. Priority goes to ..." under a shared heading
                label = plan.Groups["label"].Value;
                title = $"{section.Title}: {label}";
                body = body[plan.Length..];
            }

            if (TrailingProvenance().Match(body) is { Success: true } tail)
            {
                (publisher, date) = (tail.Groups["who"].Value, tail.Groups["date"].Value);
                body = body[..tail.Index];
            }

            // Short unlabelled paragraphs in one section belong together.
            var previous = chunks.LastOrDefault();
            if (label is null && previous is not null && previous.Section == section.Key
                && previous.Title == title && previous.Publisher == publisher && previous.Date == date
                && Words(previous.Body) + Words(body) <= MergeUpToWords)
            {
                chunks[^1] = previous with { Body = $"{previous.Body} {body}" };
                return;
            }

            chunks.Add(new Chunk
            {
                Id = UniqueId(label),
                Source = file,
                Region = section.Region
                    ?? throw new InvalidDataException(
                        $"{file}, section '{section.Title}': no region. Add the file to data/sources.json."),
                Section = section.Key,
                Title = title,
                Publisher = publisher,
                Date = date,
                Verified = section.Verified,
                Body = body.Trim(),
            });
        }

        string UniqueId(string? label)
        {
            var id = $"{Path.GetFileNameWithoutExtension(file)}#{section.Key}{(label is null ? "" : "/" + Slug(label))}";
            for (var n = 2; !ids.Add(id); n++) id = $"{id.Split('~')[0]}~{n}";
            return id;
        }
    }

    /// <summary>Drops page markers and the running header (the first line, repeated after each marker).</summary>
    private static List<string> RemovePageFurniture(string text)
    {
        var lines = text.ReplaceLineEndings("\n").Split('\n').Select(l => l.Trim()).ToList();
        var header = lines.FirstOrDefault(l => l.Length > 0);
        var firstAt = lines.IndexOf(header ?? "");
        return lines.Where((l, i) => !PageMarker().IsMatch(l) && (l != header || i == firstAt)).ToList();
    }

    private static IEnumerable<List<string>> SplitBlocks(List<string> lines)
    {
        var block = new List<string>();
        foreach (var line in lines.Append(""))
        {
            if (line.Length > 0)
            {
                // Markdown headings start a block even with no blank line above.
                if (line.StartsWith('#') && block.Count > 0) { yield return block; block = []; }
                block.Add(line);
            }
            else if (block.Count > 0)
            {
                yield return block;
                block = [];
            }
        }
    }

    private static Section? ReadHeading(List<string> block, Section current, string? defaultRegion)
    {
        var line = block[0];

        if (RegionHeading().Match(line) is { Success: true } r)
        {
            var name = r.Groups["name"].Value;
            var region = name.Contains("all regions", StringComparison.OrdinalIgnoreCase)
                ? Chunk.AllRegions
                : ToTitleCase(name);
            return new Section
            {
                Started = true, Region = region, RegionSlug = Slug(name),
                Key = Slug(name), Title = ToTitleCase(Parenthetical().Replace(name, "")),
            };
        }

        if (NumberedHeading().Match(line) is { Success: true } n && line.Length <= 110 && !line.EndsWith('.'))
            return WithProvenance(n.Groups["title"].Value, n.Groups["number"].Value);

        if (AnnexHeading().Match(line) is { Success: true } a)
            return WithProvenance(line, $"annex-{a.Groups["letter"].Value.ToLowerInvariant()}");

        if (MarkdownHeading().Match(line) is { Success: true } m)
        {
            // A level-one heading is the document's title, not a section.
            var title = m.Groups["title"].Value;
            return m.Groups["level"].Value.Length == 1
                ? new Section { Region = defaultRegion }
                : WithProvenance(title, Slug(Parenthetical().Replace(title, "")));
        }

        // "Transport" on a line of its own, with text below, inside a region.
        if (current.RegionSlug is not null && block.Count > 1 && TopicLine().IsMatch(line))
            return new Section
            {
                Started = true, Region = current.Region, RegionSlug = current.RegionSlug,
                Key = $"{current.RegionSlug}/{Slug(line)}", Title = line,
            };

        return null;

        Section WithProvenance(string title, string key)
        {
            var p = TrailingProvenance().Match(title);
            return new Section
            {
                Started = true, Region = defaultRegion, Key = key,
                Title = Tidy(p.Success ? title[..p.Index] : title),
                Publisher = p.Success ? p.Groups["who"].Value : null,
                Date = p.Success ? p.Groups["date"].Value : null,
            };
        }
    }

    private static IEnumerable<string> SplitLong(string body)
    {
        if (Words(body) <= SplitAboveWords) { yield return body; yield break; }

        var part = new StringBuilder();
        foreach (var sentence in Sentences(body))
        {
            if (part.Length > 0 && Words(part.ToString()) + Words(sentence) > MergeUpToWords)
            {
                yield return part.ToString();
                part.Clear();
            }
            part.Append(part.Length > 0 ? " " : "").Append(sentence);
        }
        if (part.Length > 0) yield return part.ToString();
    }

    public static string[] Sentences(string text) => SentenceBreak().Split(text);

    private static int Words(string s) => s.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;

    private static string Slug(string s) => NonWord().Replace(s.ToLowerInvariant(), "-").Trim('-');

    private static string Tidy(string s) => s.Any(char.IsLower) ? s.Trim() : ToTitleCase(s);

    private static string ToTitleCase(string s)
    {
        s = s.Trim().ToLowerInvariant();
        return Regex.Replace(s, @"(^|[\s(–-])\p{L}", m => m.Value.ToUpperInvariant());
    }

    private sealed class Section
    {
        public bool Started { get; init; }
        public string? Region { get; init; }
        public string? RegionSlug { get; init; }
        public string Key { get; init; } = "";
        public string Title { get; init; } = "";
        public string? Publisher { get; set; }
        public string? Date { get; set; }
        public bool Verified { get; set; } = true;
    }

    [GeneratedRegex(@"^-{2,}\s*page\s+\d+\s*-{2,}$", RegexOptions.IgnoreCase)]
    private static partial Regex PageMarker();

    [GeneratedRegex(@"^==\s*(?<name>.+?)\s*==$")]
    private static partial Regex RegionHeading();

    [GeneratedRegex(@"^(?<number>\d+(\.\d+)*)\.?\s+(?<title>\p{Lu}.+)$")]
    private static partial Regex NumberedHeading();

    [GeneratedRegex(@"^ANNEX\s+(?<letter>[A-Z])\b", RegexOptions.IgnoreCase)]
    private static partial Regex AnnexHeading();

    [GeneratedRegex(@"^(?<level>#{1,6})\s+(?<title>.+)$")]
    private static partial Regex MarkdownHeading();

    [GeneratedRegex(@"^\p{Lu}[\p{L} ]{2,40}$")]
    private static partial Regex TopicLine();

    [GeneratedRegex(@"^(?<who>[^.()]+), (?<date>(" + Months + @") \d{4})$")]
    private static partial Regex ProvenanceLine();

    [GeneratedRegex(@"^(?<title>\p{Lu}[^.()]{3,80}) \((?<who>[^()]+), (?<date>(" + Months + @") \d{4})\)\.\s+")]
    private static partial Regex LeadWithProvenance();

    [GeneratedRegex(@"\s*\((?<who>[^()]+), (?<date>(" + Months + @") \d{4})\)\.?$")]
    private static partial Regex TrailingProvenance();

    [GeneratedRegex(@"^(?<label>\p{Lu}\p{Ll}+)\.\s+(?=\p{Lu})")]
    private static partial Regex LeadLabel();

    [GeneratedRegex(@"^[^.]{0,120}\.\s+(Not verified|Unverified)\.$", RegexOptions.IgnoreCase)]
    private static partial Regex UnverifiedNotice();

    [GeneratedRegex("(" + Months + @") \d{4}")]
    private static partial Regex AnyDate();

    [GeneratedRegex(@"\s*\([^)]*\)")]
    private static partial Regex Parenthetical();

    [GeneratedRegex(@"(?<=[.!?])\s+(?=\p{Lu}|\d)")]
    private static partial Regex SentenceBreak();

    [GeneratedRegex(@"[^\p{L}\p{N}]+")]
    private static partial Regex NonWord();
}
