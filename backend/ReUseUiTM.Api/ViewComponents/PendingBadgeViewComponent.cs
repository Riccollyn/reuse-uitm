using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ReUseUiTM.Infrastructure;

namespace ReUseUiTM.Api.ViewComponents;

/// <summary>Counts the requests waiting for the signed-in owner's decision, for the sidebar.</summary>
public sealed class PendingBadgeViewComponent(ReUseDbContext db) : ViewComponent
{
    public async Task<IViewComponentResult> InvokeAsync()
    {
        var count = Guid.TryParse(UserClaimsPrincipal.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
            ? await db.SharingRequests.CountAsync(x => x.OwnerId == id && x.Status == "Pending", HttpContext.RequestAborted) : 0;
        return View(count);
    }
}
