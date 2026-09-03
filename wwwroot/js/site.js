function toggleSidebar(){ document.getElementById("sidebar")?.classList.toggle("open"); }
document.querySelectorAll(".cms-tabs").forEach(tabset => {
  tabset.addEventListener("click", e => {
    const button = e.target.closest("[data-tab]"); if(!button) return;
    const container = tabset.parentElement;
    container.querySelectorAll(".tab").forEach(x => x.classList.remove("active"));
    container.querySelectorAll(".tab-panel").forEach(x => x.classList.remove("active"));
    button.classList.add("active");
    container.querySelector("#tab-" + button.dataset.tab)?.classList.add("active");
  });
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
