using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using RegionalAssistant.Api.Api;
using RegionalAssistant.Api.Generation;

namespace RegionalAssistant.Tests;

public class ChatModelTests
{
    private const string Hello = "data: {\"choices\":[{\"delta\":{\"content\":\"Hello\"},\"finish_reason\":null}]}\n\n";
    private const string Done = "data: {\"choices\":[{\"delta\":{},\"finish_reason\":\"stop\"}]}\n\ndata: [DONE]\n\n";

    [Test]
    public async Task Reads_text_and_ignores_chunks_without_choices()
    {
        var (text, _) = await RunAsync(new StubHandler(HttpStatusCode.OK, "data: {\"choices\":[]}\n\n" + Hello + Done));
        Assert.That(text, Is.EqualTo("Hello"));
    }

    [TestCase(Hello, "provider_interrupted")]
    [TestCase(Hello + "data: {\"choices\":[{\"delta\":{},\"finish_reason\":\"length\"}]}\n\n", "output_truncated")]
    public async Task A_cut_off_answer_is_not_reported_as_complete(string body, string code)
    {
        var (text, error) = await RunAsync(new StubHandler(HttpStatusCode.OK, body));
        Assert.That(text, Is.EqualTo("Hello"));
        Assert.That(error!.Code, Is.EqualTo(code));
    }

    [TestCase(HttpStatusCode.Unauthorized, "provider_auth", false)]
    [TestCase(HttpStatusCode.TooManyRequests, "rate_limited", true)]
    [TestCase(HttpStatusCode.BadGateway, "provider_unavailable", true)]
    public async Task Provider_errors_become_safe_messages(HttpStatusCode status, string code, bool retryable)
    {
        var (_, error) = await RunAsync(new StubHandler(status, "account acct_123 is over quota"));
        Assert.That(error!.Code, Is.EqualTo(code));
        Assert.That(error.Retryable, Is.EqualTo(retryable));
        Assert.That(error.Message, Does.Not.Contain("acct_123"));
    }

    [Test]
    public async Task Settings_alone_switch_to_an_Azure_style_endpoint()
    {
        var handler = new StubHandler(HttpStatusCode.OK, Hello + Done);
        await RunAsync(handler, new LlmOptions
        {
            BaseUrl = "https://example.openai.azure.com/openai/v1/", Model = "my-deployment",
            ApiKey = "k", ApiKeyHeader = "api-key", MaxTokensField = "max_completion_tokens",
        });

        Assert.That(handler.Request!.RequestUri!.AbsoluteUri,
            Is.EqualTo("https://example.openai.azure.com/openai/v1/chat/completions"));
        Assert.That(handler.Request.Headers.GetValues("api-key"), Is.EqualTo(new[] { "k" }));
        Assert.That(handler.Request.Headers.Authorization, Is.Null);
        Assert.That(handler.Body, Does.Contain("max_completion_tokens").And.Not.Contain("temperature"));
    }

    private static async Task<(string Text, RunException? Error)> RunAsync(StubHandler handler, LlmOptions? options = null)
    {
        var model = new OpenAiCompatibleChatModel(new HttpClient(handler),
            Options.Create(options ?? new LlmOptions { BaseUrl = "http://model.test/v1", Model = "m" }),
            NullLogger<OpenAiCompatibleChatModel>.Instance);
        var text = "";
        try
        {
            await foreach (var part in model.StreamAsync([new("user", "Hi")], default)) text += part;
            return (text, null);
        }
        catch (RunException e)
        {
            return (text, e);
        }
    }

    private sealed class StubHandler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public HttpRequestMessage? Request { get; private set; }
        public string? Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Request = request;
            Body = await request.Content!.ReadAsStringAsync(ct);
            return new HttpResponseMessage(status) { Content = new StringContent(body) };
        }
    }
}
