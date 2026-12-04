// ============================================================
//  Trip Fuel Calculator - web page code (runs in the browser)
// ============================================================

const form = document.getElementById("trip-form");
const button = document.getElementById("calc-btn");
const errorBox = document.getElementById("error");
const results = document.getElementById("results");

let map = null;        // the Leaflet map (created the first time)
let mapLayer = null;   // the route line + markers we draw

// Swap "From" and "To"
document.getElementById("swap").addEventListener("click", () => {
  const from = document.getElementById("from");
  const to = document.getElementById("to");
  [from.value, to.value] = [to.value, from.value];
});

// When the user clicks "Calculate trip"
form.addEventListener("submit", async (event) => {
  event.preventDefault(); // stop the page from reloading

  // 1. Read the values from the form
  const params = new URLSearchParams({
    from: document.getElementById("from").value,
    to: document.getElementById("to").value,
    efficiency: document.getElementById("efficiency").value,
    efficiencyUnit: document.getElementById("efficiencyUnit").value,
    price: document.getElementById("price").value,
    priceUnit: document.getElementById("priceUnit").value,
    roundTrip: document.getElementById("roundTrip").checked,
    people: document.getElementById("people").value || 1
  });

  // 2. Show "loading"
  button.disabled = true;
  button.textContent = "Calculating… 🗺️";
  errorBox.hidden = true;

  try {
    // 3. Call our C# API
    const response = await fetch("/api/trip?" + params.toString());
    const data = await response.json();

    if (!response.ok) {
      showError(data.error || "Something went wrong.");
      return;
    }

    // 4. Show the results
    showResults(data);
  } catch {
    showError("Could not reach the server. Is the app still running?");
  } finally {
    button.disabled = false;
    button.textContent = "Calculate trip";
  }
});

function showError(message) {
  errorBox.textContent = message;
  errorBox.hidden = false;
  results.hidden = true;
}

function showResults(data) {
  const currency = document.getElementById("currency").value || "";
  const money = (n) => currency + n.toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 });
  const num = (n) => n.toLocaleString(undefined, { maximumFractionDigits: 2 });

  document.getElementById("route-names").textContent =
    `📍 ${data.from}  →  ${data.to}${data.roundTrip ? "  (round trip)" : ""}`;

  document.getElementById("km").textContent = num(data.distanceKm) + " km";
  document.getElementById("miles").textContent = num(data.distanceMiles) + " miles";

  const hours = Math.floor(data.drivingMinutes / 60);
  const minutes = data.drivingMinutes % 60;
  document.getElementById("time").textContent = `${hours} h ${minutes} min`;

  document.getElementById("liters").textContent = num(data.fuelLiters) + " L";
  document.getElementById("gallons").textContent =
    `${num(data.fuelUsGallons)} US gal · ${num(data.fuelUkGallons)} UK gal`;

  document.getElementById("cost").textContent = money(data.totalCost);
  document.getElementById("per-person").textContent =
    data.people > 1 ? `${money(data.costPerPerson)} per person (${data.people} people)` : "for the whole trip";

  results.hidden = false;
  drawMap(data);
}

function drawMap(data) {
  // Create the map only once
  if (!map) {
    map = L.map("map");
    L.tileLayer("https://tile.openstreetmap.org/{z}/{x}/{y}.png", {
      maxZoom: 18,
      attribution: "© OpenStreetMap contributors"
    }).addTo(map);
  }

  // Remove the old route before drawing a new one
  if (mapLayer) mapLayer.remove();

  const line = L.polyline(data.routeLine, { color: "#0e7c86", weight: 5 });
  const startMarker = L.marker(data.startPoint).bindPopup("Start: " + data.from);
  const endMarker = L.marker(data.endPoint).bindPopup("End: " + data.to);

  mapLayer = L.layerGroup([line, startMarker, endMarker]).addTo(map);

  // The map was hidden before, so tell Leaflet to re-measure its size
  setTimeout(() => {
    map.invalidateSize();
    map.fitBounds(line.getBounds(), { padding: [30, 30] });
  }, 50);
}
