using System.Globalization;
using System.Text;
using DefaulterDetectionSystem.DataAccess;
using DefaulterDetectionSystem.Interfaces;
using DefaulterDetectionSystem.Models;
using DefaulterDetectionSystem.Services;
using Microsoft.AspNetCore.Identity;
using Npgsql;

namespace DefaulterDetectionSystem.UI;

/// <summary>
/// dotnet run --project UI -- --seed-sample
/// Fills a development database with invented businesses, employees, verifiers and about 240 cases over 7 months.
/// Everything goes through the real services, so the data follows every rule, CNICs are encrypted and the audit trail is complete.
/// Nothing here can match a real person: CNICs start with 30 and mobiles with 0399 (not in use in Pakistan as far as we know),
/// landline numbers start with 0, and emails use the reserved ".example" ending.
/// </summary>
public static class SampleSeeder
{
    public const string AuthorEmail = "aroush.academia@gmail.com";
    private const string StaffDomain = "defaulterdetection.example";
    private const int CaseCount = 240;

    private sealed record Shop(string Name, string City, string Street, string Owner, string[] Employees, string[] Categories);
    private sealed record Product(string Name, string Category, int From, int To);

    private static readonly (string Role, string Name)[] Staff =
    [
        (ProjectRoles.BusinessVerifier, "Hina Qureshi"), (ProjectRoles.BusinessVerifier, "Imran Yousafzai"),
        (ProjectRoles.CaseVerifier, "Saad Mehmood"), (ProjectRoles.CaseVerifier, "Rabia Anwar"), (ProjectRoles.CaseVerifier, "Danish Khokhar"),
        (ProjectRoles.SupportAgent, "Maham Iqbal"), (ProjectRoles.SupportAgent, "Faizan Lodhi")
    ];

    private static readonly Shop[] Shops =
    [
        new("Zarbano Electronics", "Lahore", "24 Canal View Market", "Ayesha Siddiqui", ["Bilal Hashmi", "Sadia Noreen", "Umar Gondal", "Komal Rashid"], ["Electronics", "Home appliances"]),
        new("Mehrvan Motors", "Faisalabad", "8 Satiana Auto Lane", "Khurram Warraich", ["Adnan Lashari", "Nimra Saleem", "Zohaib Arshad"], ["Vehicles"]),
        new("Sitaro Furnishings", "Gujranwala", "112 Timber Row", "Lubna Farooqi", ["Haris Tanoli", "Mehwish Rauf"], ["Furniture"]),
        new("Karwanex Mobiles", "Karachi", "Shop 31, Harbour Arcade", "Shayan Jatoi", ["Areeba Soomro", "Fahad Paracha", "Muneeb Lakhani", "Sidra Memon"], ["Mobile phones"]),
        new("Dilnava Home Appliances", "Rawalpindi", "57 Saddar Link Road", "Nasreen Satti", ["Waleed Rajput", "Hira Kayani"], ["Home appliances"]),
        new("Noorvista Solar", "Multan", "3 Bosan Trade Centre", "Asad Bukhari", ["Rimsha Gillani", "Talha Khosa", "Anum Daha"], ["Energy"]),
        new("Qalbira Computers", "Peshawar", "Unit 14, University Plaza", "Zarak Marwat", ["Spogmai Afridi", "Junaid Orakzai"], ["Computers"]),
        new("Rehvora Traders", "Quetta", "69 Jinnah Cloth Market", "Gul Baloch", ["Mahrang Kasi", "Essa Rind"], ["Home appliances", "Furniture"])
    ];

    private static readonly (string Name, string City, string Person)[] Waiting =
    [
        ("Tamkeen Kitchenware", "Sialkot", "Rohail Butt"), ("Virsana Textiles", "Hyderabad", "Sanam Talpur"), ("Orbitane Cycles", "Sargodha", "Moiz Tiwana"), ("Laleh Beauty Supplies", "Abbottabad", "Palwasha Swati")
    ];

    private static readonly (string Name, string City, string Person, string Reason)[] Rejected =
    [
        ("Quickmint Loans", "Lahore", "Nofil Rana", "The registration certificate does not match the business name."),
        ("Baghira Autos", "Sukkur", "Kamran Mahar", "No authority letter for the representative was provided.")
    ];

    private static readonly Product[] Products =
    [
        new("LED television 55 inch", "Electronics", 115000, 240000), new("Home theatre system", "Electronics", 38000, 95000), new("Digital camera kit", "Electronics", 85000, 210000),
        new("Inverter air conditioner 1.5 ton", "Home appliances", 135000, 225000), new("Refrigerator 14 cubic feet", "Home appliances", 98000, 190000), new("Automatic washing machine", "Home appliances", 62000, 140000), new("Microwave oven", "Home appliances", 24000, 58000),
        new("Motorcycle 125cc", "Vehicles", 165000, 290000), new("Motorcycle 70cc", "Vehicles", 98000, 160000), new("Electric scooter", "Vehicles", 180000, 340000),
        new("Seven-seater sofa set", "Furniture", 90000, 260000), new("Bedroom set with wardrobe", "Furniture", 160000, 420000), new("Dining table, six chairs", "Furniture", 70000, 185000),
        new("Smartphone 256 GB", "Mobile phones", 48000, 320000), new("Smartphone 128 GB", "Mobile phones", 28000, 110000), new("Tablet 11 inch", "Mobile phones", 55000, 190000),
        new("Solar panel set 3 kW", "Energy", 280000, 520000), new("Hybrid inverter 5 kW", "Energy", 190000, 360000), new("Lithium battery 5 kWh", "Energy", 210000, 410000),
        new("Laptop Core i5", "Computers", 110000, 235000), new("Gaming desktop", "Computers", 180000, 450000), new("Laser printer", "Computers", 42000, 98000)
    ];

    // Ordinary names, combined at random. Well-known people were left out on purpose.
    private static readonly string[] First = ["Adeel", "Asma", "Farah", "Iqra", "Jawad", "Kiran", "Luqman", "Mahnoor", "Nabeel", "Omer", "Rida", "Shahzaib", "Tahira", "Usama", "Yasir", "Zainab", "Saima", "Rizwan", "Noman", "Amna", "Danial", "Huma", "Sohail", "Arooj", "Mudassar", "Bushra"];
    private static readonly string[] Middle = ["", "", "", "Ahmed ", "Ali ", "Bibi ", "Hassan "];
    private static readonly string[] Last = ["Awan", "Cheema", "Gondal", "Hashmi", "Kazmi", "Lashari", "Paracha", "Rajput", "Tanoli", "Warraich", "Bhatti", "Chaudhry", "Satti", "Virk", "Janjua", "Khokhar", "Bajwa", "Malhi"];
    private static readonly string[] Streets = ["House 12, Street 4, Model Colony", "Flat 7, Block C, Gulberg Heights", "House 88, Lane 2, Officers Town", "Plot 5, Sector F, Green Valley", "House 31-B, Railway Scheme", "Village Chak 204, near Grain Market"];
    private static readonly string[] Attempts = ["Called 4 times and sent 2 reminder letters", "Visited the address twice, left a written notice", "Sent 3 text reminders and one registered letter", "Called weekly for two months; last call not answered"];
    private static readonly string[] Reasons = ["Instalment agreement for 12 months; payments stopped after the {0} instalment.", "Goods delivered and signed for. The balance was due in 60 days and is still unpaid after the {0} reminder.", "Cheque returned by the bank on the {0} attempt. No new payment date was agreed."];
    private static readonly string[] Ordinals = ["second", "third", "fourth", "fifth"];
    private static readonly string[] RejectReasons = ["The invoice does not show the customer's name.", "The evidence shows the balance was already paid.", "The signed agreement is missing.", "The amount does not match the invoice."];

    /// <summary>Every sample sign-in, so --disable-demo can switch them off again.</summary>
    public static IEnumerable<string> Emails =>
        Staff.Select(s => Email(s.Name, StaffDomain)).Concat(Shops.SelectMany(s => s.Employees.Prepend(s.Owner).Select(p => Email(p, Domain(s.Name)))));

    public static async Task RunAsync(IServiceProvider services, Action<string> log)
    {
        using var scope = services.CreateScope();
        var sp = scope.ServiceProvider;
        var source = sp.GetRequiredService<NpgsqlDataSource>();
        if (await DemoData.UserExistsAsync(source, Email(Staff[0].Name, StaffDomain))) { log("Sample data already exists."); return; }
        if (await DemoData.FindAdminAsync(source, AuthorEmail) is not { } adminId) { log("Create the administrator first (--create-admin)."); return; }

        var random = new Random(20261217);   // the same data on every computer
        var admin = new Actor(adminId, null, ProjectRoles.PlatformAdmin);
        var hasher = sp.GetRequiredService<IPasswordHasher<ProjectUser>>();
        var mailer = new NotificationMailer(new NoEmail(), sp.GetRequiredService<IInvitationRepository>(), sp.GetRequiredService<ILogger<NotificationMailer>>());
        var applications = sp.GetRequiredService<BusinessApplicationService>();
        var reviews = new ApplicationReviewService(sp.GetRequiredService<IBusinessApplicationRepository>(), sp.GetRequiredService<ICnicProtector>(), mailer);
        var cases = sp.GetRequiredService<CaseService>();
        DateTime DaysAgo(double days) => DateTime.UtcNow.AddDays(-days).AddMinutes(-random.Next(60, 600));

        // 1. Verifiers and support, created by the administrator.
        var staff = new List<Actor>();
        foreach (var (role, name) in Staff)
        {
            var input = new StaffAccountInput { DisplayName = name, Email = Email(name, StaffDomain), RoleName = role, Password = DemoSeeder.Password, ConfirmPassword = DemoSeeder.Password };
            var id = await sp.GetRequiredService<StaffAccountService>().CreateAsync(admin, input);
            await DemoData.BackdateAsync(source, id, DaysAgo(random.Next(235, 250)));
            staff.Add(new Actor(id, null, role));
        }
        Actor Any(string role) => Pick(random, staff.Where(s => s.Role == role).ToArray());

        // 2. Businesses: application -> approval -> owner and employees.
        var teams = new List<(Shop Shop, Actor Owner, Actor[] Members)>();
        foreach (var shop in Shops)
        {
            var applied = random.Next(215, 232);
            var applicationId = await applications.SubmitAsync(Application(random, shop.Name, shop.City, shop.Street, shop.Owner), [Pdf("registration-certificate", shop.Name, "Registration certificate")]);
            await DemoData.BackdateAsync(source, applicationId, DaysAgo(applied));
            await reviews.ReviewAsync(Any(ProjectRoles.BusinessVerifier), applicationId, ReviewStatus.Approved, "Registration and authority confirmed.");
            await DemoData.BackdateAsync(source, applicationId, DaysAgo(applied - 2));
            var businessId = await DemoData.ClaimBusinessAsync(source, applicationId);
            async Task<Actor> AddAsync(string name, string role, int joined) => new(await DemoData.AddUserAsync(source, role, name, Email(name, Domain(shop.Name)),
                hasher.HashPassword(new ProjectUser(), DemoSeeder.Password), businessId, DaysAgo(joined), DaysAgo(random.Next(0, 9))), businessId, role);
            var owner = await AddAsync(shop.Owner, ProjectRoles.BusinessPrimeAdmin, applied - 4);
            var members = new List<Actor> { owner };
            foreach (var employee in shop.Employees) members.Add(await AddAsync(employee, ProjectRoles.BusinessEmployee, random.Next(205, 211)));
            teams.Add((shop, owner, [.. members]));
        }

        // 3. Applications still waiting, and two that were refused.
        foreach (var (name, city, person) in Waiting)
            await DemoData.BackdateAsync(source, await applications.SubmitAsync(Application(random, name, city, "Main Bazaar", person), [Pdf("registration-proof", name, "Registration proof")]), DaysAgo(random.Next(0, 6)));
        foreach (var (name, city, person, reason) in Rejected)
        {
            var id = await applications.SubmitAsync(Application(random, name, city, "Main Bazaar", person), [Pdf("registration-proof", name, "Registration proof")]);
            await DemoData.BackdateAsync(source, id, DaysAgo(62));
            await reviews.ReviewAsync(Any(ProjectRoles.BusinessVerifier), id, ReviewStatus.Rejected, reason);
            await DemoData.BackdateAsync(source, id, DaysAgo(59));
        }

        // 4. Customers: some appear at several businesses, which is what the CNIC search is for.
        var people = Enumerable.Range(0, 170).Select(_ => (Name: $"{Pick(random, First)} {Pick(random, Middle)}{Pick(random, Last)}", Cnic: Cnic(random), Phone: Mobile(random),
            Address: $"{Pick(random, Streets)}, {Pick(random, Shops).City}")).ToArray();
        (string Cnic, string Phone, string Name)? cleared = null, open = null;
        for (var i = 0; i < CaseCount; i++)
        {
            var (shop, owner, members) = teams[i % 5 == 0 ? random.Next(teams.Count) : i % teams.Count];
            var submitter = Pick(random, members);
            var person = i < people.Length ? people[i] : people[random.Next(40)];
            var product = Pick(random, Products.Where(p => shop.Categories.Contains(p.Category)).ToArray());
            var age = i < 40 ? random.Next(0, 9) : random.Next(9, 200);
            var amount = random.Next(product.From / 500, product.To / 500) * 500m;
            var invoice = $"{Initials(shop.Name)}-{DateTime.UtcNow.Year % 100}-{1001 + i}";
            var id = await cases.SubmitAsync(submitter, new CaseSubmission
            {
                FullName = person.Name, Cnic = person.Cnic, PhoneNumber = random.Next(10) < 8 ? person.Phone : null, CompleteAddress = person.Address,
                ProductName = product.Name, ProductCategory = product.Category, InvoiceReference = invoice, PurchaseDate = DateTime.UtcNow.Date.AddDays(-age - random.Next(75, 380)),
                OriginalAmount = amount, ContactAttempts = Pick(random, Attempts), Description = string.Format(CultureInfo.InvariantCulture, Pick(random, Reasons), Pick(random, Ordinals))
            }, random.Next(10) < 7 ? [Pdf(invoice.ToLowerInvariant(), shop.Name, $"Invoice {invoice}", $"{product.Name}: PKR {amount:N0}")] : []);
            var submitted = DaysAgo(age);
            await DemoData.BackdateAsync(source, id, submitted);
            if (i < 22) continue;   // still waiting for a verifier

            var approve = random.Next(100) < 86;
            var reviewed = Earlier(submitted.AddHours(random.Next(5, 80)));
            await cases.ReviewAsync(Any(ProjectRoles.CaseVerifier), id, approve ? ReviewStatus.Approved : ReviewStatus.Rejected, approve ? "Invoice and agreement match." : Pick(random, RejectReasons));
            await DemoData.BackdateAsync(source, id, reviewed);
            if (!approve) continue;
            open ??= (person.Cnic, person.Phone, person.Name);

            // About half of the debts are paid in part, and many of those in full.
            if (age < 25 || random.Next(100) < 48) continue;
            var paid = Math.Round(amount * random.Next(15, 70) / 100m / 500m) * 500m;
            var payment = Earlier(reviewed.AddDays(random.Next(6, 20)));
            if (paid > 0 && paid < amount && await cases.UpdateSettlementAsync(owner, new SettlementInput { CaseId = id, AmountPaid = paid, Note = "Paid in cash at the shop" }))
                await DemoData.BackdateAsync(source, id, payment);
            if (random.Next(100) < 45) continue;
            await cases.UpdateSettlementAsync(owner, new SettlementInput { CaseId = id, MarkFullyPaid = true, Note = "Balance received by bank transfer" });
            await DemoData.BackdateAsync(source, id, Earlier(payment.AddDays(random.Next(10, 45))));
            cleared ??= (person.Cnic, person.Phone, person.Name);
        }

        // 5. Everyday account changes: two invitations (one expired), one employee who left, one suspended business.
        var team = new TeamService(sp.GetRequiredService<IUserRepository>(), sp.GetRequiredService<IInvitationRepository>(), mailer);
        foreach (var (index, name, days) in new[] { (0, "Taimoor Aslam", 0.0), (3, "Laiba Shaikh", 12.0) })
        {
            var address = Email(name, Domain(teams[index].Shop.Name));
            await team.InviteAsync(teams[index].Owner, new EmployeeInvitationInput { DisplayName = name, Email = address });
            if (days > 0 && await DemoData.FindInvitationAsync(source, address) is { } invitation) await DemoData.BackdateAsync(source, invitation, DaysAgo(days));
        }
        await team.SetEmployeeActiveAsync(teams[1].Owner, teams[1].Members[^1].UserId, false);
        await sp.GetRequiredService<AccountManagementService>().SetBusinessActiveAsync(admin, teams[^1].Owner.BusinessId!.Value, false);

        log($"Sample data created: {Staff.Length} staff, {Shops.Length} businesses with {Shops.Sum(s => s.Employees.Length + 1)} people, {Waiting.Length + Rejected.Length} more applications, {CaseCount} cases.");
        log($"Password for every sample account: {DemoSeeder.Password}");
        foreach (var (role, name) in Staff) log($"  {role,-19}{Email(name, StaffDomain)}");
        foreach (var shop in Shops) log($"  {"Business owner",-19}{Email(shop.Owner, Domain(shop.Name))}  ({shop.Name}, {shop.City})");
        if (open is { } o) log($"Try a search with a record:  {CnicRules.Format(o.Cnic)}  ({o.Name})");
        if (cleared is { } c) log($"Try a search that was paid:  {CnicRules.Format(c.Cnic)}  ({c.Name})");
        log("Try a search with no record: 30999-0000000-1");
    }

    private static BusinessApplicationInput Application(Random random, string name, string city, string street, string person) => new()
    {
        BusinessName = name, RegistrationNumber = $"{city[..3].ToUpperInvariant()}-{random.Next(10000, 99999)}", BusinessEmail = "accounts@" + Domain(name), BusinessPhone = Landline(random),
        BusinessAddress = $"{street}, {city}", City = city, RepresentativeName = person, RepresentativeCnic = Cnic(random), RepresentativeEmail = Email(person, Domain(name)), RepresentativePhone = Mobile(random)
    };

    private static T Pick<T>(Random random, T[] items) => items[random.Next(items.Length)];
    private static string Cnic(Random random) => "30" + Digits(random, 12)[1..];
    private static string Mobile(Random random) => "0399-" + Digits(random, 7);
    private static string Landline(Random random) => "042-0" + Digits(random, 7);
    private static string Digits(Random random, int count) => string.Concat(Enumerable.Range(0, count).Select(_ => random.Next(10)));
    private static string Domain(string business) => business.Replace(" ", "").ToLowerInvariant() + ".example";
    private static string Email(string person, string domain) => person.Replace(' ', '.').ToLowerInvariant() + "@" + domain;
    private static string Initials(string business) => string.Concat(business.Split(' ').Select(w => w[0]));
    /// <summary>Nothing may happen in the future.</summary>
    private static DateTime Earlier(DateTime when) => when < DateTime.UtcNow.AddHours(-1) ? when : DateTime.UtcNow.AddHours(-1);

    /// <summary>A small but valid one-page PDF, clearly marked as a sample.</summary>
    private static FileUpload Pdf(string fileName, params string[] lines)
    {
        var text = string.Concat(lines.Append("SAMPLE DOCUMENT - not a real record").Select(l => $"({l.Replace("(", "").Replace(")", "")}) Tj 0 -24 Td "));
        var content = $"BT /F1 14 Tf 60 760 Td {text}ET";
        string[] objects =
        [
            "<< /Type /Catalog /Pages 2 0 R >>", "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> >>",
            $"<< /Length {content.Length} >>\nstream\n{content}\nendstream", "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>"
        ];
        var pdf = new StringBuilder("%PDF-1.4\n");
        var offsets = new List<int>();
        for (var i = 0; i < objects.Length; i++) { offsets.Add(pdf.Length); pdf.Append(CultureInfo.InvariantCulture, $"{i + 1} 0 obj\n{objects[i]}\nendobj\n"); }
        var xref = pdf.Length;
        pdf.Append(CultureInfo.InvariantCulture, $"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets) pdf.Append(CultureInfo.InvariantCulture, $"{offset:D10} 00000 n \n");
        pdf.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return new FileUpload { FileName = fileName + ".pdf", Content = Encoding.ASCII.GetBytes(pdf.ToString()) };
    }

    /// <summary>Sample invitations are recorded as sent, but no email leaves the computer.</summary>
    private sealed class NoEmail : IEmailSender
    {
        public bool IsConfigured => true;
        public Task SendInvitationAsync(string email, string displayName, string token, DateTimeOffset expiry, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task SendPasswordResetAsync(string email, string displayName, string token, DateTimeOffset expiry, CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
