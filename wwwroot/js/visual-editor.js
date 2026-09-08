(() => {
  const canvas = document.getElementById("builderCanvas");
  const form = document.getElementById("builderForm");
  const htmlField = document.getElementById("builderHtml");
  const empty = document.getElementById("builderEmpty");
  const inspector = document.getElementById("builderInspector");
  const pageHtmlCode = document.querySelector("[data-page-html-code]");
  const media = window.siteflowBuilderMedia || { images: [], videos: [], files: [] };
  if (!canvas || !form || !htmlField) return;

  let selectedBlock = null;
  let selectedMediaTarget = null;
  let dragged = null;

  const escapeHtml = value => String(value ?? "")
    .replaceAll("&", "&amp;")
    .replaceAll("<", "&lt;")
    .replaceAll(">", "&gt;")
    .replaceAll('"', "&quot;");
  const first = (items, fallback = "") => items[0]?.url || items[0]?.Url || fallback;
  const fileName = item => item.fileName || item.FileName || "Файл";
  const fileUrl = item => item.url || item.Url || "#";
  const fallbackImage = "https://images.unsplash.com/photo-1509062522246-3755977927d7?auto=format&fit=crop&w=1400&q=80";

  function block(type) {
    const image = first(media.images, fallbackImage);
    const secondImage = first(media.images.slice(1), image);
    const thirdImage = first(media.images.slice(2), image);
    const video = first(media.videos, "");
    const fileItems = media.files.slice(0, 6);

    if (type === "hero") {
      return `<section class="sf-block sf-hero tone-soft" data-sf-block="hero"><div><span contenteditable="true">Новини и събития</span><h2 contenteditable="true">Добре дошли в нашата институция</h2><p contenteditable="true">Добавете кратко представяне, мисия или важен акцент за родители и ученици.</p><a href="#contacts" contenteditable="true">Свържете се с нас</a></div><img src="${escapeHtml(image)}" alt="" loading="lazy" /></section>`;
    }

    if (type === "text") {
      return `<section class="sf-block sf-text" data-sf-block="text"><h2 contenteditable="true">Заглавие на секцията</h2><p contenteditable="true">Напишете съдържание свободно. Може да добавяте текст, списъци и връзки.</p></section>`;
    }

    if (type === "image") {
      return `<section class="sf-block sf-image" data-sf-block="image"><img src="${escapeHtml(image)}" alt="" loading="lazy" /><p contenteditable="true">Кратко описание към снимката.</p></section>`;
    }

    if (type === "gallery") return galleryBlock("grid");

    if (type === "video") {
      return `<section class="sf-block sf-video" data-sf-block="video">${video ? `<video src="${escapeHtml(video)}" controls preload="metadata"></video>` : `<div class="sf-placeholder">Качете видео в Галерия и го поставете тук.</div>`}<h2 contenteditable="true">Видео секция</h2><p contenteditable="true">Добавете описание към видеото.</p></section>`;
    }

    if (type === "files") return filesBlock("cards", fileItems);

    if (type === "cards") {
      return `<section class="sf-block sf-cards" data-sf-block="cards"><div class="sf-block-head"><div><span contenteditable="true">Предимства</span><h2 contenteditable="true">Какво предлагаме</h2></div><select data-card-layout><option value="3">3 карти</option><option value="2">2 карти</option></select></div><div class="sf-card-grid cols-3"><article><img src="${escapeHtml(image)}" alt="" loading="lazy" /><h3 contenteditable="true">Съвременна среда</h3><p contenteditable="true">Опишете кабинети, занимални, спортна база или STEM пространство.</p></article><article><img src="${escapeHtml(secondImage)}" alt="" loading="lazy" /><h3 contenteditable="true">Екип от специалисти</h3><p contenteditable="true">Представете учители, възпитатели и педагогически подход.</p></article><article><img src="${escapeHtml(thirdImage)}" alt="" loading="lazy" /><h3 contenteditable="true">Активен живот</h3><p contenteditable="true">Добавете клубове, олимпиади, събития или работа с родители.</p></article></div></section>`;
    }

    if (type === "columns") {
      return `<section class="sf-block sf-columns" data-sf-block="columns"><div class="sf-columns-grid"><div><span contenteditable="true">За нас</span><h2 contenteditable="true">Образование с грижа и посока</h2><p contenteditable="true">Разкажете накратко за институцията, историята и ценностите.</p></div><div><h3 contenteditable="true">Бързи акценти</h3><ul><li contenteditable="true">Прием и документи</li><li contenteditable="true">Програми и профили</li><li contenteditable="true">Календар и събития</li></ul></div></div></section>`;
    }

    if (type === "quote") {
      return `<section class="sf-block sf-quote tone-accent" data-sf-block="quote"><p contenteditable="true">"Вярваме, че всяко дете има свой ритъм, талант и нужда от подкрепяща среда."</p><strong contenteditable="true">Директор на институцията</strong></section>`;
    }

    if (type === "accordion") {
      return `<section class="sf-block sf-accordion" data-sf-block="accordion"><h2 contenteditable="true">Често задавани въпроси</h2><details open><summary contenteditable="true">Как става приемът?</summary><p contenteditable="true">Добавете условия, срокове и нужни документи.</p></details><details><summary contenteditable="true">Какви документи са нужни?</summary><p contenteditable="true">Опишете изискванията ясно и кратко.</p></details><details><summary contenteditable="true">Как можем да се свържем?</summary><p contenteditable="true">Добавете телефон, имейл или форма за контакт.</p></details></section>`;
    }

    if (type === "contact") {
      return `<section class="sf-block sf-contact" data-sf-block="contact" id="contacts"><div><span contenteditable="true">Контакти</span><h2 contenteditable="true">Свържете се с нас</h2><p contenteditable="true">Добавете адрес, работно време и удобни канали за връзка.</p></div><div class="sf-contact-grid"><a href="tel:+359000000000" contenteditable="true">+359 00 000 0000</a><a href="mailto:office@example.bg" contenteditable="true">office@example.bg</a><a href="#" contenteditable="true">Вижте карта</a></div></section>`;
    }

    if (type === "cta") {
      return `<section class="sf-block sf-cta" data-sf-block="cta"><h2 contenteditable="true">Нуждаете се от повече информация?</h2><p contenteditable="true">Свържете се с нас за прием, документи или въпроси.</p><a href="#contacts" contenteditable="true">Свържете се</a></section>`;
    }

    return "";
  }

  function galleryBlock(mode) {
    const items = media.images.slice(0, 8);
    const images = items.length
      ? items.map(x => `<img src="${escapeHtml(fileUrl(x))}" alt="${escapeHtml(fileName(x))}" loading="lazy" />`).join("")
      : `<div class="sf-placeholder">Качете снимки в Галерия.</div>`;
    return `<section class="sf-block sf-gallery ${mode === "masonry" ? "masonry" : ""}" data-sf-block="gallery"><div class="sf-block-head"><div><span contenteditable="true">Снимки</span><h2 contenteditable="true">Галерия</h2></div><select data-gallery-mode><option value="grid" ${mode === "grid" ? "selected" : ""}>Подредена решетка</option><option value="masonry" ${mode === "masonry" ? "selected" : ""}>Жива мозайка</option></select></div><div class="sf-gallery-grid">${images}</div></section>`;
  }

  function filesBlock(mode, items = media.files.slice(0, 8)) {
    const content = items.length
      ? items.map(x => fileLink(x)).join("")
      : `<div class="sf-placeholder">Качете файлове в Галерия.</div>`;
    return `<section class="sf-block sf-files ${mode === "text" ? "text-list" : ""}" data-sf-block="files"><div class="sf-block-head"><div><span contenteditable="true">Документи</span><h2 contenteditable="true">Файлове</h2></div><select data-files-mode><option value="cards" ${mode === "cards" ? "selected" : ""}>Като карти</option><option value="text" ${mode === "text" ? "selected" : ""}>Като текстов списък</option></select></div><div class="sf-file-list">${content}</div></section>`;
  }

  function fileLink(item) {
    return `<a class="sf-file" href="${escapeHtml(fileUrl(item))}" target="_blank"><strong>${escapeHtml(fileName(item))}</strong><span>Отвори файл</span></a>`;
  }

  function normalizeBlocks() {
    canvas.querySelectorAll(".builder-block-toolbar").forEach(x => x.remove());
    canvas.querySelectorAll(".sf-block").forEach(section => {
      section.setAttribute("draggable", "true");
      section.dataset.editorReady = "true";
      section.querySelectorAll("h1,h2,h3,p,span,strong,li,summary,a").forEach(node => {
        if (!node.closest(".builder-block-toolbar") && !node.matches(".sf-file")) node.setAttribute("contenteditable", "true");
      });
      if (!section.querySelector(":scope > .builder-block-toolbar")) {
        const toolbar = document.getElementById("builderBlockToolbar").content.firstElementChild.cloneNode(true);
        section.prepend(toolbar);
      }
    });
    empty.hidden = canvas.querySelectorAll(".sf-block").length > 0;
    if (selectedBlock && !canvas.contains(selectedBlock)) selectBlock(canvas.querySelector(".sf-block"));
    refreshSelection();
  }

  function cleanHtml() {
    const clone = canvas.cloneNode(true);
    clone.querySelectorAll(".builder-block-toolbar").forEach(x => x.remove());
    clone.querySelectorAll(".selected, .media-target").forEach(x => x.classList.remove("selected", "media-target"));
    clone.querySelectorAll("[draggable]").forEach(x => x.removeAttribute("draggable"));
    clone.querySelectorAll("[data-editor-ready]").forEach(x => delete x.dataset.editorReady);
    clone.querySelectorAll("[contenteditable]").forEach(x => x.removeAttribute("contenteditable"));
    return clone.innerHTML.trim();
  }

  function selectBlock(section) {
    selectedBlock = section || null;
    selectedMediaTarget = null;
    refreshSelection();
    updateInspector();
  }

  function refreshSelection() {
    canvas.querySelectorAll(".sf-block").forEach(section => section.classList.toggle("selected", section === selectedBlock));
    canvas.querySelectorAll(".media-target").forEach(node => node.classList.toggle("media-target", node === selectedMediaTarget));
  }

  function updateInspector() {
    if (!inspector) return;
    const emptyState = inspector.querySelector("[data-inspector-empty]");
    const controls = inspector.querySelector("[data-inspector-controls]");
    if (!selectedBlock) {
      emptyState.hidden = false;
      controls.hidden = true;
      return;
    }

    emptyState.hidden = true;
    controls.hidden = false;
    const tone = [...selectedBlock.classList].find(x => x.startsWith("tone-")) || "tone-default";
    inspector.querySelector("[data-inspector-bg]").value = tone;
    inspector.querySelector("[data-inspector-padding]").value = parseInt(selectedBlock.style.padding || "28", 10);
    inspector.querySelector("[data-inspector-align]").value = selectedBlock.style.textAlign || "left";
    inspector.querySelector("[data-inspector-radius]").value = parseInt(selectedBlock.style.borderRadius || "18", 10);
  }

  function applyInspectorChange(target) {
    if (!selectedBlock) return;
    if (target.matches("[data-inspector-bg]")) {
      selectedBlock.classList.remove("tone-default", "tone-soft", "tone-dark", "tone-accent", "tone-clean");
      selectedBlock.classList.add(target.value);
    }
    if (target.matches("[data-inspector-padding]")) selectedBlock.style.padding = `${target.value}px`;
    if (target.matches("[data-inspector-align]")) selectedBlock.style.textAlign = target.value;
    if (target.matches("[data-inspector-radius]")) selectedBlock.style.borderRadius = `${target.value}px`;
  }

  function addMediaToSelection(button) {
    const item = {
      url: button.dataset.url,
      fileName: button.dataset.name || "Файл"
    };
    const kind = button.dataset.kind;

    if (selectedMediaTarget && kind === "image" && selectedMediaTarget.matches("img")) {
      selectedMediaTarget.src = item.url;
      selectedMediaTarget.alt = item.fileName;
      return;
    }

    if (selectedMediaTarget && kind === "video" && selectedMediaTarget.matches("video")) {
      selectedMediaTarget.src = item.url;
      selectedMediaTarget.load();
      return;
    }

    if (selectedBlock?.matches(".sf-gallery") && kind === "image") {
      const grid = selectedBlock.querySelector(".sf-gallery-grid");
      grid.querySelector(".sf-placeholder")?.remove();
      grid.insertAdjacentHTML("beforeend", `<img src="${escapeHtml(item.url)}" alt="${escapeHtml(item.fileName)}" loading="lazy" />`);
      return;
    }

    if (selectedBlock?.matches(".sf-files") && kind === "file") {
      const list = selectedBlock.querySelector(".sf-file-list");
      list.querySelector(".sf-placeholder")?.remove();
      list.insertAdjacentHTML("beforeend", fileLink(item));
      return;
    }

    const type = kind === "video" ? "video" : kind === "file" ? "files" : "image";
    canvas.insertAdjacentHTML("beforeend", block(type));
    normalizeBlocks();
    selectBlock(canvas.lastElementChild);
  }

  document.querySelectorAll("[data-add-block]").forEach(button => {
    button.addEventListener("click", () => {
      canvas.insertAdjacentHTML("beforeend", block(button.dataset.addBlock));
      normalizeBlocks();
      selectBlock(canvas.lastElementChild);
    });
  });

  document.querySelectorAll(".builder-media-item").forEach(button => {
    button.addEventListener("click", () => addMediaToSelection(button));
  });

  inspector?.addEventListener("input", e => applyInspectorChange(e.target));
  inspector?.addEventListener("change", e => applyInspectorChange(e.target));

  canvas.addEventListener("click", e => {
    const target = e.target;
    const section = target.closest(".sf-block");
    if (!section) return;

    if (target.closest("[data-block-delete]")) {
      const next = section.nextElementSibling || section.previousElementSibling;
      section.remove();
      normalizeBlocks();
      selectBlock(next?.matches(".sf-block") ? next : canvas.querySelector(".sf-block"));
      return;
    }

    if (target.closest("[data-block-duplicate]")) {
      section.insertAdjacentHTML("afterend", section.outerHTML);
      normalizeBlocks();
      selectBlock(section.nextElementSibling);
      return;
    }

    if (target.closest("[data-block-up]") && section.previousElementSibling) section.previousElementSibling.before(section);
    if (target.closest("[data-block-down]") && section.nextElementSibling) section.nextElementSibling.after(section);

    selectBlock(section);

    if (target.matches("img, video")) {
      selectedMediaTarget = target;
      refreshSelection();
    }
  });

  canvas.addEventListener("change", e => {
    if (e.target.matches("[data-gallery-mode]")) {
      const section = e.target.closest(".sf-gallery");
      section.classList.toggle("masonry", e.target.value === "masonry");
    }
    if (e.target.matches("[data-files-mode]")) {
      const section = e.target.closest(".sf-files");
      section.classList.toggle("text-list", e.target.value === "text");
    }
    if (e.target.matches("[data-card-layout]")) {
      const grid = e.target.closest(".sf-cards")?.querySelector(".sf-card-grid");
      if (grid) {
        grid.classList.remove("cols-2", "cols-3");
        grid.classList.add(e.target.value === "2" ? "cols-2" : "cols-3");
      }
    }
  });

  canvas.addEventListener("dragstart", e => {
    dragged = e.target.closest(".sf-block");
    if (dragged) dragged.classList.add("dragging");
  });

  canvas.addEventListener("dragend", () => {
    dragged?.classList.remove("dragging");
    dragged = null;
  });

  canvas.addEventListener("dragover", e => {
    e.preventDefault();
    if (!dragged) return;
    const after = [...canvas.querySelectorAll(".sf-block:not(.dragging)")].find(item => e.clientY < item.getBoundingClientRect().top + item.offsetHeight / 2);
    if (after) canvas.insertBefore(dragged, after);
    else canvas.appendChild(dragged);
  });

  document.querySelectorAll("[data-builder-device]").forEach(button => {
    button.addEventListener("click", () => {
      document.querySelectorAll("[data-builder-device]").forEach(x => x.classList.remove("active"));
      button.classList.add("active");
      document.getElementById("builderStage").className = `builder-stage ${button.dataset.builderDevice}`;
    });
  });

  document.querySelectorAll("[data-site-editor-mode]").forEach(button => {
    button.addEventListener("click", () => {
      const mode = button.dataset.siteEditorMode;
      if (mode !== "visual" && pageHtmlCode) pageHtmlCode.value = cleanHtml();
      if (mode === "visual" && pageHtmlCode) {
        canvas.innerHTML = pageHtmlCode.value;
        normalizeBlocks();
        selectBlock(canvas.querySelector(".sf-block"));
      }
      document.querySelectorAll("[data-site-editor-mode]").forEach(item => item.classList.toggle("active", item === button));
      document.querySelectorAll("[data-site-editor-panel]").forEach(panel => panel.classList.toggle("active", panel.dataset.siteEditorPanel === mode));
    });
  });

  document.querySelector("[data-apply-page-html]")?.addEventListener("click", () => {
    document.querySelector('[data-site-editor-mode="visual"]')?.click();
  });

  form.addEventListener("submit", () => {
    const htmlModeActive = document.querySelector('[data-site-editor-mode="html"].active');
    htmlField.value = htmlModeActive && pageHtmlCode ? pageHtmlCode.value.trim() : cleanHtml();
    if (pageHtmlCode) pageHtmlCode.value = htmlField.value;
  });

  if (!canvas.querySelector(".sf-block") && canvas.textContent.trim()) {
    canvas.innerHTML = `<section class="sf-block sf-text" data-sf-block="text">${canvas.innerHTML}</section>`;
  }

  normalizeBlocks();
  selectBlock(canvas.querySelector(".sf-block"));
})();
