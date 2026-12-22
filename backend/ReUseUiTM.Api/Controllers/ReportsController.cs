using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ReUseUiTM.Core;
using ReUseUiTM.Infrastructure;

namespace ReUseUiTM.Api.Controllers;

[ApiController, Route("api/reports")]
public sealed class ReportsController(ReUseDbContext db) : ControllerBase
{
    private Guid AccountId => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    [Authorize(Roles = "Student"), HttpPost, Consumes("application/json")]
    public async Task<IActionResult> Submit(ReportInput input, CancellationToken ct)
    {
        var listing = await db.Listings.FindAsync([input.ListingId], ct);
        if (listing is null) return NotFound();
        if (listing.OwnerId == AccountId) return BadRequest(new { message = "You cannot report your own listing." });
        var accountId = AccountId;
        if (await db.ListingReports.AnyAsync(x => x.ListingId == input.ListingId && x.ReporterId == accountId, ct))
            return Conflict(new { message = "You have already reported this listing." });
        var report = new ListingReport { ListingId = input.ListingId, ReporterId = accountId, Reason = input.Reason.Trim() };
        db.ListingReports.Add(report);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException) { return Conflict(new { message = "The report could not be saved." }); }
        return StatusCode(201, new { report.Id, report.Status });
    }

    [Authorize(Roles = "Admin"), HttpGet]
    public Task<List<ListingReport>> List(CancellationToken ct) => db.ListingReports.AsNoTracking()
        .OrderByDescending(x => x.CreatedAtUtc).ToListAsync(ct);

    [Authorize(Roles = "Admin"), HttpGet("audit")]
    public Task<List<ListingReport>> Audit(CancellationToken ct) => db.ListingReports.AsNoTracking()
        .Where(x => x.ReviewedAtUtc != null).OrderByDescending(x => x.ReviewedAtUtc).ToListAsync(ct);

    [Authorize(Roles = "Admin"), HttpGet("audit/requests")]
    public Task<List<RequestAuditEntry>> RequestAudit(CancellationToken ct) =>
        db.RequestAuditEntries.AsNoTracking().OrderByDescending(x => x.CreatedAtUtc).ToListAsync(ct);

    [Authorize(Roles = "Admin"), HttpPatch("{id:int}"), Consumes("application/json")]
    public async Task<IActionResult> Review(int id, Decision input, CancellationToken ct)
    {
        if (input.Status is not ("Hidden" or "Dismissed")) return BadRequest();
        var report = await db.ListingReports.FindAsync([id], ct);
        if (report is null) return NotFound();
        if (report.Status != "Open") return Conflict(new { message = "This report was already resolved." });
        report.Status = input.Status;
        report.ReviewedBy = AccountId;
        report.ReviewedAtUtc = DateTime.UtcNow;
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Conflict(new { message = "This report changed during review." }); }
        return Ok(report);
    }

    public sealed record ReportInput([Range(1, int.MaxValue)] int ListingId, [Required, MaxLength(500)] string Reason);
    public sealed record Decision([Required, MaxLength(16)] string Status);
}
