using System.Net;
using System.Net.Http.Json;
using FleetTracker.Application.DTOs;
using FleetTracker.Domain.Events;
using FleetTracker.Driving;

namespace FleetTracker.IntegrationTests;

/// <summary>The driving part of the app against the real API, with a connection that comes and goes.</summary>
[Collection(FleetApiCollection.Name)]
public sealed class DriverTests(FleetApi api) : IDisposable
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"drive-{Guid.NewGuid():N}.db");
    private readonly Connection _connection = new();
    private readonly FakeGps _gps = new();

    [Fact]
    public async Task Positions_arrive_while_there_is_a_connection()
    {
        var tracker = await StartAppAsync();
        var trip = await BeginTripAsync(tracker);

        Drive(41.98, 41.99, 42.00);

        await UntilAsync(() => tracker.Unsent == 0);
        Assert.Equal(1, (await api.GetTripAsync(trip.TripId)).StopsCompleted);
        Assert.Equal((await api.GetTripAsync(trip.TripId)).DistanceTraveled, tracker.Current!.DistanceKm, precision: 6);
    }

    [Fact]
    public async Task Everything_driven_offline_arrives_later_with_the_right_times()
    {
        var tracker = await StartAppAsync();
        var trip = await BeginTripAsync(tracker);
        _connection.State = ConnectionState.Down;

        Drive(Enumerable.Range(0, 250).Select(i => 41.98 + i * 0.0003).ToArray());      // more than two batches, past both stops
        await UntilAsync(() => tracker.IsOffline);

        // The phone can do without the server
        Assert.Equal(250, tracker.Unsent);
        Assert.Null(tracker.Current!.NextStop);
        Assert.Equal(0, (await api.GetTripAsync(trip.TripId)).DistanceTraveled);

        _connection.State = ConnectionState.Up;
        tracker.OnNetworkAvailable();
        await UntilAsync(() => tracker.Unsent == 0 && !tracker.IsOffline);

        var view = await api.GetTripAsync(trip.TripId);
        Assert.Equal(2, view.StopsCompleted);
        Assert.Equal(tracker.Current!.DistanceKm, view.DistanceTraveled, precision: 6);
        Assert.Equal(_gps.Fixes.Select(f => f.MeasuredAt), (await GetReplayAsync(trip.TripId))
            .Events.Where(e => e.EventType == nameof(LocationUpdated)).Select(e => e.Timestamp));
    }

    [Fact]
    public async Task Nothing_is_recorded_twice_when_the_answer_gets_lost()
    {
        var tracker = await StartAppAsync();
        var trip = await BeginTripAsync(tracker);
        _connection.State = ConnectionState.LosesAnswers;

        Drive(41.90, 41.91, 41.92);
        await UntilAsync(() => tracker.IsOffline);
        _connection.State = ConnectionState.Up;
        Drive(41.93);
        tracker.OnNetworkAvailable();
        await UntilAsync(() => tracker.Unsent == 0);

        Assert.Equal(4, (await GetReplayAsync(trip.TripId)).Events.Count(e => e.EventType == nameof(LocationUpdated)));
        Assert.Equal(3.336, (await api.GetTripAsync(trip.TripId)).DistanceTraveled, precision: 3);
    }

    [Fact]
    public async Task Sending_goes_on_after_an_unexpected_error()
    {
        var tracker = await StartAppAsync();
        await BeginTripAsync(tracker);
        _connection.State = ConnectionState.FailsStrangely;

        Drive(41.90);
        await UntilAsync(() => tracker.IsOffline);
        _connection.State = ConnectionState.Up;
        tracker.OnNetworkAvailable();

        await UntilAsync(() => tracker.Unsent == 0);
    }

    [Fact]
    public async Task A_trip_goes_on_after_the_app_was_closed()
    {
        _connection.State = ConnectionState.Down;
        var before = await StartAppAsync();
        var trip = await BeginTripAsync(before);
        Drive(41.98, 41.99, 42.00);
        _gps.Unplug();

        var after = await StartAppAsync();

        Assert.True(_gps.IsOn);
        Assert.Equal(3, after.Unsent);
        Assert.Equal((trip.TripId, "Customer"), (after.Current!.Details.TripId, after.Current.NextStop!.Name));
        Assert.Equal(before.Current!.DistanceKm, after.Current.DistanceKm, precision: 9);

        _connection.State = ConnectionState.Up;
        after.OnNetworkAvailable();
        Drive(42.01);
        await UntilAsync(() => after.Unsent == 0);
        Assert.Equal(after.Current.DistanceKm, (await api.GetTripAsync(trip.TripId)).DistanceTraveled, precision: 6);
    }

    [Fact]
    public async Task A_trip_can_end_offline()
    {
        var tracker = await StartAppAsync();
        var trip = await BeginTripAsync(tracker);
        _connection.State = ConnectionState.Down;
        Drive(41.98, 41.99, 42.00);

        Assert.False(await tracker.EndAsync());
        Assert.Null(tracker.Current);
        Assert.False(_gps.IsOn);
        Assert.True(tracker.IsEnding(trip.TripId));
        var endedAt = DateTimeOffset.UtcNow;
        Assert.Equal("InProgress", (await api.GetTripAsync(trip.TripId)).Status);

        await Task.Delay(1000);
        _connection.State = ConnectionState.Up;
        tracker.OnNetworkAvailable();
        await UntilAsync(() => !tracker.IsEnding(trip.TripId));

        var view = await api.GetTripAsync(trip.TripId);
        Assert.Equal(("Completed", 1), (view.Status, view.StopsCompleted));
        Assert.InRange(view.EndedAt!.Value, endedAt.UtcDateTime.AddSeconds(-0.9), endedAt.UtcDateTime.AddSeconds(0.1));
        Assert.Equal(HttpStatusCode.OK, (await api.PostStartAsync(trip.VehicleId)).StatusCode);
    }

    [Fact]
    public async Task The_phone_stops_when_someone_else_ends_the_trip()
    {
        var tracker = await StartAppAsync();
        var trip = await BeginTripAsync(tracker);
        var wasTold = false;
        tracker.EndedElsewhere += () => wasTold = true;

        await api.PostEndAsync(trip.TripId);
        Drive(41.98);

        await UntilAsync(() => wasTold);
        Assert.Null(tracker.Current);
        Assert.False(_gps.IsOn);
        Assert.Equal(0, tracker.Unsent);
    }

    [Fact]
    public async Task Nothing_is_recorded_while_paused()
    {
        var tracker = await StartAppAsync();
        var trip = await BeginTripAsync(tracker);
        Drive(41.98);

        tracker.Pause();
        Drive(41.99);
        Assert.Equal([41.98, 41.98], tracker.Current!.Route.Select(p => p.Latitude));
        await UntilAsync(() => tracker.Unsent == 0);
        Assert.Equal(0, (await api.GetTripAsync(trip.TripId)).CurrentSpeed);     // it isn't seen driving on

        await tracker.ContinueAsync();
        Drive(42.00);
        Assert.Equal(3, tracker.Current!.Route.Count);
    }

    [Fact]
    public async Task A_trip_does_not_begin_without_permission_for_the_gps()
    {
        var tracker = await StartAppAsync();
        _gps.IsAllowed = false;

        Assert.False(await tracker.BeginAsync(await StartTripAsync()));
        Assert.Null(tracker.Current);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(501)]
    public async Task Batches_have_a_size_limit(int count)
    {
        var trip = await StartTripAsync();
        var location = new { Latitude = 41.9, Longitude = 21.4, Speed = 50, Heading = 0, MeasuredAt = DateTimeOffset.UtcNow };

        var response = await api.CreateClient().PostAsJsonAsync("/api/location/batch",
            new { trip.TripId, trip.VehicleId, Locations = Enumerable.Repeat(location, count) });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        foreach (var file in Directory.GetFiles(Path.GetTempPath(), Path.GetFileName(_file) + "*")) File.Delete(file);
    }

    // ---- The phone -----------------------------------------------------------

    private async Task<DriveTracker> StartAppAsync()
    {
        var store = new DriveStore(_file);
        var tracker = new DriveTracker(store, new DriveSender(api.CreateDefaultClient(_connection), store), _gps, TimeProvider.System);
        await tracker.RestoreAsync();
        return tracker;
    }

    private async Task<DriveDetails> StartTripAsync()
    {
        var vehicleId = await api.RegisterVehicleAsync();
        var tripId = await api.StartTripAsync(vehicleId);
        var stops = (await GetReplayAsync(tripId)).PlannedStops
            .Select(s => new PlannedStop(s.StopId, s.SequenceNumber, s.Name, s.Address, s.Latitude, s.Longitude)).ToList();

        // The trip began a while ago, so what the GPS measures below is in the past
        var startedAt = DateTimeOffset.UtcNow.AddHours(-2);
        await api.ExecuteAsync("""
            UPDATE Events SET EventData = JSON_MODIFY(EventData, '$.StartedAt', @StartedAt)
            WHERE StreamId = @StreamId AND EventType = 'TripStarted'
            """, new { StartedAt = startedAt.ToString("O"), StreamId = $"trip-{tripId}" });
        _gps.Now = startedAt;
        return new DriveDetails(tripId, vehicleId, "Test van", "Driver", startedAt, stops, [], 0);
    }

    private async Task<DriveDetails> BeginTripAsync(DriveTracker tracker)
    {
        var trip = await StartTripAsync();
        Assert.True(await tracker.BeginAsync(trip));
        return trip;
    }

    private void Drive(params double[] latitudes)
    {
        foreach (var latitude in latitudes) _gps.Measure(latitude);
    }

    private async Task<TripReplayDto> GetReplayAsync(Guid tripId)
        => (await api.CreateClient().GetFromJsonAsync<TripReplayDto>($"/api/trips/{tripId}/replay"))!;

    private static async Task UntilAsync(Func<bool> condition)
    {
        for (var i = 0; i < 400 && !condition(); i++) await Task.Delay(25);
        Assert.True(condition(), "This took longer than ten seconds.");
    }

    private class FakeGps : IGps
    {
        public event Action<GpsFix>? FixReceived;

        public bool IsAllowed { get; set; } = true;
        public bool IsOn { get; private set; }
        public DateTimeOffset Now { get; set; }
        public List<GpsFix> Fixes { get; } = [];

        public Task<bool> StartAsync(string vehicleName) => Task.FromResult(IsOn = IsAllowed);

        public void Stop() => IsOn = false;

        public void Unplug()
        {
            FixReceived = null;
            IsOn = false;
        }

        public void Measure(double latitude)
        {
            Now = DateTimeOffset.FromUnixTimeMilliseconds(Now.AddSeconds(18).ToUnixTimeMilliseconds());
            var fix = new GpsFix(Now.AddMilliseconds(1), latitude, 21.40, AccuracyMeters: 5, SpeedKmh: 50, Heading: 0);
            Fixes.Add(fix);
            FixReceived?.Invoke(fix);
        }
    }

    private enum ConnectionState { Up, Down, LosesAnswers, FailsStrangely }

    private class Connection : DelegatingHandler
    {
        public ConnectionState State { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            if (State == ConnectionState.Down) throw new HttpRequestException("No network");
            if (State == ConnectionState.FailsStrangely) throw new WebException("Socket closed");     // like Android
            var response = await base.SendAsync(request, token);
            return State == ConnectionState.LosesAnswers ? throw new HttpRequestException("Connection lost") : response;
        }
    }
}
