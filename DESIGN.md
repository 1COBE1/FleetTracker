# FleetTracker UI Design Reference

The app and the web dashboard share one look, based on road signs: a motorway sign at the top, number plates for vehicles, and the same map with the same pins. This document describes it, so new pages stay consistent.

## The language of the design

- **Green** is the sign and everything done, **yellow** is what is next, **red** is an alert. Nothing else has a color.
- **Number plates** identify a vehicle everywhere: on its card, its pin and its page.
- **Round is a vehicle, square is a stop, a diamond is harsh braking.** The same marks are on the map, in the lists and in the replay.
- **Status is never color alone**: every state also has its own shape, number or text.
- **Day and night** follow the system until someone chooses. In the app that is "Day or night colors" in the menu, in the dashboard the button in the header.
- **Typeface**: Overpass, which is based on the lettering of road signs. The app has it in `MAUI/Resources/Fonts` (OFL license), the dashboard and the map load it from a CDN.

## The app

### Colors

`MAUI/Resources/Styles/Colors.xaml` has every color twice: `Sign` for the day and `SignNight` for the night. XAML uses the pair through `AppThemeBinding`, C# through `Palette.Paint`.

| Color | Used for |
|---|---|
| `Sign`, `OnSign`, `OnSignMute` | The header and the text on it |
| `Soft`, `Panel`, `Hover`, `Line` | Page, cards and panels, pressed or disabled, thin lines |
| `Ink`, `Mute`, `Idle` | Text, less important text, borders and things that are off |
| `Go`, `GoHover`, `OnGo` | Buttons, stops that are done |
| `Next`, `OnNext` | The next stop, progress, the chosen speed |
| `Alert` | Harsh braking, ending a trip |
| `PlateFace`, `PlateInk`, `PlateStrip` | Number plates |

### Styles

`MAUI/Resources/Styles/Styles.xaml`:

- **Text**: `Heading`, `Name`, `Meta` (small and muted), `Message` (in the middle of an empty page)
- **Surfaces**: `Card`, `Separator`
- **Buttons**: the default one is the main action of a page, `Secondary` everything else, `Destructive` for ending or stopping
- **Choices**: `Segment`, for radio buttons next to each other

### Controls

`MAUI/Controls`:

| Control | What it is |
|---|---|
| `MapView` | The map. Pages call its methods (`ShowVehicles`, `ShowTrip`, `PickPlace`…) once it is `Ready` |
| `MapSplit` | Map and panel next to each other, or on top of each other when the page is narrow |
| `CardGrid` | A list of cards in as many columns as fit |
| `PlateView` | A number plate |
| `StopMark`, `StopsTrack` | The square of one stop; the row of squares of a whole trip |
| `Figure` | A number with its label and unit |
| `Field` | The box around an `Entry` or a `Picker`, green while it is in use |

Validation is shown with `DisplayAlertAsync("Validation", "...", "OK")` in the commands of the view models. Pages that load something derive their view model from `PageViewModel`, which has the loading state and the message for when the API can't be reached.

### Navigation

Defined in `MAUI/AppShell.xaml`.

- **Tabs**: Live Fleet, Trips, History, Start
- **Menu**: Fleet (back to the tabs), Vehicles, Simulator, Day or night colors, Server address
- **Driving** (`DrivePage`) opens from a trip on a phone, and by itself when the app starts in the middle of one. It has no tabs, so nothing else is easy to hit by accident.
- What Windows draws itself is set in `MAUI/Platforms/Windows` (`App.xaml`, `SignTitleBar.cs`, and `ShellTabs.cs`, which keeps the right tab marked).

### The driving screen

A driver looks at it for a second at most, so it answers one question per area: where to go (large, on the sign), where am I (the map), and does it work (two lights with a sentence each). The lights are green when all is well and yellow when the driver should know something, such as "No connection. 12 positions are saved on this phone." No connection is never an error message: driving simply goes on.

## The map

There is one map, in `API/wwwroot/map.js`, with its styles in `signs.css`. The dashboard loads it as a page of the API. The app has a copy of the same files (linked in `MAUI.csproj`) and shows it in a `HybridWebView`; `MAUI/Resources/Raw/map` holds the page around it and `app-map.js`, which passes messages between C# and the map.

- **Pins** have an arrow (driving), pause bars (at a stop) or a P (parked). The ring around a pin has one piece per stop, yellow when done.
- **Stops** are white with their number, yellow when next, green with a check when done.
- **The route** is colored by speed. The colors come from the key on the page.
- **Vehicles outside the view** get an arrow at the edge. Those close together share one, with their number.
- **Motion**: pins glide from one update to the next. This is off when the system asks for reduced motion.
- The background colors are at the top of `map.js`. The map data is from OpenStreetMap, so its credit in the corner has to stay readable.

## Web dashboard

`API/wwwroot` holds one page, served by the API at `/`.

| File | Contents |
|---|---|
| `index.html` | Structure and icons |
| `signs.css` | Colors, number plates, pins, buttons on the map. Shared with the app |
| `dashboard.css` | Layout of the page |
| `dashboard.js` | Loading, live updates, selected vehicle, activity |
| `map.js` | The map, shared with the app |
| `dom.js` | Small helpers for both |
| `timeline.js` | Time axis and the track of each row |

- **Colors** are CSS variables at the top of `signs.css`, each with a day and a night value (`light-dark()`). They are the same as in the app.
- **Timeline**: a line for the time driven, squares for stops, diamonds for harsh braking, dots up to the next stop, and the number of stops after that. Finished trips are faded.
- **Phones**: the map is on top, the lists scroll below it, and the card slides over them.
