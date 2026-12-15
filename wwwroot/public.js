import {
  el,
  node,
  icon,
  api,
  day,
  pretty,
  clock,
  fill,
  range,
  setDate,
  note,
  renderTimes,
} from "./common.js";
let catalog,
  selected = "",
  version = 0,
  busy = false;
const menu = document.querySelector(".menu");
function expand(open) {
  menu.setAttribute("aria-expanded", String(open));
  el("nav").classList.toggle("open", open);
}
menu.onclick = () => expand(menu.getAttribute("aria-expanded") === "false");
document.addEventListener("keydown", (e) => {
  if (e.key === "Escape") expand(false);
});
document.querySelector(".skip").onclick = (e) => {
  e.preventDefault();
  el("main").focus();
};
function show(id) {
  expand(false);
  document.querySelectorAll(".page").forEach((p) => (p.hidden = p.id !== id));
  document.querySelectorAll("header a").forEach((a) => {
    if (a.hash === "#" + id) a.setAttribute("aria-current", "page");
    else a.removeAttribute("aria-current");
  });
  document.title =
    {
      home: "Juniper Advisory",
      team: "Our team",
      services: "Services",
      about: "About",
      manage: "Manage booking",
      booking: "Book a session",
      receipt: "Confirmation",
    }[id] + (id === "home" ? "" : " | Juniper Advisory");
  if (id !== "receipt") {
    el("reference").value = "";
    note("copied");
  }
  if (id === "booking" && catalog && !busy) {
    note("bookNote");
    loadTimes();
  }
  if (id === "manage") {
    note("result");
    el("cancel").reset();
  }
  window.scrollTo(0, 0);
  el("main").focus({ preventScroll: true });
}
function route() {
  if (location.hash === "#confirmation" && el("reference").value) {
    show("receipt");
    return;
  }
  const hash = location.hash.slice(1);
  show(
    ["services", "team", "about", "manage", "booking"].includes(hash)
      ? hash
      : "home",
  );
}
window.addEventListener("hashchange", route);
function cards(root, items, kind) {
  root.replaceChildren();
  items.forEach((item, i) => {
    const card = node("article");
    if (kind === "service") {
      const image = node("img");
      image.src = "/assets/" + ["intro", "strategy", "review"][i] + ".jpg";
      image.alt = "";
      image.loading = "lazy";
      card.append(image);
    } else
      card.append(
        node(
          "span",
          item.name
            .split(" ")
            .map((x) => x[0])
            .join(""),
          "avatar",
        ),
      );
    const body = node("div");
    const link = node(
      "a",
      kind === "service"
        ? "Book this session"
        : "Book with " + item.name.split(" ")[0],
      "link",
    );
    link.href = "#booking";
    link.append(icon("arrow"));
    link.onclick = () => {
      el(kind).value = item.id;
    };
    body.append(
      node("div", kind === "service" ? "30 minutes" : "Advisor", "kicker"),
      node("h3", item.name),
      node("p", item.description),
      link,
    );
    card.append(body);
    root.append(card);
  });
}
function update() {
  const service = catalog.services.find((x) => x.id === +el("service").value);
  note("choice", service.name);
  note("explain", service.description);
  note("who", el("provider").selectedOptions[0].text);
  note("when", pretty(el("date").value));
  note("hour", selected ? clock(selected) + " IST" : "Select a time");
  el("confirm").disabled = !selected || busy;
  const step = selected
    ? el("name").validity.valid && el("email").validity.valid
      ? 2
      : 1
    : 0;
  document
    .querySelectorAll(".steps span")
    .forEach((n, i) =>
      i === step
        ? n.setAttribute("aria-current", "step")
        : n.removeAttribute("aria-current"),
    );
}
const getSlots = (id, date) =>
  api("availability?" + new URLSearchParams({ providerId: id, date }));
async function loadTimes() {
  const ticket = ++version;
  selected = "";
  update();
  el("times").replaceChildren();
  if (!el("date").checkValidity()) {
    note("slotNote", "Choose a day within the next 30 days.", true);
    return;
  }
  note("slotNote", "Checking openings…");
  try {
    const result = await getSlots(el("provider").value, el("date").value);
    if (ticket !== version) return;
    note(
      "slotNote",
      renderTimes("times", result.slots, (t) => {
        selected = t;
        note("bookNote");
        update();
      }),
    );
  } catch (err) {
    if (ticket === version) note("slotNote", err.message, true);
  }
}
let search = 0,
  opening;
async function soon(initial = false) {
  const ticket = ++search;
  opening = null;
  note("next", "Checking openings…");
  try {
    const first = await api("next");
    if (ticket !== search) return;
    if (!first.id) {
      note("next", "No slots in the next 30 days");
      return;
    }
    opening = first;
    note("next", pretty(first.date) + " · " + clock(first.time) + " IST");
    if (initial && version === 0) setDate("date", first.date);
  } catch {
    if (ticket === search) note("next", "View calendar");
  }
}
document.querySelector(".float").onclick = () => {
  if (!opening) return;
  setDate("date", opening.date);
  el("provider").value = opening.id;
};
async function init() {
  try {
    catalog = await api("catalog");
    fill("service", catalog.services);
    fill("provider", catalog.providers);
    range("date", catalog);
    const d = day(catalog.today);
    while ([0, 6].includes(d.getUTCDay())) d.setUTCDate(d.getUTCDate() + 1);
    setDate("date", d.toISOString().slice(0, 10));
    document
      .querySelectorAll(".services")
      .forEach((root) => cards(root, catalog.services, "service"));
    cards(el("advisors"), catalog.providers, "provider");
    el("offline").hidden = true;
    await soon(true);
    route();
  } catch {
    el("offline").hidden = false;
  }
}
el("retry").onclick = init;
for (const id of ["provider", "date"])
  el(id).onchange = () => {
    note("bookNote");
    loadTimes();
  };
for (const id of ["service", "name", "email"])
  el(id).oninput = () => {
    if (catalog) update();
  };
el("reserve").onsubmit = async (e) => {
  e.preventDefault();
  if (!selected || busy) return;
  const body = {
    providerId: +el("provider").value,
    serviceId: +el("service").value,
    startsAt: selected,
    customerName: el("name").value,
    email: el("email").value,
  };
  const info = [
    el("choice").textContent,
    el("who").textContent,
    pretty(selected),
    clock(selected) + " IST",
  ].join(" · ");
  busy = true;
  el("reserve").inert = true;
  update();
  note("bookNote", "Reserving…");
  try {
    const result = await api("bookings", body);
    el("reference").value = result.reference;
    note("summary", info);
    el("name").value = "";
    el("email").value = "";
    selected = "";
    history.replaceState(null, "", "#confirmation");
    show("receipt");
    soon();
  } catch (err) {
    note("bookNote", err.message, true);
    if (err.status === 409) await loadTimes();
  } finally {
    busy = false;
    el("reserve").inert = false;
    update();
  }
};
el("copy").onclick = async () => {
  try {
    await navigator.clipboard.writeText(el("reference").value);
    note("copied", "Reference copied.");
  } catch {
    el("reference").select();
    note(
      "copied",
      "Use your device’s copy command to save the selected reference.",
    );
  }
};
el("cancel").onsubmit = async (e) => {
  e.preventDefault();
  const btn = el("cancel").querySelector("button");
  if (btn.disabled) return;
  btn.disabled = true;
  note("result", "Cancelling…");
  try {
    await api("bookings/cancel", { reference: el("code").value });
    note("result", "Your session is cancelled.");
    el("cancel").reset();
    soon();
  } catch (err) {
    note("result", err.message, true);
  } finally {
    btn.disabled = false;
  }
};
route();
init();
