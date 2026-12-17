using DefaulterDetectionSystem.DataAccess;
using DefaulterDetectionSystem.Models;
using DefaulterDetectionSystem.Services;
using Microsoft.AspNetCore.Identity;
using Npgsql;

namespace DefaulterDetectionSystem.UI;

/// <summary>
/// dotnet run --project UI -- --seed-demo
/// Creates one account per role plus sample applications and cases, using the real services
/// (so CNICs are encrypted and audit rows are written). Safe to run again: it stops if the demo exists.
/// </summary>
public static class DemoSeeder
{
    public const string Password = "Demo@2026!";

    public static readonly (string Role, string Name, string Email)[] Accounts =
    [
        (ProjectRoles.BusinessVerifier, "Demo Verifier", "demo.verifier@example.test"),
        (ProjectRoles.CaseVerifier, "Demo Case Verifier", "demo.cases@example.test"),
        (ProjectRoles.SupportAgent, "Demo Support", "demo.support@example.test"),
        (ProjectRoles.BusinessPrimeAdmin, "Demo Owner", "demo.owner@example.test"),
        (ProjectRoles.BusinessEmployee, "Demo Employee", "demo.employee@example.test")
    ];

    public static async Task RunAsync(IServiceProvider services, Action<string> log)
    {
        using var scope = services.CreateScope();
        var sp = scope.ServiceProvider;
        var source = sp.GetRequiredService<NpgsqlDataSource>();
        if (await DemoData.UserExistsAsync(source, Accounts[0].Email)) { log("Demo data already exists."); Print(log); return; }

        var hash = new PasswordHasher<ProjectUser>().HashPassword(new ProjectUser(), Password);
        var verifier = new Actor(await DemoData.AddUserAsync(source, ProjectRoles.BusinessVerifier, Accounts[0].Name, Accounts[0].Email, hash, null), null, ProjectRoles.BusinessVerifier);
        var caseVerifier = new Actor(await DemoData.AddUserAsync(source, ProjectRoles.CaseVerifier, Accounts[1].Name, Accounts[1].Email, hash, null), null, ProjectRoles.CaseVerifier);
        await DemoData.AddUserAsync(source, ProjectRoles.SupportAgent, Accounts[2].Name, Accounts[2].Email, hash, null);

        // A business that went through the real application and approval.
        var applications = sp.GetRequiredService<BusinessApplicationService>();
        var appId = await applications.SubmitAsync(Application("Demo Traders", "REG-DEMO-001", "Lahore", "35202-1111111-1", Accounts[3].Email), [Pdf()]);
        await sp.GetRequiredService<ApplicationReviewService>().ReviewAsync(verifier, appId, ReviewStatus.Approved, "");
        var businessId = await DemoData.ClaimBusinessAsync(source, appId);
        var owner = new Actor(await DemoData.AddUserAsync(source, ProjectRoles.BusinessPrimeAdmin, Accounts[3].Name, Accounts[3].Email, hash, businessId), businessId, ProjectRoles.BusinessPrimeAdmin);
        var employee = new Actor(await DemoData.AddUserAsync(source, ProjectRoles.BusinessEmployee, Accounts[4].Name, Accounts[4].Email, hash, businessId), businessId, ProjectRoles.BusinessEmployee);

        // One more application waiting in the verifier's queue.
        await applications.SubmitAsync(Application("Sample Electronics", "REG-DEMO-002", "Karachi", "42101-2222222-2", "sample.owner@example.test"), [Pdf()]);

        // Cases: one approved (searchable), one pending, one submitted by the employee.
        var cases = sp.GetRequiredService<CaseService>();
        var approved = await cases.SubmitAsync(owner, Case("Ali Raza", "35202-3333333-3", "INV-DEMO-001", 85000m, "Laptop"), [Pdf()]);
        await cases.ReviewAsync(caseVerifier, approved, ReviewStatus.Approved, "");
        await cases.SubmitAsync(owner, Case("Sara Ahmed", "35202-4444444-4", "INV-DEMO-002", 42000m, "Refrigerator"), []);
        await cases.SubmitAsync(employee, Case("Usman Tariq", "35202-5555555-5", "INV-DEMO-003", 23500m, "Mobile phone"), []);

        log("Demo data created.");
        Print(log);
    }

    /// <summary>dotnet run --project UI -- --disable-demo : before entering real data.</summary>
    public static async Task DisableAsync(IServiceProvider services, Action<string> log)
    {
        var count = await DemoData.DisableAsync(services.GetRequiredService<NpgsqlDataSource>(), [.. Accounts.Select(a => a.Email), .. SampleSeeder.Emails]);
        log($"Demo accounts switched off: {count}. Their businesses are suspended; the records are kept for the audit trail.");
    }

    private static void Print(Action<string> log)
    {
        log($"Password for every demo account: {Password}");
        foreach (var (role, _, email) in Accounts) log($"  {role,-20} {email}");
        log("  Try CNIC search with 35202-3333333-3 (approved case).");
    }

    private static BusinessApplicationInput Application(string name, string reg, string city, string cnic, string repEmail) => new()
    {
        BusinessName = name, RegistrationNumber = reg, BusinessEmail = "contact@" + name.Replace(" ", "").ToLowerInvariant() + ".example.test",
        BusinessPhone = "042-111-000-111", BusinessAddress = "12 Main Boulevard", City = city,
        RepresentativeName = "Demo Owner", RepresentativeCnic = cnic, RepresentativeEmail = repEmail, RepresentativePhone = "0300-1234567"
    };

    private static CaseSubmission Case(string person, string cnic, string invoice, decimal amount, string product) => new()
    {
        FullName = person, Cnic = cnic, PhoneNumber = "0301-7654321", CompleteAddress = "House 5, Street 9, Lahore",
        ProductName = product, ProductCategory = "Electronics", InvoiceReference = invoice, PurchaseDate = DateTime.Today.AddMonths(-3),
        OriginalAmount = amount, ContactAttempts = "Called 3 times, sent 2 reminders", Description = "Instalments unpaid for two months."
    };

    private static FileUpload Pdf() => new() { FileName = "document.pdf", Content = "%PDF-1.4\n% demo document\n"u8.ToArray() };
}
