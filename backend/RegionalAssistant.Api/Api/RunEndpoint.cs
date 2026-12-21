using System.Text.Json;
using RegionalAssistant.Api.Infrastructure;

namespace RegionalAssistant.Api.Api;

/// <summary>
/// What both endpoints share: read the body, open the event stream, and make sure
/// the run ends with run.completed or run.failed unless the client has gone.
/// </summary>
public static class RunEndpoint
{
    public static async Task ExecuteAsync<TRequest>(
        HttpContext context,
        ILogger logger,
        Func<TRequest, string?> getRunId,
        Func<TRequest, RunStream, CancellationToken, Task> run)
        where TRequest : class
    {
        var ct = context.RequestAborted;
        var request = await ReadBodyAsync<TRequest>(context, ct);
        var runId = request is null ? null : getRunId(request);

        context.Response.ContentType = "text/event-stream; charset=utf-8";
        context.Response.Headers.CacheControl = "no-cache, no-transform";
        context.Response.Headers["X-Accel-Buffering"] = "no";
        var stream = new RunStream(context.Response, runId ?? "");

        try
        {
            if (request is null) throw RunException.Invalid("The request body is not valid JSON for this endpoint.");
            RequestRules.CheckRunId(runId);
            await run(request, stream, ct);
            await stream.CompleteAsync(ct);
        }
        catch (Exception) when (ct.IsCancellationRequested)
        {
            // The user stopped the run or closed the page. Nobody is left to tell.
            logger.LogInformation("Run {RunId} was cancelled by the client", runId);
        }
        catch (RunException e)
        {
            logger.LogWarning(e.InnerException, "Run {RunId} failed: {Code}", runId, e.Code);
            await stream.FailAsync(e.Code, e.Message, e.Retryable, ct);
        }
        catch (Exception e)
        {
            logger.LogError(e, "Run {RunId} failed unexpectedly", runId);
            if (!stream.Ended)
                await stream.FailAsync("internal_error", "Something went wrong on the server. Try again.", true, ct);
        }
    }

    private static async Task<T?> ReadBodyAsync<T>(HttpContext context, CancellationToken ct) where T : class
    {
        try
        {
            return await JsonSerializer.DeserializeAsync<T>(context.Request.Body, Json.Web, ct);
        }
        catch (Exception e) when (e is JsonException or BadHttpRequestException)
        {
            return null;
        }
    }
}
