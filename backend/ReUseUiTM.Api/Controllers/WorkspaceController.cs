using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using ReUseUiTM.Core;
using ReUseUiTM.Infrastructure;

namespace ReUseUiTM.Api.Controllers;

[AutoValidateAntiforgeryToken]
public sealed class WorkspaceController(ReUseDbContext db) : Controller
{
    // Share the existing command rules while the API stays available to existing clients.
    private T Command<T>() where T : ControllerBase
    {
        var command = HttpContext.RequestServices.GetRequiredService<T>();
        command.ControllerContext = ControllerContext;
        return command;
    }

    private Guid AccountId => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    private IActionResult Finish(IActionResult? result, string location, string success)
    {
        if (!ModelState.IsValid)
            TempData["Error"] = string.Join(" ", ModelState.Values.SelectMany(value => value.Errors)
                .Select(error => error.ErrorMessage).Where(message => !string.IsNullOrWhiteSpace(message)).Append("Check the submitted fields."));
        else
        {
            var status = (result as Microsoft.AspNetCore.Mvc.Infrastructure.IStatusCodeActionResult)?.StatusCode ?? 400;
            if (status is >= 200 and < 300) TempData["Message"] = success;
            else
            {
                var value = (result as ObjectResult)?.Value;
                TempData["Error"] = value?.GetType().GetProperty("message")?.GetValue(value)?.ToString()
                    ?? (status == 401 ? "Sign-in failed. Check your credentials."
                        : status == 403 ? "You do not have access to that action."
                        : status == 404 ? "The record was not found." : "The action could not be completed.");
            }
        }
        return LocalRedirect(location);
    }

    [HttpGet("/")]
    public async Task<IActionResult> Home(CancellationToken ct) =>
        User.IsInRole("Admin") ? LocalRedirect("/admin")
        : User.Identity?.IsAuthenticated == true ? LocalRedirect("/items")
        : View(await Command<DashboardController>().Sustainability(ct));

    [HttpGet("/account")]
    public IActionResult Account() => View();

    [HttpGet("/account/register")]
    public IActionResult CreateAccount() =>
        User.Identity?.IsAuthenticated == true ? LocalRedirect("/account") : View();

    [HttpGet("/access-denied")]
    public IActionResult AccessDenied() => View();

    [HttpPost("/account/login"), EnableRateLimiting("login")]
    public async Task<IActionResult> SignIn(AccountsController.Credentials input, CancellationToken ct)
    {
        var result = ModelState.IsValid ? await Command<AccountsController>().Login(input, ct) : null;
        if (result is NoContentResult)
        {
            return LocalRedirect(HttpContext.Items["ReUseSignedInRole"] as string == "Admin" ? "/admin" : "/items");
        }
        return Finish(result, "/account", "Signed in.");
    }

    [HttpPost("/account/register"), EnableRateLimiting("registration")]
    public async Task<IActionResult> Register(AccountsController.Registration input, string? confirmPassword, CancellationToken ct)
    {
        if (input.Password != confirmPassword) ModelState.AddModelError(nameof(confirmPassword), "Passwords do not match.");
        var result = ModelState.IsValid ? await Command<AccountsController>().Register(input, ct) : null;
        return Finish(result, result is NoContentResult ? "/account" : "/account/register", "Account created. You can now sign in.");
    }

    [Authorize, HttpPost("/account/logout")]
    public async Task<IActionResult> SignOutAccount()
    {
        await HttpContext.SignOutAsync();
        return LocalRedirect("/account");
    }

    [Authorize(Roles = "Student"), HttpGet("/items/new")]
    public IActionResult NewListing() => View("ListingForm", new ListingForm(null));

    [Authorize(Roles = "Student"), HttpGet("/items/{id:int}/edit")]
    public async Task<IActionResult> EditListing(int id, CancellationToken ct)
    {
        var listing = await db.Listings.FindAsync([id], ct);
        if (listing is null) return NotFound();
        return listing.OwnerId == AccountId ? View("ListingForm", new ListingForm(listing)) : Forbid();
    }

    [Authorize(Roles = "Student"), HttpPost("/items"), EnableRateLimiting("photos")]
    [RequestSizeLimit(ListingPhotoStorage.MaximumBytes + 16384)]
    public async Task<IActionResult> Publish(ItemsController.ListingInput input, IFormFile? photo, CancellationToken ct)
    {
        if (photo is null) ModelState.AddModelError("photo", "Choose a listing photo.");
        var result = ModelState.IsValid ? await Command<ItemsController>().Create(input, photo!, ct) : null;
        return Finish(result?.Result, result?.Result is CreatedAtActionResult ? "/items" : "/items/new", "Listing published.");
    }

    [Authorize(Roles = "Student"), HttpPost("/items/{id:int}/edit")]
    public async Task<IActionResult> SaveListing(int id, ItemsController.ListingInput input, CancellationToken ct)
    {
        var result = ModelState.IsValid ? await Command<ItemsController>().Update(id, input, ct) : null;
        return Finish(result?.Result ?? (result?.Value is not null ? Ok(result.Value) : null), $"/items/{id}/edit", "Listing updated.");
    }

    [Authorize(Roles = "Student"), HttpPost("/items/{id:int}/photo"), EnableRateLimiting("photos")]
    [RequestSizeLimit(ListingPhotoStorage.MaximumBytes + 16384)]
    public async Task<IActionResult> ReplacePhoto(int id, IFormFile photo, CancellationToken ct) =>
        Finish(ModelState.IsValid ? await Command<ListingPhotosController>().Upload(id, photo, ct) : null,
            $"/items/{id}/edit", "Photo updated.");

    [Authorize(Roles = "Student"), HttpPost("/items/{id:int}/withdraw")]
    public async Task<IActionResult> Withdraw(int id, CancellationToken ct)
    {
        var result = await Command<ItemsController>().Delete(id, ct);
        return Finish(result, result is NoContentResult ? "/items" : $"/items/{id}/edit", "Listing withdrawn.");
    }

    [Authorize(Roles = "Student"), HttpPost("/requests")]
    public async Task<IActionResult> SubmitRequest(RequestsController.CreateInput input, CancellationToken ct)
    {
        var result = ModelState.IsValid ? await Command<RequestsController>().Create(input, ct) : null;
        return Finish(result, $"/items/{input.ListingId}", "Request submitted.");
    }

    [Authorize(Roles = "Student"), HttpGet("/requests"), HttpGet("/requests/mine"), HttpGet("/requests/pending"), HttpGet("/feedback")]
    public async Task<IActionResult> Requests(CancellationToken ct)
    {
        var mode = HttpContext.Request.Path.Value switch { "/feedback" => "feedback", "/requests/pending" => "incoming", _ => "outgoing" };
        var rows = await Command<RequestsController>().List(ct);
        var filtered = rows.Where(row => mode == "incoming" ? row.OwnerId == AccountId :
            mode == "outgoing" ? row.RequesterId == AccountId : row.Status == "Completed").ToList();
        return View(new RequestPage(AccountId, mode, filtered,
            await Listings(filtered.SelectMany(row => new[] { row.ListingId, row.OfferedItemId ?? row.ListingId }), ct),
            await Names(filtered.SelectMany(row => new[] { row.OwnerId, row.RequesterId }), ct)));
    }

    [Authorize(Roles = "Student"), HttpPost("/requests/{id:int}/status")]
    public async Task<IActionResult> RequestStatus(int id, RequestsController.StatusInput input, bool incoming,
        DateTime? collectionAtMyt, DateTime? returnDueAtMyt, CancellationToken ct)
    {
        static DateTimeOffset? CampusTime(DateTime? value) => value is DateTime time
            ? new DateTimeOffset(DateTime.SpecifyKind(time, DateTimeKind.Unspecified), TimeSpan.FromHours(8)) : null;
        input = input with { CollectionAt = CampusTime(collectionAtMyt), ReturnDueAt = CampusTime(returnDueAtMyt) };
        return Finish(ModelState.IsValid ? await Command<RequestsController>().ChangeStatus(id, input, ct) : null,
            incoming ? "/requests/pending" : "/requests/mine", "Request updated.");
    }

    [Authorize(Roles = "Student"), HttpPost("/ratings/{id:int}")]
    public async Task<IActionResult> Rating(int id, RequestsController.FeedbackInput input, CancellationToken ct) =>
        Finish(ModelState.IsValid ? await Command<RequestsController>().Feedback(id, input, ct) : null, "/feedback", "Rating saved.");

    [HttpGet("/sustainability"), HttpGet("/dashboard")]
    public async Task<IActionResult> Sustainability(CancellationToken ct)
    {
        var controller = Command<DashboardController>();
        var campus = await controller.Sustainability(ct);
        var personal = User.Identity?.IsAuthenticated == true ? await controller.PersonalSustainability(ct) : null;
        return View(new SustainabilityPage(campus, personal));
    }

    [Authorize(Roles = "Student"), HttpPost("/reports")]
    public async Task<IActionResult> SubmitReport(ReportsController.ReportInput input, CancellationToken ct) =>
        Finish(ModelState.IsValid ? await Command<ReportsController>().Submit(input, ct) : null,
            $"/items/{input.ListingId}", "Report submitted.");

    [Authorize(Roles = "Admin"), HttpGet("/admin"), HttpGet("/admin/reports"), HttpGet("/admin/users"), HttpGet("/admin/audit")]
    public async Task<IActionResult> Admin(CancellationToken ct)
    {
        var mode = Request.Path.Value switch { "/admin/reports" => "reports", "/admin/users" => "users", "/admin/audit" => "audit", _ => "dashboard" };
        var reports = Command<ReportsController>();
        var accounts = Command<AdminAccountsController>();
        var dashboard = Command<DashboardController>();
        var reportRows = mode switch
        {
            "reports" => await reports.List(ct),
            "audit" => await reports.Audit(ct),
            "dashboard" => await db.ListingReports.AsNoTracking().Where(x => x.Status == "Open")
                .OrderByDescending(x => x.CreatedAtUtc).Take(5).ToListAsync(ct),
            _ => []
        };
        var accountAudit = mode == "audit" ? await accounts.Audit(ct) : [];
        var requestAudit = mode == "audit" ? await reports.RequestAudit(ct) : [];
        return View(new AdminPage(mode,
            mode == "dashboard" ? await dashboard.Admin(ct) : null,
            mode == "dashboard" ? await dashboard.Sustainability(ct) : null,
            reportRows, mode == "users" ? await accounts.List(ct) : [], accountAudit, requestAudit,
            await Listings(reportRows.Select(x => x.ListingId), ct),
            await Names(ReportPeople(reportRows).Concat(accountAudit.SelectMany(x => new[] { x.AccountId, x.AdminId }))
                .Concat(requestAudit.Select(x => x.ActorId)), ct)));
    }

    [Authorize(Roles = "Admin"), HttpPost("/admin/reports/{id:int}/resolve")]
    public async Task<IActionResult> ReviewReport(int id, ReportsController.Decision input, CancellationToken ct) =>
        Finish(ModelState.IsValid ? await Command<ReportsController>().Review(id, input, ct) : null, "/admin/reports", "Report reviewed.");

    [Authorize(Roles = "Admin"), HttpGet("/admin/reports/{id:int}")]
    public async Task<IActionResult> ReportDetails(int id, CancellationToken ct)
    {
        var report = await db.ListingReports.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (report is null) return NotFound();
        return View("Admin", new AdminPage("review", null, null, [report], [], [], [],
            await Listings([report.ListingId], ct), await Names(ReportPeople([report]), ct)));
    }

    [Authorize(Roles = "Admin"), HttpPost("/admin/users/{id:guid}/suspend")]
    public async Task<IActionResult> ModerateAccount(Guid id, AdminAccountsController.StatusInput input, CancellationToken ct) =>
        Finish(ModelState.IsValid ? await Command<AdminAccountsController>().SetStatus(id, input, ct) : null, "/admin/users", "Account updated.");

    private static IEnumerable<Guid> ReportPeople(IEnumerable<ListingReport> reports) =>
        reports.SelectMany(x => new[] { x.ReporterId, x.ReviewedBy ?? x.ReporterId });

    // Past requests and reports can refer to withdrawn or hidden listings, whose pages and photos are no longer served.
    private async Task<Dictionary<int, ListingSummary>> Listings(IEnumerable<int> ids, CancellationToken ct)
    {
        var wanted = ids.Distinct().ToList();
        if (wanted.Count == 0) return [];
        var visible = await db.Listings.Where(x => wanted.Contains(x.Id)).Select(x => x.Id).ToListAsync(ct);
        var rows = await db.Listings.IgnoreQueryFilters().AsNoTracking().Where(x => wanted.Contains(x.Id))
            .Select(x => new ListingSummary(x.Id, x.Title, x.Category, x.Condition, x.SharingType, x.OwnerName, x.ImageUrl, false))
            .ToListAsync(ct);
        return rows.ToDictionary(x => x.Id, x => x with { IsVisible = visible.Contains(x.Id) });
    }

    private async Task<Dictionary<Guid, string>> Names(IEnumerable<Guid> ids, CancellationToken ct)
    {
        var wanted = ids.Distinct().ToList();
        return wanted.Count == 0 ? [] : await db.Accounts.AsNoTracking().Where(x => wanted.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.DisplayName, ct);
    }

    public sealed record ListingSummary(int Id, string Title, string Category, string Condition, string SharingType,
        string OwnerName, string ImageUrl, bool IsVisible);
    public sealed record ListingForm(ItemListing? Listing);
    public sealed record RequestPage(Guid AccountId, string Mode, List<SharingRequest> Rows,
        Dictionary<int, ListingSummary> Listings, Dictionary<Guid, string> Names);
    public sealed record SustainabilityPage(DashboardController.SustainabilityResult Campus, DashboardController.SustainabilityResult? Personal);
    public sealed record AdminPage(string Mode, DashboardController.AdminTotals? Metrics,
        DashboardController.SustainabilityResult? Campus, List<ListingReport> Reports, List<AdminAccountsController.AccountSummary> Accounts,
        List<AccountModeration> AccountAudit, List<RequestAuditEntry> RequestAudit,
        Dictionary<int, ListingSummary> Listings, Dictionary<Guid, string> Names);
}
