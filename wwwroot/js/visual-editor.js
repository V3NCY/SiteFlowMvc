(() => {
  const canvas = document.getElementById("builderCanvas");
  const form = document.getElementById("builderForm");
  const htmlField = document.getElementById("builderHtml");
  const empty = document.getElementById("builderEmpty");
  const inspector = document.getElementById("builderInspector");
  const pageHtmlCode = document.querySelector("[data-page-html-code]");
  const undoButton = document.querySelector("[data-builder-undo]");
  const redoButton = document.querySelector("[data-builder-redo]");
  const saveState = document.querySelector("[data-builder-save-state]");
  const selectedBlockName = document.querySelector("[data-selected-block-name]");
  const toolsSidebar = document.getElementById("builderSidebar");
  const media = window.siteflowBuilderMedia || { images: [], videos: [], files: [] };
  if (!canvas || !form || !htmlField) return;

  let selectedBlock = null;
  let selectedMediaTarget = null;
  let dragged = null;
  let libraryBlockType = null;
  let history = [];
  let historyIndex = -1;
  let savedHtml = "";
  let historyTimer = null;
  let isSubmitting = false;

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

    if (type === "news") {
      return `<section class="sf-block sf-news" data-sf-block="news"><div class="sf-block-head"><div><span contenteditable="true">Актуално</span><h2 contenteditable="true">Последни новини</h2></div></div><div class="sf-news-grid"><article><small contenteditable="true">15 септември</small><h3 contenteditable="true">Нова учебна година</h3><p contenteditable="true">Добавете кратко въведение към новината.</p></article><article><small contenteditable="true">20 септември</small><h3 contenteditable="true">Предстоящо събитие</h3><p contenteditable="true">Представете важно събитие или инициатива.</p></article><article><small contenteditable="true">25 септември</small><h3 contenteditable="true">Успехи и отличия</h3><p contenteditable="true">Споделете постиженията на институцията.</p></article></div></section>`;
    }

    if (type === "events") {
      return `<section class="sf-block sf-events tone-clean" data-sf-block="events"><div><span contenteditable="true">Календар</span><h2 contenteditable="true">Предстоящи събития</h2></div><div class="sf-event-list"><article><strong contenteditable="true">18</strong><span contenteditable="true">ОКТ</span><div><h3 contenteditable="true">Ден на отворените врати</h3><p contenteditable="true">10:00 ч. · Основна сграда</p></div></article><article><strong contenteditable="true">24</strong><span contenteditable="true">ОКТ</span><div><h3 contenteditable="true">Среща с родители</h3><p contenteditable="true">17:30 ч. · Актова зала</p></div></article></div></section>`;
    }

    if (type === "stats") {
      return `<section class="sf-block sf-stats tone-dark" data-sf-block="stats"><div><strong contenteditable="true">560</strong><span contenteditable="true">ученици</span></div><div><strong contenteditable="true">48</strong><span contenteditable="true">преподаватели</span></div><div><strong contenteditable="true">25</strong><span contenteditable="true">години опит</span></div><div><strong contenteditable="true">18</strong><span contenteditable="true">клубове</span></div></section>`;
    }

    if (type === "team") {
      return `<section class="sf-block sf-team" data-sf-block="team"><div class="sf-block-head"><div><span contenteditable="true">Нашият екип</span><h2 contenteditable="true">Хората зад успеха</h2></div></div><div class="sf-team-grid"><article><img src="${escapeHtml(image)}" alt="" loading="lazy" /><h3 contenteditable="true">Име и фамилия</h3><p contenteditable="true">Директор</p></article><article><img src="${escapeHtml(secondImage)}" alt="" loading="lazy" /><h3 contenteditable="true">Име и фамилия</h3><p contenteditable="true">Заместник-директор</p></article><article><img src="${escapeHtml(thirdImage)}" alt="" loading="lazy" /><h3 contenteditable="true">Име и фамилия</h3><p contenteditable="true">Преподавател</p></article></div></section>`;
    }

    if (type === "spacer") {
      return `<section class="sf-block sf-spacer" data-sf-block="spacer" style="min-height:48px" aria-label="Разстояние"></section>`;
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

  const blockLabels = {
    hero: "Hero", text: "Текст", image: "Снимка", gallery: "Галерия", video: "Видео",
    files: "Файлове", cards: "Карти", columns: "Колони", quote: "Цитат", accordion: "Въпроси",
    contact: "Контакти", cta: "Призив", news: "Новини", events: "Събития", stats: "Статистика",
    team: "Екип", spacer: "Разстояние"
  };

  function updateHistoryUi() {
    if (undoButton) undoButton.disabled = historyIndex <= 0;
    if (redoButton) redoButton.disabled = historyIndex >= history.length - 1;
    const dirty = cleanHtml() !== savedHtml;
    if (saveState) {
      saveState.textContent = dirty ? "Незаписани промени" : "Запазено";
      saveState.classList.toggle("dirty", dirty);
    }
  }

  function captureHistory() {
    const html = cleanHtml();
    if (history[historyIndex] === html) return updateHistoryUi();
    history = history.slice(0, historyIndex + 1);
    history.push(html);
    if (history.length > 60) history.shift();
    historyIndex = history.length - 1;
    updateHistoryUi();
  }

  function scheduleHistory() {
    window.clearTimeout(historyTimer);
    historyTimer = window.setTimeout(captureHistory, 350);
    if (saveState) {
      saveState.textContent = "Незаписани промени";
      saveState.classList.add("dirty");
    }
  }

  function restoreHistory(index) {
    if (index < 0 || index >= history.length) return;
    historyIndex = index;
    canvas.innerHTML = history[historyIndex];
    normalizeBlocks();
    selectBlock(canvas.querySelector(".sf-block"));
    updateHistoryUi();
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
    if (selectedBlockName) selectedBlockName.textContent = selectedBlock ? blockLabels[selectedBlock.dataset.sfBlock] || "Секция" : "Няма";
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
    inspector.querySelector("[data-inspector-width]").value = selectedBlock.classList.contains("width-narrow") ? "width-narrow" : selectedBlock.classList.contains("width-wide") ? "width-wide" : "width-default";
    inspector.querySelector("[data-inspector-shadow]").checked = selectedBlock.classList.contains("block-elevated");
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
    if (target.matches("[data-inspector-width]")) {
      selectedBlock.classList.remove("width-default", "width-narrow", "width-wide");
      selectedBlock.classList.add(target.value);
    }
    if (target.matches("[data-inspector-shadow]")) selectedBlock.classList.toggle("block-elevated", target.checked);
    scheduleHistory();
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
      captureHistory();
      return;
    }

    if (selectedMediaTarget && kind === "video" && selectedMediaTarget.matches("video")) {
      selectedMediaTarget.src = item.url;
      selectedMediaTarget.load();
      captureHistory();
      return;
    }

    if (selectedBlock?.matches(".sf-gallery") && kind === "image") {
      const grid = selectedBlock.querySelector(".sf-gallery-grid");
      grid.querySelector(".sf-placeholder")?.remove();
      grid.insertAdjacentHTML("beforeend", `<img src="${escapeHtml(item.url)}" alt="${escapeHtml(item.fileName)}" loading="lazy" />`);
      captureHistory();
      return;
    }

    if (selectedBlock?.matches(".sf-files") && kind === "file") {
      const list = selectedBlock.querySelector(".sf-file-list");
      list.querySelector(".sf-placeholder")?.remove();
      list.insertAdjacentHTML("beforeend", fileLink(item));
      captureHistory();
      return;
    }

    const type = kind === "video" ? "video" : kind === "file" ? "files" : "image";
    canvas.insertAdjacentHTML("beforeend", block(type));
    normalizeBlocks();
    selectBlock(canvas.lastElementChild);
    captureHistory();
  }

  document.querySelectorAll("[data-add-block]").forEach(button => {
    button.addEventListener("click", () => {
      canvas.insertAdjacentHTML("beforeend", block(button.dataset.addBlock));
      normalizeBlocks();
      selectBlock(canvas.lastElementChild);
      captureHistory();
    });
  });

  const closeTools = () => {
    toolsSidebar?.classList.remove("open");
    document.body.classList.remove("builder-tools-open");
  };
  document.querySelector("[data-builder-tools-toggle]")?.addEventListener("click", () => {
    toolsSidebar?.classList.toggle("open");
    document.body.classList.toggle("builder-tools-open", toolsSidebar?.classList.contains("open"));
  });
  document.querySelector("[data-builder-tools-close]")?.addEventListener("click", closeTools);

  const blockSearch = document.querySelector("[data-block-search]");
  blockSearch?.addEventListener("input", () => {
    const query = blockSearch.value.trim().toLocaleLowerCase("bg");
    let visible = 0;
    document.querySelectorAll("[data-add-block]").forEach(button => {
      const matches = !query || (button.dataset.blockLabel || button.textContent).toLocaleLowerCase("bg").includes(query);
      button.hidden = !matches;
      if (matches) visible++;
    });
    const count = document.querySelector("[data-block-count]");
    if (count) count.textContent = visible;
  });

  document.querySelectorAll("[data-add-block]").forEach(button => {
    button.addEventListener("dragstart", e => {
      libraryBlockType = button.dataset.addBlock;
      e.dataTransfer.effectAllowed = "copy";
      e.dataTransfer.setData("text/siteflow-block", libraryBlockType);
    });
    button.addEventListener("dragend", () => { libraryBlockType = null; });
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
      captureHistory();
      return;
    }

    if (target.closest("[data-block-duplicate]")) {
      section.insertAdjacentHTML("afterend", section.outerHTML);
      normalizeBlocks();
      selectBlock(section.nextElementSibling);
      captureHistory();
      return;
    }

    if (target.closest("[data-block-up]") && section.previousElementSibling) section.previousElementSibling.before(section);
    if (target.closest("[data-block-down]") && section.nextElementSibling) section.nextElementSibling.after(section);

    if (target.closest("[data-block-up], [data-block-down]")) captureHistory();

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
    captureHistory();
  });

  canvas.addEventListener("dragstart", e => {
    dragged = e.target.closest(".sf-block");
    if (dragged) dragged.classList.add("dragging");
  });

  canvas.addEventListener("dragend", () => {
    dragged?.classList.remove("dragging");
    dragged = null;
    captureHistory();
  });

  canvas.addEventListener("dragover", e => {
    e.preventDefault();
    if (!dragged) {
      if (libraryBlockType || Array.from(e.dataTransfer.types).includes("text/siteflow-block")) e.dataTransfer.dropEffect = "copy";
      return;
    }
    const after = [...canvas.querySelectorAll(".sf-block:not(.dragging)")].find(item => e.clientY < item.getBoundingClientRect().top + item.offsetHeight / 2);
    if (after) canvas.insertBefore(dragged, after);
    else canvas.appendChild(dragged);
  });

  canvas.addEventListener("drop", e => {
    if (!libraryBlockType) return;
    e.preventDefault();
    const target = e.target.closest(".sf-block");
    if (target) target.insertAdjacentHTML("beforebegin", block(libraryBlockType));
    else canvas.insertAdjacentHTML("beforeend", block(libraryBlockType));
    libraryBlockType = null;
    normalizeBlocks();
    captureHistory();
  });

  canvas.addEventListener("input", scheduleHistory);

  undoButton?.addEventListener("click", () => restoreHistory(historyIndex - 1));
  redoButton?.addEventListener("click", () => restoreHistory(historyIndex + 1));

  document.querySelectorAll("[data-format-command]").forEach(button => {
    button.addEventListener("click", () => {
      document.execCommand(button.dataset.formatCommand, false);
      scheduleHistory();
    });
  });
  document.querySelector("[data-format-link]")?.addEventListener("click", () => {
    const url = window.prompt("Адрес на връзката", "https://");
    if (url) {
      document.execCommand("createLink", false, url);
      scheduleHistory();
    }
  });

  document.addEventListener("keydown", e => {
    if (e.key === "Escape") closeTools();
    if (!(e.ctrlKey || e.metaKey)) return;
    const key = e.key.toLowerCase();
    if (key === "s") {
      e.preventDefault();
      form.requestSubmit();
    } else if (key === "z" && !e.shiftKey) {
      e.preventDefault();
      restoreHistory(historyIndex - 1);
    } else if (key === "y" || (key === "z" && e.shiftKey)) {
      e.preventDefault();
      restoreHistory(historyIndex + 1);
    }
  });

  window.addEventListener("beforeunload", e => {
    if (isSubmitting || cleanHtml() === savedHtml) return;
    e.preventDefault();
    e.returnValue = "";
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
    isSubmitting = true;
    const htmlModeActive = document.querySelector('[data-site-editor-mode="html"].active');
    htmlField.value = htmlModeActive && pageHtmlCode ? pageHtmlCode.value.trim() : cleanHtml();
    if (pageHtmlCode) pageHtmlCode.value = htmlField.value;
    if (saveState) {
      saveState.textContent = "Запазване...";
      saveState.classList.remove("dirty");
    }
  });

  if (!canvas.querySelector(".sf-block") && canvas.textContent.trim()) {
    canvas.innerHTML = `<section class="sf-block sf-text" data-sf-block="text">${canvas.innerHTML}</section>`;
  }

  normalizeBlocks();
  selectBlock(canvas.querySelector(".sf-block"));
  savedHtml = cleanHtml();
  history = [savedHtml];
  historyIndex = 0;
  updateHistoryUi();
})();
