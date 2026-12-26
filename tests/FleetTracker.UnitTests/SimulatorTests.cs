using FleetTracker.Domain.Aggregates;
using FleetTracker.Domain.ValueObjects;
using FleetTracker.Simulator;

namespace FleetTracker.UnitTests;

public class SimulatorTests
{
    public static readonly TheoryData<int> AllRounds = new(Enumerable.Range(0, Route.LoadAll().Count));

    [Theory, MemberData(nameof(AllRounds))]
    public void Every_round_follows_a_road_and_ends_where_it_began(int index)
    {
        var route = Route.LoadAll()[index];

        Assert.InRange(route.Length / 1000, 5, 50);
        Assert.Equal(0, route.Stops[0].Point);
        Assert.Equal(route.Points.Length - 1, route.Stops[^1].Point);
        Assert.Equal(route.Stops.OrderBy(s => s.Point), route.Stops);
        Assert.True(At(route.Points[0]).DistanceTo(At(route.Points[^1])) < 0.02);
        Assert.All(route.Points, p => Assert.InRange(p[2], 0, 130));
    }

    [Theory, MemberData(nameof(AllRounds))]
    public void A_drive_reaches_every_stop_without_driving_impossibly(int index)
    {
        var route = Route.LoadAll()[index];
        var drive = new Drive(route, new Random(index));
        var step = TimeSpan.FromSeconds(0.5);
        var stopsLeft = new Queue<RouteStop>(route.Stops);
        double time = 0, lastSpeed = 0, distance = 0;
        var last = new Location(drive.Latitude, drive.Longitude);

        while (!drive.IsFinished && time < 7200)
        {
            var harshBrake = drive.Advance(step);
            time += 0.5;

            var here = new Location(drive.Latitude, drive.Longitude);
            distance += last.DistanceTo(here);
            var acceleration = (drive.SpeedKmh - lastSpeed) / 3.6 / 0.5;
            Assert.InRange(acceleration, -10, 1.51);        // 10 m/s² is about the limit of a dry road
            Assert.InRange(drive.SpeedKmh, 0, 150);
            Assert.InRange(harshBrake ?? 0.6, 0.6, 0.95);

            if (drive.SpeedKmh == 0 && stopsLeft.Count > 0
                && here.DistanceTo(At(route.Points[stopsLeft.Peek().Point])) < 0.001)
                stopsLeft.Dequeue();
            (last, lastSpeed) = (here, drive.SpeedKmh);
        }

        Assert.True(drive.IsFinished);
        Assert.Empty(stopsLeft);
        Assert.InRange(distance, route.Length / 1000 * 0.99, route.Length / 1000 * 1.01);
        Assert.InRange(distance / (time / 3600), 12, 60);   // average km/h, waiting included
    }

    [Theory, MemberData(nameof(AllRounds))]
    public async Task A_simulated_trip_completes_every_stop_by_the_rules_of_a_real_one(int index)
    {
        var fleet = new RecordingFleet();
        var vehicle = new SimulatedVehicle("SK-1", "Van", "Driver", [Route.LoadAll()[index]], new Random(index));
        await vehicle.RegisterAsync(fleet);

        for (var i = 0; i < 3600 && fleet.Ended.Count == 0; i++)
            await vehicle.TickAsync(fleet, TimeSpan.FromSeconds(4));

        var trip = Assert.Single(fleet.Ended);
        Assert.Equal(trip.Stops.Count, trip.StopsCompleted);
    }

    [Fact]
    public async Task A_vehicle_starts_a_new_trip_when_someone_else_ended_its_trip()
    {
        var fleet = new RecordingFleet();
        var vehicle = new SimulatedVehicle("SK-1", "Van", "Driver", [Route.LoadAll()[0]], new Random(1));
        await vehicle.RegisterAsync(fleet);
        await vehicle.TickAsync(fleet, TimeSpan.FromSeconds(2));
        Assert.Equal(1, fleet.Started);

        fleet.RejectUpdates = true;
        await vehicle.TickAsync(fleet, TimeSpan.FromSeconds(2));
        fleet.RejectUpdates = false;
        await vehicle.TickAsync(fleet, TimeSpan.FromSeconds(2));
        Assert.Equal(1, fleet.Started);     // takes a break first

        await vehicle.TickAsync(fleet, TimeSpan.FromSeconds(120));
        Assert.Equal(2, fleet.Started);
    }

    [Fact]
    public void Every_vehicle_of_a_fleet_has_its_own_plate()
    {
        var plates = FleetSimulation.CreateFleet(200, new Random(1)).Select(v => v.LicensePlate).ToList();
        Assert.Equal(200, plates.Distinct().Count());
    }

    private static Location At(double[] point) => new(point[0], point[1]);

    /// <summary>Keeps the trips in memory, as real aggregates.</summary>
    private class RecordingFleet : IFleetClient
    {
        private Trip _trip = null!;

        public int Started { get; private set; }
        public List<Trip> Ended { get; } = [];
        public bool RejectUpdates { get; set; }

        public Task<Guid> RegisterVehicleAsync(string licensePlate, string model) => Task.FromResult(Guid.NewGuid());

        public Task<Guid> StartTripAsync(Guid vehicleId, string vehicleName, string driverName, Route route)
        {
            Started++;
            _trip = Trip.Start(Guid.NewGuid(), vehicleId, vehicleName, driverName, route.Stops.Select((s, i) =>
                new Domain.Events.PlannedStop(Guid.NewGuid(), i + 1, s.Name, s.Address,
                    route.Points[s.Point][0], route.Points[s.Point][1])).ToList(), DateTimeOffset.UtcNow);
            return Task.FromResult(_trip.Id);
        }

        public Task SendLocationAsync(
            Guid tripId, Guid vehicleId, double latitude, double longitude, double speed, double heading)
        {
            if (RejectUpdates) throw new RequestRejectedException("This trip has already ended.");
            _trip.RecordLocation(vehicleId, new Location(latitude, longitude), speed, heading, DateTimeOffset.UtcNow);
            return Task.CompletedTask;
        }

        public Task ReportHarshBrakeAsync(
            Guid tripId, Guid vehicleId, double latitude, double longitude, double decelerationG)
        {
            _trip.ReportHarshBrake(vehicleId, new Location(latitude, longitude), decelerationG, DateTimeOffset.UtcNow);
            return Task.CompletedTask;
        }

        public Task EndTripAsync(Guid tripId)
        {
            _trip.End(DateTimeOffset.UtcNow);
            Ended.Add(_trip);
            return Task.CompletedTask;
        }
    }
}
