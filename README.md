# FleetTracker

Live fleet tracking with trip replay, built on an event store.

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
    App["MAUI app"] -- "HTTP: commands and queries" --> API["ASP.NET Core API"]
    API -- append --> ES[("Event store<br/>Events table")]
    ES -- "EventPersisted (MediatR)" --> RM["ReadModelHandler"]
    ES -- "EventPersisted (MediatR)" --> SR["SignalRHandler"]
    RM -- update --> Views[("Read models<br/>LiveMapView, TripStatusView...")]
    Views -- query --> API
    SR -- "live push" --> App
    ES -- "read stream" --> Replay["Trip replay"]
    Replay --> App
```

1. A command such as "location update" is checked against the trip rules, then appended to the trip's stream as an event.
2. Once the event is saved, two handlers react: one updates the SQL read models, the other pushes the change to connected apps.
3. Screens query the read models. Replay skips them and reads the trip's events directly.

| Project | Contents |
|---|---|
| `FleetTracker.Domain` | Events, the `Location` value object (distance between coordinates), domain exceptions |
| `Application` | Read model projection and DTOs |
| `Infrastructure` | SQL event store and Dapper repositories |
| `API` | Controllers, services, SignalR hub |
| `MAUI` | The app: MVVM view models, pages, Leaflet maps |
| `database` | SQL schema |

**Built with** .NET 10, ASP.NET Core, SignalR, MediatR, Dapper, SQL Server, .NET MAUI, CommunityToolkit.Mvvm and Leaflet with OpenStreetMap.

## Run it

You need Windows with:

- the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and the MAUI workload (`dotnet workload install maui-windows`)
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

## Known limits

- Read models are updated in the same request as the event, and can't yet be rebuilt from the event store.
- The trip rules are checked against the read models, so two requests at exactly the same moment could both pass.
- The API has no authentication.
- There are no automated tests in the repository yet.
- The app is set up for Android, iOS and macOS too, but has only been tested on Windows.
