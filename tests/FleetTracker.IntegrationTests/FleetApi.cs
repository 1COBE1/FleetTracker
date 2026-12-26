using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Dapper;
using FleetTracker.Application.Abstractions;
using FleetTracker.Application.ReadModels;
using FleetTracker.Domain.Aggregates;
using FleetTracker.Infrastructure.ReadModels;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FleetTracker.IntegrationTests;

/// <summary>
/// The real API on a new, empty database that is dropped afterwards. Uses LocalDB unless
/// FLEET_TEST_SERVER holds a connection string for another SQL Server.
/// </summary>
public class FleetApi : WebApplicationFactory<Program>, IAsyncLifetime
{
    private static readonly string SqlServer = Environment.GetEnvironmentVariable("FLEET_TEST_SERVER")
        ?? @"Server=(localdb)\MSSQLLocalDB;Trusted_Connection=True;TrustServerCertificate=True";

    private readonly string _database = $"FleetTrackerTests_{Guid.NewGuid():N}";

    public string ConnectionString
        => new SqlConnectionStringBuilder(SqlServer) { InitialCatalog = _database }.ConnectionString;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
        => builder.UseSetting("ConnectionStrings:FleetDb", ConnectionString);

    async Task IAsyncLifetime.InitializeAsync()
    {
        await using (var server = new SqlConnection(SqlServer))
            await server.ExecuteAsync($"CREATE DATABASE {_database}");

        await using var database = new SqlConnection(ConnectionString);
        var script = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "schema.sql"));
        foreach (var batch in Regex.Split(script, @"^GO\s*$", RegexOptions.Multiline).Where(b => b.Trim() != ""))
            await database.ExecuteAsync(batch);

        // Never let a test run write to a real database
        var configured = Services.GetRequiredService<IConfiguration>().GetConnectionString("FleetDb");
        if (configured != ConnectionString)
            throw new InvalidOperationException("The API is not using the test database.");
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        await DisposeAsync();
        SqlConnection.ClearAllPools();

        await using var server = new SqlConnection(SqlServer);
        await server.ExecuteAsync(
            $"ALTER DATABASE {_database} SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE {_database}");
    }

    // ---- What most tests need ------------------------------------------------

    public static readonly object[] Stops =
    [
        new { Name = "Depot", Address = "Skopje", Latitude = 42.00, Longitude = 21.40 },
        new { Name = "Customer", Address = "Skopje", Latitude = 42.05, Longitude = 21.40 }
    ];

    public async Task<Guid> RegisterVehicleAsync()
    {
        var response = await CreateClient().PostAsJsonAsync("/api/vehicles/register",
            new { LicensePlate = $"T-{Guid.NewGuid():N}"[..10], Model = "Van" });
        return (await response.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<VehicleCreated>())!.VehicleId;
    }

    public Task<HttpResponseMessage> PostStartAsync(Guid vehicleId)
        => CreateClient().PostAsJsonAsync("/api/trips/start",
            new { VehicleId = vehicleId, VehicleName = "Test van", DriverName = "Driver", Stops });

    public async Task<Guid> StartTripAsync(Guid vehicleId)
        => (await (await PostStartAsync(vehicleId)).EnsureSuccessStatusCode()
            .Content.ReadFromJsonAsync<TripCreated>())!.TripId;

    public Task<HttpResponseMessage> PostLocationAsync(Guid tripId, Guid vehicleId, double latitude, double speed = 50)
        => CreateClient().PostAsJsonAsync("/api/location/update",
            new { TripId = tripId, VehicleId = vehicleId, Latitude = latitude, Longitude = 21.40, Speed = speed, Heading = 0 });

    public Task<HttpResponseMessage> PostHarshBrakeAsync(Guid tripId, Guid vehicleId)
        => CreateClient().PostAsJsonAsync("/api/location/harsh-brake",
            new { TripId = tripId, VehicleId = vehicleId, Latitude = 41.95, Longitude = 21.40, DecelerationG = 0.8 });

    public Task<HttpResponseMessage> PostEndAsync(Guid tripId)
        => CreateClient().PostAsync($"/api/trips/{tripId}/end", null);

    public async Task<TripView> GetTripAsync(Guid tripId)
        => (await CreateClient().GetFromJsonAsync<TripView>($"/api/trips/{tripId}"))!;

    public async Task<T> WithEventStoreAsync<T>(Func<IEventStore, Task<T>> use)
    {
        await using var scope = Services.CreateAsyncScope();
        return await use(scope.ServiceProvider.GetRequiredService<IEventStore>());
    }

    public async Task<Trip> LoadTripAsync(Guid tripId)
        => (await WithEventStoreAsync(store => store.LoadAsync<Trip>(Trip.StreamIdOf(tripId))))!;

    public Task<int> RebuildAsync() => Services.GetRequiredService<ReadModelRebuilder>().RebuildAsync();

    /// <summary>Every row of every read model, as text, so two moments can be compared.</summary>
    public async Task<string> DumpReadModelsAsync()
    {
        await using var connection = new SqlConnection(ConnectionString);
        var dump = "";
        foreach (var table in new[] { "LiveMapView", "TripStatusView", "TripStopsView", "SafetyAlertsView" })
            dump += table + string.Concat(await connection.QueryAsync<string>(
                $"SELECT * FROM {table} ORDER BY 1 FOR JSON PATH, INCLUDE_NULL_VALUES")) + "\n";
        return dump;
    }

    public async Task ExecuteAsync(string sql, object? parameters = null)
    {
        await using var connection = new SqlConnection(ConnectionString);
        await connection.ExecuteAsync(sql, parameters);
    }

    public async Task<T> ScalarAsync<T>(string sql, object? parameters = null)
    {
        await using var connection = new SqlConnection(ConnectionString);
        return (await connection.ExecuteScalarAsync<T>(sql, parameters))!;
    }

    private record VehicleCreated(Guid VehicleId);
    private record TripCreated(Guid TripId);
}

/// <summary>Shares one API and database, and runs the classes one after another.</summary>
[CollectionDefinition(Name)]
public class FleetApiCollection : ICollectionFixture<FleetApi>
{
    public const string Name = "Fleet API";
}
