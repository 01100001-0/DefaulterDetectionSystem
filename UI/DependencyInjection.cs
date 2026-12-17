using Microsoft.AspNetCore.DataProtection;
using DefaulterDetectionSystem.DataAccess;
using DefaulterDetectionSystem.Interfaces;
using DefaulterDetectionSystem.Models;
using DefaulterDetectionSystem.Services;
using DefaulterDetectionSystem.Services.Security;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Components.Authorization;
using Npgsql;
using DefaulterDetectionSystem.UI.Services;
namespace DefaulterDetectionSystem.UI;
public static class DependencyInjection
{
    /// <summary>In production the "__Host-" prefix makes browsers refuse the cookie unless it is HTTPS-only and belongs to this exact site.</summary>
    public static string SessionCookie(IHostEnvironment environment) =>
        environment.IsDevelopment() ? "DefaulterDetectionSystem.Session" : "__Host-DefaulterDetectionSystem.Session";

    public static IServiceCollection AddProject(this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        services.AddRazorComponents().AddInteractiveServerComponents();
        services.AddCascadingAuthenticationState();
        services.AddControllersWithViews();
        services.AddHttpContextAccessor();
        services.AddSingleton(TimeProvider.System);
        var keyDirectory = configuration["DataProtection:KeyDirectory"] ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DefaulterDetectionSystem", "Keys");
        var protection = services.AddDataProtection().SetApplicationName("DefaulterDetectionSystem")
            .PersistKeysToFileSystem(new DirectoryInfo(keyDirectory));
        if (OperatingSystem.IsWindows()) protection.ProtectKeysWithDpapi();
        services.AddExceptionHandler<Middleware.ExceptionHandler>();
        services.AddProblemDetails();
        services.AddResponseCompression(options => options.EnableForHttps = true);
        services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database");
        services.AddHsts(options => options.MaxAge = TimeSpan.FromDays(365));
        var cookiePolicy = environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
        services.AddAntiforgery(options =>
        {
            options.Cookie.Name = environment.IsDevelopment() ? "DefaulterDetectionSystem.Form" : "__Host-DefaulterDetectionSystem.Form";
            options.Cookie.SecurePolicy = cookiePolicy;
        });
        services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(options =>
        {
            options.LoginPath = "/account/login";
            options.AccessDeniedPath = "/account/access-denied";
            options.Cookie.Name = SessionCookie(environment);
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Lax;
            options.Cookie.SecurePolicy = cookiePolicy;
            options.ExpireTimeSpan = TimeSpan.FromHours(1);   // without activity; see UserClaims for the 8-hour maximum
            options.Events.OnValidatePrincipal = UserClaims.ValidateAsync;
        });
        services.AddAuthorization();
        services.AddSingleton(_ =>
        {
            var connection = configuration.GetConnectionString("PostgreSQL");
            if (string.IsNullOrWhiteSpace(connection)) throw new InvalidOperationException(
                "No database password found. Set ConnectionStrings:PostgreSQL with 'dotnet user-secrets set' (Setup.txt, section 1) and run in the Development environment.");
            var settings = new NpgsqlConnectionStringBuilder(connection) { ApplicationName = "DefaulterDetectionSystem" };
            // PostgreSQL accepts 100 connections by default; leave room for backups and pgAdmin.
            if (!connection.Contains("Pool Size", StringComparison.OrdinalIgnoreCase)) settings.MaxPoolSize = 60;
            return NpgsqlDataSource.Create(settings);
        });
        var email = configuration.GetSection("Email").Get<EmailSettings>() ?? new EmailSettings();
        if (!string.IsNullOrWhiteSpace(email.PickupDirectory))
            email.PickupDirectory = Path.Combine(environment.ContentRootPath, email.PickupDirectory);
        services.AddSingleton(email);

        // Data access
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<ISessionRepository, SessionRepository>();
        services.AddScoped<IBusinessApplicationRepository, BusinessApplicationRepository>();
        services.AddScoped<IInvitationRepository, InvitationRepository>();
        services.AddScoped<IAdminRepository, AdminRepository>();
        services.AddScoped<ICaseRepository, CaseRepository>();
        services.AddScoped<IEmailSender, SmtpEmailSender>();

        // Security helpers
        // PBKDF2-HMAC-SHA512 at the strength OWASP recommends (the .NET default is 100,000). Older hashes are upgraded at sign-in.
        services.Configure<PasswordHasherOptions>(options => options.IterationCount = 220_000);
        services.AddSingleton<IPasswordHasher<ProjectUser>, PasswordHasher<ProjectUser>>();
        services.AddScoped<ICnicLookupHasher, CnicLookupHasher>();
        services.AddScoped<ICnicProtector, CnicProtector>();

        // Business logic
        services.AddScoped<AccountService>();
        services.AddScoped<SessionService>();
        services.AddScoped<AdminSetupService>();
        services.AddScoped<InvitationCompletionService>();
        services.AddScoped<InvitationResendService>();
        services.AddScoped<BusinessApplicationService>();
        services.AddScoped<ApplicationReviewService>();
        services.AddScoped<NotificationMailer>();
        services.AddScoped<DashboardService>();
        services.AddScoped<AdminRecordsService>();
        services.AddScoped<StaffAccountService>();
        services.AddScoped<AccountManagementService>();
        services.AddScoped<TeamService>();
        services.AddScoped<CaseService>();
        services.AddScoped<BusinessProfileService>();
        services.AddScoped<PublicLookupService>();
        services.AddScoped<PasswordResetService>();

        // Host
        services.AddScoped<CurrentUser>();
        services.AddScoped<AuthenticationStateProvider, SessionRevalidation>();
        services.AddSingleton<PasswordResetQueue>();
        services.AddHostedService(sp => sp.GetRequiredService<PasswordResetQueue>());
        return services;
    }
}
