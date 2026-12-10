(() => {
    const maxInputSize = 2_000_000;
    const fileInput = document.getElementById("quality-file");
    const htmlInput = document.getElementById("quality-html");
    const languageInput = document.getElementById("quality-language");
    const checkButton = document.getElementById("quality-check");
    const message = document.getElementById("quality-message");
    const results = document.getElementById("quality-results");
    const findings = document.getElementById("quality-findings");

    function describe(text) {
        return text.replace(/\s+/g, " ").trim().slice(0, 120);
    }

    function checkLanguage(page, expectedLanguage) {
        const language = (page.documentElement.getAttribute("lang") ?? "").trim();
        if (!language) {
            return ["Език на страницата", "issue", "Задайте езика в елемента html, например lang=\"bg\"."];
        }

        try {
            const primaryLanguage = new Intl.Locale(language).language;
            if (expectedLanguage && primaryLanguage !== expectedLanguage) {
                return ["Език на страницата", "issue", `Зададен е „${describe(language)}“, а очакваният език е „${expectedLanguage}“. Проверете езика на текста.`];
            }
        } catch {
            return ["Език на страницата", "issue", `Проверете езиковия код „${describe(language)}“.`];
        }

        return ["Език на страницата", "ok", `Зададен език „${describe(language)}“.`];
    }

    function checkHeadings(page) {
        const headings = [...page.body.querySelectorAll("h1, h2, h3, h4, h5, h6")];
        const h1Count = headings.filter(heading => heading.localName === "h1").length;
        let mainHeading = ["Основно заглавие", "ok", "Открито е едно H1."];
        if (h1Count === 0) {
            mainHeading = ["Основно заглавие", "issue", "Добавете H1 със заглавието на страницата."];
        } else if (h1Count > 1) {
            mainHeading = ["Основно заглавие", "review", `Открити са ${h1Count} H1. Проверете кое описва основното съдържание.`];
        }

        let previousLevel = 0;
        const skips = [];
        for (const heading of headings) {
            const level = Number(heading.localName[1]);
            if (level > previousLevel + 1) {
                const from = previousLevel === 0 ? "Начало" : `H${previousLevel}`;
                const label = describe(heading.textContent);
                skips.push(label ? `${from} → H${level} „${label}“` : `${from} → H${level}`);
            }
            previousLevel = level;
        }

        let hierarchy = ["Подредба на заглавията", "ok", "Няма прескочени нива в HTML."];
        if (skips.length > 0) {
            hierarchy = ["Подредба на заглавията", "issue", `Прескочени нива (${skips.length}). ${skips.slice(0, 3).join(". ")}`];
        } else if (headings.length === 0) {
            hierarchy = ["Подредба на заглавията", "review", "Страницата няма заглавия за сравнение."];
        }

        return [mainHeading, hierarchy];
    }

    function checkImages(page) {
        const missingAlt = [...page.body.querySelectorAll("img:not([alt])")];
        if (missingAlt.length === 0) {
            return ["Описания на изображения", "ok", "Всички изображения имат атрибут alt. Прегледайте дали описанията предават смисъла на изображенията."];
        }

        const examples = missingAlt.slice(0, 3)
            .map(image => describe(image.getAttribute("src") || image.getAttribute("data-src") || "без посочен адрес"))
            .join(", ");
        return ["Описания на изображения", "issue", `Изображения без alt (${missingAlt.length}). Примери: ${examples}. Добавете описание или задайте празен alt за декоративните изображения.`];
    }

    function checkStatement(page) {
        const statementLink = [...page.body.querySelectorAll("a[href]")].some(link => {
            const href = link.getAttribute("href").trim();
            if (!href || href.startsWith("#")) return false;

            try {
                const url = new URL(href, "https://siteflow.invalid/");
                if (url.protocol !== "https:" && url.protocol !== "http:") return false;
            } catch {
                return false;
            }

            const name = `${link.getAttribute("aria-label") ?? ""} ${link.textContent}`.replace(/\s+/g, " ");
            return /деклараци[яи]\s+за\s+достъпност|accessibility\s+statement/i.test(name);
        });

        return statementLink
            ? ["Декларация за достъпност", "ok", "Открита е изрично означена връзка. Проверете дали води до актуалната декларация."]
            : ["Декларация за достъпност", "review", "В този HTML няма изрично означена връзка. Проверете долната част на сайта и вътрешните страници."];
    }

    const statusLabels = {
        ok: ["Проверено", "success"],
        review: ["За преглед", "warning"],
        issue: ["За корекция", "critical"]
    };

    function showResults(report) {
        const rows = report.map(([title, status, detail]) => {
            const row = document.createElement("tr");
            const badge = document.createElement("span");
            const [label, style] = statusLabels[status];
            badge.className = `pill ${style}`;
            badge.textContent = label;
            row.insertCell().textContent = title;
            row.insertCell().append(badge);
            row.insertCell().textContent = detail;
            return row;
        });

        findings.replaceChildren(...rows);
        results.hidden = false;
        message.textContent = `Проверката приключи. За корекция: ${report.filter(([, status]) => status === "issue").length}.`;
    }

    function resetResults() {
        results.hidden = true;
        message.textContent = "";
    }

    htmlInput.addEventListener("input", resetResults);
    languageInput.addEventListener("change", resetResults);
    fileInput.addEventListener("change", async () => {
        const file = fileInput.files[0];
        if (!file) return;

        resetResults();
        fileInput.value = "";
        if (file.size > maxInputSize) {
            message.textContent = "Изберете HTML файл до 2 MB.";
            return;
        }

        fileInput.disabled = true;
        htmlInput.readOnly = true;
        checkButton.disabled = true;
        try {
            htmlInput.value = await file.text();
            message.textContent = `Зареден е файл „${describe(file.name)}“.`;
        } catch {
            message.textContent = "Файлът не може да бъде прочетен. Поставете HTML кода в полето.";
        } finally {
            fileInput.disabled = false;
            htmlInput.readOnly = false;
            checkButton.disabled = false;
        }
    });

    checkButton.addEventListener("click", () => {
        resetResults();
        const html = htmlInput.value.trim();
        if (!html.startsWith("<") || html.length > maxInputSize) {
            message.textContent = "Поставете изходния HTML код или изберете HTML файл до 2 MB.";
            return;
        }

        // The parsed document stays detached. Only text is copied into the report.
        const page = new DOMParser().parseFromString(html, "text/html");
        showResults([
            checkLanguage(page, languageInput.value),
            ...checkHeadings(page),
            checkImages(page),
            checkStatement(page)
        ]);
    });
})();
