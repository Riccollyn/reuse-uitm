using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using ReUseUiTM.Core;

public sealed class GeminiSearch(HttpClient client, IConfiguration configuration, ILogger<GeminiSearch> logger)
{
    private const int Dimensions = 768;
    public bool Enabled => !string.IsNullOrWhiteSpace(configuration["Gemini:ApiKey"]);
    public string Model => configuration["Gemini:Model"] ?? "gemini-embedding-2";

    public async Task<IReadOnlyList<ItemListing>?> Rank(string query, List<ItemListing> listings, CancellationToken ct)
    {
        if (!Enabled || query.Length is < 3 or > 300 || listings.Count == 0 || HasPrivateDetails(query)) return null;
        string[] searchTexts = [$"task: search result | query: {query}"];
        if (Regex.IsMatch(query, @"\b(?:write something|(?:tak(?:e|ing)|writ(?:e|ing)|jot(?:ting)? down) (?:some )?notes)\b",
            RegexOptions.CultureInvariant | RegexOptions.IgnoreCase))
        {
            searchTexts = [.. searchTexts, "task: search result | query: notebook for handwriting and taking notes"];
        }
        var vectors = await Embed(searchTexts, ct);
        if (vectors is null) return null;
        var cutoff = Math.Clamp(configuration.GetValue("Gemini:MinimumSimilarity", 0.35), -1, 1);
        return listings.Select(item => (item, vector: ReadVector(item.EmbeddingJson)))
            .Where(result => result.vector is not null)
            .Select(result => (result.item, score: vectors.Max(vector => Similarity(vector, result.vector!))))
            .Where(result => result.score >= cutoff)
            .OrderByDescending(result => result.score).ThenBy(result => result.item.Id)
            .Take(20).Select(result => result.item).ToList();
    }

    public Task<double[][]?> EmbedListings(IReadOnlyList<ItemListing> listings, CancellationToken ct) =>
        Embed(listings.Select(item =>
            $"title: {(HasPrivateDetails(item.Title) ? item.Category : item.Title)} | text: {item.Category}").ToArray(), ct);

    private async Task<double[][]?> Embed(string[] texts, CancellationToken ct)
    {
        var model = "models/" + Model;
        using var request = new HttpRequestMessage(HttpMethod.Post,
            $"https://generativelanguage.googleapis.com/v1beta/{model}:batchEmbedContents");
        request.Headers.Add("x-goog-api-key", configuration["Gemini:ApiKey"]);
        request.Content = JsonContent.Create(new
        {
            requests = texts.Select(text => new { model, content = new { parts = new[] { new { text } } }, outputDimensionality = Dimensions })
        });
        try
        {
            using var response = await client.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("Gemini embedding request returned HTTP {StatusCode}", (int)response.StatusCode);
                return null;
            }
            var result = await response.Content.ReadFromJsonAsync<BatchResult>(cancellationToken: ct);
            var vectors = result?.Embeddings?.Select(embedding => embedding.Values).ToArray();
            return vectors is not null && vectors.Length == texts.Length && vectors.All(IsValid) ? vectors : null;
        }
        catch (Exception error) when (!ct.IsCancellationRequested &&
            error is HttpRequestException or OperationCanceledException or JsonException)
        {
            logger.LogWarning("Gemini embedding request unavailable for {Model}", Model);
            return null;
        }
    }

    private static double[]? ReadVector(string? json)
    {
        if (json is null) return null;
        try
        {
            var vector = JsonSerializer.Deserialize<double[]>(json);
            return IsValid(vector) ? vector : null;
        }
        catch (JsonException) { return null; }
    }

    private static bool IsValid(double[]? vector) => vector is { Length: Dimensions } &&
        vector.All(double.IsFinite) && vector.Sum(value => value * value) is > 0 and < double.PositiveInfinity;

    private static double Similarity(double[] first, double[] second)
    {
        double dot = 0, firstNorm = 0, secondNorm = 0;
        for (var i = 0; i < first.Length; i++)
        {
            dot += first[i] * second[i];
            firstNorm += first[i] * first[i];
            secondNorm += second[i] * second[i];
        }
        return dot / Math.Sqrt(firstNorm) / Math.Sqrt(secondNorm);
    }

    private bool HasPrivateDetails(string value) =>
        value.Contains('@') ||
        Regex.IsMatch(value, @"(?:\+?\d[\s().-]*){7,}|\b(?:password|api[ _-]?key|token)\s*[:=]|\bBearer\s+\S+",
            RegexOptions.CultureInvariant | RegexOptions.IgnoreCase) ||
        (configuration["Gemini:ApiKey"] is { Length: > 0 } key && value.Contains(key, StringComparison.OrdinalIgnoreCase));

    private sealed record BatchResult(Embedding[] Embeddings);
    private sealed record Embedding(double[] Values);
}
