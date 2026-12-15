import {
  el,
  node,
  api,
  pretty,
  clock,
  fill,
  range,
  setDate,
  note,
  renderTimes,
} from "./common.js";
let catalog,
  account,
  selection,
  visit,
  serial = 0,
  lookup = 0;
function signOut(msg = "") {
  account = null;
  serial++;
  lookup++;
  el("desk").hidden = el("logout").hidden = true;
  el("access").hidden = false;
  el("rows").replaceChildren();
  el("blocks").replaceChildren();
  el("check").close();
  note("details");
  note("session");
  note("loginMsg", msg, !!msg);
  el("password").value = "";
  el("reason").value = "";
  visit = null;
}
function error(id, err) {
  if (err.status === 401 && account) signOut("Please sign in again.");
  else note(id, err.message, true);
}
function signIn(user) {
  account = user;
  el("password").value = "";
  el("desk").hidden = el("logout").hidden = false;
  el("access").hidden = true;
  el("demoHint").hidden = !user.guest;
  note("session", user.username);
  el("filters").reset();
  setDate("from", catalog.today);
  setDate("to", catalog.lastDate);
  el("reason").readOnly = user.guest;
  el("reason").value = user.guest ? "Blocked in the demo" : "";
  note("blockMsg");
  switchTab(false);
}
async function login(guest) {
  el("enter").disabled = el("guest").disabled = true;
  note("loginMsg", "Signing in…");
  try {
    const user = await api(
      guest ? "staff/demo" : "staff/login",
      guest
        ? {}
        : { username: el("username").value, password: el("password").value },
    );
    signIn(user);
  } catch (err) {
    error("loginMsg", err);
  } finally {
    el("enter").disabled = el("guest").disabled = false;
  }
}
el("login").onsubmit = (e) => {
  e.preventDefault();
  login(false);
};
el("guest").onclick = () => login(true);
el("logout").onclick = async () => {
  try {
    await api("staff/logout", {});
    signOut();
  } catch {
    signOut(
      "Sign-out could not be verified. Close the browser to end this session.",
    );
  }
};
function switchTab(hours) {
  el("visits").setAttribute("aria-pressed", String(!hours));
  el("hours").setAttribute("aria-pressed", String(hours));
  el("schedule").hidden = hours;
  el("availability").hidden = !hours;
  if (hours) loadBlocks();
  else loadRows();
}
el("visits").onclick = () => switchTab(false);
el("hours").onclick = () => switchTab(true);
el("filters").onsubmit = (e) => {
  e.preventDefault();
  loadRows();
};
function row(item) {
  const tr = node("tr");
  const client = node("span", item.customerName);
  if (item.email) client.append(node("small", item.email));
  const action = node("button", "Cancel", "link");
  action.onclick = () => {
    visit = item;
    note(
      "details",
      item.customerName +
        " · " +
        pretty(item.startsAt) +
        " · " +
        clock(item.startsAt) +
        " IST",
    );
    note("changeMsg");
    el("check").showModal();
  };
  const labels = ["Client", "Session", "Advisor", "Date (IST)", "Status", ""];
  const values = [
    client,
    catalog.services.find((s) => s.id === item.serviceId).name,
    catalog.providers.find((s) => s.id === item.providerId).name,
    pretty(item.startsAt) + " · " + clock(item.startsAt),
    { active: "Upcoming", completed: "Completed", cancelled: "Cancelled" }[
      item.status
    ],
    item.canCancel ? action : "—",
  ];
  values.forEach((v, i) => {
    const td = node("td");
    td.dataset.label = labels[i];
    td.append(v);
    tr.append(td);
  });
  return tr;
}
async function loadRows() {
  const token = ++serial;
  const query = new URLSearchParams({
    from: el("from").value,
    to: el("to").value,
    status: el("status").value,
  });
  if (el("person").value) query.set("providerId", el("person").value);
  note("rowsMsg", "Loading appointments…");
  el("list").hidden = true;
  el("rows").replaceChildren();
  for (const id of ["total", "upcoming", "completed", "cancelled"])
    note(id, "—");
  try {
    const result = await api("staff/appointments?" + query);
    if (token !== serial) return;
    for (const [key, value] of Object.entries(result.counts)) note(key, value);
    const items = result.appointments;
    el("rows").replaceChildren(...items.map(row));
    el("list").hidden = !items.length;
    note(
      "rowsMsg",
      items.length
        ? "Showing " +
            items.length +
            " · Totals include all statuses for the selected dates and advisor."
        : "No matches. Try different dates, advisor or status.",
    );
  } catch (err) {
    if (token === serial) error("rowsMsg", err);
  }
}
el("keep").onclick = () => el("check").close();
el("remove").onclick = async () => {
  el("remove").disabled = true;
  try {
    await api("staff/appointments/" + visit.id + "/cancel", {});
    el("check").close();
    loadRows();
  } catch (err) {
    error("changeMsg", err);
  } finally {
    el("remove").disabled = false;
  }
};
function blockLine(block) {
  const div = node("div", null, "row block");
  div.append(node("div", clock(block.startsAt) + " IST · " + block.reason));
  if (block.canRelease) {
    const btn = node("button", "Release", "link");
    btn.onclick = async () => {
      btn.disabled = true;
      try {
        await api("staff/blocks/" + block.id + "/release", {});
        note("blockMsg", "Time released.");
        loadBlocks();
      } catch (err) {
        error("blockMsg", err);
        btn.disabled = false;
      }
    };
    div.append(btn);
  }
  return div;
}
async function loadBlocks() {
  const ticket = ++lookup;
  selection = null;
  el("blockBtn").disabled = true;
  el("times").replaceChildren();
  el("blocks").replaceChildren();
  if (!el("day").checkValidity()) {
    note("openMsg", "Choose a date in the booking window.", true);
    return;
  }
  const query = new URLSearchParams({
    providerId: el("advisor").value,
    date: el("day").value,
  });
  note("openMsg", "Loading hours…");
  try {
    const [hours, blocked] = await Promise.all([
      api("availability?" + query),
      api("staff/blocks?" + query),
    ]);
    if (ticket !== lookup) return;
    note(
      "openMsg",
      renderTimes("times", hours.slots, (t) => {
        selection = { providerId: +hours.providerId, startsAt: t };
        el("blockBtn").disabled = false;
        note("blockMsg");
      }),
    );
    el("blocks").replaceChildren(...blocked.blocks.map(blockLine));
    if (!blocked.blocks.length)
      el("blocks").append(node("p", "No blocks for this day."));
  } catch (err) {
    if (ticket === lookup) error("openMsg", err);
  }
}
for (const id of ["advisor", "day"])
  el(id).onchange = () => {
    note("blockMsg");
    loadBlocks();
  };
el("blockForm").onsubmit = async (e) => {
  e.preventDefault();
  if (!selection || el("blockBtn").disabled) return;
  el("blockBtn").disabled = true;
  try {
    await api("staff/blocks", { ...selection, reason: el("reason").value });
    note("blockMsg", "Time blocked.");
    if (!account.guest) el("reason").value = "";
  } catch (err) {
    error("blockMsg", err);
  } finally {
    if (account) loadBlocks();
  }
};
async function start() {
  try {
    catalog = await api("catalog");
    fill("person", catalog.providers, true);
    fill("advisor", catalog.providers);
    range("day", catalog);
    el("guest").hidden = !catalog.demo;
    if (!catalog.signedIn) return;
    const user = await api("staff/session");
    signIn(user);
  } catch (err) {
    if (err.status !== 401) error("loginMsg", err);
  } finally {
    el("enter").disabled = !catalog;
  }
}
start();
