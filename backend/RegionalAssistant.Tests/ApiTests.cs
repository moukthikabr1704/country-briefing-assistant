using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RegionalAssistant.Api;
using RegionalAssistant.Api.Api;
using RegionalAssistant.Api.Generation;
using RegionalAssistant.Api.Infrastructure;

namespace RegionalAssistant.Tests;

/// <summary>Runs the real app on a free port, with only the model replaced.</summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class ApiTests
{
    private const string Briefing = "Solana has youth unemployment, poor transport and flooding.";
    private static readonly object[] Priorities = [new { id = "flooding", text = "Reduce flooding" }];
    private static readonly object[] Messages = [new { role = "user", content = "Write recommendations." }];

    private readonly ScriptedModel _model = new();
    private WebApplication _app = null!;
    private HttpClient _http = null!;

    [SetUp]
    public async Task Start()
    {
        _app = AppHost.Build([], DataPaths.Locate(), builder =>
        {
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Configuration["Analysis:StepDelayMs"] = "0";
            builder.Logging.ClearProviders();
            builder.Services.AddSingleton<IChatModel>(_model);
        });
        await _app.StartAsync();
        _http = new HttpClient { BaseAddress = new Uri(_app.Urls.First()) };
    }

    [TearDown]
    public async Task Stop()
    {
        _http.Dispose();
        await _app.DisposeAsync();
    }

    [Test]
    public async Task Analysis_sends_the_contract_events_in_order()
    {
        var events = await RunAsync("/api/analyze", new { runId = "r1", briefing = Briefing });

        Assert.That(events.Select(e => e.Type), Is.EqualTo(new[]
        {
            "step.started", "step.completed", "step.started", "references.selected",
            "step.completed", "priorities.proposed", "run.completed",
        }));
        Assert.That(events.Select(e => e.Seq), Is.EqualTo(Enumerable.Range(1, 7)));
        Assert.That(events.Select(e => e.RunId), Is.All.EqualTo("r1"));

        var reference = events[3].Payload.GetProperty("references")[0];
        Assert.That(reference.EnumerateObject().Select(p => p.Name), Is.EqualTo(new[] { "id", "source", "text" }));
        Assert.That(reference.GetProperty("source").GetString(), Does.EndWith(".txt").Or.EndWith(".md"));
    }

    [Test]
    public async Task Generation_streams_text_and_sends_the_model_the_references_it_reports()
    {
        _model.Script = ["Clear ", "the channels [1]."];

        var events = await GenerateAsync();

        Assert.That(events.Select(e => e.Type), Is.EqualTo(new[]
            { "references.selected", "response.delta", "response.delta", "run.completed" }));
        foreach (var reference in events[0].Payload.GetProperty("references").EnumerateArray())
            Assert.That(_model.Prompt![^1].Content, Does.Contain(reference.GetProperty("text").GetString()));
    }

    [Test]
    public async Task A_failure_partway_ends_the_run_once_and_hides_internal_details()
    {
        _model.Script = ["Partial"];
        _model.Failure = new InvalidOperationException("secret connection string");

        var events = await GenerateAsync();

        Assert.That(events.Select(e => e.Type), Is.EqualTo(new[] { "references.selected", "response.delta", "run.failed" }));
        Assert.That(events[^1].Payload.GetProperty("retryable").GetBoolean(), Is.True);
        Assert.That(events[^1].Payload.ToString(), Does.Not.Contain("secret"));
    }

    [Test]
    public async Task An_empty_answer_is_a_failure()
    {
        _model.Script = [" "];
        Assert.That((await GenerateAsync())[^1].Payload.GetProperty("code").GetString(), Is.EqualTo("empty_response"));
    }

    [Test]
    public async Task Bad_input_fails_without_calling_the_model()
    {
        var noPriorities = await RunAsync("/api/generate",
            new { runId = "r", briefing = Briefing, priorities = Array.Empty<object>(), messages = Messages });
        var wrongShape = await RunAsync("/api/analyze", "not an object");

        Assert.That(noPriorities.Single().Type, Is.EqualTo("run.failed"));
        Assert.That(wrongShape.Single().Payload.GetProperty("code").GetString(), Is.EqualTo("invalid_request"));
        Assert.That(_model.Prompt, Is.Null);
    }

    [Test]
    public async Task Stopping_the_request_cancels_the_model_call()
    {
        _model.Script = ["First words"];
        _model.HangAfterScript = true;
        using var stop = new CancellationTokenSource();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/generate") { Content = JsonContent.Create(Body()) };

        using (var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, stop.Token))
            await _model.Hanging.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await stop.CancelAsync();

        await _model.Cancelled.Task.WaitAsync(TimeSpan.FromSeconds(5));
    }

    private static object Body() => new { runId = "r", briefing = Briefing, priorities = Priorities, messages = Messages };

    private Task<List<Event>> GenerateAsync() => RunAsync("/api/generate", Body());

    private async Task<List<Event>> RunAsync(string url, object body)
    {
        using var response = await _http.PostAsJsonAsync(url, body);
        Assert.That(response.Content.Headers.ContentType!.MediaType, Is.EqualTo("text/event-stream"));

        var text = await response.Content.ReadAsStringAsync();
        Assert.That(text, Does.EndWith("\n\n"));
        return text.Split("\n\n", StringSplitOptions.RemoveEmptyEntries)
            .Select(e => JsonSerializer.Deserialize<Event>(e["data: ".Length..], Json.Web)!)
            .ToList();
    }

    private sealed record Event(string RunId, int Seq, string Type, JsonElement Payload);

    private sealed class ScriptedModel : IChatModel
    {
        public string[] Script { get; set; } = ["Text"];
        public Exception? Failure { get; set; }
        public bool HangAfterScript { get; set; }
        public IReadOnlyList<ChatMessage>? Prompt { get; private set; }
        public TaskCompletionSource Hanging { get; } = new();
        public TaskCompletionSource Cancelled { get; } = new();

        public async IAsyncEnumerable<string> StreamAsync(
            IReadOnlyList<ChatMessage> messages, [EnumeratorCancellation] CancellationToken ct)
        {
            Prompt = messages;
            foreach (var text in Script) yield return text;
            if (Failure is not null) throw Failure;
            if (!HangAfterScript) yield break;

            Hanging.SetResult();
            using var _ = ct.Register(() => Cancelled.TrySetResult());
            await Task.Delay(Timeout.Infinite, ct);
        }
    }
}
