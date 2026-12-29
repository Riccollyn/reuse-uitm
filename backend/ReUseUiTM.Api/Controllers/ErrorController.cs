using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace ReUseUiTM.Api.Controllers;

/// <summary>Replaces the browser's blank error page. Must not use the database, which may be what failed.</summary>
[AllowAnonymous, IgnoreAntiforgeryToken, ApiExplorerSettings(IgnoreApi = true)]
public sealed class ErrorController : Controller
{
    [Route("/error/{code:int?}")]
    public IActionResult Index(int code = StatusCodes.Status500InternalServerError)
    {
        var path = HttpContext.Features.Get<IExceptionHandlerPathFeature>()?.Path
            ?? HttpContext.Features.Get<IStatusCodeReExecuteFeature>()?.OriginalPath ?? "/";
        if (path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase)) return Problem(statusCode: code);
        if (Response.StatusCode == StatusCodes.Status200OK) Response.StatusCode = StatusCodes.Status404NotFound;

        // A failed form post cannot be reopened as a page, so go back to the page that holds the form.
        var retry = HttpMethods.IsGet(Request.Method) ? path
            : path.StartsWith("/admin/users", StringComparison.OrdinalIgnoreCase) ? "/admin/users"
            : path.StartsWith("/admin/reports", StringComparison.OrdinalIgnoreCase) ? "/admin/reports"
            : path.StartsWith("/account", StringComparison.OrdinalIgnoreCase) ? "/account"
            : path.StartsWith("/requests/", StringComparison.OrdinalIgnoreCase) ? "/requests/mine" : "/";
        return View(new ErrorPage(Response.StatusCode, retry));
    }

    public sealed record ErrorPage(int Code, string RetryUrl);
}
