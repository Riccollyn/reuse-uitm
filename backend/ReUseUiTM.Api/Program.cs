using Microsoft.EntityFrameworkCore;using ReUseUiTM.Infrastructure;
using Microsoft.AspNetCore.Authentication.Cookies;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.DataProtection;
using System.Security.Cryptography.X509Certificates;
using ReUseUiTM.Core;
using MySql.Data.MySqlClient;
using MySql.EntityFrameworkCore.Extensions;
var builder=WebApplication.CreateBuilder(args);builder.Services.AddControllersWithViews().AddControllersAsServices();builder.Services.AddOpenApi();builder.Services.AddCors(o=>o.AddDefaultPolicy(p=>p.WithOrigins("http://localhost:5173").AllowAnyHeader().AllowAnyMethod()));
if(builder.Configuration.GetValue<bool>("Database:UseInMemory"))builder.Services.AddDbContext<ReUseDbContext>(o=>o.UseInMemoryDatabase("ReUseUiTM"));else
{
    // Hosted databases restart and drop idle connections. Keep connections alive and retry short outages.
    var connection = new MySqlConnectionStringBuilder(builder.Configuration.GetConnectionString("MySql")!);
    if (connection.Keepalive == 0) connection.Keepalive = 30;
    // Too many connections, host unreachable, server gone, connection lost: the provider does not retry these by itself.
    int[] cannotConnect = [1040, 1042, 2006, 2013];
    builder.Services.AddDbContext<ReUseDbContext>(o => o.UseMySQL(connection.ConnectionString,
        mysql => mysql.EnableRetryOnFailure(4, TimeSpan.FromSeconds(3), cannotConnect)));
}
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(options =>
{
    options.Cookie.HttpOnly = true;
    options.LoginPath = "/account";
    options.AccessDeniedPath = "/access-denied";
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.Cookie.SecurePolicy = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
    options.Events.OnValidatePrincipal = async context =>
    {
        // The error page must work while the database is down, so it never checks the session.
        if (context.Request.Path.StartsWithSegments("/error"))
        {
            context.RejectPrincipal();
            return;
        }
        if (!Guid.TryParse(context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ||
            !int.TryParse(context.Principal?.FindFirstValue("session_version"), out var version))
        {
            context.RejectPrincipal();
            return;
        }
        var db = context.HttpContext.RequestServices.GetRequiredService<ReUseDbContext>();
        var account = await db.Accounts.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, context.HttpContext.RequestAborted);
        if (account is null || account.IsSuspended || account.SessionVersion != version)
            context.RejectPrincipal();
    };
});
builder.Services.AddAuthorization();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    AddLimit("login", 10, false);
    AddLimit("registration", 5, false);
    AddLimit("photos", 15, true);
    options.AddPolicy("semantic", context =>
        bool.TryParse(context.Request.Query["semantic"], out var semantic) && semantic
            ? RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 5, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 })
            : RateLimitPartition.GetNoLimiter("keyword"));

    void AddLimit(string policy, int limit, bool useAccount) =>
        options.AddPolicy(policy, context => RateLimitPartition.GetFixedWindowLimiter(
            (useAccount ? context.User.FindFirstValue(ClaimTypes.NameIdentifier) : null)
                ?? context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = limit, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});
builder.Services.AddSingleton<ListingPhotoStorage>();
builder.Services.AddScoped<CatalogueService>();
builder.Services.AddMemoryCache();
builder.Services.AddHttpClient<GeminiSearch>(client => client.Timeout = TimeSpan.FromSeconds(5))
    .RemoveAllLoggers();
builder.Services.AddHostedService<ListingEmbeddingWorker>();
if (builder.Environment.IsDevelopment())
    builder.Services.AddDataProtection().UseEphemeralDataProtectionProvider();
else if (builder.Configuration.GetValue<bool>("DataProtection:UseDatabase"))
{
    var encodedCertificate = builder.Configuration["DataProtection:CertificatePfx"]
        ?? throw new InvalidOperationException("A certificate is required to protect database-backed session keys.");
    var certificate = X509CertificateLoader.LoadPkcs12(
        Convert.FromBase64String(encodedCertificate), null, X509KeyStorageFlags.EphemeralKeySet);
    builder.Services.AddDataProtection().SetApplicationName("ReUseUiTM")
        .PersistKeysToDbContext<ReUseDbContext>()
        .ProtectKeysWithCertificate(certificate);
}
else if (builder.Configuration["DataProtection:KeyDirectory"] is { Length: > 0 } keyDirectory)
    builder.Services.AddDataProtection().SetApplicationName("ReUseUiTM")
        .PersistKeysToFileSystem(new DirectoryInfo(keyDirectory));
builder.Services.AddScoped<IPasswordHasher<StudentAccount>, PasswordHasher<StudentAccount>>();
var app=builder.Build();if(app.Environment.IsDevelopment())app.MapOpenApi();
if (!app.Environment.IsDevelopment())
    app.UseExceptionHandler(new ExceptionHandlerOptions { ExceptionHandlingPath = "/error", CreateScopeForErrors = true });
app.UseWhen(context => !context.Request.Path.StartsWithSegments("/api"),
    pages => pages.UseStatusCodePagesWithReExecute("/error/{0}"));
app.UseRouting();
app.UseCors();
app.UseStaticFiles();
if (app.Environment.IsDevelopment())
{
    var assets = Path.GetFullPath(Path.Combine(app.Environment.ContentRootPath, "../../frontend/public/assets"));
    if (Directory.Exists(assets))
        app.UseStaticFiles(new StaticFileOptions
        {
            RequestPath = "/assets",
            FileProvider = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(assets)
        });
}
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();
app.MapControllers();
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<ReUseDbContext>();
    var database = db.Database;
    if (database.IsRelational()) await database.MigrateAsync();
    else await database.EnsureCreatedAsync();
    var adminEmail = app.Configuration["Admin:Email"]?.Trim().ToUpperInvariant();
    var adminHash = app.Configuration["Admin:PasswordHash"];
    if (!string.IsNullOrWhiteSpace(adminEmail) && !string.IsNullOrWhiteSpace(adminHash) &&
        !await db.Accounts.AnyAsync(account => account.Email == adminEmail))
    {
        db.Accounts.Add(new StudentAccount
        {
            Id = Guid.NewGuid(), Email = adminEmail, DisplayName = "Administrator", PasswordHash = adminHash
        });
        await db.SaveChangesAsync();
    }
}
app.Run();
public partial class Program;
