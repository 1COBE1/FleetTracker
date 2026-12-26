using System.Text.RegularExpressions;
using Dapper;
using Microsoft.Data.SqlClient;

namespace FleetTracker.Infrastructure;

/// <summary>Creates the database and its tables, so nobody has to run a script by hand.</summary>
public static class DatabaseSetup
{
    /// <summary>Creates whatever is missing. Tables that already exist are left alone.</summary>
    public static async Task EnsureCreatedAsync(string connectionString)
    {
        var database = new SqlConnectionStringBuilder(connectionString).InitialCatalog;

        await using (var server = new SqlConnection(ServerOf(connectionString)))
            await server.ExecuteAsync($"IF DB_ID(@database) IS NULL CREATE DATABASE {Quote(database)}", new { database });

        await using var connection = new SqlConnection(connectionString);
        foreach (var batch in ReadSchemaBatches())
            await connection.ExecuteAsync(batch);
    }

    /// <summary>Deletes the whole database. Fails if anything still uses it.</summary>
    public static async Task DropAsync(string connectionString)
    {
        var database = new SqlConnectionStringBuilder(connectionString).InitialCatalog;

        await using var server = new SqlConnection(ServerOf(connectionString));
        await server.ExecuteAsync($"DROP DATABASE IF EXISTS {Quote(database)}");
    }

    /// <summary>What to do about a failed setup, or null when the reason is something else.</summary>
    public static string? Explain(Exception exception) => exception switch
    {
        SqlException { Number: 3702 } => "The demo is already running. Stop that one first.",
        SqlException or PlatformNotSupportedException =>
            $"The database is not available: {exception.Message.ReplaceLineEndings(" ")}\n\n" +
            "  The default is SQL Server LocalDB, which comes with Visual Studio on Windows.\n" +
            "  For another SQL Server, put its connection string in ConnectionStrings__FleetDb.",
        _ => null
    };

    private static string ServerOf(string connectionString)
        => new SqlConnectionStringBuilder(connectionString) { InitialCatalog = "master" }.ConnectionString;

    private static string Quote(string name) => $"[{name.Replace("]", "]]")}]";

    // GO is a command of sqlcmd, not of SQL Server, so the script is split on it here
    private static IEnumerable<string> ReadSchemaBatches()
    {
        using var stream = typeof(DatabaseSetup).Assembly.GetManifestResourceStream("schema.sql")!;
        using var reader = new StreamReader(stream);

        return Regex.Split(reader.ReadToEnd(), @"^GO\s*$", RegexOptions.Multiline)
            .Where(batch => !string.IsNullOrWhiteSpace(batch));
    }
}
