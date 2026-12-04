// ============================================================
//  Trip Fuel Calculator - web page code (runs in the browser)
// ============================================================

const form = document.getElementById("trip-form");
const button = document.getElementById("calc-btn");
const errorBox = document.getElementById("error");
const results = document.getElementById("results");

let map = null;        // the Leaflet map (created the first time)
let mapLayer = null;   // the route line + markers we draw

// Swap "From" and "To" (the text and the saved coordinates)
document.getElementById("swap").addEventListener("click", () => {
  const from = document.getElementById("from");
  const to = document.getElementById("to");
  [from.value, to.value] = [to.value, from.value];
  [from.dataset.lat, to.dataset.lat] = [to.dataset.lat || "", from.dataset.lat || ""];
  [from.dataset.lon, to.dataset.lon] = [to.dataset.lon || "", from.dataset.lon || ""];
});

// ============================================================
//  City suggestions while typing (for the From and To boxes)
// ============================================================

// "CA" -> 🇨🇦 (each letter becomes a special "regional indicator" symbol)
function flag(countryCode) {
  if (!countryCode || countryCode.length !== 2) return "📍";
  return String.fromCodePoint(...[...countryCode.toUpperCase()].map(c => 0x1F1E6 + c.charCodeAt(0) - 65));
}

function setupAutocomplete(input) {
  const list = document.getElementById(input.getAttribute("aria-controls"));
  let items = [];        // the suggestions shown right now
  let active = -1;       // which one is highlighted with the arrow keys
  let timer = null;      // waits until the user stops typing for a moment
  let request = null;    // so we can cancel an old search when a new one starts

  function close() {
    list.hidden = true;
    input.setAttribute("aria-expanded", "false");
    input.removeAttribute("aria-activedescendant");
    active = -1;
  }

  function choose(index) {
    const place = items[index];
    if (!place) return;
    input.value = place.label;
    input.dataset.lat = place.lat;   // remember the exact spot the user picked
    input.dataset.lon = place.lon;
    close();
  }

  function highlight(index) {
    const lis = list.querySelectorAll("li[role=option]");
    if (lis.length === 0) return;
    active = (index + lis.length) % lis.length;   // wrap around at the ends
    lis.forEach((li, i) => li.classList.toggle("active", i === active));
    lis[active].scrollIntoView({ block: "nearest" });
    input.setAttribute("aria-activedescendant", lis[active].id);
  }

  function show(places) {
    items = places;
    active = -1;
    list.innerHTML = "";

    if (places.length === 0) {
      const li = document.createElement("li");
      li.className = "empty";
      li.textContent = "No matching city. You can still type the full name.";
      list.appendChild(li);
    }

    places.forEach((place, i) => {
      const li = document.createElement("li");
      li.id = `${list.id}-${i}`;
      li.setAttribute("role", "option");

      const where = [place.region, place.country].filter(p => p && p !== place.name).join(", ");
      li.innerHTML = `<span class="flag"></span><span class="place"><span class="city"></span><span class="where"></span></span>`;
      li.querySelector(".flag").textContent = flag(place.countryCode);
      li.querySelector(".city").textContent = place.name;      // textContent = safe, no HTML injection
      li.querySelector(".where").textContent = where;

      // "mousedown" fires before the box loses focus, so the click is not lost
      li.addEventListener("mousedown", (e) => { e.preventDefault(); choose(i); });
      list.appendChild(li);
    });

    list.hidden = false;
    input.setAttribute("aria-expanded", "true");
  }

  input.addEventListener("input", () => {
    // The text changed by hand, so the old picked coordinates no longer match
    delete input.dataset.lat;
    delete input.dataset.lon;

    clearTimeout(timer);
    const text = input.value.trim();
    if (text.length < 2) { close(); return; }

    // Search 250 ms after the last key press (not on every single letter)
    timer = setTimeout(async () => {
      if (request) request.abort();
      request = new AbortController();
      try {
        const response = await fetch("/api/places?q=" + encodeURIComponent(text), { signal: request.signal });
        const places = await response.json();
        if (document.activeElement === input) show(places);   // only if still typing here
      } catch {
        /* cancelled or network problem: just don't show suggestions */
      }
    }, 250);
  });

  input.addEventListener("keydown", (e) => {
    if (list.hidden) return;
    if (e.key === "ArrowDown") { e.preventDefault(); highlight(active + 1); }
    else if (e.key === "ArrowUp") { e.preventDefault(); highlight(active - 1); }
    else if (e.key === "Enter" && active >= 0) { e.preventDefault(); choose(active); }  // pick, don't submit
    else if (e.key === "Escape") { close(); }
  });

  input.addEventListener("blur", close);
}

setupAutocomplete(document.getElementById("from"));
setupAutocomplete(document.getElementById("to"));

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

  // If a city was picked from the suggestions, also send its exact position
  for (const id of ["from", "to"]) {
    const box = document.getElementById(id);
    if (box.dataset.lat && box.dataset.lon) {
      params.set(id + "Lat", box.dataset.lat);
      params.set(id + "Lon", box.dataset.lon);
    }
  }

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
