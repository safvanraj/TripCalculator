# Trip Fuel Calculator 🚗⛽

An ASP.NET Core web app that works out the **driving distance, driving time, fuel needed and fuel cost** between any two places in the world, and draws the route on a map.

Type a start and a destination, enter your car's fuel use and the local fuel price, and get the cost of the trip. You can also make it a round trip or split the cost between friends.

![.NET](https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet&logoColor=white)
![C#](https://img.shields.io/badge/C%23-Minimal%20API-239120?logo=csharp&logoColor=white)
![Leaflet](https://img.shields.io/badge/Map-Leaflet-199900?logo=leaflet&logoColor=white)
![No API keys](https://img.shields.io/badge/API%20keys-none%20needed-brightgreen)

## Features

- **Worldwide**: any place name, such as a city, address or landmark, found with OpenStreetMap
- **City suggestions while you type**: shows matching cities with their region, country and flag, biggest cities first. Use the mouse, or the arrow keys and Enter. A picked city's exact location is sent to the server, so "London, Ontario" never gets mixed up with London, UK, and the result comes back faster.
- **Real road distance**: the driving route from OSRM, not a straight line
- **Every common unit**:
  - Fuel use in L/100 km, km/L, MPG (US) or MPG (UK)
  - Fuel price per litre, per US gallon or per UK gallon
  - Any currency symbol
- **Results**: distance in km and miles, driving time, fuel in litres and US/UK gallons, and total cost
- **Round trip** option, which doubles the distance, time and cost
- **Cost sharing**: shows the cost per person
- **Interactive map** with the route and start/end markers (Leaflet and OpenStreetMap)
- **Clear error messages** for missing input, unknown places and service problems
- **No sign-up**: every service used is free and needs no API key

## Tech stack

| Layer    | Technology |
|----------|------------|
| Backend  | ASP.NET Core 10 Minimal API, `IHttpClientFactory`, `System.Text.Json` |
| Frontend | HTML, CSS and plain JavaScript, with [Leaflet](https://leafletjs.com/) for the map |
| Services | [Open-Meteo Geocoding](https://open-meteo.com/en/docs/geocoding-api) (city suggestions), [Nominatim](https://nominatim.org/) (place search), [OSRM](https://project-osrm.org/) (driving routes), OpenStreetMap tiles |

## Getting started

### Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download)

### Run it

```bash
git clone https://github.com/safvanraj/TripCalculator.git
cd TripCalculator
dotnet run
```

Open the `http://localhost:xxxx` address printed in the terminal.

## API

### `GET /api/places?q=lond`

Returns up to 6 matching cities and towns for the suggestion list, biggest first. Needs at least 2 characters.

```json
[
  { "label": "London, England, United Kingdom", "name": "London", "region": "England",
    "country": "United Kingdom", "countryCode": "GB", "lat": 51.50853, "lon": -0.12574 },
  { "label": "London, Ontario, Canada", "name": "London", "region": "Ontario",
    "country": "Canada", "countryCode": "CA", "lat": 42.98339, "lon": -81.23304 }
]
```

### `GET /api/trip`

| Parameter        | Required | Example    | Values |
|------------------|----------|------------|--------|
| `from`           | yes      | `Toronto`  | Any place name |
| `to`             | yes      | `Montreal` | Any place name |
| `efficiency`     | yes      | `8`        | Number greater than 0 |
| `efficiencyUnit` | no       | `L100`     | `L100` (default), `KMPL`, `MPG_US`, `MPG_UK` |
| `price`          | yes      | `1.50`     | Number greater than 0 |
| `priceUnit`      | no       | `L`        | `L` (default), `GAL_US`, `GAL_UK` |
| `roundTrip`      | no       | `false`    | `true` / `false` |
| `people`         | no       | `1`        | Whole number, 1 or more |
| `fromLat`, `fromLon` | no   | `42.98`, `-81.23` | Exact start point. Sent when a suggestion was picked; skips the place search |
| `toLat`, `toLon` | no       | `43.71`, `-79.40` | Exact end point, same as above |

Example request:

```
/api/trip?from=Toronto&to=Montreal&efficiency=8&efficiencyUnit=L100&price=1.50&priceUnit=L
```

Example response (the route line is shortened here):

```json
{
  "from": "Toronto, Ontario, Canada",
  "to": "Montreal, ..., Quebec, Canada",
  "roundTrip": false,
  "distanceKm": 547.9,
  "distanceMiles": 340.4,
  "drivingMinutes": 391,
  "fuelLiters": 43.83,
  "fuelUsGallons": 11.58,
  "fuelUkGallons": 9.64,
  "litersPer100Km": 8,
  "pricePerLiter": 1.5,
  "pricePerUsGallon": 5.68,
  "totalCost": 65.75,
  "people": 1,
  "costPerPerson": 65.75,
  "startPoint": [43.6534817, -79.3839347],
  "endPoint": [45.5031824, -73.5698065],
  "routeLine": [[43.65, -79.38], "..."]
}
```

Every error returns JSON in the form `{ "error": "message" }`:

| Status | When |
|--------|------|
| 400 | A required value is missing or invalid, or a unit is unknown |
| 404 | A place could not be found |
| 422 | There is no driving route between the two places |
| 502 | The map service is busy or can't be reached |

## How it works

```
Typing "lond" ──► GET /api/places ──► Open-Meteo Geocoding ──► suggestion list

Browser form ──► GET /api/trip
                    │
                    ├─ 1. Check the input and convert units to L/100 km and price per litre
                    ├─ 2. Start point: the picked suggestion's lat/lon, or Nominatim: "Toronto" → lat/lon
                    ├─ 3. End point: the same way   (cached places answer instantly; new searches queue)
                    ├─ 4. OSRM: driving route → distance, duration and route line
                    └─ 5. Work out km, miles, litres, gallons, cost and cost per person
                    │
Browser ◄── JSON ───┘   result cards + Leaflet map with the route
```

The fuel maths:

```
litres     = distance_km × (L per 100 km) / 100
total cost = litres × price per litre
```

## Project structure

```
TripCalculator/
├── Program.cs              # API endpoints (/api/places, /api/trip), unit conversions (FuelCalc), map services (MapService)
├── TripCalculator.csproj   # Project file (.NET 10)
└── wwwroot/
    ├── index.html          # The form, result cards and map
    ├── style.css           # Styles
    └── app.js              # City suggestions, calls the API, shows results, draws the map
```

## Fair use of the free services

This project uses the free public servers of Open-Meteo, OpenStreetMap Nominatim and OSRM, which are meant for light, non-commercial use. Suggestions come from Open-Meteo, because Nominatim's policy doesn't allow suggest-as-you-type on its public server. The page waits 250 ms after the last key press before searching. To respect Nominatim's [usage policy](https://operations.osmfoundation.org/policies/nominatim/) (at most 1 request per second for the whole app), the server:

- **Caches** every place it has looked up, in memory (up to 5,000), so repeated places like "Toronto" answer instantly with no request at all.
- **Queues** new searches with a `SemaphoreSlim`, so only one goes out at a time and at least 1.1 seconds apart, even when many users click at the same moment.
- Sends a User-Agent that identifies the app. For heavy or commercial use, host your own instances or use a paid provider.

## Credits

- Map data © [OpenStreetMap](https://www.openstreetmap.org/copyright) contributors
- Routing by [OSRM](https://project-osrm.org/)
- City suggestions by [Open-Meteo](https://open-meteo.com/) (GeoNames data, CC BY 4.0)
- Maps by [Leaflet](https://leafletjs.com/)

## Deploy (free)

[![Deploy to Render](https://render.com/images/deploy-to-render-button.svg)](https://render.com/deploy?repo=https://github.com/safvanraj/TripCalculator)

The repo includes a `Dockerfile` and a `render.yaml`, so it runs on [Render](https://render.com)'s free plan:

1. Sign in to Render with GitHub.
2. Click **New → Blueprint** and pick this repo (or use the button above).
3. Click **Deploy**. Every `git push` redeploys the app automatically.

On the free plan the app sleeps after 15 minutes with no visitors, and the first visit after that takes about a minute to wake it.

To run it with Docker anywhere else:

```bash
docker build -t tripcalculator .
docker run -p 8080:8080 tripcalculator
```

## Author

**Mohmedsafvan Raj** · [@safvanraj](https://github.com/safvanraj)
