using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace FleetTracker.Driving;

/// <summary>
/// A small SQLite database on the phone. A position is in here before anything tries to send it, so nothing is
/// lost when there is no connection, the app is closed or the battery runs out.
/// </summary>
public class DriveStore
{
    private readonly string _connectionString;

    public DriveStore(string path)
    {
        _connectionString = new SqliteConnectionStringBuilder { DataSource = path }.ConnectionString;
        Execute("""
            PRAGMA journal_mode = WAL;

            CREATE TABLE IF NOT EXISTS Drives
            (
                TripId   TEXT    NOT NULL PRIMARY KEY,
                Details  TEXT    NOT NULL,                  -- JSON
                IsPaused INTEGER NOT NULL DEFAULT 0,
                EndedAt  INTEGER NULL                       -- times are Unix milliseconds
            );

            CREATE TABLE IF NOT EXISTS Positions
            (
                Id         INTEGER PRIMARY KEY AUTOINCREMENT,
                TripId     TEXT    NOT NULL,
                MeasuredAt INTEGER NOT NULL,
                Latitude   REAL    NOT NULL,
                Longitude  REAL    NOT NULL,
                Speed      REAL    NOT NULL,
                Heading    REAL    NOT NULL,
                IsSent     INTEGER NOT NULL DEFAULT 0       -- kept until the trip is over, to restore it after a restart
            );

            CREATE INDEX IF NOT EXISTS IX_Positions_Trip ON Positions (TripId, IsSent, Id);
            """);
    }

    public void Add(DriveDetails details) => Execute(
        "INSERT INTO Drives (TripId, Details) VALUES ($trip, $details)",
        ("$trip", details.TripId.ToString()), ("$details", JsonSerializer.Serialize(details)));

    /// <summary>The drive that hasn't ended, with everything that happened on it.</summary>
    public Drive? LoadCurrent()
        => Query("SELECT Details, IsPaused FROM Drives WHERE EndedAt IS NULL",
                row => (Details: JsonSerializer.Deserialize<DriveDetails>(row.GetString(0))!, IsPaused: row.GetBoolean(1)))
            .Select(d => new Drive(d.Details, GetPositions(d.Details.TripId, "", int.MaxValue).Select(p => p.Position), d.IsPaused))
            .FirstOrDefault();

    public void Add(Guid tripId, Position position) => Execute("""
        INSERT INTO Positions (TripId, MeasuredAt, Latitude, Longitude, Speed, Heading)
        VALUES ($trip, $at, $latitude, $longitude, $speed, $heading)
        """,
        ("$trip", tripId.ToString()), ("$at", position.MeasuredAt.ToUnixTimeMilliseconds()),
        ("$latitude", position.Latitude), ("$longitude", position.Longitude),
        ("$speed", position.Speed), ("$heading", position.Heading));

    public void SetPaused(Guid tripId, bool isPaused) => Execute(
        "UPDATE Drives SET IsPaused = $paused WHERE TripId = $trip", ("$trip", tripId.ToString()), ("$paused", isPaused));

    public void End(Guid tripId, DateTimeOffset at) => Execute(
        "UPDATE Drives SET EndedAt = $at WHERE TripId = $trip",
        ("$trip", tripId.ToString()), ("$at", at.ToUnixTimeMilliseconds()));

    /// <summary>The trip is over for this phone.</summary>
    public void Remove(Guid tripId) => Execute(
        "BEGIN; DELETE FROM Positions WHERE TripId = $trip; DELETE FROM Drives WHERE TripId = $trip; COMMIT",
        ("$trip", tripId.ToString()));

    // ---- What still has to be sent -------------------------------------------

    /// <summary>In the order they were driven: a vehicle can't start a trip before the last one has ended.</summary>
    public List<PendingDrive> GetDrives()
        => Query("SELECT Details, EndedAt FROM Drives ORDER BY rowid", row =>
        {
            var details = JsonSerializer.Deserialize<DriveDetails>(row.GetString(0))!;
            return new PendingDrive(details.TripId, details.VehicleId, row.IsDBNull(1) ? null : ToTime(row.GetInt64(1)));
        });

    public List<SavedPosition> GetUnsent(Guid tripId, int limit) => GetPositions(tripId, "AND IsSent = 0", limit);

    public void MarkSent(Guid tripId, long upToId) => Execute(
        "UPDATE Positions SET IsSent = 1 WHERE TripId = $trip AND Id <= $id AND IsSent = 0",
        ("$trip", tripId.ToString()), ("$id", upToId));

    public int CountUnsent() => Query("SELECT COUNT(*) FROM Positions WHERE IsSent = 0", row => row.GetInt32(0)).Single();

    private List<SavedPosition> GetPositions(Guid tripId, string condition, int limit) => Query($"""
        SELECT Id, MeasuredAt, Latitude, Longitude, Speed, Heading
        FROM Positions WHERE TripId = $trip {condition} ORDER BY Id LIMIT $limit
        """,
        row => new SavedPosition(row.GetInt64(0),
            new Position(ToTime(row.GetInt64(1)), row.GetDouble(2), row.GetDouble(3), row.GetDouble(4), row.GetDouble(5))),
        ("$trip", tripId.ToString()), ("$limit", limit));

    private static DateTimeOffset ToTime(long milliseconds) => DateTimeOffset.FromUnixTimeMilliseconds(milliseconds);

    // ---- SQLite --------------------------------------------------------------

    private void Execute(string sql, params (string Name, object Value)[] parameters)
    {
        using var connection = new SqliteConnection(_connectionString);
        using var command = CreateCommand(connection, sql, parameters);
        command.ExecuteNonQuery();
    }

    private List<T> Query<T>(string sql, Func<SqliteDataReader, T> read, params (string Name, object Value)[] parameters)
    {
        using var connection = new SqliteConnection(_connectionString);
        using var command = CreateCommand(connection, sql, parameters);
        using var reader = command.ExecuteReader();

        var rows = new List<T>();
        while (reader.Read()) rows.Add(read(reader));
        return rows;
    }

    private static SqliteCommand CreateCommand(
        SqliteConnection connection, string sql, (string Name, object Value)[] parameters)
    {
        connection.Open();
        var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value);
        return command;
    }
}

public record PendingDrive(Guid TripId, Guid VehicleId, DateTimeOffset? EndedAt);

public record SavedPosition(long Id, Position Position);
