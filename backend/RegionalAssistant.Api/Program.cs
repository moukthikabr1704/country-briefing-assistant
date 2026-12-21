using RegionalAssistant.Api;
using RegionalAssistant.Api.Evaluation;
using RegionalAssistant.Api.Indexing;
using RegionalAssistant.Api.Infrastructure;

// Usage:
//   dotnet run                  start the API
//   dotnet run -- index         rebuild data/index from data/corpus
//   dotnet run -- eval          score retrieval against data/eval/retrieval-cases.json
//   dotnet run -- eval-answers  call the configured LLM and check its answers
var paths = DataPaths.Locate();
DotEnv.Load(Path.Combine(paths.RepoRoot, ".env"));

switch (args.FirstOrDefault())
{
    case "index":
        return IndexCommand.Run(paths, Console.Out);
    case "eval":
        return RetrievalEvaluation.Run(paths, Console.Out);
    case "eval-answers":
        return await AnswerEvaluation.RunAsync(AppHost.Build([], paths), Console.Out);
    default:
        await AppHost.Build(args, paths).RunAsync();
        return 0;
}
