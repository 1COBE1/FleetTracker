# FleetTracker

[![CI](https://github.com/1COBE1/FleetTracker/actions/workflows/ci.yml/badge.svg)](https://github.com/1COBE1/FleetTracker/actions/workflows/ci.yml)

Live fleet tracking with trip replay, built with event sourcing.

![The web dashboard: twelve vehicles driving through Skopje, one of them opened to follow its trip](docs/images/dashboard.gif)

Vehicles send location updates to an ASP.NET Core API. Every update is stored as an event, projected into read models, and pushed over SignalR to a web dashboard and a .NET MAUI app. A driver can use the same app on an Android phone to send its GPS position, with or without a connection. Because the events are kept, any trip can be played back later, second by second.

## See it live

With the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and SQL Server LocalDB (included with Visual Studio), one command is enough:

```powershell
dotnet run --project API -- demo
```

It opens the dashboard with twelve vehicles on real roads, already an hour into their day. Click one to follow it. The demo has its own database, `FleetTrackerDemo`, which starts fresh every time.

## The app

![Trip replay](docs/images/trip-replay.jpg)

| Live fleet map | Trip details |
|---|---|
| ![Live fleet map](docs/images/fleet-map.jpg) | ![Trip details](docs/images/trip-details.jpg) |

### Driving with a phone

| Offline, and still counting | Trip details |
|---|---|
| ![The driving screen without a connection: next stop, map, speed, and the number of positions saved on the phone](docs/images/drive-offline.png) | ![The trip on a phone, with the button to drive it](docs/images/drive-trip.png) |

## Features

- **Live map** of every vehicle, updated over SignalR without polling
- **Web dashboard** with every trip on a timeline: the stops it made, where it braked harshly, and when it reaches the next stop
- **Route of the open trip** colored by speed, next to its event stream as it comes in
- **One design for app and dashboard**, based on road signs, with the same map and pins, in day and night colors
- **Trips with planned stops**: arrival is detected by distance, and the ETA to the next stop is recalculated on every update
- **Safety alerts**: harsh braking shows up on the open trip straight away
- **Trip replay** from the event stream, with play, pause, seek and 1× to 20× speed
- **Trip rules**: one active trip per vehicle, and no updates once a trip has ended
- **Driving with an Android phone**: its GPS follows the trip, also while the screen is off. Without a connection everything is saved on the phone and sent later, with the times it really happened
- **Simulated fleet** that follows real roads, slows down for bends, waits at stops and sometimes brakes hard, so no GPS hardware is needed

## How it works

```mermaid
flowchart LR
    Fleet["Simulated fleet"] -- "location update" --> S["API and services"]
    Phone["Driver's phone<br/>GPS and SQLite"] -- "saved positions,<br/>in batches" --> S
    App["MAUI app and<br/>web dashboard"] -- "command" --> S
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
4. **Tell.** After the commit, SignalR pushes the change to every open app and dashboard.

Screens query the read models. Replay reads the trip's events directly.

### Design decisions

- **Version checks instead of locks.** Each event takes the next version number in its stream, and a unique constraint allows each number once. If two requests load the same trip, the second save fails, reloads and decides again.
- **One trip per vehicle, even under load.** Starting a trip adds an event to both the vehicle's stream and the trip's, or to neither. Of several requests at the same moment, exactly one succeeds.
- **Read models are disposable.** Everything in them comes from events, so they can be thrown away and rebuilt.
- **Old events stay readable.** Events are never edited. When their format changes, `EventUpgrader` fills in what older ones lack while they are read.

- **The phone saves first and sends second.** Every position goes into SQLite before anything tries to send it, so a tunnel, a closed app or an empty battery loses nothing that was measured. If an answer gets lost, the phone sends the batch again and the `Trip` skips what it already has.
- **The phone runs the same rules.** `Trip` has no dependencies, so the app replays the drive through the same class as the server. Stops, distance and arrival times work offline, and both sides get the same result.

| Project | Contents |
|---|---|
| `FleetTracker.Domain` | `Trip` and `Vehicle` aggregates, events, rules. No dependencies |
| `Application` | Services that load, change and save aggregates; read model types; interfaces |
| `Infrastructure` | SQL event store, read model projector, rebuild and queries |
| `API` | Controllers, SignalR hub, error handling, demo mode, and the web dashboard in `wwwroot` (HTML, CSS and JavaScript modules, no build step) |
| `Driving` | The driver's side of the app without the user interface: filtering GPS positions, saving them in SQLite, sending them |
| `Simulator` | Vehicles that drive real routes and report to the API; also a load test |
| `MAUI` | The app: MVVM view models, pages, and the dashboard's map in a `HybridWebView` |
| `tests` | Unit tests for the rules, integration tests for the API on a real SQL Server |
| `database` | SQL schema, applied by the API when it starts in development |
| `tools` | Script that fetched the simulator's routes |

**Built with** .NET 10, ASP.NET Core, SignalR, MediatR, Dapper, SQL Server, .NET MAUI, SQLite, CommunityToolkit.Mvvm, MapLibre GL, and xUnit.

## Run it with your own data

Without `demo`, the API uses the database `FleetTrackerDB`, creates it if needed, and keeps what you put in it. The dashboard is at `http://localhost:5108`.

```powershell
dotnet run --project API
```

The app needs Windows and the MAUI workload (`dotnet workload install maui`). Start it in a second terminal. It also works with the demo.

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

### Drive with a phone

The app runs on an Android emulator or a phone with USB debugging. With the API running:

```powershell
dotnet build MAUI -f net10.0-android -t:Run
```

An emulator finds the API by itself. A phone on a USB cable does after this command (`adb` is in the `platform-tools` folder of the Android SDK):

```powershell
adb reverse tcp:5108 tcp:5108
```

To leave the desk, let the API listen on the network and enter the address of your PC under **Server address** in the app's menu. Only do this on a network you trust, because the API has no authentication. Away from that network the phone saves everything and sends it when you are back.

```powershell
dotnet run --project API -- --urls http://0.0.0.0:5108
```

Start a trip, open it in the **Trips** tab and tap **Drive with this phone**. Switch on airplane mode on the way to see what happens without a connection.

## Tests

```powershell
dotnet test tests/FleetTracker.UnitTests
dotnet test tests/FleetTracker.IntegrationTests
```

The integration tests run the real API on a new LocalDB database and drop it afterwards. They also drive trips over a connection that fails, loses answers and comes back. To use another SQL Server, set `FLEET_TEST_SERVER` to its connection string. GitHub Actions runs both, and builds the Windows app, on every pull request and every push to `master`.

## Load test

The simulator can add any number of vehicles to a running API and time every update:

```powershell
dotnet run --project Simulator -c Release -- --vehicles 500 --interval 1 --seconds 30
```

On a desktop PC (Ryzen 7 7800X3D, LocalDB, everything on the same machine), 500 vehicles sending an update every second were all answered: half within 1.4 ms and 99% within 5.3 ms. Each update is a transaction that saves its events and read models. Longer trips take longer; see the first of the known limits.

## Rebuild the read models

After changing how a read model is calculated, stop the API and rebuild from the events:

```powershell
dotnet run --project API -- rebuild-read-models
```

It runs in one transaction, so if anything fails the current read models stay as they are.

## Known limits

- A trip is loaded from all of its events on every update. That took about 50 ms after 10,000 updates and 135 ms after 30,000 on a desktop PC; snapshots would keep it constant.
- The API has no authentication.
- The ETA is the straight-line distance at the current speed. In the demo, half of the estimates are within a minute of the real arrival and 90% within four.
- When a trip is ended by someone else, what a phone saved offline and hadn't sent yet is not added to it anymore.
- After a trip ended offline, the phone sends the rest while the app is open. If Android closes it first, that happens the next time it is opened.
- Harsh braking isn't measured by the phone. Only the simulators report it.
- Driving was tested on an Android 16 emulator, not yet on the road. On iOS it would only work while the app is open. The app is set up for iOS and macOS, but has never run there.

## Credits

Map data © [OpenStreetMap](https://www.openstreetmap.org/copyright) contributors. The map tiles come from [OpenFreeMap](https://openfreemap.org) in the [OpenMapTiles](https://www.openmaptiles.org) schema, the typeface is [Overpass](https://overpassfont.org), and the icons are from [Tabler](https://tabler.io/icons). The simulator's routes were calculated with [OSRM](https://project-osrm.org).
