using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ReUseUiTM.Core;
using ReUseUiTM.Infrastructure;

namespace ReUseUiTM.Api.Controllers;

[ApiController, Authorize(Roles = "Student"), Route("api/requests")]
public sealed class RequestsController(ReUseDbContext db) : ControllerBase
{
    private Guid AccountId => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    [HttpGet]
    public Task<List<SharingRequest>> List(CancellationToken ct) =>
        db.SharingRequests.AsNoTracking()
            .Where(request => request.OwnerId == AccountId || request.RequesterId == AccountId)
            .OrderByDescending(request => request.UpdatedAtUtc).ToListAsync(ct);

    [HttpGet("notifications")]
    public async Task<IActionResult> Notifications(CancellationToken ct)
    {
        var accountId = AccountId;
        var updates = await db.SharingRequests.AsNoTracking()
            .Where(x => (x.OwnerId == accountId && x.Status == "Pending") ||
                        (x.RequesterId == accountId && x.Status != "Pending"))
            .OrderByDescending(x => x.UpdatedAtUtc).ThenByDescending(x => x.Id)
            .Take(20)
            .Select(x => new
            {
                requestId = x.Id, x.ListingId, x.Status, x.UpdatedAtUtc,
                incoming = x.OwnerId == accountId
            }).ToListAsync(ct);
        return Ok(updates);
    }

    [HttpGet("rating")]
    public async Task<object> Rating(CancellationToken ct)
    {
        var account = AccountId;
        var values = await db.SharingRequests.AsNoTracking()
            .Where(x => x.Status == "Completed" && ((x.OwnerId == account && x.Rating != null) ||
                (x.RequesterId == account && x.OwnerRating != null)))
            .Select(x => x.OwnerId == account ? x.Rating!.Value : x.OwnerRating!.Value).ToListAsync(ct);
        return new { count = values.Count, average = values.Count == 0 ? (double?)null : values.Average() };
    }

    [HttpPost, Consumes("application/json")]
    public async Task<IActionResult> Create(CreateInput input, CancellationToken ct)
    {
        var listing = await db.Listings.FindAsync([input.ListingId], ct);
        if (listing is null) return NotFound();
        if (!listing.IsAvailable || listing.OwnerId is null || listing.OwnerId == AccountId)
            return Conflict(new { message = "This listing cannot accept a request from you." });
        if (listing.SharingType == "Exchange")
        {
            if (input.OfferedItemId is null || input.OfferedItemId == listing.Id)
                return BadRequest(new { message = "Choose a different listing to offer in exchange." });
            var offered = await db.Listings.FindAsync([input.OfferedItemId.Value], ct);
            if (offered is null || offered.OwnerId != AccountId || !offered.IsAvailable || offered.SharingType != "Exchange")
                return BadRequest(new { message = "Choose an available exchange listing you own." });
        }
        else if (input.OfferedItemId != null)
            return BadRequest(new { message = "Offered items are only used for exchanges." });
        var request = new SharingRequest
        {
            ListingId = listing.Id, OwnerId = listing.OwnerId.Value,
            RequesterId = AccountId, SharingType = listing.SharingType, OfferedItemId = input.OfferedItemId, IsDemo = listing.IsDemo
        };
        db.SharingRequests.Add(request);
        if (await db.SharingRequests.AnyAsync(x => x.ListingId == listing.Id && x.RequesterId == AccountId, ct))
            return Conflict(new { message = "You already requested this listing." });
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException) { return Conflict(new { message = "The request could not be created." }); }
        return StatusCode(StatusCodes.Status201Created, request);
    }

    [HttpPatch("{id:int}"), Consumes("application/json")]
    public async Task<IActionResult> ChangeStatus(int id, StatusInput input, CancellationToken ct)
    {
        var request = await db.SharingRequests.FindAsync([id], ct);
        if (request is null || (request.OwnerId != AccountId && request.RequesterId != AccountId)) return NotFound();
        var owner = request.OwnerId == AccountId;
        var allowed = (request.Status, input.Status) switch
        {
            ("Pending", "Approved" or "Rejected") => owner,
            ("Approved", "Approved") => owner && request.CollectionAtUtc is null,
            ("Pending", "Cancelled") => !owner,
            ("Approved", "Collection Accepted") => !owner,
            ("Collection Accepted", "Handover") => owner
                ? request.OwnerHandoverAtUtc is null : request.RequesterHandoverAtUtc is null,
            ("Active", "Returned") => !owner && request.SharingType == "Borrow",
            ("Returned", "Completed") => owner && request.SharingType == "Borrow",
            ("Active", "Completed") => owner && request.SharingType != "Borrow" &&
                request.OwnerHandoverAtUtc is null && request.RequesterHandoverAtUtc is null,
            _ => false
        };
        if (!allowed) return Conflict(new { message = "This change is unavailable for the current user or status." });
        if (input.Status == "Collection Accepted" && request.CollectionAtUtc is null)
            return Conflict(new { message = "The owner must set a collection date first." });
        if (input.Status == "Approved")
        {
            if (string.IsNullOrWhiteSpace(input.CollectionPlan) || input.CollectionAt is null || input.CollectionAt <= DateTimeOffset.UtcNow)
                return BadRequest(new { message = "Enter a campus location and a future collection date and time." });
            if (request.SharingType == "Borrow" && (input.ReturnDueAt is null || input.ReturnDueAt <= input.CollectionAt))
                return BadRequest(new { message = "Choose a return date after collection." });
        }

        var listing = await db.Listings.FindAsync([request.ListingId], ct);
        if (input.Status == "Approved")
        {
            if (listing is null || (request.Status == "Pending" && !listing.IsAvailable))
                return Conflict(new { message = "The listing is unavailable." });
            if (request.SharingType == "Exchange")
            {
                var offered = request.OfferedItemId is int offeredId ? await db.Listings.FindAsync([offeredId], ct) : null;
                if (offered is null || offered.OwnerId != request.RequesterId || !offered.IsAvailable || offered.SharingType != "Exchange")
                    return Conflict(new { message = "The offered exchange item is unavailable." });
                offered.IsAvailable = false;
            }
            listing.IsAvailable = false;
            request.CollectionPlan = input.CollectionPlan!.Trim();
            request.CollectionAtUtc = input.CollectionAt!.Value.UtcDateTime;
            request.ReturnDueAtUtc = request.SharingType == "Borrow" ? input.ReturnDueAt?.UtcDateTime : null;
        }
        var now = DateTime.UtcNow;
        var nextStatus = input.Status;
        if (input.Status == "Handover")
        {
            if (owner) request.OwnerHandoverAtUtc = now;
            else request.RequesterHandoverAtUtc = now;
            nextStatus = request.OwnerHandoverAtUtc is not null && request.RequesterHandoverAtUtc is not null
                ? request.SharingType == "Borrow" ? "Active" : "Completed"
                : request.Status;
        }
        if (nextStatus == "Completed" && request.SharingType == "Borrow")
        {
            var borrowedItem = await db.Listings.IgnoreQueryFilters().SingleOrDefaultAsync(x => x.Id == request.ListingId, ct);
            if (borrowedItem is { IsWithdrawn: false }) borrowedItem.IsAvailable = true;
            listing = borrowedItem;
        }

        if (nextStatus == "Completed")
            request.EstimatedSavingsRm = listing?.EstimatedValueRm;
        request.Status = nextStatus;
        request.UpdatedAtUtc = now;
        db.RequestAuditEntries.Add(new RequestAuditEntry
        {
            RequestId = request.Id, ActorId = AccountId,
            Status = input.Status == "Handover" && nextStatus == "Collection Accepted" ? "Handover Confirmed" : nextStatus,
            CreatedAtUtc = now
        });
        return await Save(request, ct);
    }

    [HttpPut("{id:int}/feedback"), Consumes("application/json")]
    public async Task<IActionResult> Feedback(int id, FeedbackInput input, CancellationToken ct)
    {
        var request = await db.SharingRequests.FindAsync([id], ct);
        if (request is null || (request.RequesterId != AccountId && request.OwnerId != AccountId)) return NotFound();
        if (request.Status != "Completed") return Conflict(new { message = "Complete the request before leaving feedback." });
        if (request.OwnerId == AccountId)
        {
            if (request.OwnerRating != null) return Conflict(new { message = "Your rating is already saved." });
            request.OwnerRating = input.Rating;
            request.OwnerFeedback = input.Comment?.Trim();
        }
        else
        {
            if (request.Rating != null) return Conflict(new { message = "Your rating is already saved." });
            request.Rating = input.Rating;
            request.Feedback = input.Comment?.Trim();
        }
        request.UpdatedAtUtc = DateTime.UtcNow;
        return await Save(request, ct);
    }

    private async Task<IActionResult> Save(SharingRequest request, CancellationToken ct)
    {
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Conflict(new { message = "The request or listing changed. Refresh and try again." }); }
        return Ok(request);
    }

    public sealed record CreateInput([Range(1, int.MaxValue)] int ListingId, [Range(1, int.MaxValue)] int? OfferedItemId);
    public sealed record StatusInput([Required, MaxLength(20)] string Status, [MaxLength(500)] string? CollectionPlan,
        DateTimeOffset? CollectionAt, DateTimeOffset? ReturnDueAt);
    public sealed record FeedbackInput([Range(1, 5)] int Rating, [MaxLength(500)] string? Comment);
}
