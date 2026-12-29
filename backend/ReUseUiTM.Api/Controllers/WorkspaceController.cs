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
public sealed class WorkspaceController(ReUseDbContext db, ILogger<WorkspaceController> logger) : Controller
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
        : View(new SustainabilityPage(await Command<DashboardController>().Sustainability(ct), await Trend(null, ct), null, null));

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
        IActionResult? result;
        try { result = ModelState.IsValid ? await Command<AccountsController>().Login(input, ct) : null; }
        catch (Exception exception) when (!ct.IsCancellationRequested)
        {
            logger.LogError(exception, "Sign-in could not be completed");
            result = Unavailable("sign you in");
        }
        if (result is NoContentResult)
        {
            return LocalRedirect(HttpContext.Items["ReUseSignedInRole"] as string == "Admin" ? "/admin" : "/items");
        }
        TempData["Email"] = input.Email;
        return Finish(result, "/account", "Signed in.");
    }

    [HttpPost("/account/register"), EnableRateLimiting("registration")]
    public async Task<IActionResult> Register(AccountsController.Registration input, string? confirmPassword, CancellationToken ct)
    {
        if (input.Password != confirmPassword) ModelState.AddModelError(nameof(confirmPassword), "Passwords do not match.");
        IActionResult? result;
        try { result = ModelState.IsValid ? await Command<AccountsController>().Register(input, ct) : null; }
        catch (Exception exception) when (!ct.IsCancellationRequested)
        {
            logger.LogError(exception, "Registration could not be completed");
            result = Unavailable("create your account");
        }
        // Keep what was typed: the form is shown again after a problem, and sign-in needs the email.
        TempData["Email"] = input.Email;
        if (result is not NoContentResult) TempData["DisplayName"] = input.DisplayName;
        return Finish(result, result is NoContentResult ? "/account" : "/account/register", "Account created. You can now sign in.");
    }

    private ObjectResult Unavailable(string action) => StatusCode(StatusCodes.Status503ServiceUnavailable,
        new { message = $"We could not {action} because the server is not responding. Try again in a minute." });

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
        return View(mode == "feedback" ? "Feedback" : "Requests", new RequestPage(AccountId, mode, filtered,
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
        var student = User.IsInRole("Student");
        return View(new SustainabilityPage(campus, await Trend(null, ct),
            student ? await controller.PersonalSustainability(ct) : null, student ? await Trend(AccountId, ct) : null));
    }

    [Authorize(Roles = "Student"), HttpPost("/reports")]
    public async Task<IActionResult> SubmitReport(ReportsController.ReportInput input, CancellationToken ct) =>
        Finish(ModelState.IsValid ? await Command<ReportsController>().Submit(input, ct) : null,
            $"/items/{input.ListingId}", "Report submitted.");

    [Authorize(Roles = "Admin"), HttpGet("/admin"), HttpGet("/admin/reports"), HttpGet("/admin/users"), HttpGet("/admin/audit")]
    public async Task<IActionResult> Admin(CancellationToken ct)
    {
        var mode = Request.Path.Value switch { "/admin/reports" => "reports", "/admin/users" => "users", "/admin/audit" => "audit", _ => "dashboard" };
        if (mode == "dashboard")
        {
            var dashboard = Command<DashboardController>();
            var campuses = await db.Listings.GroupBy(x => x.Campus).Select(x => new { x.Key, Count = x.Count() }).ToListAsync(ct);
            return View(new AdminPage(mode)
            {
                Metrics = await dashboard.Admin(ct),
                Sustainability = new(await dashboard.Sustainability(ct), await Trend(null, ct), null, null),
                Audit = await AuditRows(5, false, ct),
                CampusTotals = campuses.OrderByDescending(x => x.Count).ThenBy(x => x.Key).Select(x => new CampusTotal(x.Key, x.Count)).ToList()
            });
        }
        if (mode == "users") return View(new AdminPage(mode) { Accounts = await Command<AdminAccountsController>().List(ct) });
        if (mode == "audit") return View(new AdminPage(mode) { Audit = await AuditRows(null, true, ct) });
        var reports = await Command<ReportsController>().List(ct);
        return View(new AdminPage(mode)
        {
            Reports = reports,
            Listings = await Listings(reports.Select(x => x.ListingId), ct),
            Names = await Names(ReportPeople(reports), ct)
        });
    }

    /// <summary>Report decisions, account actions and (optionally) request changes in one list, newest first.</summary>
    private async Task<List<AuditRow>> AuditRows(int? limit, bool includeRequests, CancellationToken ct)
    {
        IQueryable<T> Limit<T>(IQueryable<T> query) => limit is int count ? query.Take(count) : query;
        var reports = await Limit(db.ListingReports.AsNoTracking().Where(x => x.ReviewedAtUtc != null)
            .OrderByDescending(x => x.ReviewedAtUtc)).ToListAsync(ct);
        var accounts = await Limit(db.AccountModerationEvents.AsNoTracking().OrderByDescending(x => x.CreatedAtUtc)).ToListAsync(ct);
        var changes = includeRequests
            ? await Limit(from entry in db.RequestAuditEntries.AsNoTracking()
                          join request in db.SharingRequests on entry.RequestId equals request.Id
                          orderby entry.CreatedAtUtc descending
                          select new { entry.CreatedAtUtc, entry.Status, entry.ActorId, request.ListingId, request.SharingType }).ToListAsync(ct)
            : [];
        var listings = await Listings(reports.Select(x => x.ListingId).Concat(changes.Select(x => x.ListingId)), ct);
        var names = await Names(ReportPeople(reports).Concat(accounts.SelectMany(x => new[] { x.AccountId, x.AdminId }))
            .Concat(changes.Select(x => x.ActorId)), ct);
        string Title(int id) => listings.GetValueOrDefault(id)?.Title ?? "Removed listing";
        string Name(Guid? id) => names.GetValueOrDefault(id ?? Guid.Empty) ?? "Unknown account";
        var rows = reports.Select(x => new AuditRow(x.ReviewedAtUtc!.Value, "Report",
                x.Status == "Hidden" ? "Listing hidden" : "Report dismissed", Title(x.ListingId), x.Reason, Name(x.ReviewedBy)))
            .Concat(accounts.Select(x => new AuditRow(x.CreatedAtUtc, "Account",
                x.Suspended ? "Account suspended" : "Account restored", Name(x.AccountId), null, Name(x.AdminId))))
            .Concat(changes.Select(x => new AuditRow(x.CreatedAtUtc, "Request", x.Status, Title(x.ListingId),
                $"{x.SharingType} request", Name(x.ActorId))))
            .OrderByDescending(x => x.AtUtc);
        return (limit is int most ? rows.Take(most) : rows).ToList();
    }

    /// <summary>Completed transactions for each of the last six campus months, oldest first.</summary>
    private async Task<List<MonthTotal>> Trend(Guid? account, CancellationToken ct)
    {
        var today = DateTime.UtcNow.AddHours(8);
        var first = new DateTime(today.Year, today.Month, 1).AddMonths(-5);
        var since = first.AddHours(-8);
        var requests = db.SharingRequests.AsNoTracking().Where(x => x.Status == "Completed" && !x.IsDemo);
        if (account is Guid id) requests = requests.Where(x => x.OwnerId == id || x.RequesterId == id);
        var completed = await (from entry in db.RequestAuditEntries.AsNoTracking()
                               where entry.Status == "Completed" && entry.CreatedAtUtc >= since
                               join request in requests on entry.RequestId equals request.Id
                               select new { entry.CreatedAtUtc, request.SharingType }).ToListAsync(ct);
        var months = completed.ToLookup(x => (Ui.CampusMonth(x.CreatedAtUtc), x.SharingType));
        return Enumerable.Range(0, 6).Select(first.AddMonths).Select(month => new MonthTotal(month,
            months[(month, "Borrow")].Count(), months[(month, "Donate")].Count(), months[(month, "Exchange")].Count())).ToList();
    }

    [Authorize(Roles = "Admin"), HttpPost("/admin/reports/{id:int}/resolve")]
    public async Task<IActionResult> ReviewReport(int id, ReportsController.Decision input, CancellationToken ct) =>
        Finish(ModelState.IsValid ? await Command<ReportsController>().Review(id, input, ct) : null, "/admin/reports", "Report reviewed.");

    [Authorize(Roles = "Admin"), HttpGet("/admin/reports/{id:int}")]
    public async Task<IActionResult> ReportDetails(int id, CancellationToken ct)
    {
        var report = await db.ListingReports.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (report is null) return NotFound();
        return View("Admin", new AdminPage("review")
        {
            Reports = [report],
            Listings = await Listings([report.ListingId], ct),
            Names = await Names(ReportPeople([report]), ct)
        });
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
    public sealed record MonthTotal(DateTime Month, int Borrowings, int Donations, int Exchanges);
    public sealed record SustainabilityPage(DashboardController.SustainabilityResult Campus, List<MonthTotal> CampusTrend,
        DashboardController.SustainabilityResult? Personal, List<MonthTotal>? PersonalTrend);
    public sealed record AuditRow(DateTime AtUtc, string Kind, string Action, string Subject, string? Detail, string Actor);
    public sealed record CampusTotal(string Campus, int Listings);
    public sealed record AdminPage(string Mode)
    {
        public DashboardController.AdminTotals? Metrics { get; init; }
        public SustainabilityPage? Sustainability { get; init; }
        public List<ListingReport> Reports { get; init; } = [];
        public List<AdminAccountsController.AccountSummary> Accounts { get; init; } = [];
        public List<AuditRow> Audit { get; init; } = [];
        public List<CampusTotal> CampusTotals { get; init; } = [];
        public Dictionary<int, ListingSummary> Listings { get; init; } = [];
        public Dictionary<Guid, string> Names { get; init; } = [];
    }
}
