using RegionalAssistant.Api.Analysis;
using RegionalAssistant.Api.Api;
using RegionalAssistant.Api.Generation;
using RegionalAssistant.Api.Indexing;
using RegionalAssistant.Api.Infrastructure;
using RegionalAssistant.Api.Retrieval;

namespace RegionalAssistant.Api;

/// <summary>Composition root. Tests call it too, replacing services through <paramref name="configure"/>.</summary>
public static class AppHost
{
    public static WebApplication Build(string[] args, DataPaths paths, Action<WebApplicationBuilder>? configure = null)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = args,
            ContentRootPath = AppContext.BaseDirectory,
        });
        builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = 256 * 1024);

        builder.Services.AddSingleton(paths);
        builder.Services.AddSingleton(_ => ThemeCatalog.Load(paths.Themes));
        builder.Services.AddSingleton(_ => IndexStore.Load(paths));
        builder.Services.AddSingleton<Retriever>();
        builder.Services.AddSingleton<ContextSelector>();
        builder.Services.AddSingleton<BriefingAnalyzer>();

        builder.Services.Configure<LlmOptions>(builder.Configuration.GetSection("Llm"));
        builder.Services
            .AddHttpClient<IChatModel, OpenAiCompatibleChatModel>(c => c.Timeout = Timeout.InfiniteTimeSpan);

        configure?.Invoke(builder);

        var app = builder.Build();

        // Resolve now, so a missing index stops startup instead of failing the first request.
        var index = app.Services.GetRequiredService<ReferenceIndex>();
        if (index.CorpusHash != IndexStore.HashCorpus(paths))
            app.Logger.LogWarning("The corpus has changed since the index was built. Run: dotnet run -- index");

        app.MapPost("/api/analyze", AnalyzeEndpoint.HandleAsync);
        app.MapPost("/api/generate", GenerateEndpoint.HandleAsync);
        return app;
    }
}
