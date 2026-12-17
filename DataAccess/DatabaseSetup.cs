using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Npgsql;

namespace DefaulterDetectionSystem.DataAccess;

/// <summary>Creates the database if needed and applies the embedded Sql/*.sql scripts in name order.</summary>
public static class DatabaseSetup
{
    public sealed record Status(bool Connected, bool SchemaCurrent, string Message);

    public static async Task<Status> CheckAsync(NpgsqlDataSource source, CancellationToken cancellationToken = default)
    {
        try
        {
            await using var command = source.CreateCommand("SELECT scripts_hash FROM public.schema_info");
            var current = false;
            try { current = await command.ExecuteScalarAsync(cancellationToken) as string == await ScriptsHashAsync(); }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UndefinedTable) { /* set up before versions were recorded */ }
            return new(true, current, current ? "Database connected; schema is current."
                : "Database connected but the schema is missing or outdated. Run: dotnet run --project UI -- --setup-database");
        }
        catch (Exception ex) when (ex is NpgsqlException or System.Net.Sockets.SocketException)
        {
            return new(false, false, $"Cannot reach PostgreSQL ({ex.Message}). Check ConnectionStrings:PostgreSQL and that the server is running.");
        }
    }

    public static async Task RunScriptsAsync(string connectionString, Action<string> log, CancellationToken cancellationToken = default)
    {
        await EnsureDatabaseExistsAsync(connectionString, log, cancellationToken);
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        var assembly = typeof(DatabaseSetup).Assembly;
        foreach (var name in ScriptNames(assembly))
        {
            await using var command = new NpgsqlCommand(await ReadAsync(assembly, name), connection, transaction);
            await command.ExecuteNonQueryAsync(cancellationToken);
            log($"Applied {name["Sql.".Length..]}");
        }
        await using (var version = new NpgsqlCommand(@"INSERT INTO public.schema_info (scripts_hash) VALUES ($1)
            ON CONFLICT (only_row) DO UPDATE SET scripts_hash = excluded.scripts_hash, applied_at = now()", connection, transaction))
        {
            version.Parameters.Add(new NpgsqlParameter { Value = await ScriptsHashAsync() });
            await version.ExecuteNonQueryAsync(cancellationToken);
        }
        // All scripts or none: an error above leaves the database exactly as it was.
        await transaction.CommitAsync(cancellationToken);
    }

    private static IEnumerable<string> ScriptNames(Assembly assembly) =>
        assembly.GetManifestResourceNames().Where(n => n.StartsWith("Sql.")).Order(StringComparer.Ordinal);

    /// <summary>A fingerprint of every script in this build; the database stores the one it was set up with.</summary>
    private static async Task<string> ScriptsHashAsync()
    {
        var assembly = typeof(DatabaseSetup).Assembly;
        var all = new StringBuilder();
        foreach (var name in ScriptNames(assembly)) all.Append((await ReadAsync(assembly, name)).ReplaceLineEndings("\n"));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(all.ToString())));
    }

    private static async Task EnsureDatabaseExistsAsync(string connectionString, Action<string> log, CancellationToken cancellationToken)
    {
        var target = new NpgsqlConnectionStringBuilder(connectionString);
        var database = target.Database ?? throw new InvalidOperationException("The connection string has no Database.");
        var server = new NpgsqlConnectionStringBuilder(connectionString) { Database = "postgres" };
        await using var connection = new NpgsqlConnection(server.ConnectionString);
        await connection.OpenAsync(cancellationToken);
        await using var exists = new NpgsqlCommand("SELECT EXISTS (SELECT 1 FROM pg_database WHERE datname = $1)", connection);
        exists.Parameters.Add(new NpgsqlParameter { Value = database });
        if (await exists.ExecuteScalarAsync(cancellationToken) is true) return;
        // CREATE DATABASE cannot take parameters; the name is quoted as an identifier.
        await using var create = new NpgsqlCommand($"CREATE DATABASE \"{database.Replace("\"", "\"\"")}\"", connection);
        await create.ExecuteNonQueryAsync(cancellationToken);
        log($"Created database {database}");
    }

    private static async Task<string> ReadAsync(Assembly assembly, string name)
    {
        await using var stream = assembly.GetManifestResourceStream(name)!;
        using var reader = new StreamReader(stream);
        return await reader.ReadToEndAsync();
    }
}
