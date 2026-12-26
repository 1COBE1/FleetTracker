namespace FleetTracker.Simulator;

/// <summary>A vehicle that drives one round after another and reports where it is.</summary>
public class SimulatedVehicle(string licensePlate, string model, string driver, IReadOnlyList<Route> rounds, Random random)
{
    private Guid _vehicleId;
    private Guid? _tripId;
    private Drive? _drive;
    private int _round;
    private TimeSpan _breakLeft;

    public string LicensePlate => licensePlate;

    public async Task RegisterAsync(IFleetClient fleet)
        => _vehicleId = await fleet.RegisterVehicleAsync(licensePlate, model);

    /// <summary>Moves on by the given time, then sends one update.</summary>
    public async Task TickAsync(IFleetClient fleet, TimeSpan elapsed)
    {
        try
        {
            if (_tripId is null)
            {
                _breakLeft -= elapsed;
                if (_breakLeft > TimeSpan.Zero) return;

                var round = rounds[_round % rounds.Count];
                _tripId = await fleet.StartTripAsync(_vehicleId, licensePlate, driver, round);
                _drive = new Drive(round, random);
                _round++;
                elapsed = TimeSpan.Zero;
            }

            await DriveAsync(fleet, _tripId.Value, _drive!, elapsed);
        }
        catch (RequestRejectedException)
        {
            // Someone else ended this trip, or started one for this vehicle: try again later
            TakeBreak();
        }
    }

    public async Task EndTripAsync(IFleetClient fleet)
    {
        if (_tripId is { } tripId) await fleet.EndTripAsync(tripId);
        TakeBreak();
    }

    private async Task DriveAsync(IFleetClient fleet, Guid tripId, Drive drive, TimeSpan elapsed)
    {
        var harshBrake = drive.Advance(elapsed);

        await fleet.SendLocationAsync(
            tripId, _vehicleId, drive.Latitude, drive.Longitude, Math.Round(drive.SpeedKmh, 1), Math.Round(drive.Heading));

        if (harshBrake is { } g)
            await fleet.ReportHarshBrakeAsync(tripId, _vehicleId, drive.Latitude, drive.Longitude, Math.Round(g, 2));

        if (drive.IsFinished) await EndTripAsync(fleet);
    }

    private void TakeBreak()
    {
        _tripId = null;
        _breakLeft = TimeSpan.FromSeconds(30 + random.Next(60));
    }
}
