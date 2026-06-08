// Lightweight mock webhook receiver for manually testing webhook senders.
// Useful for verifying retry, backoff, and idempotency behaviour of any
// system that emits webhooks (your own services, 3rd-party integrations, etc.).
//
// Run:
//   dotnet run
//
// Default listen URL: http://localhost:5050
//
// Endpoints (all POST unless stated):
//   /webhook/500                  -> always returns 500
//   /webhook/200                  -> always returns 200
//   /webhook/flaky                -> returns 500 for the next N calls, then 200 (see /webhook/flaky/set/{n})
//   /webhook/flaky/set/{n}        -> set the remaining failure counter to N (next N calls will return 500)
//   GET /webhook/state            -> see current flaky counter
//   POST /webhook/reset           -> clear flaky counter (next call returns 200)
//
// All incoming requests are logged to the console, including the X-Webhook-Retry-Id
// header so you can verify idempotency from the sender side.

using System.Text;

var builder = WebApplication.CreateBuilder(args);

// Trim startup noise so the console focuses on webhook hits.
builder.Logging.ClearProviders();
builder.Logging.AddSimpleConsole(o => o.SingleLine = true);
builder.Logging.SetMinimumLevel(LogLevel.Warning);

var app = builder.Build();

var flakyLock = new object();
var flakyRemainingFailures = 0;

async Task LogRequestAsync(HttpRequest request, int statusCode, string label)
{
    var ts = DateTime.Now.ToString("HH:mm:ss.fff");
    var retryId = request.Headers["X-Webhook-Retry-Id"].FirstOrDefault() ?? "-";

    request.EnableBuffering();
    string body = "";
    if (request.ContentLength > 0)
    {
        request.Body.Position = 0;
        using var reader = new StreamReader(request.Body, Encoding.UTF8, leaveOpen: true);
        body = await reader.ReadToEndAsync();
        request.Body.Position = 0;
    }

    var bodyPreview = body.Length > 200 ? body.Substring(0, 200) + "..." : body;
    Console.WriteLine($"[{ts}] {label,-20} -> {statusCode}  X-Webhook-Retry-Id: {retryId}");
    if (!string.IsNullOrWhiteSpace(bodyPreview))
        Console.WriteLine($"           body: {bodyPreview}");
}

app.MapPost("/webhook/500", async (HttpRequest req) =>
{
    await LogRequestAsync(req, 500, "POST /webhook/500");
    return Results.StatusCode(500);
});

app.MapPost("/webhook/200", async (HttpRequest req) =>
{
    await LogRequestAsync(req, 200, "POST /webhook/200");
    return Results.Ok(new { received = true });
});

app.MapPost("/webhook/flaky", async (HttpRequest req) =>
{
    int remainingAfter;
    bool shouldFail;
    lock (flakyLock)
    {
        shouldFail = flakyRemainingFailures > 0;
        if (shouldFail) flakyRemainingFailures--;
        remainingAfter = flakyRemainingFailures;
    }

    if (shouldFail)
    {
        await LogRequestAsync(req, 500, $"POST /webhook/flaky (remaining {remainingAfter})");
        return Results.StatusCode(500);
    }

    await LogRequestAsync(req, 200, "POST /webhook/flaky");
    return Results.Ok(new { received = true });
});

app.MapPost("/webhook/flaky/set/{n:int}", (int n) =>
{
    lock (flakyLock)
    {
        flakyRemainingFailures = Math.Max(0, n);
    }
    Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] flaky counter set to {n}");
    return Results.Ok(new { remainingFailures = n });
});

app.MapPost("/webhook/reset", () =>
{
    lock (flakyLock) { flakyRemainingFailures = 0; }
    Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] flaky counter reset");
    return Results.Ok(new { remainingFailures = 0 });
});

app.MapGet("/webhook/state", () =>
{
    int n;
    lock (flakyLock) { n = flakyRemainingFailures; }
    return Results.Ok(new { flakyRemainingFailures = n });
});

Console.WriteLine("Mock webhook server listening on http://localhost:5050");
Console.WriteLine("  POST /webhook/500            -> always 500");
Console.WriteLine("  POST /webhook/200            -> always 200");
Console.WriteLine("  POST /webhook/flaky          -> 500 for next N calls, then 200");
Console.WriteLine("  POST /webhook/flaky/set/{n}  -> set counter");
Console.WriteLine("  POST /webhook/reset          -> clear counter");
Console.WriteLine("  GET  /webhook/state          -> show counter");
Console.WriteLine();

app.Run("http://localhost:5050");
