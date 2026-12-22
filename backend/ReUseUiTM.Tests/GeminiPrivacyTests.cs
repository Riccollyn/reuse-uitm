using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using ReUseUiTM.Core;

public sealed class GeminiPrivacyTests
{
    private const string ApiKey = "ts22-synthetic-key-canary";
    private const string Email = "fixture-owner@example.invalid";
    private const string Phone = "+60 12-345 6789";
    private const string Transaction = "unrelated-transaction-fixture";
    private const string Credential = "fixture-password-value";

    [Theory]
    [InlineData(false, "scientific calculator", "task: search result | query: scientific calculator", false)]
    [InlineData(false, "calculator " + Email, null, false)]
    [InlineData(false, "calculator " + Phone, null, false)]
    [InlineData(false, "password: " + Credential, null, false)]
    [InlineData(false, ApiKey, null, false)]
    [InlineData(true, "Calculus textbook", "title: Calculus textbook | text: Textbooks", false)]
    [InlineData(true, "Textbook " + Email, "title: Textbooks | text: Textbooks", false)]
    [InlineData(true, "Textbook " + Phone, "title: Textbooks | text: Textbooks", false)]
    [InlineData(true, "api_key=" + Credential, "title: Textbooks | text: Textbooks", false)]
    [InlineData(false, "engineering textbook", "task: search result | query: engineering textbook", true)]
    public async Task RepresentativeOperationsKeepPrivateDataOutOfPayloadsAndLogs(
        bool indexListing, string input, string? expectedText, bool providerError)
    {
        var transport = new RecordingTransport(providerError);
        using var client = new HttpClient(transport);
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["Gemini:ApiKey"] = ApiKey }).Build();
        var logger = new RecordingLogger();
        var gemini = new GeminiSearch(client, configuration, logger);
        Assert.True(gemini.Enabled);
        var listing = new ItemListing
        {
            Title = indexListing ? input : "Calculus textbook",
            Category = "Textbooks",
            OwnerName = Email,
            Description = $"{Email} {Phone} {Transaction} {Credential}",
            Condition = "Good",
            SharingType = "Borrow",
            Campus = "Shah Alam",
            ImageUrl = "/fixture.jpg",
            EmbeddingJson = JsonSerializer.Serialize(RecordingTransport.Vector)
        };

        if (indexListing)
            Assert.NotNull(await gemini.EmbedListings([listing], CancellationToken.None));
        else
        {
            var ranked = await gemini.Rank(input, [listing], CancellationToken.None);
            if (expectedText is null || providerError) Assert.Null(ranked);
            else Assert.Same(listing, Assert.Single(ranked!));
        }

        if (expectedText is null)
            Assert.Null(transport.Body);
        else
        {
            Assert.Equal(ApiKey, transport.AuthenticationHeader);
            Assert.DoesNotContain(ApiKey, transport.Uri);
            using var payload = JsonDocument.Parse(transport.Body!);
            var request = Assert.Single(payload.RootElement.GetProperty("requests").EnumerateArray());
            Assert.Equal(new[] { "content", "model", "outputDimensionality" },
                request.EnumerateObject().Select(property => property.Name).Order().ToArray());
            var part = Assert.Single(request.GetProperty("content").GetProperty("parts").EnumerateArray());
            Assert.Equal("text", Assert.Single(part.EnumerateObject()).Name);
            Assert.Equal(expectedText, part.GetProperty("text").GetString());
        }

        if (providerError) Assert.Single(logger.Entries);
        else Assert.Empty(logger.Entries);
        foreach (var value in new[] { ApiKey, Email, Phone, Transaction, Credential })
        {
            Assert.DoesNotContain(value, transport.Body ?? "");
            Assert.All(logger.Entries, entry => Assert.DoesNotContain(value, entry));
        }
    }

    private sealed class RecordingTransport(bool providerError) : HttpMessageHandler
    {
        public static readonly double[] Vector = Enumerable.Repeat(1d, 768).ToArray();
        public string? Body { get; private set; }
        public string Uri { get; private set; } = "";
        public string? AuthenticationHeader { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Assert.Null(Body);
            Body = await request.Content!.ReadAsStringAsync(ct);
            Uri = request.RequestUri!.AbsoluteUri;
            AuthenticationHeader = Assert.Single(request.Headers.GetValues("x-goog-api-key"));
            return providerError
                ? new HttpResponseMessage(HttpStatusCode.Forbidden) { Content = new StringContent($"{ApiKey} {Email} {Transaction}") }
                : new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(JsonSerializer.Serialize(new { embeddings = new[] { new { values = Vector } } }))
                };
        }
    }

    private sealed class RecordingLogger : ILogger<GeminiSearch>
    {
        public List<string> Entries { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => Entries.Add(formatter(state, exception));
    }
}
