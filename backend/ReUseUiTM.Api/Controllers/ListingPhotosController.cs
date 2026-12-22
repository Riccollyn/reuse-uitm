using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using ReUseUiTM.Infrastructure;

namespace ReUseUiTM.Api.Controllers;

[ApiController, Route("api/items/{id:int}/photo")]
public sealed class ListingPhotosController(ReUseDbContext db, ListingPhotoStorage photos) : ControllerBase
{
    [HttpGet("/api/listing-photos/{file:guid}")]
    public async Task<IActionResult> GetPublished(Guid file, CancellationToken ct)
    {
        var url = $"/api/listing-photos/{file:N}";
        if (!await db.Listings.AnyAsync(item => item.ImageUrl == url, ct)) return NotFound();
        return await Serve(file, ct);
    }

    [HttpGet]
    public async Task<IActionResult> Get(int id, CancellationToken ct)
    {
        var listing = await db.Listings.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, ct);
        var prefix = $"/api/items/{id}/photo?file=";
        if (listing is null || !listing.ImageUrl.StartsWith(prefix, StringComparison.Ordinal) ||
            !Guid.TryParseExact(listing.ImageUrl[prefix.Length..], "N", out var file)) return NotFound();
        return await Serve(file, ct);
    }

    private async Task<IActionResult> Serve(Guid file, CancellationToken ct)
    {
        var content = await photos.Read(file, ct);
        if (content is null) return NotFound();
        var type = ListingPhotoStorage.ImageType(content);
        if (type is null) return NotFound();
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return File(content, type);
    }

    [Authorize(Roles = "Student"), HttpPut, Consumes("multipart/form-data")]
    [RequestSizeLimit(ListingPhotoStorage.MaximumBytes + 16384)]
    [EnableRateLimiting("photos")]
    public async Task<IActionResult> Upload(int id, IFormFile photo, CancellationToken ct)
    {
        var listing = await db.Listings.FindAsync([id], ct);
        if (listing is null) return NotFound();
        if (listing.OwnerId != Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!)) return Forbid();
        var file = await photos.Store(photo, ct);
        if (file is null) return BadRequest(new { message = "Upload a JPEG, PNG, or WebP photo up to 5 MB." });
        var previous = listing.ImageUrl;
        try
        {
            listing.ImageUrl = $"/api/listing-photos/{file.Value:N}";
            await db.SaveChangesAsync(ct);
        }
        catch
        {
            await photos.Remove(listing.ImageUrl);
            throw;
        }
        if (!await db.SharingRequests.AnyAsync(request => request.ListingId == id || request.OfferedItemId == id, ct))
            await photos.Remove(previous);
        return Ok(listing);
    }
}
