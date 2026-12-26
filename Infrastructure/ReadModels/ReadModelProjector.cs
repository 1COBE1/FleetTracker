using System.Security.Cryptography;
using System.Text;
using Dapper;
using FleetTracker.Domain.Enums;
using FleetTracker.Domain.Events;
using FleetTracker.Infrastructure.EventStore;
using Microsoft.Data.SqlClient;

namespace FleetTracker.Infrastructure.ReadModels;

/// <summary>
/// The only code that writes the read models. Everything it writes comes from the event itself,
/// never from the clock or a random value, so replaying the same events gives the same tables.
/// </summary>
public class ReadModelProjector
{
    public Task ApplyAsync(StoredEvent stored, SqlTransaction transaction) => stored.Event switch
    {
        VehicleRegistered e => ExecuteAsync(transaction, @"
            INSERT INTO LiveMapView
                (VehicleId, VehicleName, LicensePlate, Latitude, Longitude, Speed, Status, LastUpdateUtc)
            VALUES
                (@VehicleId, @LicensePlate, @LicensePlate, 0, 0, 0, @Status, @RegisteredAt)",
            new { e.VehicleId, e.LicensePlate, Status = nameof(VehicleStatus.Idle), RegisteredAt = stored.RecordedAtUtc }),

        TripStarted e => ApplyAsync(e, transaction),

        LocationUpdated e => ExecuteAsync(transaction, @"
            UPDATE LiveMapView
            SET Latitude = @Latitude, Longitude = @Longitude, Speed = @Speed, Heading = @Heading,
                Status = @Status, LastUpdateUtc = @UpdatedAt
            WHERE VehicleId = @VehicleId;

            UPDATE TripStatusView
            SET CurrentSpeed = @Speed, DistanceTraveled = DistanceTraveled + @DistanceDelta
            WHERE TripId = @TripId",
            new
            {
                e.VehicleId, e.TripId, e.Latitude, e.Longitude, e.Speed, e.Heading, e.DistanceDelta,
                Status = nameof(VehicleStatus.Active), UpdatedAt = e.Timestamp.UtcDateTime
            }),

        StopApproached e => ExecuteAsync(transaction, @"
            UPDATE TripStopsView SET Status = @Status WHERE StopId = @StopId",
            new { e.StopId, Status = nameof(StopStatus.Active) }),

        StopCompleted e => ExecuteAsync(transaction, @"
            UPDATE TripStopsView SET Status = @Status, ActualArrival = @ArrivedAt WHERE StopId = @StopId;
            UPDATE TripStatusView SET StopsCompleted = StopsCompleted + 1 WHERE TripId = @TripId",
            new { e.StopId, e.TripId, Status = nameof(StopStatus.Completed), ArrivedAt = e.ArrivedAt.UtcDateTime }),

        EtaChanged e => ExecuteAsync(transaction, @"
            UPDATE TripStopsView SET EstimatedArrival = @Eta WHERE StopId = @StopId;
            UPDATE TripStatusView SET EstimatedArrival = @Eta WHERE TripId = @TripId",
            new { e.StopId, e.TripId, Eta = e.NewEta.UtcDateTime }),

        HarshBrakeReported e => ExecuteAsync(transaction, @"
            INSERT INTO SafetyAlertsView
                (AlertId, TripId, VehicleId, VehicleName, AlertType, Latitude, Longitude, DecelerationG, OccurredAt)
            VALUES
                (@AlertId, @TripId, @VehicleId, @VehicleName, @AlertType, @Latitude, @Longitude, @DecelerationG, @OccurredAt);

            UPDATE TripStatusView SET AlertsCount = AlertsCount + 1 WHERE TripId = @TripId",
            new
            {
                AlertId = IdFrom(stored), e.TripId, e.VehicleId, e.VehicleName,
                AlertType = nameof(AlertType.HarshBrake),
                e.Latitude, e.Longitude, e.DecelerationG, OccurredAt = e.Timestamp.UtcDateTime
            }),

        TripEnded e => ExecuteAsync(transaction, @"
            UPDATE TripStatusView SET Status = @TripStatus, EndedAt = @EndedAt WHERE TripId = @TripId;
            UPDATE LiveMapView SET Status = @VehicleStatus, ActiveTripId = NULL WHERE VehicleId = @VehicleId",
            new
            {
                e.TripId, e.VehicleId, EndedAt = e.EndedAt.UtcDateTime,
                TripStatus = nameof(TripStatus.Completed), VehicleStatus = nameof(VehicleStatus.Idle)
            }),

        // TripAssigned and TripReleased only guard the "one trip per vehicle" rule
        _ => Task.CompletedTask
    };

    public Task ClearAsync(SqlTransaction transaction) => ExecuteAsync(transaction, @"
        DELETE FROM TripStopsView;
        DELETE FROM SafetyAlertsView;
        DELETE FROM TripStatusView;
        DELETE FROM LiveMapView");

    private static async Task ApplyAsync(TripStarted e, SqlTransaction transaction)
    {
        await ExecuteAsync(transaction, @"
            INSERT INTO TripStatusView
                (TripId, VehicleId, VehicleName, DriverName, Status, StartedAt,
                 StopsTotal, StopsCompleted, AlertsCount, DistanceTraveled, CurrentSpeed)
            VALUES
                (@TripId, @VehicleId, @VehicleName, @DriverName, @TripStatus, @StartedAt,
                 @StopsTotal, 0, 0, 0, 0);

            UPDATE LiveMapView SET Status = @VehicleStatus, ActiveTripId = @TripId WHERE VehicleId = @VehicleId",
            new
            {
                e.TripId, e.VehicleId, e.VehicleName, e.DriverName, StartedAt = e.StartedAt.UtcDateTime,
                StopsTotal = e.PlannedStops.Count,
                TripStatus = nameof(TripStatus.InProgress), VehicleStatus = nameof(VehicleStatus.Active)
            });

        // Dapper runs this once per stop
        await ExecuteAsync(transaction, @"
            INSERT INTO TripStopsView
                (StopId, TripId, SequenceNumber, Name, Address, Latitude, Longitude, Status)
            VALUES
                (@StopId, @TripId, @SequenceNumber, @Name, @Address, @Latitude, @Longitude, @Status)",
            e.PlannedStops.Select(s => new
            {
                s.StopId, e.TripId, s.SequenceNumber, s.Name, s.Address, s.Latitude, s.Longitude,
                Status = nameof(StopStatus.Pending)
            }));
    }

    // Alerts have no id of their own in the event, so take one from its place in the stream
    private static Guid IdFrom(StoredEvent stored)
        => new(MD5.HashData(Encoding.UTF8.GetBytes($"{stored.StreamId}:{stored.Version}")));

    private static Task ExecuteAsync(SqlTransaction transaction, string sql, object? parameters = null)
        => transaction.Connection.ExecuteAsync(sql, parameters, transaction);
}
