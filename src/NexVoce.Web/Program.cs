using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using MudBlazor.Services;
using NexVoce.Infrastructure;
using NexVoce.Infrastructure.Data;
using NexVoce.Infrastructure.Export;
using NexVoce.Infrastructure.Security;
using NexVoce.Infrastructure.Services;
using NexVoce.Web.Components;
using NexVoce.Web.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents()
    .AddHubOptions(options =>
    {
        options.MaximumReceiveMessageSize = 10 * 1024 * 1024; // 10 MB for camera captures via JS interop
        options.ClientTimeoutInterval = TimeSpan.FromSeconds(60);
        options.KeepAliveInterval = TimeSpan.FromSeconds(15);
    });

builder.Services.AddResponseCompression(options =>
{
    options.EnableForHttps = true;
});

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("login", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 10,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }));
});

builder.Services.AddMudServices(config =>
{
    config.SnackbarConfiguration.PositionClass = MudBlazor.Defaults.Classes.Position.BottomRight;
    config.SnackbarConfiguration.PreventDuplicates = false;
    config.SnackbarConfiguration.ShowCloseIcon = true;
});
builder.Services.AddNexVoceInfrastructure(builder.Configuration);

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/login";
        options.AccessDeniedPath = "/access-denied";
        options.Cookie.Name = "NexVoce.Auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        options.ExpireTimeSpan = TimeSpan.FromHours(12);
        options.SlidingExpiration = true;
    });

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("AdminOnly", p => p.RequireRole("Admin"));
    options.AddPolicy("EditorOrAdmin", p => p.RequireRole("Admin", "Editor"));
});

builder.Services.AddCascadingAuthenticationState();
builder.Services.AddScoped<ThemeStateService>();
builder.Services.AddScoped<LocalizationService>();

var app = builder.Build();

// Ensure active database schema (SQLite or MySQL) and defaults are ready
await using (var scope = app.Services.CreateAsyncScope())
{
    try
    {
        var dbFactory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<NexVoceDbContext>>();
        await using var db = await dbFactory.CreateDbContextAsync();
        await DatabaseSeeder.EnsureDatabaseAndDefaultsAsync(db);
    }
    catch (Exception ex)
    {
        app.Logger.LogWarning(ex, "Unable to initialize active database at startup; onboarding/settings will allow reconfiguration.");
    }
}

app.UseForwardedHeaders();
app.UseResponseCompression();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
}

app.UseStaticFiles();
app.UseRouting();
app.UseRateLimiter();

// First-run interception: redirect to /onboarding if no Admin / initialization flag exists
app.Use(async (context, next) =>
{
    var path = context.Request.Path.Value ?? string.Empty;
    var isBypass = path.StartsWith("/onboarding", StringComparison.OrdinalIgnoreCase)
        || path.StartsWith("/_framework", StringComparison.OrdinalIgnoreCase)
        || path.StartsWith("/_blazor", StringComparison.OrdinalIgnoreCase)
        || path.StartsWith("/_content", StringComparison.OrdinalIgnoreCase)
        || path.StartsWith("/images", StringComparison.OrdinalIgnoreCase)
        || path.StartsWith("/favicon", StringComparison.OrdinalIgnoreCase)
        || path.StartsWith("/app.css", StringComparison.OrdinalIgnoreCase)
        || path.StartsWith("/auth", StringComparison.OrdinalIgnoreCase)
        || path.StartsWith("/Error", StringComparison.OrdinalIgnoreCase)
        || path.StartsWith("/api/health", StringComparison.OrdinalIgnoreCase);

    if (!isBypass)
    {
        var settings = context.RequestServices.GetRequiredService<ISystemSettingsService>();
        bool initialized;
        try
        {
            initialized = await settings.IsInitializedAsync(context.RequestAborted);
        }
        catch
        {
            initialized = false;
        }
        if (!initialized)
        {
            context.Response.Redirect("/onboarding");
            return;
        }
    }

    await next();
});

app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

app.MapGet("/api/health", () => Results.Ok(new { status = "ok", app = "NexVoce", utc = DateTime.UtcNow }))
    .AllowAnonymous();

app.MapGet("/api/files/company-logo", async (IDbContextFactory<NexVoceDbContext> dbFactory) =>
{
    await using var db = await dbFactory.CreateDbContextAsync();
    var company = await db.CompanyProfiles.AsNoTracking().FirstOrDefaultAsync();
    if (company is null || string.IsNullOrWhiteSpace(company.LogoPath) || !File.Exists(company.LogoPath))
        return Results.NotFound();

    var ext = Path.GetExtension(company.LogoPath).ToLowerInvariant();
    var mime = ext switch
    {
        ".jpg" or ".jpeg" => "image/jpeg",
        ".webp" => "image/webp",
        _ => "image/png"
    };
    return Results.File(Path.GetFullPath(company.LogoPath), mime);
}).RequireAuthorization();

app.MapGet("/api/invoices/{id:int}/pdf", async (
    int id,
    IDbContextFactory<NexVoceDbContext> dbFactory,
    IInvoicePdfGenerator pdfGen) =>
{
    await using var db = await dbFactory.CreateDbContextAsync();
    var invoice = await db.Invoices.AsNoTracking()
        .Include(i => i.Client)
        .Include(i => i.Lines.OrderBy(l => l.SortOrder))
        .FirstOrDefaultAsync(i => i.Id == id);
    if (invoice is null) return Results.NotFound();

    var company = await db.CompanyProfiles.AsNoTracking().FirstOrDefaultAsync()
        ?? new NexVoce.Domain.Entities.CompanyProfile { CompanyName = "NexVoce" };

    var bytes = pdfGen.GeneratePdf(invoice, company);
    var safeNum = (invoice.InvoiceNumber ?? invoice.Id.ToString()).Replace('/', '_').Replace('\\', '_').Replace(' ', '_');
    return Results.File(bytes, "application/pdf", $"Fattura_{safeNum}.pdf");
}).RequireAuthorization();

app.MapGet("/api/invoices/{id:int}/xml", async (
    int id,
    IDbContextFactory<NexVoceDbContext> dbFactory,
    IFatturaPaXmlGenerator xmlGen) =>
{
    await using var db = await dbFactory.CreateDbContextAsync();
    var invoice = await db.Invoices.AsNoTracking()
        .Include(i => i.Client)
        .Include(i => i.Lines.OrderBy(l => l.SortOrder))
        .FirstOrDefaultAsync(i => i.Id == id);
    if (invoice is null) return Results.NotFound();

    var company = await db.CompanyProfiles.AsNoTracking().FirstOrDefaultAsync()
        ?? new NexVoce.Domain.Entities.CompanyProfile { CompanyName = "NexVoce" };

    var xml = xmlGen.GenerateXml(invoice, company);
    var bytes = System.Text.Encoding.UTF8.GetBytes(xml);
    var vatClean = new string((company.VatNumber ?? string.Empty).Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
    if (vatClean.StartsWith("IT", StringComparison.Ordinal) && vatClean.Length > 2)
        vatClean = vatClean[2..];
    if (string.IsNullOrWhiteSpace(vatClean))
        vatClean = "00000000000";
    var fileName = $"IT{vatClean}_{invoice.Id:D5}.xml";
    return Results.File(bytes, "application/xml; charset=utf-8", fileName);
}).RequireAuthorization();

app.MapGet("/api/flat-rate-expenses/{id:int}/xlsx", async (
    int id,
    IFlatRateExpenseService expenseService,
    IDbContextFactory<NexVoceDbContext> dbFactory,
    IFlatRateExpenseExcelGenerator excelGen) =>
{
    var summary = await expenseService.GetByIdAsync(id);
    if (summary is null) return Results.NotFound();

    await using var db = await dbFactory.CreateDbContextAsync();
    var company = await db.CompanyProfiles.AsNoTracking().FirstOrDefaultAsync()
        ?? new NexVoce.Domain.Entities.CompanyProfile { CompanyName = "NexVoce" };

    var bytes = excelGen.GenerateXlsx(summary, company);
    var safeClient = new string((summary.Client?.Name ?? "Cliente").Where(c => char.IsLetterOrDigit(c) || c == '_' || c == '-').ToArray());
    if (string.IsNullOrWhiteSpace(safeClient)) safeClient = "Cliente";
    var fileName = $"SpeseForfettarie_{summary.Year}_{safeClient}_{summary.Id}.xlsx";
    return Results.File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);
}).RequireAuthorization();

app.MapGet("/api/flat-rate-expenses/{id:int}/pdf", async (
    int id,
    IFlatRateExpenseService expenseService,
    IDbContextFactory<NexVoceDbContext> dbFactory,
    IFlatRateExpensePdfGenerator pdfGen) =>
{
    var summary = await expenseService.GetByIdAsync(id);
    if (summary is null) return Results.NotFound();

    await using var db = await dbFactory.CreateDbContextAsync();
    var company = await db.CompanyProfiles.AsNoTracking().FirstOrDefaultAsync()
        ?? new NexVoce.Domain.Entities.CompanyProfile { CompanyName = "NexVoce" };

    var bytes = pdfGen.GeneratePdf(summary, company);
    var safeClient = new string((summary.Client?.Name ?? "Cliente").Where(c => char.IsLetterOrDigit(c) || c == '_' || c == '-').ToArray());
    if (string.IsNullOrWhiteSpace(safeClient)) safeClient = "Cliente";
    var fileName = $"SpeseForfettarie_{summary.Year}_{safeClient}_{summary.Id}.pdf";
    return Results.File(bytes, "application/pdf", fileName);
}).RequireAuthorization();

app.MapGet("/api/files/job-thumb/{jobId:int}", async (int jobId, IDbContextFactory<NexVoceDbContext> dbFactory) =>
{
    await using var db = await dbFactory.CreateDbContextAsync();
    var job = await db.AiJobs.AsNoTracking().FirstOrDefaultAsync(j => j.Id == jobId);
    if (job is null || string.IsNullOrWhiteSpace(job.ThumbnailPath) || !File.Exists(job.ThumbnailPath))
        return Results.NotFound();

    var ext = Path.GetExtension(job.ThumbnailPath).ToLowerInvariant();
    var mime = ext switch
    {
        ".png" => "image/png",
        ".webp" => "image/webp",
        _ => "image/jpeg"
    };
    return Results.File(Path.GetFullPath(job.ThumbnailPath), mime);
}).RequireAuthorization();

app.MapGet("/api/files/source/{lineId:int}", async (int lineId, IDbContextFactory<NexVoceDbContext> dbFactory) =>
{
    await using var db = await dbFactory.CreateDbContextAsync();
    var line = await db.InvoiceLines.AsNoTracking().FirstOrDefaultAsync(l => l.Id == lineId);
    if (line is null || string.IsNullOrWhiteSpace(line.SourceImagePath) || !File.Exists(line.SourceImagePath))
        return Results.NotFound();

    var ext = Path.GetExtension(line.SourceImagePath).ToLowerInvariant();
    var mime = ext switch
    {
        ".png" => "image/png",
        ".webp" => "image/webp",
        _ => "image/jpeg"
    };
    return Results.File(Path.GetFullPath(line.SourceImagePath), mime);
}).RequireAuthorization();

app.MapPost("/auth/login", async (
    HttpContext http,
    IDbContextFactory<NexVoceDbContext> dbFactory) =>
{
    var form = await http.Request.ReadFormAsync();
    var identifier = form["username"].ToString().Trim();
    var identifierLower = identifier.ToLowerInvariant();
    var password = form["password"].ToString();
    var returnUrl = form["returnUrl"].ToString();

    await using var db = await dbFactory.CreateDbContextAsync();
    var user = await db.Users.FirstOrDefaultAsync(
        u => u.IsActive && (u.Username.ToLower() == identifierLower || u.Email.ToLower() == identifierLower));
    if (user is null || !PasswordHasher.Verify(password, user.PasswordHash))
    {
        return Results.Redirect("/login?error=1");
    }

    user.LastLoginAtUtc = DateTime.UtcNow;
    await db.SaveChangesAsync();

    var claims = new List<Claim>
    {
        new(ClaimTypes.NameIdentifier, user.Id.ToString()),
        new(ClaimTypes.Name, user.Username),
        new("FullName", user.FullName),
        new(ClaimTypes.Email, user.Email),
        new(ClaimTypes.Role, user.Role.ToString())
    };

    var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
    await http.SignInAsync(
        CookieAuthenticationDefaults.AuthenticationScheme,
        new ClaimsPrincipal(identity),
        new AuthenticationProperties { IsPersistent = true });

    if (string.IsNullOrWhiteSpace(returnUrl) || !returnUrl.StartsWith('/') || returnUrl.StartsWith("//"))
    {
        returnUrl = "/";
    }

    return Results.Redirect(returnUrl);
}).AllowAnonymous().RequireRateLimiting("login").DisableAntiforgery();

app.MapPost("/auth/logout", async (HttpContext http) =>
{
    await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    return Results.Redirect("/login");
}).DisableAntiforgery();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
