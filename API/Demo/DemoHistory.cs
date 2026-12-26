using FleetTracker.Application.Abstractions;
using FleetTracker.Domain.Aggregates;
using FleetTracker.Domain.Events;
using FleetTracker.Domain.ValueObjects;
using FleetTracker.Simulator;
using Route = FleetTracker.Simulator.Route;     // not the one of ASP.NET Core

namespace FleetTracker.API.Demo;

/// <summary>
/// Drives the fleet through the past hour as fast as possible, so a demo begins with finished
/// trips to replay and vehicles already on their way.
/// </summary>
public static class DemoHistory
{
    private static readonly TimeSpan UpdateInterval = TimeSpan.FromSeconds(4);

    public static async Task RecordAsync(
        IServiceProvider services, IReadOnlyList<SimulatedVehicle> vehicles, DateTimeOffset until)
        => await Parallel.ForEachAsync(vehicles.Index(), async (item, _) =>
        {
            var (index, vehicle) = item;
            var start = until.AddMinutes(-60 - 2 * index);      // they don't all leave at once

            await using var scope = services.CreateAsyncScope();
            var recorder = new Recorder(scope.ServiceProvider.GetRequiredService<IEventStore>()) { Now = start };

            await vehicle.RegisterAsync(recorder);
            for (; recorder.Now <= until; recorder.Now += UpdateInterval)
                await vehicle.TickAsync(recorder, UpdateInterval);

            await recorder.SaveAsync();     // the trip it is on now
        });

    /// <summary>
    /// Records on the aggregates themselves, at the time it is given instead of the current one.
    /// The rules are the same as for real updates, but a trip is saved once instead of after every update.
    /// </summary>
    private class Recorder(IEventStore eventStore) : IFleetClient
    {
        private Vehicle _vehicle = null!;
        private Trip? _trip;

        public DateTimeOffset Now { get; set; }

        public Task<Guid> RegisterVehicleAsync(string licensePlate, string model)
        {
            _vehicle = Vehicle.Register(Guid.NewGuid(), licensePlate, model);
            return Task.FromResult(_vehicle.Id);
        }

        public Task<Guid> StartTripAsync(Guid vehicleId, string vehicleName, string driverName, Route route)
        {
            var stops = route.Stops.Select((s, i) => new PlannedStop(
                Guid.NewGuid(), i + 1, s.Name, s.Address, route.Points[s.Point][0], route.Points[s.Point][1])).ToList();

            _trip = Trip.Start(Guid.NewGuid(), vehicleId, vehicleName, driverName, stops, Now);
            _vehicle.AssignTrip(_trip.Id);
            return Task.FromResult(_trip.Id);
        }

        public Task SendLocationAsync(
            Guid tripId, Guid vehicleId, double latitude, double longitude, double speed, double heading)
        {
            _trip!.RecordLocation(vehicleId, new Location(latitude, longitude), speed, heading, Now);
            return Task.CompletedTask;
        }

        public Task ReportHarshBrakeAsync(
            Guid tripId, Guid vehicleId, double latitude, double longitude, double decelerationG)
        {
            _trip!.ReportHarshBrake(vehicleId, new Location(latitude, longitude), decelerationG, Now);
            return Task.CompletedTask;
        }

        public async Task EndTripAsync(Guid tripId)
        {
            _trip!.End(Now);
            _vehicle.ReleaseTrip(tripId);
            await SaveAsync();
            _trip = null;
        }

        public Task SaveAsync() => _trip is null
            ? eventStore.SaveAsync(_vehicle)
            : eventStore.SaveAsync(_vehicle, _trip);
    }
}
