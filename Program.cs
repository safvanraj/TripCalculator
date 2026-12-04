// =====================================================================
//  Trip Fuel Calculator - ASP.NET Web API (works for the whole world)
//
//  1. User sends "from" and "to" place names
//  2. OpenStreetMap (Nominatim) turns names into latitude / longitude
//  3. OSRM finds the real driving route and distance
//  4. We calculate km, miles, litres, gallons and total fuel cost
// =====================================================================

using System.Globalization;
using System.Text.Json;

var builder = WebApplication.CreateBuilder(args);

// One HttpClient for calling the free map services.
// OpenStreetMap asks every app to send a name (User-Agent), so we do that.
builder.Services.AddHttpClient("maps", client =>
{
    client.DefaultRequestHeaders.UserAgent.ParseAdd("TripFuelCalculator/1.0 (student learning project)");
    client.Timeout = TimeSpan.FromSeconds(25);
});

var app = builder.Build();

// Serve the web page files from the "wwwroot" folder (index.html, app.js, style.css)
app.UseDefaultFiles();
app.UseStaticFiles();

// ---------------------------------------------------------------------
//  GET /api/trip?from=Toronto&to=Montreal&efficiency=8&efficiencyUnit=L100
//               &price=1.50&priceUnit=L&roundTrip=false&people=1
// ---------------------------------------------------------------------
app.MapGet("/api/trip", async (
    string? from,
    string? to,
    double? efficiency,
    string? efficiencyUnit,
    double? price,
    string? priceUnit,
    bool? roundTrip,
    int? people,
    IHttpClientFactory httpFactory) =>
{
    // ---------- 1. Check the user's input ----------
    if (string.IsNullOrWhiteSpace(from) || string.IsNullOrWhiteSpace(to))
        return Error(400, "Please enter both a starting place and a destination.");

    if (efficiency is null or <= 0)
        return Error(400, "Please enter your car's fuel use (a number bigger than 0).");

    if (price is null or <= 0)
        return Error(400, "Please enter the fuel price (a number bigger than 0).");

    int peopleCount = people is null or < 1 ? 1 : people.Value;

    double? litersPer100Km = FuelCalc.ToLitersPer100Km(efficiency.Value, efficiencyUnit ?? "L100");
    if (litersPer100Km is null)
        return Error(400, "Unknown fuel-use unit.");

    double? pricePerLiter = FuelCalc.ToPricePerLiter(price.Value, priceUnit ?? "L");
    if (pricePerLiter is null)
        return Error(400, "Unknown price unit.");

    var http = httpFactory.CreateClient("maps");

    try
    {
        // ---------- 2. Find both places on the map ----------
        var start = await MapService.FindPlaceAsync(http, from);
        if (start is null)
            return Error(404, $"Could not find the place \"{from}\". Try adding the country, e.g. \"Paris, France\".");

        // OpenStreetMap allows only 1 search per second, so we wait a little
        await Task.Delay(1100);

        var end = await MapService.FindPlaceAsync(http, to);
        if (end is null)
            return Error(404, $"Could not find the place \"{to}\". Try adding the country, e.g. \"Delhi, India\".");

        // ---------- 3. Get the driving route ----------
        var route = await MapService.GetDrivingRouteAsync(http, start, end);
        if (route is null)
            return Error(422, "No driving road found between these places (for example, they may be across an ocean).");

        // ---------- 4. Do the math ----------
        double oneWayKm = route.DistanceMeters / 1000.0;
        bool isRoundTrip = roundTrip ?? false;
        double totalKm = isRoundTrip ? oneWayKm * 2 : oneWayKm;
        double totalMinutes = (isRoundTrip ? route.DurationSeconds * 2 : route.DurationSeconds) / 60.0;

        double totalMiles = totalKm / FuelCalc.KmPerMile;
        double liters = totalKm * litersPer100Km.Value / 100.0;
        double usGallons = liters / FuelCalc.LitersPerUsGallon;
        double ukGallons = liters / FuelCalc.LitersPerUkGallon;
        double totalCost = liters * pricePerLiter.Value;

        // ---------- 5. Send the answer back as JSON ----------
        return Results.Ok(new
        {
            from = start.Name,
            to = end.Name,
            roundTrip = isRoundTrip,
            distanceKm = Math.Round(totalKm, 1),
            distanceMiles = Math.Round(totalMiles, 1),
            drivingMinutes = Math.Round(totalMinutes),
            fuelLiters = Math.Round(liters, 2),
            fuelUsGallons = Math.Round(usGallons, 2),
            fuelUkGallons = Math.Round(ukGallons, 2),
            litersPer100Km = Math.Round(litersPer100Km.Value, 2),
            pricePerLiter = Math.Round(pricePerLiter.Value, 3),
            pricePerUsGallon = Math.Round(pricePerLiter.Value * FuelCalc.LitersPerUsGallon, 2),
            totalCost = Math.Round(totalCost, 2),
            people = peopleCount,
            costPerPerson = Math.Round(totalCost / peopleCount, 2),
            startPoint = new[] { start.Lat, start.Lon },
            endPoint = new[] { end.Lat, end.Lon },
            routeLine = route.Line // list of [lat, lon] points to draw on the map
        });
    }
    catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
    {
        return Error(502, "The map service is busy or not reachable right now. Please try again in a few seconds.");
    }
});

app.Run();

// Small helper so every error looks the same: { "error": "message" }
static IResult Error(int statusCode, string message) =>
    Results.Json(new { error = message }, statusCode: statusCode);


// =====================================================================
//  Records = simple "data boxes"
// =====================================================================
record Place(string Name, double Lat, double Lon);
record DrivingRoute(double DistanceMeters, double DurationSeconds, List<double[]> Line);


// =====================================================================
//  Unit conversions (fuel use and price)
// =====================================================================
static class FuelCalc
{
    public const double KmPerMile = 1.609344;
    public const double LitersPerUsGallon = 3.785411784;
    public const double LitersPerUkGallon = 4.54609;

    // Change any fuel-use unit into "litres per 100 km"
    public static double? ToLitersPer100Km(double value, string unit) => unit switch
    {
        "L100" => value,                                              // litres per 100 km (Canada, Europe)
        "KMPL" => 100.0 / value,                                      // km per litre (India)
        "MPG_US" => 100.0 * LitersPerUsGallon / (KmPerMile * value),  // miles per US gallon
        "MPG_UK" => 100.0 * LitersPerUkGallon / (KmPerMile * value),  // miles per UK gallon
        _ => null
    };

    // Change any price unit into "price per litre"
    public static double? ToPricePerLiter(double value, string unit) => unit switch
    {
        "L" => value,                          // price per litre
        "GAL_US" => value / LitersPerUsGallon, // price per US gallon
        "GAL_UK" => value / LitersPerUkGallon, // price per UK gallon
        _ => null
    };
}


// =====================================================================
//  Talking to the free map services
// =====================================================================
static class MapService
{
    // Place name  ->  latitude / longitude  (OpenStreetMap Nominatim)
    public static async Task<Place?> FindPlaceAsync(HttpClient http, string query)
    {
        string url = "https://nominatim.openstreetmap.org/search?format=jsonv2&limit=1&accept-language=en&q="
                     + Uri.EscapeDataString(query.Trim());

        string json = await http.GetStringAsync(url);
        using var doc = JsonDocument.Parse(json);

        if (doc.RootElement.GetArrayLength() == 0)
            return null; // nothing found

        var first = doc.RootElement[0];
        string name = first.GetProperty("display_name").GetString() ?? query;
        double lat = double.Parse(first.GetProperty("lat").GetString()!, CultureInfo.InvariantCulture);
        double lon = double.Parse(first.GetProperty("lon").GetString()!, CultureInfo.InvariantCulture);

        return new Place(name, lat, lon);
    }

    // Two points  ->  driving distance, time and route line  (OSRM)
    public static async Task<DrivingRoute?> GetDrivingRouteAsync(HttpClient http, Place a, Place b)
    {
        // OSRM wants "longitude,latitude" and always a dot (.) for decimals
        string coords = string.Create(CultureInfo.InvariantCulture, $"{a.Lon},{a.Lat};{b.Lon},{b.Lat}");
        string url = $"https://router.project-osrm.org/route/v1/driving/{coords}?overview=simplified&geometries=geojson";

        using var response = await http.GetAsync(url);
        string json = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(json);

        // OSRM says "Ok" when a route exists, or "NoRoute" when there is no road
        if (doc.RootElement.GetProperty("code").GetString() != "Ok")
            return null;

        var route = doc.RootElement.GetProperty("routes")[0];
        double distance = route.GetProperty("distance").GetDouble(); // meters
        double duration = route.GetProperty("duration").GetDouble(); // seconds

        // OSRM gives [lon, lat]; the map (Leaflet) wants [lat, lon], so we swap
        var line = new List<double[]>();
        foreach (var point in route.GetProperty("geometry").GetProperty("coordinates").EnumerateArray())
        {
            line.Add(new[] { point[1].GetDouble(), point[0].GetDouble() });
        }

        return new DrivingRoute(distance, duration, line);
    }
}
