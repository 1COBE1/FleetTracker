using Dapper;
using FleetTracker.Application.Abstractions;
using FleetTracker.Application.ReadModels;
using Microsoft.Data.SqlClient;

namespace FleetTracker.Infrastructure.ReadModels;

public class SqlFleetQueries(string connectionString) : IFleetQueries
{
    private const string SelectTrips = @"
        SELECT TripId, VehicleId, VehicleName, DriverName,
               Status, StartedAt, EndedAt, EstimatedArrival,
               DistanceTraveled, CurrentSpeed,
               StopsTotal, StopsCompleted, AlertsCount
        FROM TripStatusView";

    private const string SelectAlerts = @"
        SELECT AlertId, TripId, VehicleId, VehicleName,
               AlertType, Latitude, Longitude,
               DecelerationG, OccurredAt, IsAcknowledged
        FROM SafetyAlertsView";

    private const string SelectStops = @"
        SELECT StopId, TripId, SequenceNumber,
               Name, Address, Latitude, Longitude,
               Status, EstimatedArrival, ActualArrival
        FROM TripStopsView";

    public Task<IEnumerable<VehicleView>> GetVehiclesAsync() => QueryAsync<VehicleView>(@"
        SELECT VehicleId, VehicleName, LicensePlate,
               Latitude, Longitude, Speed, Heading,
               Status, ActiveTripId, LastUpdateUtc
        FROM LiveMapView
        ORDER BY VehicleName");

    public async Task<TripView?> GetTripAsync(Guid tripId)
        => (await QueryAsync<TripView>($"{SelectTrips} WHERE TripId = @TripId", new { TripId = tripId }))
            .SingleOrDefault();

    public Task<IEnumerable<TripView>> GetActiveTripsAsync()
        => QueryAsync<TripView>($"{SelectTrips} WHERE Status = 'InProgress' ORDER BY StartedAt DESC");

    public Task<IEnumerable<TripView>> GetCompletedTripsAsync()
        => QueryAsync<TripView>($"{SelectTrips} WHERE Status = 'Completed' ORDER BY EndedAt DESC");

    public async Task<bool> HasActiveTripAsync(Guid vehicleId)
        => (await QueryAsync<int>(@"
            SELECT TOP 1 1 FROM TripStatusView
            WHERE VehicleId = @VehicleId AND Status = 'InProgress'",
            new { VehicleId = vehicleId })).Any();

    public Task<IEnumerable<TripStopView>> GetStopsAsync(Guid tripId)
        => QueryAsync<TripStopView>(
            $"{SelectStops} WHERE TripId = @TripId ORDER BY SequenceNumber", new { TripId = tripId });

    public Task<IReadOnlyList<TripTimeline>> GetTimelineAsync(DateTime sinceUtc)
        => GetTimelinesAsync("WHERE EndedAt IS NULL OR EndedAt >= @SinceUtc", new { SinceUtc = sinceUtc });

    public async Task<TripTimeline?> GetTimelineAsync(Guid tripId)
        => (await GetTimelinesAsync("WHERE TripId = @TripId", new { TripId = tripId })).SingleOrDefault();

    // Three queries in one round trip, however many trips there are
    private async Task<IReadOnlyList<TripTimeline>> GetTimelinesAsync(string where, object parameters)
    {
        var ofTheseTrips = $"WHERE TripId IN (SELECT TripId FROM TripStatusView {where})";

        await using var connection = new SqlConnection(connectionString);
        await using var results = await connection.QueryMultipleAsync($@"
            {SelectTrips} {where} ORDER BY StartedAt;
            {SelectStops} {ofTheseTrips} ORDER BY SequenceNumber;
            {SelectAlerts} {ofTheseTrips} ORDER BY OccurredAt;", parameters);

        var trips = (await results.ReadAsync<TripTimeline>()).AsList();
        var stops = (await results.ReadAsync<TripStopView>()).ToLookup(s => s.TripId);
        var alerts = (await results.ReadAsync<SafetyAlertView>()).ToLookup(a => a.TripId);
        return trips.ConvertAll(t => t with { Stops = [.. stops[t.TripId]], Alerts = [.. alerts[t.TripId]] });
    }

    public async Task<FleetSummary> GetSummaryAsync(DateTime sinceUtc)
        => (await QueryAsync<FleetSummary>(@"
            SELECT COUNT(*) AS Trips,
                   ISNULL(SUM(DistanceTraveled), 0) AS DistanceKm,
                   ISNULL(SUM(StopsCompleted), 0) AS StopsCompleted,
                   ISNULL(SUM(AlertsCount), 0) AS Alerts
            FROM TripStatusView
            WHERE StartedAt >= @SinceUtc",
            new { SinceUtc = sinceUtc })).Single();

    public Task<IEnumerable<SafetyAlertView>> GetAlertsAsync(int limit)
        => QueryAsync<SafetyAlertView>(
            $"{SelectAlerts} ORDER BY OccurredAt DESC OFFSET 0 ROWS FETCH NEXT @Limit ROWS ONLY",
            new { Limit = Math.Clamp(limit, 1, 1000) });

    public Task<IEnumerable<SafetyAlertView>> GetAlertsAsync(Guid tripId)
        => QueryAsync<SafetyAlertView>(
            $"{SelectAlerts} WHERE TripId = @TripId ORDER BY OccurredAt DESC", new { TripId = tripId });

    private async Task<IEnumerable<T>> QueryAsync<T>(string sql, object? parameters = null)
    {
        await using var connection = new SqlConnection(connectionString);
        return await connection.QueryAsync<T>(sql, parameters);
    }
}
