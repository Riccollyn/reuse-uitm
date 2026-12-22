using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using ReUseUiTM.Core;
using ReUseUiTM.Infrastructure;

public sealed class SemanticSearchTests(Xunit.Abstractions.ITestOutputHelper output)
{
    private static readonly double[] QueryVector = Vector(1, 0);

    [Fact]
    public async Task WritingIntentCanFindNotebookWithoutLoweringTheCutoff()
    {
        using var transport = new GeminiTransport("writing intent");
        using var client = new HttpClient(transport);
        var notebook = Listing(1, "Notebook", QueryVector);

        var ranked = await CreateGemini(client).Rank("i want to write something", [notebook], CancellationToken.None);

        Assert.Same(notebook, Assert.Single(ranked!));
        Assert.Equal(1, transport.Requests);
    }

    [Fact]
    public async Task Ts08RanksEligibleItemsAboveCutoffAndKeepsKeywordSearchAvailable()
    {
        using var client = new HttpClient(new GeminiTransport("valid"));
        await using var db = CreateDatabase();
        db.Listings.AddRange(
            Listing(1, "Calculator near match", Vector(3, 4)),
            Listing(2, "Scientific calculator", QueryVector),
            Listing(3, "Calculator below cutoff", Vector(1, 4)),
            Listing(4, "Calculator with wrong dimensions", [1, 0]),
            Listing(5, "Calculator unavailable", QueryVector, available: false),
            Listing(6, "Calculator withdrawn", QueryVector, withdrawn: true),
            Listing(7, "Calculator tied match", QueryVector),
            Listing(8, "Calculator indexed with old model", QueryVector, model: "old-model"));
        await db.SaveChangesAsync();
        var catalogue = new CatalogueService(db, CreateGemini(client));

        var ranked = await catalogue.Search(new("calculator", null, null, null, true, 1), CancellationToken.None);
        Assert.True(ranked.UsedSemantic);
        Assert.Equal([2, 7, 1], ranked.Items.Select(item => item.Id));

        var keyword = await catalogue.Search(new("calculator", null, null, null, false, 1), CancellationToken.None);
        Assert.False(keyword.UsedSemantic);
        Assert.Contains(keyword.Items, item => item.Id == 3);
    }

    [Fact]
    public async Task Ts09ReturnsCorrectKeywordResultsWithinEightSeconds()
    {
        string[] scenarios = ["timeout", "error", "quota", "malformed", "no match"];
        var timings = await Task.WhenAll(
            scenarios.SelectMany(scenario => Enumerable.Repeat(scenario, 4)).Select(CheckFallback));

        Assert.Equal(20, timings.Length);
        var withinBudget = timings.Count(duration => duration <= TimeSpan.FromSeconds(8));
        output.WriteLine($"{withinBudget}/20 within 8 s. Slowest: {timings.Max().TotalSeconds:F3} s.");
        Assert.True(withinBudget >= 19,
            $"Fallback times in seconds: {string.Join(", ", timings.Select(duration => duration.TotalSeconds.ToString("F3")))}");
    }

    private static async Task<TimeSpan> CheckFallback(string scenario)
    {
        await using var db = CreateDatabase();
        db.Listings.AddRange(
            Listing(1, "Scientific calculator", Vector(0, 1)),
            Listing(2, "Lab goggles", Vector(0, 1)));
        await db.SaveChangesAsync();
        using var transport = new GeminiTransport(scenario);
        using var client = new HttpClient(transport) { Timeout = TimeSpan.FromSeconds(5) };
        var catalogue = new CatalogueService(db, CreateGemini(client));
        var elapsed = Stopwatch.StartNew();
        var results = await catalogue.Search(new("scientific calculator", null, null, null, true, 1), CancellationToken.None);
        elapsed.Stop();

        Assert.Equal(1, transport.Requests);
        Assert.False(results.UsedSemantic);
        Assert.Equal(scenario == "no match", results.NoSemanticMatches);
        Assert.Equal(1, Assert.Single(results.Items).Id);
        if (scenario == "timeout")
        {
            Assert.True(transport.Cancelled);
            Assert.True(elapsed.Elapsed >= TimeSpan.FromSeconds(4.9));
        }
        return elapsed.Elapsed;
    }

    private static ReUseDbContext CreateDatabase() => new(new DbContextOptionsBuilder<ReUseDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static GeminiSearch CreateGemini(HttpClient client) => new(client,
        new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["Gemini:ApiKey"] = "synthetic-test-key" }).Build(),
        NullLogger<GeminiSearch>.Instance);

    private static ItemListing Listing(int id, string title, double[] vector, bool available = true,
        bool withdrawn = false, string model = "gemini-embedding-2") => new()
    {
        Id = id, Title = title, Description = "", Category = "Calculators", Condition = "Good",
        SharingType = "Borrow", OwnerName = "Fixture", Campus = "Shah Alam", ImageUrl = "/fixture.jpg",
        IsAvailable = available, IsWithdrawn = withdrawn, EmbeddingModel = model,
        EmbeddingJson = JsonSerializer.Serialize(vector)
    };

    private static double[] Vector(double first, double second)
    {
        var vector = new double[768];
        vector[0] = first;
        vector[1] = second;
        return vector;
    }

    private sealed class GeminiTransport(string scenario) : HttpMessageHandler
    {
        public int Requests { get; private set; }
        public bool Cancelled { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests++;
            if (scenario == "timeout")
            {
                try { await Task.Delay(Timeout.InfiniteTimeSpan, ct); }
                finally { Cancelled = ct.IsCancellationRequested; }
            }
            if (scenario == "error") return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
            if (scenario == "quota") return new HttpResponseMessage(HttpStatusCode.TooManyRequests);
            if (scenario == "writing intent")
            {
                using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct));
                var requests = body.RootElement.GetProperty("requests");
                Assert.Equal(2, requests.GetArrayLength());
                Assert.Equal("task: search result | query: notebook for handwriting and taking notes",
                    requests[1].GetProperty("content").GetProperty("parts")[0].GetProperty("text").GetString());
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(new { embeddings = new[] { new { values = Vector(0, 1) }, new { values = QueryVector } } })
                };
            }
            double[] values = scenario == "malformed" ? [1] : QueryVector;
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new { embeddings = new[] { new { values } } })
            };
        }
    }
}
