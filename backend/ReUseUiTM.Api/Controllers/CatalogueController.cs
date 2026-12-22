using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using ReUseUiTM.Infrastructure;

namespace ReUseUiTM.Api.Controllers;

public sealed class CatalogueController(CatalogueService catalogue, ReUseDbContext db) : Controller
{
    [HttpGet("/"), HttpGet("/items"), EnableRateLimiting("semantic")]
    public async Task<IActionResult> Index(string? search, string? category, string? condition,
        string? sharingType, bool semantic, int page = 1, CancellationToken ct = default)
    {
        if (!ModelState.IsValid || page is < 1 or > 100000) return BadRequest();
        return View(await catalogue.Search(new(search, category, condition, sharingType, semantic, page), ct));
    }

    [HttpGet("/items/{id:int}")]
    public async Task<IActionResult> Details(int id, CancellationToken ct)
    {
        var item = await catalogue.Find(id, ct);
        if (item?.SharingType == "Exchange" && User.IsInRole("Student") &&
            Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var accountId))
            ViewData["Offers"] = await db.Listings.AsNoTracking().Where(x => x.OwnerId == accountId &&
                x.Id != id && x.IsAvailable && x.SharingType == "Exchange" && !x.IsDemo)
                .OrderBy(x => x.Title).ToListAsync(ct);
        return item is null ? NotFound() : View(item);
    }
}
