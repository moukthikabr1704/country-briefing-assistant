using System.Text.Json.Serialization;

namespace RegionalAssistant.Api.Indexing;

public enum ChunkStatus
{
    Active,
    Superseded,
    Duplicate,
}

/// <summary>One self-contained passage with the facts needed to filter it, rank it and cite it.</summary>
public sealed record Chunk
{
    public const string AllRegions = "All regions";

    public required string Id { get; init; }
    public required string Source { get; init; }
    public required string Region { get; init; }
    public required string Section { get; init; }
    public required string Title { get; init; }
    public string? Publisher { get; init; }
    public string? Date { get; init; }
    public bool Verified { get; init; } = true;
    public ChunkStatus Status { get; init; } = ChunkStatus.Active;
    public string? StatusReason { get; init; }

    /// <summary>The passage alone. This is what gets searched, together with the title.</summary>
    public required string Body { get; init; }

    /// <summary>Exactly what the model and the user see: a provenance line, then the passage.</summary>
    [JsonIgnore]
    public string Text
    {
        get
        {
            var provenance = new[] { Region, Title, Publisher, Date, Verified ? null : "UNVERIFIED" };
            return $"{string.Join(" | ", provenance.Where(p => !string.IsNullOrEmpty(p)))}\n{Body}";
        }
    }
}

public sealed record ReferenceIndex(
    string CorpusHash, IReadOnlyList<string> Regions, IReadOnlyList<Chunk> Chunks);

/// <summary>An entry in data/sources.json. Region is the default for passages with no region heading of their own.</summary>
public sealed record SourceEntry(string File, string? Region);
