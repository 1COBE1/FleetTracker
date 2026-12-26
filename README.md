# FleetTracker

[![CI](https://github.com/1COBE1/FleetTracker/actions/workflows/ci.yml/badge.svg)](https://github.com/1COBE1/FleetTracker/actions/workflows/ci.yml)

Live fleet tracking with trip replay, built with event sourcing.

Vehicles send location updates to an ASP.NET Core API. Every update is stored as an event, projected into read models, and pushed to a .NET MAUI app over SignalR. Because the events are kept, any trip can be played back later, second by second.

![Trip replay](docs/images/trip-replay.jpg)

| Live fleet map | Trip details |
|---|---|
| ![Live fleet map](docs/images/fleet-map.jpg) | ![Trip details](docs/images/trip-details.jpg) |

## Features

- **Live map** of every vehicle, updated over SignalR without polling
- **Trips with planned stops**: arrival is detected by distance, and the ETA to the next stop is recalculated on every update
- **Safety alerts**: harsh braking shows up on the open trip straight away
- **Trip replay** from the event stream, with play, pause, seek and 1× to 20× speed
- **Trip rules**: one active trip per vehicle, and no updates once a trip has ended
- **Built-in simulator** that drives a trip along its stops, so no GPS hardware is needed

## How it works

```mermaid
flowchart LR
    App["MAUI app"] -- "command" --> S["API and services"]
    S -- "load, decide" --> A["Trip and Vehicle<br/>aggregates"]
    A -- "new events" --> ES
    subgraph TX["One SQL transaction"]
        ES[("Event store")] -- "ReadModelProjector" --> Views[("Read models")]
    end
    ES -- "after commit" --> SR["SignalRHandler"]
    SR -- "live push" --> App
    Views -- "queries" --> App
    ES -- "trip replay" --> App
```

1. **Load.** A request such as "location update" loads the `Trip` by replaying its events.
2. **Decide.** The `Trip` checks its rules and raises events: the new location, a stop reached, a new ETA.
3. **Save.** The events and the read models they change are saved in one transaction, so they always agree.
4. **Tell.** After the commit, SignalR pushes the change to every connected app.

Screens query the read models. Replay reads the trip's events directly.

### Design decisions

- **Version checks instead of locks.** Each event takes the next version number in its stream, and a unique constraint allows each number once. If two requests load the same trip, the second save fails, reloads and decides again.
- **One trip per vehicle, even under load.** Starting a trip adds an event to both the vehicle's stream and the trip's, or to neither. Of several requests at the same moment, exactly one succeeds.
- **Read models are disposable.** Everything in them comes from events, so they can be thrown away and rebuilt.
- **Old events stay readable.** Events are never edited. When their format changes, `EventUpgrader` fills in what older ones lack while they are read.

| Project | Contents |
|---|---|
| `FleetTracker.Domain` | `Trip` and `Vehicle` aggregates, events, rules. No dependencies |
| `Application` | Services that load, change and save aggregates; read model types; interfaces |
| `Infrastructure` | SQL event store, read model projector, rebuild and queries |
| `API` | Controllers, SignalR hub, error handling |
| `MAUI` | The app: MVVM view models, pages, Leaflet maps |
| `tests` | Unit tests for the rules, integration tests for the API on a real SQL Server |
| `database` | SQL schema |

**Built with** .NET 10, ASP.NET Core, SignalR, MediatR, Dapper, SQL Server, .NET MAUI, CommunityToolkit.Mvvm, Leaflet with OpenStreetMap, and xUnit.

## Run it

You need Windows with:

- the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and the MAUI workload (`dotnet workload install maui`)
- SQL Server LocalDB (included with Visual Studio) and `sqlcmd`

Run these from the repository root.

**1. Create the database**

```powershell
sqlcmd -S "(localdb)\MSSQLLocalDB" -Q "CREATE DATABASE FleetTrackerDB"
sqlcmd -S "(localdb)\MSSQLLocalDB" -d FleetTrackerDB -i database\schema.sql
```

**2. Start the API** (it listens on `http://localhost:5108`)

```powershell
dotnet run --project API
```

**3. Start the app** in a second terminal

```powershell
dotnet run --project MAUI -f net10.0-windows10.0.19041.0
```

To use another SQL Server, set the `ConnectionStrings__FleetDb` environment variable before starting the API.

### Try it out

1. Open the menu (☰), choose **Vehicles** and register one.
2. Choose **Fleet** in the menu, then the **Start** tab. Pick the vehicle, enter a driver and add at least two stops on the map.
3. Open **Simulator** from the menu, pick the trip, press **Load Stops**, then **Start**.
4. Go back to **Fleet** and watch the vehicle move on the map.
5. When it arrives, open the trip in the **Trips** tab and press **End Trip**. Then press **Replay** in the **History** tab.

You can also call the API directly with the requests in [`API/API.http`](API/API.http).

## Tests

```powershell
dotnet test tests/FleetTracker.UnitTests
dotnet test tests/FleetTracker.IntegrationTests
```

The integration tests run the real API on a new LocalDB database and drop it afterwards. To use another SQL Server, set `FLEET_TEST_SERVER` to its connection string. GitHub Actions runs both, and builds the Windows app, on every pull request and every push to `master`.

## Rebuild the read models

After changing how a read model is calculated, stop the API and rebuild from the events:

```powershell
dotnet run --project API -- rebuild-read-models
```

It runs in one transaction, so if anything fails the current read models stay as they are.

## Known limits

- A trip is loaded from all of its events on every update. That took about 50 ms after 10,000 updates and 135 ms after 30,000 on a desktop PC; snapshots would keep it constant.
- The API has no authentication.
- An open trip page shows new distance only when a stop is completed.
- The app is set up for Android, iOS and macOS too, but has only been tested on Windows.
