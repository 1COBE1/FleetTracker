using FleetTracker.API.Handlers;
using FleetTracker.API.Hubs;
using FleetTracker.API.Json;
using FleetTracker.Application.Abstractions;
using FleetTracker.Application.Services;
using FleetTracker.Infrastructure.EventStore;
using FleetTracker.Infrastructure.ReadModels;
using MediatR;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("FleetDb")!;

// Write side: event store and the read models it keeps up to date
builder.Services.AddSingleton<ReadModelProjector>();
builder.Services.AddSingleton(sp => new ReadModelRebuilder(connectionString, sp.GetRequiredService<ReadModelProjector>()));
builder.Services.AddScoped<IEventStore>(sp => new SqlEventStore(
    connectionString, sp.GetRequiredService<ReadModelProjector>(), sp.GetRequiredService<IPublisher>()));

// Read side
builder.Services.AddSingleton<IFleetQueries>(new SqlFleetQueries(connectionString));

// Services
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<VehicleService>();
builder.Services.AddScoped<TripService>();
builder.Services.AddScoped<LocationService>();

// MediatR: tells SignalRHandler about saved events
builder.Services.AddMediatR(cfg => cfg.RegisterServicesFromAssemblyContaining<Program>());

// SignalR
builder.Services.AddSignalR()
    .AddJsonProtocol(options => options.PayloadSerializerOptions.Converters.Add(new UtcDateTimeConverter()));

// Controllers
builder.Services.AddControllers()
    .AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(new UtcDateTimeConverter()));

// Errors: domain exceptions -> 404/409 ProblemDetails, everything else -> 500
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();

// CORS
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
        policy.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod());
});

var app = builder.Build();

// dotnet run --project API -- rebuild-read-models
if (args.Contains("rebuild-read-models"))
{
    var replayed = await app.Services.GetRequiredService<ReadModelRebuilder>().RebuildAsync();
    Console.WriteLine($"Read models rebuilt from {replayed} events.");
    return;
}

app.UseExceptionHandler();
app.UseCors();
app.MapControllers();
app.MapHub<FleetHub>("/fleetHub");

app.Run();
