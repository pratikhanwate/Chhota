const STORAGE_KEY = "chhota.links";
const $ = (id) => document.getElementById(id);

const form = $("form");
const list = $("links");

// The server has no accounts, so "your links" are remembered by this browser only.
function loadLinks() {
  try { return JSON.parse(localStorage.getItem(STORAGE_KEY)) ?? []; } catch { return []; }
}
function saveLinks() {
  try { localStorage.setItem(STORAGE_KEY, JSON.stringify(links)); } catch { /* private mode */ }
}
let links = loadLinks();

function showError(field, message) {
  const box = $(`${field}-error`) ?? $("form-error");
  box.textContent = message;
  $(field)?.setAttribute("aria-invalid", "true");
  $(field)?.focus();
}

function clearErrors() {
  form.querySelectorAll(".error").forEach((e) => (e.textContent = ""));
  form.querySelectorAll("[aria-invalid]").forEach((e) => e.removeAttribute("aria-invalid"));
}

form.addEventListener("submit", async (event) => {
  event.preventDefault();
  clearErrors();

  const days = Number($("expiry").value);
  const button = form.querySelector("button");
  button.disabled = true;

  try {
    const response = await fetch("/api/urls", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({
        longUrl: $("longUrl").value,
        alias: $("alias").value || null,
        expiresAt: days ? new Date(Date.now() + days * 86_400_000).toISOString() : null,
      }),
    });
    const body = await response.json().catch(() => ({}));

    if (response.ok) {
      links = [body, ...links].slice(0, 50);
      saveLinks();
      form.reset();
      render();
      $("status").textContent = `Created ${body.shortUrl}`;
      list.querySelector(".copy").focus();
    } else if (body.errors) {
      for (const [field, messages] of Object.entries(body.errors)) showError(field, messages[0]);
    } else if (response.status === 429) {
      showError("form", "Too many links in the last minute. Wait a moment, then try again.");
    } else {
      showError("form", "The link wasn't created. Try again.");
    }
  } catch {
    showError("form", "Can't reach the server. Check your connection, then try again.");
  } finally {
    button.disabled = false;
  }
});

function render() {
  $("empty").hidden = links.length > 0;
  list.replaceChildren(...links.map(renderLink));
}

function renderLink(link) {
  const item = $("link-template").content.cloneNode(true).firstElementChild;
  const short = item.querySelector(".short");
  short.href = link.shortUrl;
  short.textContent = link.shortUrl.replace(/^https?:\/\//, "");

  const long = item.querySelector(".long");
  long.textContent = link.longUrl;
  long.title = link.longUrl;

  const copy = item.querySelector(".copy");
  copy.addEventListener("click", async () => {
    try {
      await navigator.clipboard.writeText(link.shortUrl);
      copy.textContent = "Copied";
      $("status").textContent = "Copied";
    } catch {
      copy.textContent = "Can't copy";
    }
    setTimeout(() => (copy.textContent = "Copy"), 1500);
  });

  const toggle = item.querySelector(".toggle");
  const stats = item.querySelector(".stats");
  toggle.addEventListener("click", async () => {
    const open = stats.hidden;
    stats.hidden = !open;
    toggle.setAttribute("aria-expanded", String(open));
    toggle.textContent = open ? "Hide clicks" : "Show clicks";
    if (open) await showStats(stats, link.code);
  });
  return item;
}

function el(tag, props = {}, ...children) {
  const node = Object.assign(document.createElement(tag), props);
  node.append(...children);
  return node;
}

const plural = (n) => `${n.toLocaleString()} ${n === 1 ? "click" : "clicks"}`;
const formatDay = (iso) =>
  new Date(`${iso}T00:00:00Z`).toLocaleDateString(undefined, { day: "numeric", month: "short", timeZone: "UTC" });

async function showStats(box, code) {
  box.textContent = "Loading clicks";
  let data;
  try {
    const response = await fetch(`/api/urls/${encodeURIComponent(code)}/stats`);
    if (response.status === 404) {
      box.textContent = "This link no longer exists on the server.";
      return;
    }
    if (!response.ok) throw new Error(response.statusText);
    data = await response.json();
  } catch {
    box.textContent = "Clicks couldn't be loaded. Hide and show them to try again.";
    return;
  }

  const { total, days, referrers } = data.clicks;
  if (total === 0) {
    box.textContent = "No clicks yet. New clicks take a second or two to appear.";
    return;
  }

  const max = Math.max(...days.map((d) => d.clicks), 1);
  const chart = el("div", { className: "chart" }, ...days.map((d) => {
    const label = `${formatDay(d.day)}: ${plural(d.clicks)}`;
    const bar = el("i");
    bar.style.height = d.clicks ? `max(4px, ${(d.clicks / max) * 100}%)` : "0";
    const day = el("div", { className: "day", tabIndex: 0 }, bar, el("span", { className: "tip", textContent: label }));
    day.setAttribute("role", "img");
    day.setAttribute("aria-label", label);
    return day;
  }));

  box.replaceChildren(
    el("section", {},
      el("h3", { textContent: `${plural(total)} in total, last 14 days shown` }),
      chart,
      el("div", { className: "axis" },
        el("span", { textContent: formatDay(days[0].day) }),
        el("span", { textContent: formatDay(days.at(-1).day) }))),
    el("section", {},
      el("h3", { textContent: "Where clicks came from" }),
      el("table", { className: "sources" }, el("tbody", {}, ...referrers.map((r) =>
        el("tr", {}, el("td", { textContent: r.referrer }), el("td", { textContent: r.clicks.toLocaleString() })))))),
  );
}

render();
