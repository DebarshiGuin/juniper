export const el = (id) => document.getElementById(id);
export function node(tag, text, cls) {
  const n = document.createElement(tag);
  if (text != null) n.textContent = text;
  if (cls) n.className = cls;
  return n;
}
const shapes = {
  arrow: "M5 19 19 5M6 5h13v13",
  right: "M3 12h18m-7-7 7 7-7 7",
  menu: "M3 6h18M3 12h18M3 18h18",
  clock: "M21 12a9 9 0 1 1-18 0 9 9 0 1 1 18 0M12 6v6l4 2",
  calendar:
    "M5 5h14q2 0 2 2v12q0 2-2 2H5q-2 0-2-2V7q0-2 2-2M7 3v4m10-4v4M3 10h18M8 15l3 3 5-5",
  people:
    "M13 8a4 4 0 1 1-8 0 4 4 0 1 1 8 0M2 20v-1q0-5 7-5t7 5v1M16 4q6 4 0 8M18 15q4 0 4 5",
  rotate: "M3 4v6h6M3 10a9 9 0 1 1 1 7",
};
export function icon(key) {
  const svg = document.createElementNS("http://www.w3.org/2000/svg", "svg");
  svg.setAttribute("viewBox", "0 0 24 24");
  svg.setAttribute("aria-hidden", "true");
  const p = document.createElementNS(svg.namespaceURI, "path");
  p.setAttribute("d", shapes[key]);
  svg.append(p);
  return svg;
}
document
  .querySelectorAll("[data-icon]")
  .forEach((n) => n.replaceWith(icon(n.dataset.icon)));
export function note(id, text = "", error = false) {
  el(id).textContent = text;
  el(id).classList.toggle("error", error);
}
export async function api(path, data) {
  const options = { cache: "no-store" };
  if (data !== undefined)
    Object.assign(options, {
      method: "POST",
      headers: { "Content-Type": "application/json", "X-Staff-Request": "1" },
      body: JSON.stringify(data),
    });
  const response = await fetch("/api/" + path, options);
  const json = await response.json().catch(() => ({}));
  if (!response.ok) {
    const msg =
      response.status === 429
        ? "Too many attempts. Try again in a minute."
        : json.message || "The request failed. Please try again.";
    throw Object.assign(new Error(msg), { status: response.status });
  }
  return json;
}
// Slot values already contain IST wall time. Format the date without applying the device offset.
export const day = (d) => new Date(d + "T12:00:00Z");
export const pretty = (d) =>
  d
    ? day(d.slice(0, 10)).toLocaleDateString("en-IN", {
        weekday: "short",
        month: "short",
        day: "numeric",
        timeZone: "UTC",
      })
    : "Choose a date";
export function clock(value) {
  const h = Number(value.slice(11, 13));
  return (h % 12 || 12) + value.slice(13, 16) + (h < 12 ? " am" : " pm");
}
export function fill(id, items, all = false) {
  el(id).replaceChildren(
    ...(all ? [new Option("All advisors", "")] : []),
    ...items.map((i) => new Option(i.name, i.id)),
  );
}
// Keep the native picker and keyboard editing, with an unambiguous date at rest.
const dateFormat = new Intl.DateTimeFormat("en-IN", {
  day: "numeric", month: "short", year: "numeric", timeZone: "UTC",
});
function showDate(input) {
  input.nextElementSibling.dataset.formattedDate = input.value
    ? dateFormat.format(day(input.value))
    : "Select date";
}
for (const input of document.querySelectorAll('input[type="date"]')) {
  const holder = node("span", null, "date-field");
  const display = node("span", null, "date-display");
  display.setAttribute("aria-hidden", "true");
  display.append(icon("calendar"));
  input.before(holder);
  holder.append(input, display);
  showDate(input);
  input.addEventListener("input", () => showDate(input));
  input.addEventListener("blur", () => showDate(input));
}
export function setDate(id, value) {
  const input = el(id);
  input.value = value;
  showDate(input);
}
export function range(id, catalog) {
  Object.assign(el(id), {
    min: catalog.today,
    max: catalog.lastDate,
  });
  setDate(id, catalog.today);
}
export function renderTimes(target, slots, onPick) {
  const root = el(target);
  root.replaceChildren();
  for (const slot of slots) {
    const button = node("button", clock(slot.startsAt));
    button.type = "button";
    button.disabled = !slot.available;
    button.setAttribute("aria-pressed", "false");
    button.onclick = () => {
      root
        .querySelectorAll("button")
        .forEach((b) => b.setAttribute("aria-pressed", String(b === button)));
      onPick(slot.startsAt);
    };
    root.append(button);
  }
  const count = slots.filter((x) => x.available).length;
  return count
    ? count + " available"
    : slots.length
      ? "No openings left. Try another day."
      : "We’re closed on weekends. Choose a weekday.";
}
