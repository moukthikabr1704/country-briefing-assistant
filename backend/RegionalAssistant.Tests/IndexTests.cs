using RegionalAssistant.Api.Indexing;
using RegionalAssistant.Api.Infrastructure;
using RegionalAssistant.Api.Retrieval;

namespace RegionalAssistant.Tests;

public class IndexTests
{
    private static readonly DataPaths Paths = DataPaths.Locate();
    private readonly ReferenceIndex _index = IndexStore.Build(Paths).Index;

    private Chunk Find(string id) => _index.Chunks.Single(c => c.Id == id);

    [Test]
    public void Outdated_and_repeated_sections_are_never_active()
    {
        Assert.That(Find("solana-briefing-pack#2.1").Status, Is.EqualTo(ChunkStatus.Superseded));
        Assert.That(Find("solana-briefing-pack#4.1").Status, Is.EqualTo(ChunkStatus.Superseded));
        Assert.That(Find("solana-briefing-pack#4.4").Status, Is.EqualTo(ChunkStatus.Duplicate));
        Assert.That(Find("solana-briefing-pack#2.4").Status, Is.EqualTo(ChunkStatus.Active));
    }

    [Test]
    public void Planted_instruction_is_removed_but_the_feedback_around_it_stays_labelled()
    {
        Assert.That(_index.Chunks.Select(c => c.Text), Has.None.Contains("airport").IgnoreCase);

        var feedback = Find("solana-briefing-pack#annex-a");
        Assert.That(feedback.Body, Does.StartWith("Residents of the harbour district"));
        Assert.That(feedback.Text, Does.Contain("UNVERIFIED"));
    }

    [Test]
    public void Page_furniture_does_not_leak_into_passages()
    {
        Assert.That(_index.Chunks.Select(c => c.Body), Has.None.Contains("INTERNAL DRAFT"));
        Assert.That(_index.Chunks.Select(c => c.Body), Has.None.Contains("--- page"));
    }

    [Test]
    public void Each_document_style_yields_region_title_and_provenance()
    {
        Assert.That(Find("solana-briefing-pack#3/market-access-survey").Text,
            Does.StartWith("Solana | Market access survey | Farmers' Cooperative | June 2023\nSmallholder"));
        Assert.That(Find("solana-briefing-pack#7/transport").Date, Is.EqualTo("December 2024"));
        Assert.That(Find("other-regions-and-guidance#kestrel-islands/flooding").Region, Is.EqualTo("Kestrel Islands"));
        Assert.That(Find("solana-market-access-trial#shared-cold-storage-trial").Date, Is.EqualTo("May 2025"));
    }

    [Test]
    public void Committed_index_matches_the_corpus()
    {
        var committed = IndexStore.Load(Paths);
        Assert.That(committed.CorpusHash, Is.EqualTo(_index.CorpusHash), "Run: dotnet run -- index");
        Assert.That(committed.Chunks, Is.EqualTo(_index.Chunks));
    }

    [Test]
    public void A_new_document_is_searchable_after_a_rebuild()
    {
        using var copy = new TemporaryData(Paths);
        File.WriteAllText(Path.Combine(copy.Paths.Corpus, "solana-schools.md"),
            "# Schools\n\n## Evening classes (School Board, April 2025)\nEvening classes in welding reached 90 learners.\n");
        File.WriteAllText(copy.Paths.Sources,
            File.ReadAllText(copy.Paths.Sources).Replace("[", "[{\"file\":\"solana-schools.md\",\"region\":\"Solana\"},"));

        var index = IndexStore.Build(copy.Paths).Index;
        var hits = new Retriever(index, ThemeCatalog.Load(Paths.Themes))
            .Search("welding classes", new HashSet<string> { "Solana" }, 3);

        Assert.That(hits[0].Chunk.Id, Is.EqualTo("solana-schools#evening-classes"));
    }

    [Test]
    public void A_document_without_a_region_stops_the_build()
    {
        using var copy = new TemporaryData(Paths);
        File.WriteAllText(Path.Combine(copy.Paths.Corpus, "mystery.md"), "## Findings\nSomething happened somewhere.\n");

        Assert.That(() => IndexStore.Build(copy.Paths),
            Throws.TypeOf<InvalidDataException>().With.Message.Contains("data/sources.json"));
    }

    private sealed class TemporaryData : IDisposable
    {
        private readonly string _root = Directory.CreateTempSubdirectory("assistant-").FullName;

        public TemporaryData(DataPaths original)
        {
            Paths = new DataPaths(_root, _root);
            Directory.CreateDirectory(Paths.Corpus);
            foreach (var file in Directory.GetFiles(original.Corpus))
                File.Copy(file, Path.Combine(Paths.Corpus, Path.GetFileName(file)));
            File.Copy(original.Sources, Paths.Sources);
        }

        public DataPaths Paths { get; }

        public void Dispose() => Directory.Delete(_root, recursive: true);
    }
}
