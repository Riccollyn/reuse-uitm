using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ReUseUiTM.Infrastructure;

public sealed class ListingEmbeddingWorker(IServiceScopeFactory scopes, ILogger<ListingEmbeddingWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        var cursor = 0;
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                var gemini = scope.ServiceProvider.GetRequiredService<GeminiSearch>();
                if (!gemini.Enabled) return;
                var db = scope.ServiceProvider.GetRequiredService<ReUseDbContext>();
                var items = await db.Listings.Where(x => !x.IsDemo && x.Id > cursor &&
                    (x.EmbeddingJson == null || x.EmbeddingModel != gemini.Model))
                    .OrderBy(x => x.Id).Take(10).ToListAsync(ct);
                cursor = items.Count == 0 ? 0 : items[^1].Id;
                if (items.Count == 0) continue;
                var vectors = await gemini.EmbedListings(items, ct);
                if (vectors is null) continue;
                for (var i = 0; i < items.Count; i++)
                {
                    items[i].EmbeddingJson = JsonSerializer.Serialize(vectors[i]);
                    items[i].EmbeddingModel = gemini.Model;
                    items[i].EmbeddedAtUtc = DateTime.UtcNow;
                }
                await db.SaveChangesAsync(ct);
            }
            catch (Exception exception) when (!ct.IsCancellationRequested)
            {
                logger.LogWarning("Listing embedding refresh failed ({ErrorType})", exception.GetType().Name);
            }
        } while (await timer.WaitForNextTickAsync(ct));
    }
}
