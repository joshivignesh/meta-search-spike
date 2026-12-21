using System.Diagnostics;
using MetaSearch;
using Microsoft.AspNetCore.Mvc;

var builder = WebApplication.CreateBuilder(args);

var serperKey = Environment.GetEnvironmentVariable("SERPER_API_KEY");
var perplexityKey = Environment.GetEnvironmentVariable("PERPLEXITY_API_KEY");
var perplexityMode = Environment.GetEnvironmentVariable("PERPLEXITY_SEARCH_TYPE") ?? "fast";
var mode = string.IsNullOrWhiteSpace(serperKey) && string.IsNullOrWhiteSpace(perplexityKey)
    ? "demo"
    : "live";

builder.Services.AddHttpClient();
builder.Services.AddSingleton<PreferencesStore>();
builder.Services.AddSingleton<ISearchProvider>(sp =>
{
    var factory = sp.GetRequiredService<IHttpClientFactory>();
    return string.IsNullOrWhiteSpace(serperKey)
        ? new DemoProvider("demo-serper", 1.0, false)
        : new SerperProvider(factory.CreateClient("serper"), serperKey!);
});
builder.Services.AddSingleton<ISearchProvider>(sp =>
{
    var factory = sp.GetRequiredService<IHttpClientFactory>();
    return string.IsNullOrWhiteSpace(perplexityKey)
        ? new DemoProvider("demo-perplexity", 1.1, true)
        : new PerplexityProvider(factory.CreateClient("perplexity"), perplexityKey!, perplexityMode);
});

var app = builder.Build();
app.UseDefaultFiles();
app.UseStaticFiles();

app.MapGet("/api/health", () => Results.Ok(new
{
    ok = true,
    mode,
    providers = mode == "demo" ? new[] { "demo-serper", "demo-perplexity" } : new[]
    {
        string.IsNullOrWhiteSpace(serperKey) ? "demo-serper" : "serper",
        string.IsNullOrWhiteSpace(perplexityKey) ? "demo-perplexity" : "perplexity"
    }
}));

app.MapGet("/api/search", async (
    [FromQuery] string q,
    [FromServices] IEnumerable<ISearchProvider> providers,
    [FromServices] PreferencesStore preferences,
    CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(q))
        return Results.BadRequest(new { error = "q is required" });

    var overall = Stopwatch.StartNew();
    var calls = providers.Select(async provider =>
    {
        var sw = Stopwatch.StartNew();
        try
        {
            var hits = await provider.SearchAsync(q, ct);
            return (Name: provider.Name, Weight: provider.Weight, Hits: hits,
                    Ms: sw.ElapsedMilliseconds, Error: "");
        }
        catch (Exception ex)
        {
            return (Name: provider.Name, Weight: provider.Weight, Hits: new List<SearchHit>(),
                    Ms: sw.ElapsedMilliseconds, Error: ex.Message);
        }
    });
    var responses = await Task.WhenAll(calls);

    var results = Ranker.Merge(q,
        responses.Select(r => (r.Name, r.Weight, r.Hits)),
        preferences.GetAll());

    return Results.Ok(new SearchResponse
    {
        Query = q,
        Mode = mode,
        ElapsedMs = overall.ElapsedMilliseconds,
        Results = results,
        Providers = responses.Select(r => new ProviderTiming
        {
            Name = r.Name, Count = r.Hits.Count, Ms = r.Ms, Error = r.Error
        }).ToList()
    });
});

app.MapGet("/api/preferences", ([FromServices] PreferencesStore preferences) =>
    Results.Ok(preferences.GetAll()));

app.MapPost("/api/preferences", ([FromBody] PrefRule rule, [FromServices] PreferencesStore preferences) =>
{
    try { return Results.Ok(preferences.Upsert(rule)); }
    catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
});

app.MapDelete("/api/preferences/{domain}", (string domain, [FromServices] PreferencesStore preferences) =>
    preferences.Remove(domain)
        ? Results.Ok(new { removed = domain })
        : Results.NotFound(new { error = "no rule for that domain" }));

Console.WriteLine($"meta-search-spike :: mode={mode} :: http://localhost:5080");
app.Run();
