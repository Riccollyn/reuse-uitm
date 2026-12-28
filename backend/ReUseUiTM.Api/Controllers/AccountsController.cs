using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using ReUseUiTM.Core;
using ReUseUiTM.Infrastructure;

namespace ReUseUiTM.Api.Controllers;

[ApiController, Route("api/account")]
public sealed class AccountsController(ReUseDbContext db, IPasswordHasher<StudentAccount> passwords, IConfiguration configuration, IWebHostEnvironment environment) : ControllerBase
{
    private string? AdminEmail => configuration["Admin:Email"]?.Trim().ToUpperInvariant();
    [HttpPost("register"), Consumes("application/json"), EnableRateLimiting("registration")]
    public async Task<IActionResult> Register(Registration input, CancellationToken ct)
    {
        if (!environment.IsDevelopment() && input.Password.Length < 8)
            return BadRequest(new { message = "Use at least 8 characters for your password." });
        var email = input.Email.Trim().ToUpperInvariant();
        if (email == AdminEmail || await db.Accounts.AnyAsync(account => account.Email == email, ct))
            return Conflict(new { message = "An account already uses that email." });

        var account = new StudentAccount { Id = Guid.NewGuid(), Email = email, DisplayName = input.DisplayName.Trim() };
        account.PasswordHash = passwords.HashPassword(account, input.Password);
        db.Accounts.Add(account);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException exception) when (exception.InnerException is MySql.Data.MySqlClient.MySqlException { Number: 1062 })
        {
            return Conflict(new { message = "An account already uses that email." });
        }
        return NoContent();
    }

    [HttpPost("login"), Consumes("application/json"), EnableRateLimiting("login")]
    public async Task<IActionResult> Login(Credentials input, CancellationToken ct)
    {
        var email = input.Email.Trim().ToUpperInvariant();
        var localHash = configuration["Admin:LocalTestingPasswordHash"];
        var localAdmin = environment.IsDevelopment() && email == "ADMIN" &&
            AdminEmail is not null && !string.IsNullOrWhiteSpace(localHash);
        if (localAdmin) email = AdminEmail!;
        else if (!new EmailAddressAttribute().IsValid(email)) return Unauthorized();
        var account = await db.Accounts.SingleOrDefaultAsync(account => account.Email == email, ct);
        if (account is null || passwords.VerifyHashedPassword(account, localAdmin ? localHash! : account.PasswordHash, input.Password) == PasswordVerificationResult.Failed)
            return Unauthorized();
        // Only someone with the right password learns that the account is suspended.
        if (account.IsSuspended)
            return Unauthorized(new { message = "This account is suspended. Contact an administrator to restore it." });

        var role = "Student";
        if (localAdmin || (email == AdminEmail && configuration["Admin:PasswordHash"] is { Length: > 0 } adminHash &&
            passwords.VerifyHashedPassword(account, adminHash, input.Password) != PasswordVerificationResult.Failed))
            role = "Admin";
        var identity = new ClaimsIdentity(
            [new(ClaimTypes.NameIdentifier, account.Id.ToString()), new(ClaimTypes.Name, account.DisplayName), new(ClaimTypes.Role, role), new("session_version", account.SessionVersion.ToString(System.Globalization.CultureInfo.InvariantCulture))],
            CookieAuthenticationDefaults.AuthenticationScheme);
        await HttpContext.SignInAsync(new ClaimsPrincipal(identity));
        HttpContext.Items["ReUseSignedInRole"] = role;
        return NoContent();
    }

    [Authorize, HttpGet("me")]
    public object Me() => new { id = User.FindFirstValue(ClaimTypes.NameIdentifier), displayName = User.Identity!.Name, isAdmin = User.IsInRole("Admin") };

    [Authorize, HttpPost("logout"), Consumes("application/json")]
    public async Task<IActionResult> Logout([FromBody] System.Text.Json.JsonElement _)
    {
        await HttpContext.SignOutAsync();
        return NoContent();
    }

    public sealed record Registration(
        [Required, EmailAddress, MaxLength(254)] string Email,
        [Required, MaxLength(128)] string Password,
        [Required, MaxLength(100)] string DisplayName);

    public sealed record Credentials(
        [Required, MaxLength(254)] string Email,
        [Required, MaxLength(128)] string Password);
}
