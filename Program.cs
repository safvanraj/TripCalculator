// =====================================================================
//  Trip Fuel Calculator - ASP.NET Web API (works for the whole world)
//
//  1. User sends "from" and "to" place names
//  2. OpenStreetMap (Nominatim) turns names into latitude / longitude
//  3. OSRM finds the real driving route and distance
//  4. We calculate km, miles, litres, gallons and total fuel cost
// =====================================================================

using System.Collections.Concurrent;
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
//  GET /api/places?q=toro  ->  suggestions while the user types
//  e.g. [{ "label": "Toronto, Ontario, Canada", "lat": 43.7, "lon": -79.4, ... }]
// ---------------------------------------------------------------------
app.MapGet("/api/places", async (string? q, IHttpClientFactory httpFactory) =>
{
    // Wait until the user has typed at least 2 letters
    if (string.IsNullOrWhiteSpace(q) || q.Trim().Length < 2)
        return Results.Ok(Array.Empty<PlaceSuggestion>());

    try
    {
        var suggestions = await MapService.SuggestPlacesAsync(httpFactory.CreateClient("maps"), q);
        return Results.Ok(suggestions);
    }
    catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
    {
        // Suggestions are only a helper: if the service fails, just show none
        return Results.Ok(Array.Empty<PlaceSuggestion>());
    }
});

// ---------------------------------------------------------------------
//  GET /api/trip?from=Toronto&to=Montreal&efficiency=8&efficiencyUnit=L100
//               &price=1.50&priceUnit=L&roundTrip=false&people=1
//  Optional: fromLat, fromLon, toLat, toLon  (sent when the user picked a
//  suggestion, so we already know the exact spot and can skip the search)
// ---------------------------------------------------------------------
app.MapGet("/api/trip", async (
    string? from,
    string? to,
    double? fromLat,
    double? fromLon,
    double? toLat,
    double? toLon,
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
        // If the user picked a suggestion we already have its coordinates.
        // Otherwise we search for the typed name. (FindPlaceAsync uses a cache and a
        // queue, so OpenStreetMap never gets more than 1 search per second.)
        Place? start = MapService.FromCoordinates(from, fromLat, fromLon)
                       ?? await MapService.FindPlaceAsync(http, from);
        if (start is null)
            return Error(404, $"Could not find the place \"{from}\". Try adding the country, e.g. \"Paris, France\".");

        Place? end = MapService.FromCoordinates(to, toLat, toLon)
                     ?? await MapService.FindPlaceAsync(http, to);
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
record PlaceSuggestion(string Label, string Name, string Region, string Country, string CountryCode, double Lat, double Lon);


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
    // Coordinates sent by the browser  ->  a Place (or null if they are missing or not valid)
    public static Place? FromCoordinates(string name, double? lat, double? lon)
    {
        if (lat is null || lon is null) return null;
        if (lat is < -90 or > 90 || lon is < -180 or > 180) return null;
        return new Place(name.Trim(), lat.Value, lon.Value);
    }

    // What the user typed so far  ->  up to 6 matching cities/towns  (Open-Meteo geocoding)
    // Results come with the biggest cities first, which is what people usually mean.
    public static async Task<List<PlaceSuggestion>> SuggestPlacesAsync(HttpClient http, string query)
    {
        string url = "https://geocoding-api.open-meteo.com/v1/search?count=10&language=en&format=json&name="
                     + Uri.EscapeDataString(query.Trim());

        string json = await http.GetStringAsync(url);
        using var doc = JsonDocument.Parse(json);

        var list = new List<PlaceSuggestion>();
        if (!doc.RootElement.TryGetProperty("results", out var results))
            return list; // nothing found

        foreach (var r in results.EnumerateArray())
        {
            // Keep only populated places (cities, towns, villages: GeoNames codes "PPL...").
            // This skips things like mountains or rivers with the same name.
            string code = Text(r, "feature_code");
            if (!code.StartsWith("PPL")) continue;

            string name = Text(r, "name");
            string region = Text(r, "admin1");
            string country = Text(r, "country");

            // "Toronto, Ontario, Canada" (skip empty or repeated parts)
            string label = string.Join(", ", new[] { name, region, country }
                .Where(p => p != "").Distinct());

            if (list.Any(s => s.Label == label)) continue; // no duplicates

            list.Add(new PlaceSuggestion(label, name, region, country, Text(r, "country_code"),
                r.GetProperty("latitude").GetDouble(), r.GetProperty("longitude").GetDouble()));

            if (list.Count == 6) break;
        }
        return list;
    }

    private static string Text(JsonElement e, string field) =>
        e.TryGetProperty(field, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()!.Trim() : "";

    // ---------- CACHE (memory) ----------
    // Places we already searched. "toronto" -> Toronto's position (or null = not found).
    // Shared by all users; ConcurrentDictionary is safe when many requests use it at once.
    private static readonly ConcurrentDictionary<string, Place?> placeCache = new();
    private const int MaxCachedPlaces = 5000;   // keep memory small on the free server

    // ---------- QUEUE (line) ----------
    // Only 1 search may go to OpenStreetMap at a time, at most 1 per second
    // for the whole app (all users together), as Nominatim's usage policy requires.
    private static readonly SemaphoreSlim searchLine = new(1, 1);
    private static DateTime lastSearchTime = DateTime.MinValue;
    private static readonly TimeSpan MinTimeBetweenSearches = TimeSpan.FromMilliseconds(1100);

    // Place name  ->  latitude / longitude  (OpenStreetMap Nominatim)
    public static async Task<Place?> FindPlaceAsync(HttpClient http, string query)
    {
        string key = query.Trim().ToLowerInvariant();

        // 1. Already in the cache? Answer right away, no internet call.
        if (placeCache.TryGetValue(key, out var cached))
            return cached;

        // 2. Wait for our turn in the line (one search at a time)
        await searchLine.WaitAsync();
        try
        {
            // 3. Someone may have searched the same place while we waited
            if (placeCache.TryGetValue(key, out cached))
                return cached;

            // 4. Make sure at least 1.1 seconds have passed since the last search
            var wait = lastSearchTime + MinTimeBetweenSearches - DateTime.UtcNow;
            if (wait > TimeSpan.Zero)
                await Task.Delay(wait);
            lastSearchTime = DateTime.UtcNow;

            // 5. Search OpenStreetMap and remember the answer
            Place? place = await SearchNominatimAsync(http, query);

            if (placeCache.Count >= MaxCachedPlaces)
                placeCache.Clear();   // simple way to stop the cache growing forever
            placeCache[key] = place;

            return place;
        }
        finally
        {
            // 6. Let the next request in line go (even if this one failed)
            searchLine.Release();
        }
    }

    // The actual call to OpenStreetMap Nominatim (only used by FindPlaceAsync above)
    private static async Task<Place?> SearchNominatimAsync(HttpClient http, string query)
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
