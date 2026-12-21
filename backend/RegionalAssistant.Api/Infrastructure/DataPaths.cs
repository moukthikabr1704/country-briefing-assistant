namespace RegionalAssistant.Api.Infrastructure;

public sealed record DataPaths(string RepoRoot, string Data)
{
    public string Corpus => Path.Combine(Data, "corpus");
    public string Sources => Path.Combine(Data, "sources.json");
    public string Themes => Path.Combine(Data, "themes.json");
    public string Index => Path.Combine(Data, "index", "index.json");
    public string CurationReport => Path.Combine(Data, "index", "curation-report.md");
    public string RetrievalCases => Path.Combine(Data, "eval", "retrieval-cases.json");

    /// <summary>Walks up from the working directory, then the binaries, so commands work from any folder in the repo.</summary>
    public static DataPaths Locate()
    {
        foreach (var start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            for (var dir = new DirectoryInfo(start); dir is not null; dir = dir.Parent)
            {
                if (File.Exists(Path.Combine(dir.FullName, "data", "sources.json")))
                    return new DataPaths(dir.FullName, Path.Combine(dir.FullName, "data"));
            }
        }
        throw new InvalidOperationException("Could not find data/sources.json. Run from inside the repository.");
    }
}
