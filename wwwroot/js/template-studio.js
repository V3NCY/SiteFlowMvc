(() => {
  const form = document.getElementById("templateStudioForm");
  if (!form) return;

  const frame = form.querySelector("[data-studio-frame]");
  const frameShell = form.querySelector("[data-studio-frame-shell]");
  const htmlCode = form.querySelector('[data-studio-code="html"]');
  const cssCode = form.querySelector('[data-studio-code="css"]');
  const jsCode = form.querySelector('[data-studio-code="javascript"]');
  let selectedSection = null;
  let draggedSection = null;
  let imported = Boolean(htmlCode.value.trim());

  const cleanVisualHtml = () => {
    const doc = frame.contentDocument;
    if (!doc?.body) return htmlCode.value;
    const clone = doc.body.cloneNode(true);
    clone.querySelectorAll("[data-studio-runtime]").forEach(node => node.remove());
    clone.querySelectorAll("[contenteditable], [draggable], [data-studio-selected]").forEach(node => {
      node.removeAttribute("contenteditable");
      node.removeAttribute("draggable");
      node.removeAttribute("data-studio-selected");
    });
    clone.querySelectorAll(".studio-selected-section").forEach(node => node.classList.remove("studio-selected-section"));
    return clone.innerHTML.trim();
  };

  const syncVisualToCode = () => {
    if (frame.dataset.ready === "true") htmlCode.value = cleanVisualHtml();
  };

  const bindVisualEditing = () => {
    const doc = frame.contentDocument;
    if (!doc?.body) return;
    frame.dataset.ready = "true";
    doc.body.contentEditable = "true";
    [...doc.body.children].forEach(section => section.draggable = true);
    doc.querySelectorAll("a,button,form").forEach(node => node.addEventListener("click", event => event.preventDefault()));

    doc.body.addEventListener("click", event => {
      const section = event.target.closest("body > *");
      if (!section) return;
      selectedSection?.classList.remove("studio-selected-section");
      selectedSection = section;
      selectedSection.classList.add("studio-selected-section");
    });
    doc.body.addEventListener("input", syncVisualToCode);
    doc.body.addEventListener("dragstart", event => {
      draggedSection = event.target.closest("body > *");
      if (draggedSection) event.dataTransfer.effectAllowed = "move";
    });
    doc.body.addEventListener("dragover", event => {
      event.preventDefault();
      if (!draggedSection) return;
      const target = event.target.closest("body > *");
      if (!target || target === draggedSection) return;
      const bounds = target.getBoundingClientRect();
      target.parentElement.insertBefore(draggedSection, event.clientY < bounds.top + bounds.height / 2 ? target : target.nextSibling);
    });
    doc.body.addEventListener("dragend", () => {
      draggedSection = null;
      syncVisualToCode();
    });
  };

  const renderFromCode = () => {
    selectedSection = null;
    frame.dataset.ready = "false";
    const customJavaScript = jsCode.value.replaceAll("</script>", "<\\/script>");
    frame.srcdoc = `<!doctype html><html><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><link rel="stylesheet" href="/css/template-preview.css"><style>:root{--tp-accent:${form.dataset.accent};}${cssCode.value}.studio-selected-section{outline:3px solid #6366f1!important;outline-offset:-3px!important}</style></head><body class="${form.dataset.bodyClass}">${htmlCode.value}<script data-studio-runtime>${customJavaScript}<\/script></body></html>`;
  };

  frame.addEventListener("load", () => {
    if (!imported && !htmlCode.value.trim() && !frame.srcdoc) {
      const doc = frame.contentDocument;
      if (!doc?.body) return;
      const clone = doc.body.cloneNode(true);
      clone.querySelector(".tp-preview-footer")?.remove();
      clone.querySelectorAll("script").forEach(node => node.remove());
      htmlCode.value = clone.innerHTML.trim();
      imported = true;
      renderFromCode();
      return;
    }
    bindVisualEditing();
  });

  form.querySelectorAll("[data-studio-tab]").forEach(button => button.addEventListener("click", () => {
    if (button.dataset.studioTab !== "visual") syncVisualToCode();
    form.querySelectorAll("[data-studio-tab]").forEach(item => item.classList.toggle("active", item === button));
    form.querySelectorAll("[data-studio-panel]").forEach(panel => panel.classList.toggle("active", panel.dataset.studioPanel === button.dataset.studioTab));
    if (button.dataset.studioTab === "visual") renderFromCode();
  }));

  form.querySelectorAll("[data-studio-device]").forEach(button => button.addEventListener("click", () => {
    form.querySelectorAll("[data-studio-device]").forEach(item => item.classList.toggle("active", item === button));
    frameShell.className = `studio-frame-shell ${button.dataset.studioDevice}`;
  }));

  form.querySelector("[data-studio-apply]")?.addEventListener("click", () => {
    form.querySelector('[data-studio-tab="visual"]').click();
  });

  form.querySelector("[data-studio-add-section]")?.addEventListener("click", () => {
    const doc = frame.contentDocument;
    if (!doc?.body) return;
    const section = doc.createElement("section");
    section.className = "tp-editorial-intro";
    section.innerHTML = "<div><span class=\"tp-number\">+</span><small>Нова секция</small></div><h2>Добавете заглавие</h2><p>Редактирайте свободно текста и структурата.</p>";
    section.draggable = true;
    doc.body.appendChild(section);
    syncVisualToCode();
  });

  form.querySelector("[data-studio-delete-section]")?.addEventListener("click", () => {
    if (!selectedSection) return;
    selectedSection.remove();
    selectedSection = null;
    syncVisualToCode();
  });

  let renderTimer;
  [cssCode, jsCode].forEach(editor => editor.addEventListener("input", () => {
    window.clearTimeout(renderTimer);
    renderTimer = window.setTimeout(renderFromCode, 450);
  }));
  form.addEventListener("submit", syncVisualToCode);

  if (htmlCode.value.trim()) renderFromCode();
  else frame.src = form.dataset.previewUrl;
})();
