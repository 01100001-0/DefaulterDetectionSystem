using System.Security.Cryptography;
using DefaulterDetectionSystem.DataAccess;
using DefaulterDetectionSystem.Models;
using DefaulterDetectionSystem.Services.Security;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace DefaulterDetectionSystem.Tests.Integration;

/// <summary>
/// Real repositories against a disposable PostgreSQL database.
/// Set DDS_TEST_DB to a connection string of a database created from DataAccess/Sql (never the real one).
/// </summary>
public static class TestDb
{
    private static readonly string? ConnectionString = Environment.GetEnvironmentVariable("DDS_TEST_DB");
    private static NpgsqlDataSource? _source;

    public static NpgsqlDataSource Source
    {
        get
        {
            if (string.IsNullOrWhiteSpace(ConnectionString)) Assert.Inconclusive("DDS_TEST_DB is not set.");
            return _source ??= NpgsqlDataSource.Create(ConnectionString!);
        }
    }

    public static CnicProtector Protector { get; } = new(new EphemeralDataProtectionProvider());

    public static CnicLookupHasher Hasher { get; } = new(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
        ["CnicProtection:LookupKey"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
    }).Build());

    public static BusinessApplicationRepository Applications => new(Source);
    public static InvitationRepository Invitations => new(Source);
    public static UserRepository Users => new(Source);

    /// <summary>Inserts an active internal staff account directly (test database only).</summary>
    public static async Task<Actor> CreateStaffAsync(string role)
    {
        var id = Guid.NewGuid();
        await ScalarAsync<object>("INSERT INTO project_users (id, display_name, email, password_hash, role_name) VALUES ($1, $2, $3, 'x', $4)",
            id, role + " Tester", $"{role.ToLowerInvariant()}{id:N}@example.test", role);
        return new Actor(id, null, role);
    }

    /// <summary>Inserts an active business and its BusinessPrimeAdmin directly (test database only).</summary>
    public static async Task<Actor> CreateBusinessAdminAsync()
    {
        var business = Guid.NewGuid();
        await ScalarAsync<object>("INSERT INTO businesses (id, business_name, registration_number, email, phone, address, city) VALUES ($1, 'Test Biz', 'R', 'b@example.test', '0', 'A', 'C')", business);
        return await CreateBusinessUserAsync(business, "BusinessPrimeAdmin");
    }

    public static async Task<Actor> CreateBusinessUserAsync(Guid businessId, string role)
    {
        var id = Guid.NewGuid();
        await ScalarAsync<object>("INSERT INTO project_users (id, business_id, display_name, email, password_hash, role_name) VALUES ($1, $2, 'Member', $3, 'x', $4)",
            id, businessId, $"member{id:N}@example.test", role);
        return new Actor(id, businessId, role);
    }

    public static async Task<T> ScalarAsync<T>(string sql, params object[] args)
    {
        await using var command = Source.CreateCommand(sql);
        foreach (var arg in args) command.Parameters.Add(new NpgsqlParameter { Value = arg });
        return (T)(await command.ExecuteScalarAsync() ?? default(T))!;
    }

    /// <summary>Looks through every page of a list (a reused test database can hold many rows).</summary>
    public static async Task<bool> AnyPageAsync<T>(Func<int, Task<PagedResult<T>>> load, Func<T, bool> match)
    {
        for (var page = 1; ; page++)
        {
            var result = await load(page);
            if (result.Items.Any(match)) return true;
            if (page >= result.PageCount) return false;
        }
    }

    public static FileUpload Pdf(string name = "proof.pdf") => new() { FileName = name, Content = "%PDF-1.7 synthetic"u8.ToArray() };

    public static BusinessApplicationInput Application(string? cnic = null) => new()
    {
        BusinessName = "Synthetic Traders " + Guid.NewGuid().ToString("N")[..6], RegistrationNumber = "REG-" + Guid.NewGuid().ToString("N")[..12],
        BusinessEmail = "biz@example.test", BusinessPhone = "0300-0000000", BusinessAddress = "1 Test Road", City = "Lahore",
        RepresentativeName = "Test Representative", RepresentativeCnic = cnic ?? RandomCnic(),
        RepresentativeEmail = $"rep{Guid.NewGuid():N}@example.test", RepresentativePhone = "0300-1111111"
    };

    public static string RandomCnic() => "3" + string.Concat(Enumerable.Range(0, 12).Select(_ => Random.Shared.Next(10)));
}
