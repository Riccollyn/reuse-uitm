using Microsoft.EntityFrameworkCore;
using ReUseUiTM.Core;
using ReUseUiTM.Infrastructure;

public sealed class CatalogueService(ReUseDbContext db, GeminiSearch gemini)
{
    public const int PageSize = 20;
    public sealed record Filters(string? Search, string? Category, string? Condition, string? SharingType, bool Semantic, int? Page);
    public sealed record Results(IReadOnlyList<ItemListing> Items, int Total, bool UsedSemantic, Filters Filters,
        bool NoSemanticMatches = false);

    public async Task<Results> Search(Filters filters, CancellationToken ct)
    {
        var query = db.Listings.AsNoTracking();
        var noSemanticMatches = false;
        if (!string.IsNullOrWhiteSpace(filters.Category))
        {
            var category = (ListingCategories.Canonicalize(filters.Category) ?? filters.Category.Trim()).ToLowerInvariant();
            query = query.Where(item => item.Category.ToLower() == category);
        }
        if (!string.IsNullOrWhiteSpace(filters.Condition))
        {
            var label = (ListingConditions.LabelFor(filters.Condition) ?? filters.Condition.Trim()).ToLowerInvariant();
            var stored = (ListingConditions.Canonicalize(filters.Condition) ?? filters.Condition.Trim()).ToLowerInvariant();
            query = query.Where(item => item.Condition.ToLower().Trim() == label ||
                item.Condition.ToLower().Trim() == stored);
        }
        if (!string.IsNullOrWhiteSpace(filters.SharingType)) query = query.Where(item => item.SharingType == filters.SharingType);
        if (!string.IsNullOrWhiteSpace(filters.Search))
        {
            var term = filters.Search.Trim().ToLowerInvariant();
            if (filters.Semantic && gemini.Enabled)
            {
                var eligible = await query.Where(item => item.IsAvailable && item.EmbeddingJson != null &&
                    item.EmbeddingModel == gemini.Model).OrderBy(item => item.Id).ToListAsync(ct);
                var matches = await gemini.Rank(term, eligible, ct);
                if (matches is { Count: > 0 }) return new(matches, matches.Count, true, filters);
                noSemanticMatches = matches is { Count: 0 };
            }
            query = query.Where(item => item.Title.ToLower().Contains(term) ||
                item.Category.ToLower().Contains(term) || item.Description.ToLower().Contains(term));
        }
        var ordered = query.OrderByDescending(item => item.CreatedAtUtc).ThenByDescending(item => item.Id);
        if (filters.Page is null)
        {
            var all = await ordered.ToListAsync(ct);
            return new(all, all.Count, false, filters, noSemanticMatches);
        }
        var total = await query.CountAsync(ct);
        var items = await ordered.Skip((filters.Page.Value - 1) * PageSize).Take(PageSize).ToListAsync(ct);
        return new(items, total, false, filters, noSemanticMatches);
    }

    public Task<ItemListing?> Find(int id, CancellationToken ct) =>
        db.Listings.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, ct);
}
