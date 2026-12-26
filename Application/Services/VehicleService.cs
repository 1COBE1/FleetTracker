using FleetTracker.Application.Abstractions;
using FleetTracker.Domain.Aggregates;

namespace FleetTracker.Application.Services;

public class VehicleService(IEventStore eventStore)
{
    public async Task<Guid> RegisterVehicleAsync(string licensePlate, string model)
    {
        var vehicleId = Guid.NewGuid();
        await eventStore.SaveAsync(Vehicle.Register(vehicleId, licensePlate, model));
        return vehicleId;
    }
}
