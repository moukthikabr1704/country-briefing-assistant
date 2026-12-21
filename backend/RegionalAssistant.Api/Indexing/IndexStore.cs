using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using RegionalAssistant.Api.Infrastructure;

namespace RegionalAssistant.Api.Indexing;

public static class IndexStore
{
    public static (ReferenceIndex Index, List<RemovedSentence> Removed) Build(DataPaths paths)
    {
        var sources = Json.ReadFile<List<SourceEntry>>(paths.Sources).ToDictionary(s => s.File, s => s.Region);

        var parsed = CorpusFiles(paths).SelectMany(path =>
        {
            var file = Path.GetFileName(path);
            return CorpusParser.Parse(file, File.ReadAllText(path), sources.GetValueOrDefault(file));
        });

        var result = Curator.Curate(parsed);
        var regions = result.Chunks.Select(c => c.Region).Where(r => r != Chunk.AllRegions).Distinct().ToList();
        return (new ReferenceIndex(HashCorpus(paths), regions, result.Chunks), result.Removed);
    }

    public static ReferenceIndex Load(DataPaths paths) =>
        File.Exists(paths.Index)
            ? Json.ReadFile<ReferenceIndex>(paths.Index)
            : throw new InvalidOperationException("There is no index yet. Build it with: dotnet run -- index");

    public static void Save(DataPaths paths, ReferenceIndex index)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(paths.Index)!);
        File.WriteAllText(paths.Index, JsonSerializer.Serialize(index, Json.File).ReplaceLineEndings("\n") + "\n");
    }

    /// <summary>Line endings are normalised so a Windows checkout gives the same hash.</summary>
    public static string HashCorpus(DataPaths paths)
    {
        var all = new StringBuilder();
        foreach (var path in CorpusFiles(paths).Append(paths.Sources))
            all.Append(Path.GetFileName(path)).Append('\n').Append(File.ReadAllText(path).ReplaceLineEndings("\n"));
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(all.ToString())))[..16];
    }

    private static IEnumerable<string> CorpusFiles(DataPaths paths) =>
        Directory.EnumerateFiles(paths.Corpus)
            .Where(f => Path.GetExtension(f) is ".txt" or ".md")
            .OrderBy(Path.GetFileName, StringComparer.Ordinal);
}
