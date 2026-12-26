using Dapper;
using FleetTracker.Infrastructure.EventStore;
using Microsoft.Data.SqlClient;

namespace FleetTracker.Infrastructure.ReadModels;

/// <summary>
/// Empties the read models and fills them again from the event store, for example after fixing
/// or changing the projector.
/// </summary>
public class ReadModelRebuilder(string connectionString, ReadModelProjector projector)
{
    private const int BatchSize = 1000;

    /// <returns>The number of events replayed.</returns>
    public async Task<int> RebuildAsync()
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();

        // One transaction: if anything fails, the old read models stay as they were
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync();

        // New events wait until the rebuild is done, or they would be missed or counted twice
        await connection.ExecuteScalarAsync<long?>(
            "SELECT MAX(Id) FROM Events WITH (TABLOCKX, HOLDLOCK)", transaction: transaction);

        await projector.ClearAsync(transaction);

        var upgrader = new EventUpgrader();
        var replayed = 0;
        long lastId = 0;

        while (true)
        {
            var batch = (await connection.QueryAsync<EventRow>(@"
                SELECT TOP (@BatchSize) Id, StreamId, Version, EventType, EventData, Timestamp
                FROM Events
                WHERE Id > @LastId
                ORDER BY Id",
                new { BatchSize, LastId = lastId }, transaction)).ToList();

            if (batch.Count == 0) break;

            foreach (var row in batch)
                await projector.ApplyAsync(row.ToStoredEvent(upgrader), transaction);

            replayed += batch.Count;
            lastId = batch[^1].Id;
        }

        await transaction.CommitAsync();
        return replayed;
    }
}
