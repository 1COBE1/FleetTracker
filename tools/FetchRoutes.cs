// Recreates Simulator/Routes/skopje.json: delivery rounds that follow real streets.
// Run from the repository root, only after changing the rounds below:
//
//     dotnet run tools/FetchRoutes.cs
//
// Uses the public OSRM server, so please don't run it in a loop.

using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

var places = new Dictionary<string, (double Latitude, double Longitude)>
{
    ["East depot"] = (42.00391, 21.46505),
    ["West depot"] = (42.01746, 21.36427),
    ["Aerodrom"] = (41.98650, 21.45950),
    ["Bit Pazar"] = (42.00371, 21.43948),
    ["Butel"] = (42.02292, 21.44939),
    ["Čair"] = (42.01064, 21.43832),
    ["Čento"] = (42.00608, 21.50403),
    ["City Park"] = (42.00680, 21.41780),
    ["Debar Maalo"] = (42.00000, 21.42050),
    ["Dračevo"] = (41.93238, 21.52192),
    ["Gorno Lisiče"] = (41.96802, 21.48654),
    ["Hrom"] = (42.00209, 21.37174),
    ["Jurumleri"] = (41.96665, 21.55639),
    ["Karpoš"] = (42.00424, 21.40796),
    ["Kisela Voda"] = (41.97835, 21.43992),
    ["Kozle"] = (41.99364, 21.40197),
    ["Madžari"] = (41.99651, 21.50070),
    ["Novo Lisiče"] = (41.98436, 21.47683),
    ["Pintija"] = (41.95398, 21.48578),
    ["Radišani"] = (42.06263, 21.44754),
    ["Railway Station"] = (41.99090, 21.44598),
    ["Saraj"] = (41.99997, 21.33123),
    ["Skopje Airport"] = (41.96173, 21.62184),
    ["Šuto Orizari"] = (42.04054, 21.42359),
    ["Taftalidže"] = (42.00040, 21.39708),
    ["Topansko Pole"] = (42.01724, 21.43358),
    ["Trubarevo"] = (41.98088, 21.52575),
    ["Vlae"] = (42.00896, 21.37685),
    ["Volkovo"] = (42.04420, 21.34846),
    ["Železara"] = (42.01411, 21.45879),
};

// Every round ends where it began, so a vehicle can start its next one without jumping
string[][] rounds =
[
    ["East depot", "Bit Pazar", "Debar Maalo", "Kisela Voda", "East depot"],
    ["East depot", "Čento", "Madžari", "Trubarevo", "East depot"],
    ["East depot", "Aerodrom", "Novo Lisiče", "Gorno Lisiče", "Pintija", "East depot"],
    ["East depot", "Skopje Airport", "Jurumleri", "East depot"],
    ["East depot", "Butel", "Radišani", "Šuto Orizari", "East depot"],
    ["East depot", "Railway Station", "Kisela Voda", "Dračevo", "East depot"],
    ["West depot", "Saraj", "Hrom", "Vlae", "West depot"],
    ["West depot", "Volkovo", "Šuto Orizari", "Topansko Pole", "West depot"],
    ["West depot", "Karpoš", "City Park", "Debar Maalo", "Kozle", "West depot"],
    ["West depot", "Taftalidže", "Railway Station", "Čair", "West depot"],
    ["West depot", "Bit Pazar", "Železara", "Butel", "West depot"],
    ["West depot", "Taftalidže", "Kisela Voda", "Kozle", "West depot"],
];

using var http = new HttpClient { BaseAddress = new Uri("https://router.project-osrm.org") };
http.DefaultRequestHeaders.UserAgent.ParseAdd("route-data-script/1.0");

var lines = new List<string>();
foreach (var round in rounds)
{
    lines.Add(await FetchAsync(round));
    await Task.Delay(1000);
}

var json = $$"""
    {
    "attribution": "Road data © OpenStreetMap contributors (ODbL), routed with OSRM",
    "routes": [
    {{string.Join(",\n", lines)}}
    ]
    }

    """;
await File.WriteAllTextAsync("Simulator/Routes/skopje.json", json.ReplaceLineEndings("\n"));

async Task<string> FetchAsync(string[] round)
{
    var coordinates = string.Join(";", round.Select(name => Invariant($"{places[name].Longitude},{places[name].Latitude}")));
    using var response = JsonDocument.Parse(await http.GetStringAsync(
        $"/route/v1/driving/{coordinates}?overview=full&geometries=geojson&annotations=speed"));

    var route = response.RootElement.GetProperty("routes")[0];
    var points = route.GetProperty("geometry").GetProperty("coordinates").EnumerateArray().ToList();

    // One speed for every piece of road between two points, leg after leg
    var legs = route.GetProperty("legs").EnumerateArray()
        .Select(leg => leg.GetProperty("annotation").GetProperty("speed").EnumerateArray().Select(s => s.GetDouble()).ToList())
        .ToList();
    var speeds = legs.SelectMany(leg => leg).ToList();
    if (speeds.Count != points.Count - 1)
        throw new InvalidOperationException($"{points.Count} points but {speeds.Count} speeds.");

    // A stop is the point where one leg ends and the next begins
    var stopPoint = 0;
    var stops = response.RootElement.GetProperty("waypoints").EnumerateArray().Select((waypoint, i) =>
    {
        if (i > 0) stopPoint += legs[i - 1].Count;
        var street = waypoint.GetProperty("name").GetString();
        return $$"""{"name":{{Quote(round[i])}},"address":{{Quote(street is "" or null ? "Skopje" : street)}},"point":{{stopPoint}}}""";
    }).ToList();

    var road = new StringBuilder();
    for (var i = 0; i < points.Count; i++)
    {
        var kmh = speeds[Math.Min(i, speeds.Count - 1)] * 3.6;
        road.Append(Invariant($"{(i > 0 ? "," : "")}[{points[i][1].GetDouble():0.#####},{points[i][0].GetDouble():0.#####},{kmh:0}]"));
    }

    Console.WriteLine(Invariant(
        $"{string.Join(" > ", round)}: {route.GetProperty("distance").GetDouble() / 1000:0.0} km, {points.Count} points"));
    return $$"""{"stops":[{{string.Join(",", stops)}}],"points":[{{road}}]}""";
}

static string Quote(string text) => $"\"{JsonEncodedText.Encode(text, JavaScriptEncoder.UnsafeRelaxedJsonEscaping)}\"";
static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
