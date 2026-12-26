using Dapper;
using FleetTracker.Application.Abstractions;
using FleetTracker.Application.Notifications;
using FleetTracker.Domain.Aggregates;
using FleetTracker.Domain.Events;
using FleetTracker.Domain.Exceptions;
using FleetTracker.Infrastructure.ReadModels;
using MediatR;
using Microsoft.Data.SqlClient;

namespace FleetTracker.Infrastructure.EventStore;

public class SqlEventStore(string connectionString, ReadModelProjector projector, IPublisher publisher) : IEventStore
{
    public async Task<T?> LoadAsync<T>(string streamId) where T : AggregateRoot, new()
    {
        var events = await ReadAsync(streamId);
        if (events.Count == 0) return null;

        var aggregate = new T();
        foreach (var stored in events)
            aggregate.Replay(stored.Event, stored.Version);

        return aggregate;
    }

    public async Task<IReadOnlyList<DomainEvent>> ReadStreamAsync(string streamId)
        => (await ReadAsync(streamId)).Select(e => e.Event).ToList();

    public async Task SaveAsync(params AggregateRoot[] aggregates)
    {
        var events = aggregates.SelectMany(a => a.NewEvents).ToList();

        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync();

        // Events and read models commit together, so they can never disagree
        foreach (var aggregate in aggregates)
        {
            var version = aggregate.StoredVersion;
            foreach (var @event in aggregate.NewEvents)
            {
                var stored = await AppendAsync(aggregate.StreamId, ++version, @event, transaction);
                await projector.ApplyAsync(stored, transaction);
            }
        }

        await transaction.CommitAsync();

        foreach (var aggregate in aggregates)
            aggregate.MarkSaved();

        foreach (var @event in events)
            await publisher.Publish(new EventPersisted(@event));
    }

    /// <summary>
    /// The version check: the event must be the next one after the version we loaded. If another
    /// request got there first, that version exists and UQ_Events_Stream_Version rejects ours.
    /// </summary>
    private static async Task<StoredEvent> AppendAsync(
        string streamId, int version, DomainEvent @event, SqlTransaction transaction)
    {
        var (eventType, eventData) = EventSerializer.Serialize(@event);

        try
        {
            var recordedAt = await transaction.Connection.ExecuteScalarAsync<DateTime>(@"
                INSERT INTO Events (StreamId, EventType, EventData, Version)
                OUTPUT inserted.Timestamp
                VALUES (@StreamId, @EventType, @EventData, @Version)",
                new { StreamId = streamId, EventType = eventType, EventData = eventData, Version = version },
                transaction);

            return new StoredEvent(streamId, version, recordedAt, @event);
        }
        catch (SqlException ex) when (ex.Number is 2601 or 2627)   // unique index or constraint
        {
            throw new ConcurrencyException(streamId, ex);
        }
    }

    private async Task<List<StoredEvent>> ReadAsync(string streamId)
    {
        await using var connection = new SqlConnection(connectionString);
        var rows = await connection.QueryAsync<EventRow>(@"
            SELECT Id, StreamId, Version, EventType, EventData, Timestamp
            FROM Events
            WHERE StreamId = @StreamId
            ORDER BY Version",
            new { StreamId = streamId });

        var upgrader = new EventUpgrader();
        return rows.Select(row => row.ToStoredEvent(upgrader)).ToList();
    }
}

/// <summary>A row of the Events table.</summary>
internal record EventRow(
    long Id, string StreamId, int Version, string EventType, string EventData, DateTime Timestamp)
{
    public StoredEvent ToStoredEvent(EventUpgrader upgrader)
        => new(StreamId, Version, Timestamp, upgrader.Upgrade(EventSerializer.Deserialize(EventType, EventData)));
}
