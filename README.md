# Trip Fuel Calculator 🚗⛽

An ASP.NET Core web app that works out the **driving distance, driving time, fuel needed and fuel cost** between any two places in the world, and draws the route on a map.

Type a start and a destination, enter your car's fuel use and the local fuel price, and get the cost of the trip. You can also make it a round trip or split the cost between friends.

![.NET](https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet&logoColor=white)
![C#](https://img.shields.io/badge/C%23-Minimal%20API-239120?logo=csharp&logoColor=white)
![Leaflet](https://img.shields.io/badge/Map-Leaflet-199900?logo=leaflet&logoColor=white)
![No API keys](https://img.shields.io/badge/API%20keys-none%20needed-brightgreen)

## Features

- **Worldwide**: any place name, such as a city, address or landmark, found with OpenStreetMap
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
| Services | [Nominatim](https://nominatim.org/) (place search), [OSRM](https://project-osrm.org/) (driving routes), OpenStreetMap tiles |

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
Browser form ──► GET /api/trip
                    │
                    ├─ 1. Check the input and convert units to L/100 km and price per litre
                    ├─ 2. Nominatim: "Toronto" → latitude/longitude   (waits 1 s between searches)
                    ├─ 3. Nominatim: "Montreal" → latitude/longitude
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
├── Program.cs              # The API endpoint, unit conversions (FuelCalc) and map services (MapService)
├── TripCalculator.csproj   # Project file (.NET 10)
└── wwwroot/
    ├── index.html          # The form, result cards and map
    ├── style.css           # Styles
    └── app.js              # Calls the API, shows results, draws the map
```

## Fair use of the free services

This project uses the free public servers of OpenStreetMap Nominatim and OSRM, which are meant for light use. The app sends a User-Agent and waits one second between place searches, as Nominatim's [usage policy](https://operations.osmfoundation.org/policies/nominatim/) asks. For heavy or commercial use, host your own instances or use a paid provider.

## Credits

- Map data © [OpenStreetMap](https://www.openstreetmap.org/copyright) contributors
- Routing by [OSRM](https://project-osrm.org/)
- Maps by [Leaflet](https://leafletjs.com/)

## Author

**Mohmedsafvan Raj** · [@safvanraj](https://github.com/safvanraj)
