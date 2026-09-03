(() => {
  const messages = document.getElementById("chatMessages");
  const input = document.getElementById("chatInput");
  const send = document.getElementById("chatSend");
  if (!messages || !input || !send) return;

  const state = { step: "company", companyName: "", neispuoCode: "", contactName: "", email: "", phone: "", websiteType: "", domainChoice: "", domainName: "", languages: "Български + Английски", notes: "", websiteTemplateId: null, pendingTemplate: null };
  const transcript = Array.from(messages.querySelectorAll(".bubble")).map(item => ({ type: item.classList.contains("user") ? "user" : "bot", text: item.textContent.trim() })).filter(item => item.text);
  const bubble = (text, type = "bot") => { const d = document.createElement("div"); d.className = `bubble ${type}`; d.textContent = text; messages.appendChild(d); transcript.push({ type, text }); messages.scrollTop = messages.scrollHeight; };
  const choices = (items, handler) => { const row = document.createElement("div"); row.className = "choice-row"; items.forEach(item => { const b = document.createElement("button"); b.type = "button"; b.className = "choice"; b.textContent = item; b.onclick = () => { row.remove(); bubble(item, "user"); handler(item); }; row.appendChild(b); }); messages.appendChild(row); messages.scrollTop = messages.scrollHeight; };
  const normalizeText = value => value.toLowerCase().replace(/[.,!?;:()\[\]"']/g, "").replace(/\s+/g, " ").trim();
  const isValidEmail = value => /^[^\s@]+@[^\s@]+\.[^\s@]{2,}$/i.test(value.trim());
  const setComposerEnabled = enabled => { input.disabled = !enabled; send.disabled = !enabled; };
  const isGreetingOnly = value => ["здравейте", "здравей", "здрасти", "здр", "привет", "добър ден", "добро утро", "добър вечер", "hello", "helo", "hi", "hey", "hej", "hei", "хей"].includes(normalizeText(value));
  const isNotInstitutionName = value => {
    const raw = value.trim();
    const text = normalizeText(raw);
    const blockedExact = ["да", "не", "ок", "добре", "може", "може ли", "мога ли", "мога ли да пиша", "може ли да пиша", "искам сайт", "трябва ми сайт", "не знам", "нямам име"];
    const blockedStarts = ["мога ли", "може ли", "как ", "какво ", "къде ", "защо ", "искам да", "може да", "пиша", "да пиша", "имам въпрос"];
    const looksLikeInstitution = /\b(оу|су|ну|пг|дг|нч|университет|училище|гимназия|детска градина|читалище|институт|академия|колеж)\b/i.test(text);
    return text.length < 3 || (!looksLikeInstitution && text.length < 5) || !/[a-zа-я0-9]/i.test(text) || raw.includes("?") || isGreetingOnly(raw) || blockedExact.includes(text) || blockedStarts.some(start => text.startsWith(start));
  };

  const askContactName = () => { state.step = "contactName"; bubble("Благодаря. А как се казвате вие като лице за контакт?"); };
  const askNeispuoCode = () => { state.step = "neispuoCode"; bubble("Какъв е кодът по НЕИСПУО на институцията? Ако не го знаете, напишете 'не знам'."); };
  const askEmail = () => { state.step = "email"; bubble("На кой имейл да ви пише нашият екип?"); };
  const askPhone = () => { state.step = "phone"; bubble("И телефон за връзка? Напишете 'пропусни', ако предпочитате само имейл."); };
  const askWebsiteType = () => {
    state.step = "websiteType-choice";
    bubble("За каква институция искате да създадем сайт?");
    choices(["Училище", "Детска градина", "Друга институция"], v => {
      if (v === "Друга институция") {
        state.step = "institutionType";
        bubble("Каква е институцията?");
        return;
      }
      state.websiteType = v;
      askDomain();
    });
  };
  const askDomain = () => {
    state.step = "domain-choice";
    bubble("Домейнът е адресът на сайта, например www.example.bg или www.example.com. Имате ли вече домейн?");
    choices(["Имам домейн", "Искам нов домейн", "Имам нужда от помощ"], v => {
      state.domainChoice = v;
      if (v === "Имам домейн") {
        state.step = "domainName";
        bubble("Напишете домейна, например www.example.bg");
      } else if (v === "Искам нов домейн") {
        state.domainChoice = "Искам регистрация на нов домейн";
        state.step = "desiredDomain";
        bubble("Напишете желания домейн, ако имате идея. Например www.moeto-uchilishte.bg. Ако още нямате идея, напишете 'не знам'.");
      } else {
        state.domainChoice = "Имам нужда от помощ за домейна";
        bubble("Няма проблем. Екипът ще провери наличните възможности и ще ви предложи подходящо решение за домейна.");
        loadTemplates();
      }
    });
  };

  async function loadTemplates() {
    state.step = "templates";
    state.pendingTemplate = null;
    bubble("Подбирам три най-подходящи шаблона. Може първо да ги прегледате и след това да изберете.");
    try {
      const r = await fetch(`/api/chatbot/templates?websiteType=${encodeURIComponent(state.websiteType)}`);
      const templates = await r.json();
      const row = document.createElement("div");
      row.className = "template-choice-grid";
      templates.forEach(t => {
        const slug = (t.slug || "").toLowerCase();
        const family = slug.includes("gradina") || slug.includes("montesori") ? "kindergarten" : slug.includes("akadem") || slug.includes("universitet") || slug.includes("fakultet") ? "university" : slug.includes("chitalishte") || slug.includes("kulturen") || slug.includes("scena") ? "culture" : "school";
        const layout = ["stem-gimnazia", "prikazna-gradina", "universitet-akademika", "kulturen-dom"].includes(slug) ? "immersive" : ["profesionalno-uchilishte", "montesori-start", "fakultet-pro", "scena-i-biblioteka"].includes(slug) ? "modular" : "editorial";
        const card = document.createElement("article");
        card.className = `template-choice template-choice-${layout}`;
        card.style.borderTop = `4px solid ${t.accent || "#4f46e5"}`;
        card.innerHTML = `<div class="template-choice-visual" style="--choice-image:url('/images/templates/${family}-hero.png');--choice-accent:${t.accent || "#4f46e5"}"><i></i><span></span><b></b></div><strong>${escapeHtml(t.name)}</strong><small>${escapeHtml(t.industry)} · ${escapeHtml(t.description || "")}</small><div class="template-choice-actions"></div>`;
        const actions = card.querySelector(".template-choice-actions");
        const preview = document.createElement("a");
        preview.className = "btn btn-light btn-sm";
        preview.href = t.previewUrl || "#";
        preview.target = "_blank";
        preview.textContent = "Преглед";
        const choose = document.createElement("button");
        choose.type = "button";
        choose.className = "btn btn-primary btn-sm";
        choose.textContent = "Избирам";
        choose.onclick = () => confirmTemplate(t, row);
        actions.append(preview, choose);
        row.appendChild(card);
      });
      messages.appendChild(row);
      messages.scrollTop = messages.scrollHeight;
    } catch {
      bubble("Не успях да заредя шаблоните. Моля, опитайте отново.");
    }
  }

  function confirmTemplate(template, row) {
    state.pendingTemplate = template;
    bubble(`Избирам ${template.name}`, "user");
    bubble("Сигурни ли сте, че искате този шаблон?");
    choices(["Да", "Не"], answer => {
      if (answer === "Да") {
        row.remove();
        state.websiteTemplateId = template.id;
        askNotes();
      } else {
        state.pendingTemplate = null;
        bubble("Няма проблем. Прегледайте отново трите шаблона и изберете друг.");
      }
    });
  }

  const askNotes = () => { state.step = "notes"; bubble("Има ли нещо друго важно? Напишете бележка или 'не'."); };
  async function submitRequest() {
    if (state.step === "submitting") return;
    state.step = "submitting";
    setComposerEnabled(false);
    bubble("Чудесно. Изпращам брифа към екипа...");
    try {
      const r = await fetch("/api/chatbot/submit", { method: "POST", headers: { "Content-Type": "application/json" }, body: JSON.stringify(state) });
      const result = await r.json().catch(() => null);
      if (!r.ok) {
        const error = new Error("submit-failed");
        error.validationErrors = result?.errors || {};
        throw error;
      }
      bubble(`Готово. Заявка ${result.reference} е получена. Екипът вече вижда детайлите, домейна и избрания шаблон.`);
      addTranscriptDownload(result.reference);
      state.step = "submitted";
    } catch (error) {
      setComposerEnabled(true);
      const emailErrors = error.validationErrors?.Email || error.validationErrors?.email;
      if (emailErrors) {
        state.step = "retry-email";
        bubble(`Имейлът „${state.email}“ не е валиден. Напишете коректен имейл, например office@example.bg.`);
        input.focus();
        return;
      }
      state.step = "retry-submit";
      bubble("Не успях да изпратя заявката. Данните са запазени в разговора и може да опитате отново.");
      choices(["Опитай отново"], submitRequest);
    }
  }

  function acceptText(v) {
    switch (state.step) {
      case "company":
        if (isNotInstitutionName(v)) {
          bubble("За да продължим, моля напишете името на институцията и населеното място. Например: ОУ Иван Вазов, гр. Пловдив или ДГ Слънце, с. Марково.");
          break;
        }
        state.companyName = v;
        askNeispuoCode();
        break;
      case "neispuoCode": state.neispuoCode = ["не знам", "neznam", "не", "нямам"].includes(normalizeText(v)) ? "" : v; askContactName(); break;
      case "contactName": state.contactName = v; askEmail(); break;
      case "email":
        if (!isValidEmail(v)) {
          bubble("Моля, въведете валиден имейл адрес, например office@example.bg.");
          break;
        }
        state.email = v;
        askPhone();
        break;
      case "phone": state.phone = ["skip", "пропусни"].includes(v.toLowerCase()) ? "" : v; askWebsiteType(); break;
      case "institutionType": state.websiteType = v; askDomain(); break;
      case "domainName": state.domainName = v; loadTemplates(); break;
      case "desiredDomain":
        state.domainName = v.toLowerCase() === "не знам" ? "" : v;
        bubble("Ще проверим дали желаният домейн е свободен и ще предложим подходящ вариант, ако не е.");
        loadTemplates();
        break;
      case "notes": state.notes = v.toLowerCase() === "не" ? "" : v; submitRequest(); break;
      case "retry-email":
        if (!isValidEmail(v)) {
          bubble("Този имейл все още не изглежда валиден. Проверете дали съдържа @ и завършва например на .bg или .com.");
          break;
        }
        state.email = v;
        submitRequest();
        break;
      case "retry-submit": bubble("Използвайте бутона „Опитай отново“, за да изпратите запазените данни."); break;
      case "submitted": break;
      default: bubble("Моля, използвайте бутоните с опциите по-горе.");
    }
  }

  function addTranscriptDownload(reference) {
    const row = document.createElement("div");
    row.className = "choice-row";
    const button = document.createElement("button");
    button.type = "button";
    button.className = "choice";
    button.textContent = "Изтегли PDF на разговора";
    button.onclick = () => printTranscript(reference);
    row.appendChild(button);
    messages.appendChild(row);
    messages.scrollTop = messages.scrollHeight;
  }

  function printTranscript(reference) {
    const popup = window.open("", "_blank");
    if (!popup) {
      bubble("Браузърът блокира прозореца за PDF. Позволете pop-up прозорци и опитайте отново.");
      return;
    }
    const rows = transcript.map(item => `<div class="line ${item.type}"><strong>${item.type === "user" ? "Клиент" : "SiteFlow Асистент"}:</strong><p>${escapeHtml(item.text)}</p></div>`).join("");
    popup.document.write(`<!doctype html><html lang="bg"><head><meta charset="utf-8"><title>${escapeHtml(reference)} - чатбот кореспонденция</title><style>body{font-family:Arial,sans-serif;margin:34px;color:#111827}.header{border-bottom:2px solid #4f46e5;padding-bottom:14px;margin-bottom:22px}.header h1{font-size:24px;margin:0 0 6px}.header p{margin:0;color:#64748b}.line{break-inside:avoid;border:1px solid #e5e7eb;border-radius:10px;padding:12px;margin:10px 0}.line.user{background:#eef2ff}.line.bot{background:#fff}.line strong{display:block;margin-bottom:6px;color:#3730a3}.line p{margin:0;white-space:pre-wrap;line-height:1.45}@media print{button{display:none}body{margin:18mm}}</style></head><body><button onclick="window.print()">Запази като PDF</button><div class="header"><h1>Кореспонденция по ${escapeHtml(reference)}</h1><p>SiteFlow чатбот заявка</p></div>${rows}<script>setTimeout(() => window.print(), 300);<\/script></body></html>`);
    popup.document.close();
  }

  function onSend() { const v = input.value.trim(); if (!v) return; input.value = ""; bubble(v, "user"); acceptText(v); }
  send.addEventListener("click", onSend);
  input.addEventListener("keydown", e => { if (e.key === "Enter") onSend(); });
  function escapeHtml(v) { return String(v).replaceAll("&", "&amp;").replaceAll("<", "&lt;").replaceAll(">", "&gt;").replaceAll('"', "&quot;").replaceAll("'", "&#039;"); }
})();
