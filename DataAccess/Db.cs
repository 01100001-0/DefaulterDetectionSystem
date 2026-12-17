using DefaulterDetectionSystem.Models;
using Npgsql;

namespace DefaulterDetectionSystem.DataAccess;

/// <summary>
/// Creates parameterized calls to PostgreSQL functions. User input is never joined into SQL text.
/// Each call is one statement, so PostgreSQL saves all of it or none of it: no half-finished work to undo in C#.
/// </summary>
internal static class Db
{
    private const int MaximumAttempts = 3;

    public static Task<object?> ScalarAsync(this NpgsqlDataSource source, string sql, CancellationToken cancellationToken, params object?[] args) =>
        RunAsync(source, sql, args, command => command.ExecuteScalarAsync(cancellationToken), cancellationToken);

    public static Task<List<T>> ListAsync<T>(this NpgsqlDataSource source, string sql, Func<NpgsqlDataReader, T> map, CancellationToken cancellationToken, params object?[] args) =>
        RunAsync(source, sql, args, async command =>
        {
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            var result = new List<T>();
            while (await reader.ReadAsync(cancellationToken)) result.Add(map(reader));
            return result;
        }, cancellationToken);

    public static async Task<T?> SingleAsync<T>(this NpgsqlDataSource source, string sql, Func<NpgsqlDataReader, T> map, CancellationToken cancellationToken, params object?[] args) where T : class =>
        (await source.ListAsync(sql, map, cancellationToken, args)).FirstOrDefault();

    /// <summary>For functions that end with (offset, limit) and return {"total", "items"}.</summary>
    public static async Task<PagedResult<T>> PageAsync<T>(this NpgsqlDataSource source, string sql, int page, CancellationToken cancellationToken, params object?[] args)
    {
        const int size = PagedResult<T>.DefaultPageSize;
        var result = Json.Read<PagedResult<T>>(await source.ScalarAsync(sql, cancellationToken, [.. args, (page - 1) * size, size])) ?? new();
        result.Page = page;
        return result;
    }

    private static async Task<TResult> RunAsync<TResult>(NpgsqlDataSource source, string sql, object?[] args, Func<NpgsqlCommand, Task<TResult>> execute, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            await using var command = source.CreateCommand(sql);
            foreach (var arg in args) command.Parameters.Add(new NpgsqlParameter { Value = arg ?? DBNull.Value });
            try { return await execute(command); }
            // Two requests blocked each other and PostgreSQL rolled this one back completely, so running it again is safe.
            catch (PostgresException ex) when (attempt < MaximumAttempts && ex.SqlState is PostgresErrorCodes.DeadlockDetected or PostgresErrorCodes.SerializationFailure)
            {
                await Task.Delay(Random.Shared.Next(20, 80) * attempt, cancellationToken);
            }
            catch (PostgresException ex) { throw Translate(ex); }
        }
    }

    /// <summary>Maps the SQL functions' permission/validation errors to the exceptions the app already handles.</summary>
    private static Exception Translate(PostgresException ex) => ex.SqlState switch
    {
        PostgresErrorCodes.InsufficientPrivilege => new UnauthorizedAccessException("You do not have access to this action.", ex),
        PostgresErrorCodes.UniqueViolation => new ArgumentException("This record already exists.", ex),
        // Bad input that slipped past the app's own checks is the caller's mistake, not a server error.
        PostgresErrorCodes.InvalidParameterValue or PostgresErrorCodes.CheckViolation or PostgresErrorCodes.NumericValueOutOfRange or
        PostgresErrorCodes.CharacterNotInRepertoire or PostgresErrorCodes.UntranslatableCharacter => new ArgumentException("The submitted information is not valid.", ex),
        _ => ex
    };

    public static Guid? GetNullableGuid(this NpgsqlDataReader reader, int ordinal) => reader.IsDBNull(ordinal) ? null : reader.GetGuid(ordinal);
}
