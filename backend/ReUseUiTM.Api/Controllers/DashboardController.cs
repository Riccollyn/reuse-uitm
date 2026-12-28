using Microsoft.AspNetCore.Authorization;
using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ReUseUiTM.Infrastructure;

namespace ReUseUiTM.Api.Controllers;

[ApiController, Route("api/dashboard")]
public sealed class DashboardController(ReUseDbContext db, IConfiguration configuration) : ControllerBase
{
    [HttpGet("sustainability")]
    public Task<SustainabilityResult> Sustainability(CancellationToken ct) =>
        SustainabilityTotals(db.SharingRequests, ct);

    [Authorize, HttpGet("sustainability/me")]
    public Task<SustainabilityResult> PersonalSustainability(CancellationToken ct)
    {
        var id = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        return SustainabilityTotals(db.SharingRequests.Where(x => x.OwnerId == id || x.RequesterId == id), ct);
    }

    private static async Task<SustainabilityResult> SustainabilityTotals(IQueryable<ReUseUiTM.Core.SharingRequest> requests, CancellationToken ct)
    {
        var completed = requests.Where(x => x.Status == "Completed");
        var actual = await Summarize(completed.Where(x => !x.IsDemo), ct);
        return new(actual.Borrowings, actual.Donations, actual.Exchanges, actual.ItemsReused, actual.EstimatedSavingsRm,
            await Summarize(completed.Where(x => x.IsDemo), ct));
    }

    private static async Task<Totals> Summarize(IQueryable<ReUseUiTM.Core.SharingRequest> completed, CancellationToken ct)
    {
        var counts = await completed
            .GroupBy(x => x.SharingType)
            .Select(group => new { Type = group.Key, Count = group.Count() })
            .ToDictionaryAsync(x => x.Type, x => x.Count, ct);
        var borrowings = counts.GetValueOrDefault("Borrow");
        var donations = counts.GetValueOrDefault("Donate");
        var exchanges = counts.GetValueOrDefault("Exchange");
        var twoItemExchanges = await completed.CountAsync(x => x.SharingType == "Exchange" && x.OfferedItemId != null, ct);
        var estimate = await completed.Where(x => x.EstimatedSavingsRm >= 0).SumAsync(x => x.EstimatedSavingsRm, ct) ?? 0m;
        return new(borrowings, donations, exchanges, borrowings + donations + exchanges + twoItemExchanges, estimate);
    }

    public sealed record Totals(int Borrowings, int Donations, int Exchanges, int ItemsReused, decimal EstimatedSavingsRm);
    public sealed record SustainabilityResult(int Borrowings, int Donations, int Exchanges, int ItemsReused, decimal EstimatedSavingsRm, Totals Demo);
    public sealed record AdminTotals(int OpenReports, int CampusListings, int StudentMembers);

    [Authorize(Roles = "Admin"), HttpGet("admin")]
    public async Task<AdminTotals> Admin(CancellationToken ct)
    {
        var adminEmail = configuration["Admin:Email"]?.Trim().ToUpperInvariant();
        return new(
            await db.ListingReports.CountAsync(report => report.Status == "Open", ct),
            await db.Listings.CountAsync(ct),
            await db.Accounts.CountAsync(account => account.Email != adminEmail, ct));
    }
}
