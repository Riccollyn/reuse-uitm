using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ReUseUiTM.Core;
using ReUseUiTM.Infrastructure;

namespace ReUseUiTM.Api.Controllers;

[ApiController, Authorize(Roles = "Admin"), Route("api/admin/accounts")]
public sealed class AdminAccountsController(ReUseDbContext db, IConfiguration configuration) : ControllerBase
{
    private string? AdminEmail => configuration["Admin:Email"]?.Trim().ToUpperInvariant();

    [HttpGet]
    public Task<List<AccountSummary>> List(CancellationToken ct)
    {
        var adminEmail = AdminEmail;
        return db.Accounts.AsNoTracking().Where(x => x.Email != adminEmail)
            .OrderBy(x => x.DisplayName).Select(x => new AccountSummary(x.Id, x.DisplayName, x.Email, x.IsSuspended))
            .ToListAsync(ct);
    }

    [HttpGet("audit")]
    public Task<List<AccountModeration>> Audit(CancellationToken ct) =>
        db.AccountModerationEvents.AsNoTracking().OrderByDescending(x => x.CreatedAtUtc).ToListAsync(ct);

    [HttpPatch("{id:guid}"), Consumes("application/json")]
    public async Task<IActionResult> SetStatus(Guid id, StatusInput input, CancellationToken ct)
    {
        var adminId = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var account = await db.Accounts.FindAsync([id], ct);
        if (account is null) return NotFound();
        if (account.Id == adminId || account.Email == AdminEmail) return Forbid();
        if (account.IsSuspended != input.Suspended)
        {
            account.IsSuspended = input.Suspended;
            account.SessionVersion++;
            db.AccountModerationEvents.Add(new AccountModeration
            {
                AccountId = id, AdminId = adminId, Suspended = input.Suspended, CreatedAtUtc = DateTime.UtcNow
            });
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateConcurrencyException) { return Conflict(new { message = "The account was changed. Refresh and retry." }); }
        }
        return Ok(new { account.Id, account.DisplayName, account.Email, account.IsSuspended });
    }

    public sealed record StatusInput(bool Suspended);
    public sealed record AccountSummary(Guid Id, string DisplayName, string Email, bool IsSuspended);
}
