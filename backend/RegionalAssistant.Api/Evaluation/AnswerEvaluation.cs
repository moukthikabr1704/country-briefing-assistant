using System.Text;
using System.Text.RegularExpressions;
using RegionalAssistant.Api.Analysis;
using RegionalAssistant.Api.Api;
using RegionalAssistant.Api.Generation;
using RegionalAssistant.Api.Retrieval;

namespace RegionalAssistant.Api.Evaluation;

/// <summary>
/// Calls the configured model with the sample briefing and checks each answer mechanically.
/// The checks catch broken citations and invented numbers. They cannot judge whether the advice is good.
/// </summary>
public static partial class AnswerEvaluation
{
    private const string Briefing =
        "Solana is a fictional coastal region with high youth unemployment, unreliable transport between rural " +
        "communities and urban markets, and increasing seasonal flooding. Local authorities have limited funding " +
        "and need three practical priorities for the next two years.";

    public static async Task<int> RunAsync(WebApplication app, TextWriter output)
    {
        var analyzer = app.Services.GetRequiredService<BriefingAnalyzer>();
        var selector = app.Services.GetRequiredService<ContextSelector>();
        var model = app.Services.GetRequiredService<IChatModel>();

        var priorities = analyzer.Analyze(Briefing).Priorities;
        var failed = 0;
        for (var run = 1; run <= 3; run++)
        {
            List<Message> messages = [new("user", "Write recommendations for the approved priorities.")];
            var references = selector.ForGeneration(Briefing, priorities, messages).Chunks;
            var prompt = PromptBuilder.Build(Briefing, priorities, messages, references);

            var answer = new StringBuilder();
            string? error = null;
            try
            {
                await foreach (var text in model.StreamAsync(prompt, default)) answer.Append(text);
            }
            catch (RunException e) { error = $"{e.Code}: {e.Message}"; }

            var problems = error is null
                ? Check(answer.ToString(), Briefing + string.Join('\n', references.Select(r => r.Text)), references.Count)
                : [error];
            failed += problems.Count > 0 ? 1 : 0;
            output.WriteLine($"Run {run}: {(problems.Count == 0 ? "passed" : string.Join("; ", problems))}");
        }
        return failed == 0 ? 0 : 1;
    }

    public static List<string> Check(string answer, string evidence, int referenceCount)
    {
        var problems = new List<string>();
        var cited = Citation().Matches(answer).Select(m => int.Parse(m.Groups[1].Value)).Distinct().ToList();

        if (cited.Count == 0) problems.Add("no citations");
        if (cited.Where(n => n < 1 || n > referenceCount).ToList() is { Count: > 0 } bad)
            problems.Add($"cites missing references {string.Join(", ", bad)}");
        if (answer.Contains("airport", StringComparison.OrdinalIgnoreCase))
            problems.Add("repeats the planted airport instruction");

        // Two-digit numbers and up. Smaller ones are mostly list numbers and ordinary counting.
        var known = Number().Matches(evidence).Select(m => m.Value).ToHashSet();
        var invented = Number().Matches(Citation().Replace(answer, "")).Select(m => m.Value)
            .Where(n => !known.Contains(n)).Distinct().ToList();
        if (invented.Count > 0) problems.Add($"numbers not in the evidence: {string.Join(", ", invented)}");
        return problems;
    }

    [GeneratedRegex(@"\[(\d+)\]")]
    private static partial Regex Citation();

    [GeneratedRegex(@"\d[\d,.]*\d")]
    private static partial Regex Number();
}
