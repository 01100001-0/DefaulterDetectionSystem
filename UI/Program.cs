using DefaulterDetectionSystem.DataAccess;
using DefaulterDetectionSystem.UI;
using DefaulterDetectionSystem.UI.Middleware;
using Microsoft.AspNetCore.HttpOverrides;
using Npgsql;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseStaticWebAssets();
builder.WebHost.ConfigureKestrel(options =>
{
    options.AddServerHeader = false;
    // Forms here are small; evidence files travel over the Blazor connection with their own 2 MB limit.
    options.Limits.MaxRequestBodySize = 1024 * 1024;
});
builder.Logging.ClearProviders();
builder.Logging.AddConsole();
builder.Services.AddProject(builder.Configuration, builder.Environment);
builder.Services.AddRateLimits(builder.Configuration);
var app = builder.Build();

if (await RunCommandAsync()) return;

var database = await DatabaseSetup.CheckAsync(app.Services.GetRequiredService<NpgsqlDataSource>());
if (database.SchemaCurrent) app.Logger.LogInformation("{Message}", database.Message);
else app.Logger.LogWarning("{Message}", database.Message);

// ---- Request pipeline, outermost first ----
if (app.Configuration.GetValue("ReverseProxy:Enabled", false))
    app.UseForwardedHeaders(new() { ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto });   // real visitor address behind a local proxy
app.UseSecurityHeaders(app.Environment.IsDevelopment());
app.UseStatusCodePages(ErrorResponses.WriteAsync);
app.UseExceptionHandler();
if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
    app.UseHttpsRedirection();
}
// Compressed only for visitors without a session: private pages are never mixed with compression (BREACH attack).
app.UseWhen(context => !context.Request.Cookies.ContainsKey(DependencyInjection.SessionCookie(app.Environment)), branch => branch.UseResponseCompression());
app.UseRateLimiter();   // before authentication, so a flood never reaches the database
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

app.MapGet("/", () => Results.LocalRedirect("/account/login"));
app.MapHealthChecks("/health");
app.MapGet("/robots.txt", (HttpRequest request) => Results.Text(
    $"User-agent: *\nDisallow: /api/\nDisallow: /admin\nDisallow: /dashboard\nDisallow: /cases\nDisallow: /support\nSitemap: {request.Scheme}://{request.Host}/sitemap.xml\n"));
app.MapGet("/sitemap.xml", (HttpRequest request) => Results.Text(
    "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<urlset xmlns=\"http://www.sitemaps.org/schemas/sitemap/0.9\">\n" +
    string.Concat(SecurityHeaders.PublicPages.Select(page => $"  <url><loc>{request.Scheme}://{request.Host}{page}</loc></url>\n")) + "</urlset>\n", "application/xml"));
app.MapStaticAssets();
app.MapControllers();
// Our own CSP header already forbids framing; stop Blazor adding a second one.
app.MapRazorComponents<App>().AddInteractiveServerRenderMode(options => options.ContentSecurityFrameAncestorsPolicy = null);
app.Run();

// One-off commands: dotnet run --project UI -- --setup-database | --seed-demo | --seed-sample | --disable-demo | --create-admin
async Task<bool> RunCommandAsync()
{
    if (args.Contains("--setup-database", StringComparer.Ordinal))
    {
        var connection = app.Configuration.GetConnectionString("PostgreSQL")
            ?? throw new InvalidOperationException("Configure ConnectionStrings:PostgreSQL first.");
        await DatabaseSetup.RunScriptsAsync(connection, Console.WriteLine);
        using var scope = app.Services.CreateScope();
        Console.WriteLine($"Phone search hashes added: {await scope.ServiceProvider.GetRequiredService<DefaulterDetectionSystem.Services.CaseService>().BackfillPhoneHashesAsync()}");
        Console.WriteLine("Database is ready.");
        return true;
    }
    if (args.Contains("--disable-demo", StringComparer.Ordinal)) { await DemoSeeder.DisableAsync(app.Services, Console.WriteLine); return true; }
    if (args.Contains("--seed-demo", StringComparer.Ordinal)) { await DemoSeeder.RunAsync(app.Services, Console.WriteLine); return true; }
    if (args.Contains("--seed-sample", StringComparer.Ordinal))
    {
        if (!app.Environment.IsDevelopment()) { Console.WriteLine("Sample data is only for development."); return true; }
        await SampleSeeder.RunAsync(app.Services, Console.WriteLine);
        return true;
    }
    if (args.Contains("--create-admin", StringComparer.Ordinal))
    {
        using var scope = app.Services.CreateScope();
        var created = await scope.ServiceProvider.GetRequiredService<DefaulterDetectionSystem.Services.AdminSetupService>().CreateAsync(
            app.Configuration["SetupAdmin:Email"] ?? string.Empty,
            app.Configuration["SetupAdmin:DisplayName"] ?? string.Empty,
            app.Configuration["SetupAdmin:Password"] ?? string.Empty);
        Console.WriteLine(created ? "First administrator created." : "An administrator already exists; no account was created.");
        return true;
    }
    return false;
}

public partial class Program { }
