function toggleSidebar(){ document.getElementById("sidebar")?.classList.toggle("open"); }
document.addEventListener("keydown", event => {
  if (event.key !== "/" || event.ctrlKey || event.metaKey || event.altKey) return;
  const active = document.activeElement;
  if (active && ["INPUT", "TEXTAREA", "SELECT"].includes(active.tagName)) return;
  const search = document.querySelector(".top-search input");
  if (search) { event.preventDefault(); search.focus(); search.select(); }
});
document.querySelectorAll(".cms-tabs").forEach(tabset => {
  const activate = target => {
    const container = tabset.parentElement;
    const button = container.querySelector(`.cms-tabs [data-tab="${target}"]`);
    const panel = container.querySelector("#tab-" + target);
    if (!button || !panel) return;
    container.querySelectorAll(".tab").forEach(x => x.classList.remove("active"));
    container.querySelectorAll(".tab-panel").forEach(x => x.classList.remove("active"));
    button.classList.add("active");
    panel.classList.add("active");
  };
  tabset.addEventListener("click", e => {
    const button = e.target.closest("[data-tab]"); if(!button) return;
    activate(button.dataset.tab);
    history.replaceState(null, "", "#tab-" + button.dataset.tab);
  });
  const initialTab = location.hash.startsWith("#tab-") ? location.hash.slice(5) : "";
  if (initialTab) activate(initialTab);
});
document.querySelectorAll(".tab-jump").forEach(button => {
  button.addEventListener("click", () => {
    const target = button.dataset.targetTab;
    const container = button.closest(".card");
    container?.querySelector(`.cms-tabs [data-tab="${target}"]`)?.click();
  });
});

document.querySelectorAll("[data-live-region][data-live-url]").forEach(region => {
  const interval = Number(region.dataset.liveInterval || 3500);
  let lastHtml = region.innerHTML.trim();
  let busy = false;
  const refresh = async () => {
    if (busy || document.hidden) return;
    const active = document.activeElement;
    if (active && region.contains(active) && ["INPUT", "SELECT", "TEXTAREA", "BUTTON"].includes(active.tagName)) return;
    busy = true;
    try {
      const response = await fetch(region.dataset.liveUrl, { cache: "no-store", headers: { "X-Requested-With": "XMLHttpRequest" } });
      if (response.redirected && response.url.includes("/Account/Login")) return;
      if (!response.ok) return;
      const html = (await response.text()).trim();
      if (html && html !== lastHtml) {
        region.innerHTML = html;
        lastHtml = html;
        region.classList.add("live-region-updated");
        window.setTimeout(() => region.classList.remove("live-region-updated"), 900);
      }
    } catch {
      // Live refresh is best-effort; the normal page still works if polling fails.
    } finally {
      busy = false;
    }
  };
  window.setInterval(refresh, interval);
  window.setTimeout(refresh, 900);
});

const requestContextMenu = document.querySelector("[data-request-context-menu]");
if (requestContextMenu) {
  const hideRequestContextMenu = () => {
    requestContextMenu.hidden = true;
    requestContextMenu.removeAttribute("data-open");
  };
  const showRequestContextMenu = (row, clientX, clientY) => {
    requestContextMenu.querySelector("[data-context-details]").href = row.dataset.detailsUrl;
    requestContextMenu.querySelector("[data-context-handoff]").href = row.dataset.handoffUrl;
    requestContextMenu.querySelector("[data-context-edit]").href = row.dataset.editUrl;
    requestContextMenu.hidden = false;
    requestContextMenu.setAttribute("data-open", "true");

    const margin = 10;
    const width = requestContextMenu.offsetWidth;
    const height = requestContextMenu.offsetHeight;
    requestContextMenu.style.left = `${Math.max(margin, Math.min(clientX, window.innerWidth - width - margin))}px`;
    requestContextMenu.style.top = `${Math.max(margin, Math.min(clientY, window.innerHeight - height - margin))}px`;
    requestContextMenu.querySelector("a")?.focus();
  };

  document.addEventListener("contextmenu", event => {
    const row = event.target.closest("[data-request-context]");
    if (!row) { hideRequestContextMenu(); return; }
    event.preventDefault();
    showRequestContextMenu(row, event.clientX, event.clientY);
  });
  document.addEventListener("keydown", event => {
    if (event.key === "Escape") hideRequestContextMenu();
    if (event.key !== "F10" || !event.shiftKey) return;
    const row = document.activeElement?.closest?.("[data-request-context]");
    if (!row) return;
    event.preventDefault();
    const bounds = row.getBoundingClientRect();
    showRequestContextMenu(row, bounds.left + Math.min(bounds.width - 20, 220), bounds.top + 38);
  });
  document.addEventListener("click", event => {
    if (!requestContextMenu.contains(event.target)) hideRequestContextMenu();
  });
  window.addEventListener("resize", hideRequestContextMenu);
  window.addEventListener("scroll", hideRequestContextMenu, true);
}
