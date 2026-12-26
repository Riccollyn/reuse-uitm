using Microsoft.AspNetCore.Mvc;using Microsoft.EntityFrameworkCore;using ReUseUiTM.Core;using ReUseUiTM.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.RateLimiting;
using System.Security.Claims;
using System.ComponentModel.DataAnnotations;
namespace ReUseUiTM.Api.Controllers;
[ApiController,Route("api/items")] public sealed class ItemsController(ReUseDbContext db, CatalogueService catalogue, ListingPhotoStorage photos):ControllerBase {
 [HttpGet, EnableRateLimiting("semantic")]
 public async Task<IReadOnlyList<ItemListing>> Get(string? search, string? category, string? condition,
     string? sharingType, bool semantic, [Range(1, 100000)] int? page, CancellationToken ct)
 {
     var result = await catalogue.Search(new(search, category, condition, sharingType, semantic, page), ct);
     Response.Headers["X-Search-Mode"] = result.UsedSemantic ? "semantic" : "keyword";
     if (page is not null && !result.UsedSemantic)
         Response.Headers["X-Total-Count"] = result.Total.ToString(System.Globalization.CultureInfo.InvariantCulture);
     return result.Items;
 }
 [Authorize(Roles = "Student"), HttpGet("offers")]
 public Task<List<ItemListing>> Offers(CancellationToken ct)
 {
     var id = CurrentAccountId;
     return db.Listings.AsNoTracking()
         .Where(item => item.OwnerId == id && item.IsAvailable && item.SharingType == "Exchange" && !item.IsDemo)
         .OrderBy(item => item.Title).ToListAsync(ct);
 }
 [HttpGet("{id:int}")]
 public async Task<ActionResult<ItemListing>> GetById(int id, CancellationToken ct)
 {
     var listing = await catalogue.Find(id, ct);
     if (listing is null) return NotFound();
     return listing;
 }

 [Authorize(Roles = "Student"), HttpPost, Consumes("multipart/form-data")]
 [RequestSizeLimit(ListingPhotoStorage.MaximumBytes + 16384)]
 [EnableRateLimiting("photos")]
 public async Task<ActionResult<ItemListing>> Create([FromForm] ListingInput input, [FromForm, Required] IFormFile photo, CancellationToken ct)
 {
     if (!IsSharingType(input.SharingType)) return BadRequest(new { message = "Select Borrow, Donate, or Exchange." });
     var category = ListingCategories.Canonicalize(input.Category);
     if (category is null) return BadRequest(new { message = "Choose an approved academic item category." });
     var condition = ListingConditions.Canonicalize(input.Condition);
     if (condition is null) return BadRequest(new { message = "Choose one of the listed item conditions." });
     var ownerId = CurrentAccountId;
     if (await db.Listings.IgnoreQueryFilters().CountAsync(item => item.OwnerId == ownerId, ct) >= 50)
         return Conflict(new { message = "Each account can have up to 50 listings." });
     var photoId = await photos.Store(photo, ct);
     if (photoId is null) return BadRequest(new { message = "Upload a JPEG, PNG, or WebP photo up to 5 MB." });
     var listing = new ItemListing
     {
         OwnerId = CurrentAccountId,
         OwnerName = User.Identity!.Name!,
         Title = input.Title.Trim(),
         Description = input.Description?.Trim() ?? "",
         Category = category,
         Condition = condition,
         SharingType = input.SharingType,
         Campus = input.Campus.Trim(),
         EstimatedValueRm = input.EstimatedValueRm,
         ImageUrl = $"/api/listing-photos/{photoId.Value:N}"
     };
     db.Listings.Add(listing);
     try { await db.SaveChangesAsync(ct); }
     catch
     {
         await photos.Remove(listing.ImageUrl);
         throw;
     }
     return CreatedAtAction(nameof(GetById), new { id = listing.Id }, listing);
 }

 [Authorize(Roles = "Student"), HttpPut("{id:int}"), Consumes("application/json")]
 public async Task<ActionResult<ItemListing>> Update(int id, ListingInput input, CancellationToken ct)
 {
     var listing = await db.Listings.FindAsync([id], ct);
     if (listing is null) return NotFound();
     if (listing.OwnerId != CurrentAccountId) return Forbid();
     if (!IsSharingType(input.SharingType)) return BadRequest(new { message = "Select Borrow, Donate, or Exchange." });
     var category = ListingCategories.Canonicalize(input.Category);
     if (category is null) return BadRequest(new { message = "Choose an approved academic item category." });
     var condition = ListingConditions.Canonicalize(input.Condition);
     if (condition is null) return BadRequest(new { message = "Choose one of the listed item conditions." });
     if (listing.SharingType != input.SharingType &&
         await db.SharingRequests.AnyAsync(x => (x.ListingId == id || x.OfferedItemId == id) && x.Status != "Completed" && x.Status != "Cancelled" && x.Status != "Rejected", ct))
         return Conflict(new { message = "Resolve current requests before changing the sharing type." });
     listing.Title = input.Title.Trim();
     listing.Description = input.Description?.Trim() ?? "";
     listing.Category = category;
     listing.EmbeddingJson = null;
     listing.EmbeddingModel = null;
     listing.EmbeddedAtUtc = null;
     listing.Condition = condition;
     listing.SharingType = input.SharingType;
     listing.Campus = input.Campus.Trim();
     listing.EstimatedValueRm = input.EstimatedValueRm;
     await db.SaveChangesAsync(ct);
     return listing;
 }

 [Authorize(Roles = "Student"), HttpDelete("{id:int}")]
 public async Task<IActionResult> Delete(int id, CancellationToken ct)
 {
     var listing = await db.Listings.FindAsync([id], ct);
     if (listing is null) return NotFound();
     if (listing.OwnerId != CurrentAccountId) return Forbid();
     if (await db.SharingRequests.AnyAsync(x => (x.ListingId == id || x.OfferedItemId == id) && x.Status != "Completed" && x.Status != "Cancelled" && x.Status != "Rejected", ct))
         return Conflict(new { message = "Resolve current requests before deleting this listing." });
     listing.IsWithdrawn = true;
     listing.IsAvailable = false;
     try { await db.SaveChangesAsync(ct); }
     catch (DbUpdateConcurrencyException)
     {
         return Conflict(new { message = "The listing changed. Refresh and try again." });
     }
     return NoContent();
 }

 private Guid CurrentAccountId => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
 private static bool IsSharingType(string value) => value is "Borrow" or "Donate" or "Exchange";

 public sealed record ListingInput(
     [Required, MaxLength(150)] string Title,
     [MaxLength(2000)] string? Description,
     [Required, MaxLength(80)] string Category,
     [Required, MaxLength(80)] string Condition,
     [Required, MaxLength(16)] string SharingType,
     [Required, MaxLength(100)] string Campus,
     [Range(typeof(decimal), "0", "999999.99")] decimal? EstimatedValueRm);
}
