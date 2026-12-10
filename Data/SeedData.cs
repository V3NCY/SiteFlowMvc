using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SiteFlow.Models;

namespace SiteFlow.Data;

public static class SeedData
{
    private static bool ResetPasswords;

    public static async Task InitializeAsync(IServiceProvider services)
    {
        var db = services.GetRequiredService<ApplicationDbContext>();
        var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();
        var roleManager = services.GetRequiredService<RoleManager<IdentityRole>>();

        await db.Database.EnsureCreatedAsync();
        await EnsureArchiveColumnsAsync(db);

        foreach (var role in new[] { "Admin", "Staff", "Client" }.Concat(TeamRoles.FunctionalRoles))
            if (!await roleManager.RoleExistsAsync(role))
                await roleManager.CreateAsync(new IdentityRole(role));

        var adminPassword = Environment.GetEnvironmentVariable("SITEFLOW_ADMIN_PASSWORD");
        var staffPassword = Environment.GetEnvironmentVariable("SITEFLOW_STAFF_PASSWORD");
        var clientPassword = Environment.GetEnvironmentVariable("SITEFLOW_CLIENT_PASSWORD");
        // Opt-in recovery: when SITEFLOW_RESET_PASSWORDS=true, existing seeded accounts get their password
        // reset to the value of the matching SITEFLOW_*_PASSWORD variable (skipped when that variable is empty).
        ResetPasswords = string.Equals(Environment.GetEnvironmentVariable("SITEFLOW_RESET_PASSWORDS"), "true", StringComparison.OrdinalIgnoreCase);

        var venceslava = await EnsureUserAsync(userManager, "admin-venceslava@siteflow.local", adminPassword, "Venceslava Georgieva", "Design", "Web Designer", "Admin", "admin-venceslava");
        if (!await userManager.IsInRoleAsync(venceslava, "Staff")) await userManager.AddToRoleAsync(venceslava, "Staff");
        var sysadmin = await EnsureUserAsync(userManager, "sysadmin@siteflow.local", staffPassword, "Stoyan Petkov", "Infrastructure", "Sys Admin", "Staff");
        var qa = await EnsureUserAsync(userManager, "qa@siteflow.local", staffPassword, "Georgi Georgiev", "Quality Assurance", "QA", "Staff");
        var callcenter = await EnsureUserAsync(userManager, "callcenter@siteflow.local", staffPassword, "Elvira Shugova", "Call Center", "Call Specialist", "Staff");
        var clientUser = await EnsureUserAsync(userManager, "client@arkodental.bg", clientPassword, "Maria Ivanova", "Client", "Site Owner", "Client");
        await EnsureRolesAsync(userManager, venceslava, TeamRoles.SuperAdmin, TeamRoles.WebDesigner);
        await EnsureRolesAsync(userManager, sysadmin, TeamRoles.SysAdmin);
        await EnsureRolesAsync(userManager, qa, TeamRoles.QA);
        await EnsureRolesAsync(userManager, callcenter, TeamRoles.CallCenter);
        await DisableLegacyUsersAsync(db, userManager, venceslava.Id);

        var templates = await EnsureEducationTemplatesAsync(db);

        await EnsureServiceCatalogAsync(db);

        var hasClients = await db.ClientAccounts.AnyAsync();
        await EnsureDemoClientAsync(db, userManager, templates, venceslava.Id);
        await EnsurePackagesAsync(db);
        if (hasClients) return;

        var arko = new ClientAccount { CompanyName = "Arko Dental", Slug = "arko-dental", ContactName = "Maria Ivanova", ContactEmail = "client@arkodental.bg", ContactPhone = "+359 888 000 111" };
        var bella = new ClientAccount { CompanyName = "Bella Home", Slug = "bella-home", ContactName = "Elena Petrova", ContactEmail = "shop@bellahome.bg" };
        var urban = new ClientAccount { CompanyName = "Urban Fox", Slug = "urban-fox", ContactName = "Kiril Petrov", ContactEmail = "hello@urbanfox.eu" };
        var kinetik = new ClientAccount { CompanyName = "Kinetik Lab", Slug = "kinetik-lab", ContactName = "Raya Koleva", ContactEmail = "team@kinetiklab.com" };
        var mira = new ClientAccount { CompanyName = "Mira Studio", Slug = "mira-studio", ContactName = "Mira Staneva", ContactEmail = "hello@mirastudio.bg" };
        db.ClientAccounts.AddRange(arko, bella, urban, kinetik, mira);
        await db.SaveChangesAsync();

        db.ClientMemberships.Add(new ClientMembership { ClientAccountId = arko.Id, UserId = clientUser.Id, ClientRole = "Site Owner" });

        var websites = new[]
        {
            new Website { ClientAccountId = arko.Id, WebsiteTemplateId = templates[1].Id, Name = "Arko Dental", Domain = "arkodental.bg", CheckUrl = "https://example.com", Status = WebsiteStatus.Healthy, UptimePercent = 99.96m, LastResponseMs = 410, LastScanAtUtc = DateTime.UtcNow.AddMinutes(-8) },
            new Website { ClientAccountId = bella.Id, WebsiteTemplateId = templates[2].Id, Name = "Bella Home", Domain = "bellahome.bg", CheckUrl = "https://example.com", Status = WebsiteStatus.Healthy, UptimePercent = 99.99m, LastResponseMs = 320, LastScanAtUtc = DateTime.UtcNow.AddMinutes(-7) },
            new Website { ClientAccountId = urban.Id, WebsiteTemplateId = templates[2].Id, Name = "Urban Fox", Domain = "urbanfox.eu", CheckUrl = "https://example.invalid", Status = WebsiteStatus.Critical, UptimePercent = 97.42m, LastScanAtUtc = DateTime.UtcNow.AddMinutes(-4) },
            new Website { ClientAccountId = kinetik.Id, WebsiteTemplateId = templates[3].Id, Name = "Kinetik Lab", Domain = "kinetiklab.com", CheckUrl = "https://example.com", Status = WebsiteStatus.ReadyToLaunch, UptimePercent = 100m, LastResponseMs = 250 },
            new Website { ClientAccountId = mira.Id, WebsiteTemplateId = templates[0].Id, Name = "Mira Studio", Domain = "mira-studio.bg", CheckUrl = "https://example.invalid", Status = WebsiteStatus.Setup, UptimePercent = 100m }
        };
        db.Websites.AddRange(websites);
        await db.SaveChangesAsync();

        db.WebsiteRequests.AddRange(
            new WebsiteRequest { CompanyName = "Mira Studio", ContactName = "Mira Staneva", Email = "hello@mirastudio.bg", WebsiteType = "Portfolio", DomainChoice = "Need help", WebsiteTemplateId = templates[0].Id, Status = RequestStatus.NeedsReview, AssignedToUserId = venceslava.Id, CreatedAtUtc = DateTime.UtcNow.AddHours(-2) },
            new WebsiteRequest { CompanyName = "Arko Dental", ContactName = "Maria Ivanova", Email = "office@arkodental.bg", WebsiteType = "Corporate", DomainChoice = "Existing", DomainName = "arkodental.bg", WebsiteTemplateId = templates[1].Id, Status = RequestStatus.ForDesigner, AssignedToUserId = venceslava.Id, CreatedAtUtc = DateTime.UtcNow.AddHours(-5) },
            new WebsiteRequest { CompanyName = "Bella Home", ContactName = "Elena Petrova", Email = "shop@bellahome.bg", WebsiteType = "E-commerce", DomainChoice = "Existing", DomainName = "bellahome.bg", WebsiteTemplateId = templates[2].Id, Status = RequestStatus.InContact, AssignedToUserId = callcenter.Id, CreatedAtUtc = DateTime.UtcNow.AddDays(-1) },
            new WebsiteRequest { CompanyName = "Kinetik Lab", ContactName = "Raya Koleva", Email = "team@kinetiklab.com", WebsiteType = "Landing page", DomainChoice = "Existing", DomainName = "kinetiklab.com", WebsiteTemplateId = templates[3].Id, Status = RequestStatus.Online, AssignedToUserId = qa.Id, CreatedAtUtc = DateTime.UtcNow.AddDays(-1) }
        );

        db.MonitoringIncidents.AddRange(
            new MonitoringIncident { WebsiteId = websites[2].Id, Title = "Checkout returns HTTP 500", Description = "Critical checkout flow is unavailable.", AiDiagnosis = "Probable plugin or deployment regression. Compare the latest deployment and payment extension versions, then reproduce in staging before rollback.", Category = "Application", Severity = IncidentSeverity.Critical, Status = IncidentStatus.Investigating, AssignedToUserId = sysadmin.Id, DetectedAtUtc = DateTime.UtcNow.AddMinutes(-34) },
            new MonitoringIncident { WebsiteId = websites[4].Id, Title = "DNS does not resolve", Description = "The monitoring agent could not resolve the website hostname.", AiDiagnosis = "Check authoritative nameservers, registrar delegation and recent DNS changes. If the domain was just updated, confirm propagation before changing hosting.", Category = "DNS", Severity = IncidentSeverity.Critical, Status = IncidentStatus.Open, DetectedAtUtc = DateTime.UtcNow.AddMinutes(-42) },
            new MonitoringIncident { WebsiteId = websites[0].Id, Title = "Homepage performance regression", Description = "Largest content asset grew significantly after a content update.", AiDiagnosis = "New media is the likely driver. Compress the hero image, serve WebP/AVIF and verify responsive image sizes.", Category = "Performance", Severity = IncidentSeverity.Warning, Status = IncidentStatus.Open, AssignedToUserId = venceslava.Id, DetectedAtUtc = DateTime.UtcNow.AddHours(-3) }
        );

        db.TeamOrders.AddRange(
            new TeamOrder { Title = "Replace homepage hero images", ClientAccountId = arko.Id, AssignedToUserId = venceslava.Id, Priority = WorkPriority.High, Status = WorkStatus.InProgress, DueAtUtc = DateTime.UtcNow.Date.AddHours(17), Notes = "Compress and replace images, then check mobile." },
            new TeamOrder { Title = "Investigate checkout 500 error", ClientAccountId = urban.Id, AssignedToUserId = sysadmin.Id, Priority = WorkPriority.Critical, Status = WorkStatus.InProgress, DueAtUtc = DateTime.UtcNow.AddHours(2), Notes = "Reproduce, identify regression, restore checkout." },
            new TeamOrder { Title = "Responsive QA before launch", ClientAccountId = kinetik.Id, AssignedToUserId = qa.Id, Priority = WorkPriority.Normal, Status = WorkStatus.Queued, DueAtUtc = DateTime.UtcNow.AddDays(1), Notes = "Desktop, tablet, mobile, forms, keyboard navigation." }
        );

        db.CmsPages.AddRange(
            new CmsPage { WebsiteId = websites[0].Id, Title = "Home", Slug = "", Status = ContentStatus.Published, BodyHtml = "<h1>Welcome to Arko Dental</h1><p>Modern dental care.</p>", MetaTitle = "Arko Dental", MetaDescription = "Modern dental care and appointments.", UpdatedByUserId = clientUser.Id },
            new CmsPage { WebsiteId = websites[0].Id, Title = "Services", Slug = "services", Status = ContentStatus.Published, BodyHtml = "<h1>Services</h1><p>Our treatments and services.</p>", MetaTitle = "Dental Services | Arko Dental", MetaDescription = "Explore our dental services.", UpdatedByUserId = venceslava.Id },
            new CmsPage { WebsiteId = websites[0].Id, Title = "About us", Slug = "about", Status = ContentStatus.Draft, BodyHtml = "<h1>About us</h1><p>Our team and story.</p>", UpdatedByUserId = clientUser.Id }
        );

        db.MediaAssets.AddRange(
            new MediaAsset { WebsiteId = websites[0].Id, FileName = "hero-clinic.jpg", Url = "/demo-media/hero-clinic.jpg", ContentType = "image/jpeg", SizeBytes = 842000, IsOptimized = false },
            new MediaAsset { WebsiteId = websites[0].Id, FileName = "team.webp", Url = "/demo-media/team.webp", ContentType = "image/webp", SizeBytes = 218000, IsOptimized = true },
            new MediaAsset { WebsiteId = websites[0].Id, FileName = "price-list.pdf", Url = "/demo-media/price-list.pdf", ContentType = "application/pdf", SizeBytes = 330000, IsOptimized = true }
        );

        db.FormSubmissions.AddRange(
            new FormSubmission { WebsiteId = websites[0].Id, FormName = "Book appointment", SubmitterName = "Demo Patient", Email = "demo@example.com", PayloadJson = "{\"message\":\"I would like an appointment.\"}", IsSpam = false, CreatedAtUtc = DateTime.UtcNow.AddMinutes(-21) },
            new FormSubmission { WebsiteId = websites[0].Id, FormName = "Contact", SubmitterName = "Test User", Email = "test@example.com", PayloadJson = "{\"message\":\"Please call me.\"}", IsSpam = false, CreatedAtUtc = DateTime.UtcNow.AddHours(-2) }
        );

        db.BackupSnapshots.AddRange(
            new BackupSnapshot { WebsiteId = websites[0].Id, Label = "BK-8492", Reason = "Automatic daily backup", CreatedByUserId = venceslava.Id, CreatedAtUtc = DateTime.UtcNow.Date.AddHours(3) },
            new BackupSnapshot { WebsiteId = websites[0].Id, Label = "BK-8480", Reason = "Before content update", CreatedByUserId = venceslava.Id, CreatedAtUtc = DateTime.UtcNow.AddDays(-1).AddHours(-2) }
        );

        await db.SaveChangesAsync();
    }

    private static async Task<List<WebsiteTemplate>> EnsureEducationTemplatesAsync(ApplicationDbContext db)
    {
        var visible = new[]
        {
            new WebsiteTemplate { Name = "Училищен портал Класика", Slug = "uchilishten-portal-klasika", Industry = "Училище", Description = "Подреден сайт за основни и средни училища с новини, прием, документи и страници за родители.", MatchingKeywords = "училище,school,образование,ученици,родители,прием,документи", Accent = "#2563eb", IsPublished = true, SelectionCount = 18 },
            new WebsiteTemplate { Name = "STEM Гимназия", Slug = "stem-gimnazia", Industry = "Гимназия / училище", Description = "Модерен шаблон за гимназии, професионални училища и институции с програми, лаборатории и постижения.", MatchingKeywords = "гимназия,училище,stem,професионално,специализирано,program,students", Accent = "#0f766e", IsPublished = true, SelectionCount = 14 },
            new WebsiteTemplate { Name = "Професионално училище", Slug = "profesionalno-uchilishte", Industry = "Училище", Description = "Гъвкав шаблон за частни, спортни, обединени, духовни и специализирани училища с прием, направления и активности.", MatchingKeywords = "училище,school,спортно,обединено,духовно,специализирано,частно,професионално,прием", Accent = "#0891b2", IsPublished = true, SelectionCount = 10 },
            new WebsiteTemplate { Name = "Академичен институт", Slug = "akademichen-institut", Industry = "Висше образование", Description = "По-официална структура за колежи, институти и академии с катедри, новини и кандидатстване.", MatchingKeywords = "университет,академия,институт,колеж,висше,кандидатстване,education", Accent = "#4338ca", IsPublished = true, SelectionCount = 9 },
            new WebsiteTemplate { Name = "Университет Академика", Slug = "universitet-akademika", Industry = "Университет / висше образование", Description = "Пълен университетски портал с факултети, програми, прием, студентски новини и научни направления.", MatchingKeywords = "университет,university,висше,академия,факултет,студенти,прием,кандидатстване", Accent = "#1d4ed8", IsPublished = true, SelectionCount = 8 },
            new WebsiteTemplate { Name = "Факултет Про", Slug = "fakultet-pro", Industry = "Университет / факултет", Description = "Стегнат шаблон за факултети, катедри и специалности с екипи, учебни планове и кандидат-студенти.", MatchingKeywords = "университет,факултет,катедра,специалности,студенти,висше,учебни планове", Accent = "#7c3aed", IsPublished = true, SelectionCount = 7 },
            new WebsiteTemplate { Name = "Детска градина Слънце", Slug = "detska-gradina-slance", Industry = "Детска градина", Description = "Топъл и ясен сайт за детски градини с групи, меню, събития и информация за родители.", MatchingKeywords = "детска градина,kindergarten,деца,родители,групи,меню,прием", Accent = "#f97316", IsPublished = true, SelectionCount = 22 },
            new WebsiteTemplate { Name = "Приказна градина", Slug = "prikazna-gradina", Industry = "Детска градина", Description = "По-игрив дизайн за детски градини с акцент върху снимки, занимания, празници и комуникация.", MatchingKeywords = "детска градина,kindergarten,занимания,снимки,празници,деца", Accent = "#db2777", IsPublished = true, SelectionCount = 16 },
            new WebsiteTemplate { Name = "Монтесори старт", Slug = "montesori-start", Industry = "Детска градина", Description = "Чист шаблон за частни градини и занимални с програма, такси, екип и бързи запитвания.", MatchingKeywords = "детска градина,монтесори,занималня,частна,такси,програма,прием", Accent = "#65a30d", IsPublished = true, SelectionCount = 11 },
            new WebsiteTemplate { Name = "Читалище Класика", Slug = "chitalishte-klasika", Industry = "Читалище", Description = "Традиционен и подреден сайт за читалища с новини, библиотека, школи, събития и самодейни състави.", MatchingKeywords = "читалище,chitalishte,култура,самодейци,библиотека,събития,школи", Accent = "#be123c", IsPublished = true, SelectionCount = 6 },
            new WebsiteTemplate { Name = "Културен дом", Slug = "kulturen-dom", Industry = "Читалище / културна институция", Description = "По-съвременен шаблон за културни институции с програма, сцена, галерии, клубове и събитийни акценти.", MatchingKeywords = "читалище,културен дом,култура,сцена,галерия,клубове,събития", Accent = "#b45309", IsPublished = true, SelectionCount = 5 },
            new WebsiteTemplate { Name = "Сцена и библиотека", Slug = "scena-i-biblioteka", Industry = "Читалище", Description = "Топъл обществен дизайн за библиотека, сцена, школи и местни инициативи с лесни страници за екипа.", MatchingKeywords = "читалище,библиотека,сцена,школи,инициативи,култура,общност", Accent = "#15803d", IsPublished = true, SelectionCount = 4 }
        };

        var visibleSlugs = visible.Select(x => x.Slug).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var existingTemplates = await db.WebsiteTemplates.ToListAsync();
        foreach (var existing in existingTemplates.Where(x => !visibleSlugs.Contains(x.Slug)))
            existing.IsPublished = false;

        foreach (var template in visible)
        {
            var existing = existingTemplates.FirstOrDefault(x => x.Slug == template.Slug);
            if (existing is null)
            {
                template.PreviewUrl = $"/template-preview/{template.Slug}";
                db.WebsiteTemplates.Add(template);
                existingTemplates.Add(template);
                continue;
            }

            existing.Name = template.Name;
            existing.Industry = template.Industry;
            existing.Description = template.Description;
            existing.MatchingKeywords = template.MatchingKeywords;
            existing.Accent = template.Accent;
            existing.PreviewUrl = $"/template-preview/{template.Slug}";
            existing.IsPublished = true;
            if (existing.SelectionCount == 0) existing.SelectionCount = template.SelectionCount;
        }

        await db.SaveChangesAsync();
        return await db.WebsiteTemplates.Where(x => visibleSlugs.Contains(x.Slug)).OrderBy(x => x.Id).ToListAsync();
    }

    private static async Task EnsureArchiveColumnsAsync(ApplicationDbContext db)
    {
        await EnsureColumnAsync(db, "Websites", "IsArchived", "INTEGER NOT NULL DEFAULT 0");
        await EnsureColumnAsync(db, "Websites", "IsDeleted", "INTEGER NOT NULL DEFAULT 0");
        await EnsureColumnAsync(db, "Websites", "ArchivedAtUtc", "TEXT NULL");
        await EnsureColumnAsync(db, "Websites", "ArchivedByUserId", "TEXT NULL");
        await EnsureColumnAsync(db, "Websites", "ArchiveReason", "TEXT NOT NULL DEFAULT ''");
        await EnsureColumnAsync(db, "Websites", "PendingArchiveAction", "TEXT NOT NULL DEFAULT ''");
        await EnsureColumnAsync(db, "Websites", "ArchiveRequestedAtUtc", "TEXT NULL");
        await EnsureColumnAsync(db, "Websites", "ArchiveRequestedByUserId", "TEXT NULL");
        await EnsureColumnAsync(db, "Websites", "CustomCss", "TEXT NOT NULL DEFAULT ''");
        await EnsureColumnAsync(db, "Websites", "CustomJavaScript", "TEXT NOT NULL DEFAULT ''");

        await EnsureColumnAsync(db, "WebsiteTemplates", "DesignHtml", "TEXT NOT NULL DEFAULT ''");
        await EnsureColumnAsync(db, "WebsiteTemplates", "DesignCss", "TEXT NOT NULL DEFAULT ''");
        await EnsureColumnAsync(db, "WebsiteTemplates", "DesignJavaScript", "TEXT NOT NULL DEFAULT ''");
        await EnsureColumnAsync(db, "WebsiteTemplates", "DesignUpdatedAtUtc", "TEXT NOT NULL DEFAULT '0001-01-01 00:00:00'");
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TABLE IF NOT EXISTS "TemplateDesignRevisions" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_TemplateDesignRevisions" PRIMARY KEY AUTOINCREMENT,
                "WebsiteTemplateId" INTEGER NOT NULL,
                "DesignHtml" TEXT NOT NULL DEFAULT '',
                "DesignCss" TEXT NOT NULL DEFAULT '',
                "DesignJavaScript" TEXT NOT NULL DEFAULT '',
                "CreatedAtUtc" TEXT NOT NULL,
                "CreatedByUserId" TEXT NULL,
                "CreatedByName" TEXT NOT NULL DEFAULT '',
                CONSTRAINT "FK_TemplateDesignRevisions_WebsiteTemplates_WebsiteTemplateId" FOREIGN KEY ("WebsiteTemplateId") REFERENCES "WebsiteTemplates" ("Id") ON DELETE CASCADE
            );
            CREATE INDEX IF NOT EXISTS "IX_TemplateDesignRevisions_WebsiteTemplateId_CreatedAtUtc" ON "TemplateDesignRevisions" ("WebsiteTemplateId", "CreatedAtUtc");
            """);

        await db.Database.ExecuteSqlRawAsync("""
            CREATE TABLE IF NOT EXISTS "ServiceOfferings" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_ServiceOfferings" PRIMARY KEY AUTOINCREMENT,
                "Code" TEXT NOT NULL,
                "Name" TEXT NOT NULL,
                "Category" TEXT NOT NULL DEFAULT 'AddOn',
                "Description" TEXT NOT NULL DEFAULT '',
                "Price" TEXT NOT NULL DEFAULT '0',
                "Currency" TEXT NOT NULL DEFAULT 'EUR',
                "BillingPeriod" TEXT NOT NULL DEFAULT 'Monthly',
                "FeatureKey" TEXT NOT NULL DEFAULT '',
                "LocksFeature" INTEGER NOT NULL DEFAULT 0,
                "IsActive" INTEGER NOT NULL DEFAULT 1,
                "SortOrder" INTEGER NOT NULL DEFAULT 0,
                "CreatedAtUtc" TEXT NOT NULL
            );
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_ServiceOfferings_Code" ON "ServiceOfferings" ("Code");

            CREATE TABLE IF NOT EXISTS "ClientServiceSubscriptions" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_ClientServiceSubscriptions" PRIMARY KEY AUTOINCREMENT,
                "ClientAccountId" INTEGER NOT NULL,
                "ServiceOfferingId" INTEGER NOT NULL,
                "Status" TEXT NOT NULL DEFAULT 'Requested',
                "Price" TEXT NOT NULL DEFAULT '0',
                "Currency" TEXT NOT NULL DEFAULT 'EUR',
                "BillingPeriod" TEXT NOT NULL DEFAULT 'Monthly',
                "RequestedAtUtc" TEXT NOT NULL,
                "RequestedByUserId" TEXT NULL,
                "ActivatedAtUtc" TEXT NULL,
                "PaidThroughDate" TEXT NULL,
                "CancelRequestedAtUtc" TEXT NULL,
                "EndedAtUtc" TEXT NULL,
                "ClientNote" TEXT NOT NULL DEFAULT '',
                "InternalNote" TEXT NOT NULL DEFAULT '',
                CONSTRAINT "FK_ClientServiceSubscriptions_ClientAccounts_ClientAccountId" FOREIGN KEY ("ClientAccountId") REFERENCES "ClientAccounts" ("Id") ON DELETE CASCADE,
                CONSTRAINT "FK_ClientServiceSubscriptions_ServiceOfferings_ServiceOfferingId" FOREIGN KEY ("ServiceOfferingId") REFERENCES "ServiceOfferings" ("Id") ON DELETE CASCADE
            );
            CREATE INDEX IF NOT EXISTS "IX_ClientServiceSubscriptions_ClientAccountId_Status" ON "ClientServiceSubscriptions" ("ClientAccountId", "Status");
            CREATE INDEX IF NOT EXISTS "IX_ClientServiceSubscriptions_ServiceOfferingId" ON "ClientServiceSubscriptions" ("ServiceOfferingId");

            CREATE TABLE IF NOT EXISTS "ServiceSubscriptionEvents" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_ServiceSubscriptionEvents" PRIMARY KEY AUTOINCREMENT,
                "ClientServiceSubscriptionId" INTEGER NOT NULL,
                "Action" TEXT NOT NULL DEFAULT '',
                "Details" TEXT NOT NULL DEFAULT '',
                "Amount" TEXT NULL,
                "Currency" TEXT NOT NULL DEFAULT 'EUR',
                "UserId" TEXT NULL,
                "UserDisplayName" TEXT NOT NULL DEFAULT '',
                "CreatedAtUtc" TEXT NOT NULL,
                CONSTRAINT "FK_ServiceSubscriptionEvents_ClientServiceSubscriptions_ClientServiceSubscriptionId" FOREIGN KEY ("ClientServiceSubscriptionId") REFERENCES "ClientServiceSubscriptions" ("Id") ON DELETE CASCADE
            );
            CREATE INDEX IF NOT EXISTS "IX_ServiceSubscriptionEvents_ClientServiceSubscriptionId" ON "ServiceSubscriptionEvents" ("ClientServiceSubscriptionId");

            CREATE TABLE IF NOT EXISTS "SiteCredentials" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_SiteCredentials" PRIMARY KEY AUTOINCREMENT,
                "WebsiteId" INTEGER NOT NULL,
                "Label" TEXT NOT NULL,
                "LoginUrl" TEXT NOT NULL DEFAULT '',
                "Username" TEXT NOT NULL DEFAULT '',
                "ProtectedPassword" TEXT NOT NULL DEFAULT '',
                "Notes" TEXT NOT NULL DEFAULT '',
                "CreatedAtUtc" TEXT NOT NULL,
                "UpdatedAtUtc" TEXT NOT NULL,
                "UpdatedByName" TEXT NOT NULL DEFAULT '',
                CONSTRAINT "FK_SiteCredentials_Websites_WebsiteId" FOREIGN KEY ("WebsiteId") REFERENCES "Websites" ("Id") ON DELETE CASCADE
            );
            CREATE INDEX IF NOT EXISTS "IX_SiteCredentials_WebsiteId" ON "SiteCredentials" ("WebsiteId");
            CREATE TABLE IF NOT EXISTS "ContractTerminations" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_ContractTerminations" PRIMARY KEY AUTOINCREMENT,
                "WebsiteId" INTEGER NOT NULL,
                "ClientAccountId" INTEGER NOT NULL,
                "ReceivedOn" TEXT NOT NULL,
                "EffectiveDate" TEXT NOT NULL,
                "Reason" TEXT NOT NULL DEFAULT 'Other',
                "ReasonDetails" TEXT NOT NULL DEFAULT '',
                "EndAction" TEXT NOT NULL DEFAULT 'Archive',
                "Stage" TEXT NOT NULL DEFAULT 'Received',
                "Notes" TEXT NOT NULL DEFAULT '',
                "CreatedByUserId" TEXT NULL,
                "CreatedByName" TEXT NOT NULL DEFAULT '',
                "CreatedAtUtc" TEXT NOT NULL,
                "UpdatedAtUtc" TEXT NOT NULL,
                "CompletedAtUtc" TEXT NULL,
                "WithdrawnAtUtc" TEXT NULL,
                CONSTRAINT "FK_ContractTerminations_Websites_WebsiteId" FOREIGN KEY ("WebsiteId") REFERENCES "Websites" ("Id") ON DELETE CASCADE,
                CONSTRAINT "FK_ContractTerminations_ClientAccounts_ClientAccountId" FOREIGN KEY ("ClientAccountId") REFERENCES "ClientAccounts" ("Id") ON DELETE CASCADE
            );
            CREATE INDEX IF NOT EXISTS "IX_ContractTerminations_WebsiteId_Stage" ON "ContractTerminations" ("WebsiteId", "Stage");
            CREATE INDEX IF NOT EXISTS "IX_ContractTerminations_ClientAccountId" ON "ContractTerminations" ("ClientAccountId");
            CREATE TABLE IF NOT EXISTS "SitePackages" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_SitePackages" PRIMARY KEY AUTOINCREMENT,
                "WebsiteId" INTEGER NOT NULL,
                "ClientAccountId" INTEGER NOT NULL,
                "Plan" TEXT NOT NULL DEFAULT 'Standard',
                "ContractNumber" TEXT NOT NULL DEFAULT '',
                "ContractDate" TEXT NULL,
                "TermMonths" INTEGER NOT NULL DEFAULT 24,
                "MonthlyFee" TEXT NOT NULL DEFAULT '0',
                "Currency" TEXT NOT NULL DEFAULT 'EUR',
                "CorrectionsPerYear" INTEGER NULL,
                "CorrectionSlaDays" INTEGER NOT NULL DEFAULT 2,
                "EduBoxProfiles" INTEGER NOT NULL DEFAULT 0,
                "HostingGb" INTEGER NOT NULL DEFAULT 0,
                "IncludesTraining" INTEGER NOT NULL DEFAULT 0,
                "IncludesDomainMail" INTEGER NOT NULL DEFAULT 0,
                "VipPhoneSupport" INTEGER NOT NULL DEFAULT 0,
                "Features" TEXT NOT NULL DEFAULT '',
                "ExtraRatePer30Min" TEXT NOT NULL DEFAULT '36',
                "Notes" TEXT NOT NULL DEFAULT '',
                "Source" TEXT NOT NULL DEFAULT 'Manual',
                "CreatedAtUtc" TEXT NOT NULL,
                "UpdatedAtUtc" TEXT NOT NULL,
                "UpdatedByName" TEXT NOT NULL DEFAULT '',
                CONSTRAINT "FK_SitePackages_Websites_WebsiteId" FOREIGN KEY ("WebsiteId") REFERENCES "Websites" ("Id") ON DELETE CASCADE,
                CONSTRAINT "FK_SitePackages_ClientAccounts_ClientAccountId" FOREIGN KEY ("ClientAccountId") REFERENCES "ClientAccounts" ("Id") ON DELETE CASCADE
            );
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_SitePackages_WebsiteId" ON "SitePackages" ("WebsiteId");
            CREATE INDEX IF NOT EXISTS "IX_SitePackages_ClientAccountId" ON "SitePackages" ("ClientAccountId");
            CREATE TABLE IF NOT EXISTS "SiteExtraCharges" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_SiteExtraCharges" PRIMARY KEY AUTOINCREMENT,
                "WebsiteId" INTEGER NOT NULL,
                "ClientAccountId" INTEGER NOT NULL,
                "Kind" TEXT NOT NULL DEFAULT 'OneTime',
                "Title" TEXT NOT NULL,
                "Details" TEXT NOT NULL DEFAULT '',
                "Minutes" INTEGER NULL,
                "Amount" TEXT NOT NULL DEFAULT '0',
                "Currency" TEXT NOT NULL DEFAULT 'EUR',
                "Status" TEXT NOT NULL DEFAULT 'Open',
                "FormSubmissionId" INTEGER NULL,
                "CreatedAtUtc" TEXT NOT NULL,
                "CreatedByName" TEXT NOT NULL DEFAULT '',
                "PaidAtUtc" TEXT NULL,
                CONSTRAINT "FK_SiteExtraCharges_Websites_WebsiteId" FOREIGN KEY ("WebsiteId") REFERENCES "Websites" ("Id") ON DELETE CASCADE,
                CONSTRAINT "FK_SiteExtraCharges_ClientAccounts_ClientAccountId" FOREIGN KEY ("ClientAccountId") REFERENCES "ClientAccounts" ("Id") ON DELETE CASCADE
            );
            CREATE INDEX IF NOT EXISTS "IX_SiteExtraCharges_WebsiteId_Status" ON "SiteExtraCharges" ("WebsiteId", "Status");
            CREATE INDEX IF NOT EXISTS "IX_SiteExtraCharges_ClientAccountId" ON "SiteExtraCharges" ("ClientAccountId");
            """);

        await EnsureColumnAsync(db, "WebsiteRequests", "IsArchived", "INTEGER NOT NULL DEFAULT 0");
        await EnsureColumnAsync(db, "WebsiteRequests", "IsDeleted", "INTEGER NOT NULL DEFAULT 0");
        await EnsureColumnAsync(db, "WebsiteRequests", "ArchivedAtUtc", "TEXT NULL");
        await EnsureColumnAsync(db, "WebsiteRequests", "ArchivedByUserId", "TEXT NULL");
        await EnsureColumnAsync(db, "WebsiteRequests", "ArchiveReason", "TEXT NOT NULL DEFAULT ''");
        await EnsureColumnAsync(db, "WebsiteRequests", "NeispuoCode", "TEXT NOT NULL DEFAULT ''");
        await EnsureColumnAsync(db, "WebsiteRequests", "PendingArchiveAction", "TEXT NOT NULL DEFAULT ''");
        await EnsureColumnAsync(db, "WebsiteRequests", "ArchiveRequestedAtUtc", "TEXT NULL");
        await EnsureColumnAsync(db, "WebsiteRequests", "ArchiveRequestedByUserId", "TEXT NULL");
        await EnsureColumnAsync(db, "WebsiteRequests", "WebsiteId", "INTEGER NULL");

        await EnsureColumnAsync(db, "TeamOrders", "IsArchived", "INTEGER NOT NULL DEFAULT 0");
        await EnsureColumnAsync(db, "TeamOrders", "IsDeleted", "INTEGER NOT NULL DEFAULT 0");
        await EnsureColumnAsync(db, "TeamOrders", "ArchivedAtUtc", "TEXT NULL");
        await EnsureColumnAsync(db, "TeamOrders", "ArchivedByUserId", "TEXT NULL");

        await EnsureColumnAsync(db, "MonitoringIncidents", "InternalNotes", "TEXT NOT NULL DEFAULT ''");

        await EnsureColumnAsync(db, "CmsPages", "MenuOrder", "INTEGER NOT NULL DEFAULT 0");
        await EnsureColumnAsync(db, "CmsPages", "ParentPageId", "INTEGER NULL");
        await EnsureColumnAsync(db, "CmsPages", "ShowInMenu", "INTEGER NOT NULL DEFAULT 1");
        await EnsureColumnAsync(db, "CmsPages", "Language", "TEXT NOT NULL DEFAULT 'bg'");
        await EnsureColumnAsync(db, "CmsPages", "MigrationSourceKey", "TEXT NOT NULL DEFAULT ''");
        await EnsureColumnAsync(db, "CmsPages", "MigrationSourceHash", "TEXT NOT NULL DEFAULT ''");
        await db.Database.ExecuteSqlRawAsync("CREATE INDEX IF NOT EXISTS \"IX_CmsPages_WebsiteId_MigrationSourceKey\" ON \"CmsPages\" (\"WebsiteId\", \"MigrationSourceKey\");");

        await EnsureColumnAsync(db, "MediaAssets", "Folder", "TEXT NOT NULL DEFAULT 'Общи'");
        await EnsureColumnAsync(db, "MediaAssets", "Tags", "TEXT NOT NULL DEFAULT ''");
        await EnsureColumnAsync(db, "MediaAssets", "AltText", "TEXT NOT NULL DEFAULT ''");

        await EnsureColumnAsync(db, "FormSubmissions", "Status", "TEXT NOT NULL DEFAULT 'New'");
        await EnsureColumnAsync(db, "FormSubmissions", "InternalNotes", "TEXT NOT NULL DEFAULT ''");
        await EnsureColumnAsync(db, "FormSubmissions", "HandledAtUtc", "TEXT NULL");

        await EnsureColumnAsync(db, "BackupSnapshots", "SnapshotJson", "TEXT NOT NULL DEFAULT ''");
        await EnsureColumnAsync(db, "BackupSnapshots", "PageCount", "INTEGER NOT NULL DEFAULT 0");

        await db.Database.ExecuteSqlRawAsync("""
            CREATE TABLE IF NOT EXISTS "CmsPageRevisions" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_CmsPageRevisions" PRIMARY KEY AUTOINCREMENT,
                "WebsiteId" INTEGER NOT NULL,
                "CmsPageId" INTEGER NOT NULL,
                "Title" TEXT NOT NULL DEFAULT '',
                "Slug" TEXT NOT NULL DEFAULT '',
                "BodyHtml" TEXT NOT NULL DEFAULT '',
                "Status" INTEGER NOT NULL,
                "MetaTitle" TEXT NOT NULL DEFAULT '',
                "MetaDescription" TEXT NOT NULL DEFAULT '',
                "NoIndex" INTEGER NOT NULL DEFAULT 0,
                "Language" TEXT NOT NULL DEFAULT 'bg',
                "Action" TEXT NOT NULL DEFAULT 'Редакция',
                "CreatedByUserId" TEXT NULL,
                "CreatedAtUtc" TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS "IX_CmsPageRevisions_CmsPageId_CreatedAtUtc" ON "CmsPageRevisions" ("CmsPageId", "CreatedAtUtc");
            CREATE TABLE IF NOT EXISTS "CmsAuditEntries" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_CmsAuditEntries" PRIMARY KEY AUTOINCREMENT,
                "WebsiteId" INTEGER NOT NULL,
                "UserId" TEXT NULL,
                "UserDisplayName" TEXT NOT NULL DEFAULT '',
                "Action" TEXT NOT NULL DEFAULT '',
                "EntityType" TEXT NOT NULL DEFAULT '',
                "EntityName" TEXT NOT NULL DEFAULT '',
                "Details" TEXT NOT NULL DEFAULT '',
                "CreatedAtUtc" TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS "IX_CmsAuditEntries_WebsiteId_CreatedAtUtc" ON "CmsAuditEntries" ("WebsiteId", "CreatedAtUtc");
            CREATE TABLE IF NOT EXISTS "WebsiteMigrationPlans" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_WebsiteMigrationPlans" PRIMARY KEY AUTOINCREMENT,
                "WebsiteId" INTEGER NOT NULL,
                "SourceUrl" TEXT NOT NULL DEFAULT '',
                "Platform" TEXT NOT NULL DEFAULT 'WordPress',
                "Status" TEXT NOT NULL DEFAULT 'Планиране',
                "TestDomain" TEXT NOT NULL DEFAULT '',
                "ProductionDomain" TEXT NOT NULL DEFAULT '',
                "ImportedPages" INTEGER NOT NULL DEFAULT 0,
                "ImportedMedia" INTEGER NOT NULL DEFAULT 0,
                "LastImportAtUtc" TEXT NULL,
                "Notes" TEXT NOT NULL DEFAULT '',
                "UpdatedByUserId" TEXT NULL,
                "UpdatedAtUtc" TEXT NOT NULL,
                CONSTRAINT "FK_WebsiteMigrationPlans_Websites_WebsiteId" FOREIGN KEY ("WebsiteId") REFERENCES "Websites" ("Id") ON DELETE CASCADE
            );
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_WebsiteMigrationPlans_WebsiteId" ON "WebsiteMigrationPlans" ("WebsiteId");
            CREATE TABLE IF NOT EXISTS "MigrationRedirects" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_MigrationRedirects" PRIMARY KEY AUTOINCREMENT,
                "WebsiteId" INTEGER NOT NULL,
                "SourcePath" TEXT NOT NULL DEFAULT '',
                "TargetPath" TEXT NOT NULL DEFAULT '',
                "HttpStatus" INTEGER NOT NULL DEFAULT 301,
                "IsActive" INTEGER NOT NULL DEFAULT 1,
                CONSTRAINT "FK_MigrationRedirects_Websites_WebsiteId" FOREIGN KEY ("WebsiteId") REFERENCES "Websites" ("Id") ON DELETE CASCADE
            );
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_MigrationRedirects_WebsiteId_SourcePath" ON "MigrationRedirects" ("WebsiteId", "SourcePath");
            CREATE TABLE IF NOT EXISTS "LaunchChecklistItems" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_LaunchChecklistItems" PRIMARY KEY AUTOINCREMENT,
                "WebsiteId" INTEGER NOT NULL,
                "Key" TEXT NOT NULL DEFAULT '',
                "Label" TEXT NOT NULL DEFAULT '',
                "Team" TEXT NOT NULL DEFAULT '',
                "IsRequired" INTEGER NOT NULL DEFAULT 1,
                "IsComplete" INTEGER NOT NULL DEFAULT 0,
                "Notes" TEXT NOT NULL DEFAULT '',
                "CompletedByUserId" TEXT NULL,
                "CompletedAtUtc" TEXT NULL,
                "SortOrder" INTEGER NOT NULL DEFAULT 0,
                CONSTRAINT "FK_LaunchChecklistItems_Websites_WebsiteId" FOREIGN KEY ("WebsiteId") REFERENCES "Websites" ("Id") ON DELETE CASCADE
            );
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_LaunchChecklistItems_WebsiteId_Key" ON "LaunchChecklistItems" ("WebsiteId", "Key");
            CREATE TABLE IF NOT EXISTS "PortalContentItems" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_PortalContentItems" PRIMARY KEY AUTOINCREMENT,
                "WebsiteId" INTEGER NOT NULL,
                "Type" TEXT NOT NULL DEFAULT 'News',
                "Title" TEXT NOT NULL DEFAULT '',
                "Slug" TEXT NOT NULL DEFAULT '',
                "Category" TEXT NOT NULL DEFAULT '',
                "Summary" TEXT NOT NULL DEFAULT '',
                "BodyHtml" TEXT NOT NULL DEFAULT '',
                "FeaturedImageUrl" TEXT NOT NULL DEFAULT '',
                "AttachmentUrl" TEXT NOT NULL DEFAULT '',
                "AttachmentName" TEXT NOT NULL DEFAULT '',
                "EventStartUtc" TEXT NULL,
                "EventEndUtc" TEXT NULL,
                "PublishedAtUtc" TEXT NULL,
                "Status" INTEGER NOT NULL DEFAULT 0,
                "IsFeatured" INTEGER NOT NULL DEFAULT 0,
                "CreatedAtUtc" TEXT NOT NULL,
                "UpdatedAtUtc" TEXT NOT NULL,
                "UpdatedByUserId" TEXT NULL,
                CONSTRAINT "FK_PortalContentItems_Websites_WebsiteId" FOREIGN KEY ("WebsiteId") REFERENCES "Websites" ("Id") ON DELETE CASCADE
            );
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_PortalContentItems_WebsiteId_Type_Slug" ON "PortalContentItems" ("WebsiteId", "Type", "Slug");
            CREATE TABLE IF NOT EXISTS "TeamHandoffs" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_TeamHandoffs" PRIMARY KEY AUTOINCREMENT,
                "WebsiteRequestId" INTEGER NULL,
                "WebsiteId" INTEGER NULL,
                "ClientAccountId" INTEGER NULL,
                "FromUserId" TEXT NOT NULL,
                "ToUserId" TEXT NOT NULL,
                "FromRole" TEXT NOT NULL DEFAULT '',
                "ToRole" TEXT NOT NULL DEFAULT '',
                "Title" TEXT NOT NULL DEFAULT '',
                "Instructions" TEXT NOT NULL DEFAULT '',
                "ResponseNote" TEXT NOT NULL DEFAULT '',
                "Priority" INTEGER NOT NULL DEFAULT 1,
                "Status" INTEGER NOT NULL DEFAULT 0,
                "CreatedAtUtc" TEXT NOT NULL,
                "DueAtUtc" TEXT NULL,
                "AcceptedAtUtc" TEXT NULL,
                "CompletedAtUtc" TEXT NULL,
                CONSTRAINT "FK_TeamHandoffs_WebsiteRequests_WebsiteRequestId" FOREIGN KEY ("WebsiteRequestId") REFERENCES "WebsiteRequests" ("Id") ON DELETE SET NULL,
                CONSTRAINT "FK_TeamHandoffs_Websites_WebsiteId" FOREIGN KEY ("WebsiteId") REFERENCES "Websites" ("Id") ON DELETE SET NULL,
                CONSTRAINT "FK_TeamHandoffs_ClientAccounts_ClientAccountId" FOREIGN KEY ("ClientAccountId") REFERENCES "ClientAccounts" ("Id") ON DELETE SET NULL,
                CONSTRAINT "FK_TeamHandoffs_AspNetUsers_FromUserId" FOREIGN KEY ("FromUserId") REFERENCES "AspNetUsers" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "FK_TeamHandoffs_AspNetUsers_ToUserId" FOREIGN KEY ("ToUserId") REFERENCES "AspNetUsers" ("Id") ON DELETE RESTRICT
            );
            CREATE INDEX IF NOT EXISTS "IX_TeamHandoffs_ToUserId_Status_DueAtUtc" ON "TeamHandoffs" ("ToUserId", "Status", "DueAtUtc");
            CREATE INDEX IF NOT EXISTS "IX_TeamHandoffs_WebsiteRequestId_Status" ON "TeamHandoffs" ("WebsiteRequestId", "Status");
            CREATE TABLE IF NOT EXISTS "SavedAdminSearches" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_SavedAdminSearches" PRIMARY KEY AUTOINCREMENT,
                "UserId" TEXT NOT NULL,
                "Name" TEXT NOT NULL DEFAULT '',
                "Query" TEXT NOT NULL DEFAULT '',
                "Scope" TEXT NOT NULL DEFAULT 'all',
                "CreatedAtUtc" TEXT NOT NULL,
                CONSTRAINT "FK_SavedAdminSearches_AspNetUsers_UserId" FOREIGN KEY ("UserId") REFERENCES "AspNetUsers" ("Id") ON DELETE CASCADE
            );
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_SavedAdminSearches_UserId_Name" ON "SavedAdminSearches" ("UserId", "Name");
            CREATE TABLE IF NOT EXISTS "ManagedSiteProfiles" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_ManagedSiteProfiles" PRIMARY KEY AUTOINCREMENT,
                "WebsiteId" INTEGER NOT NULL,
                "SourceNumber" INTEGER NOT NULL,
                "Location" TEXT NOT NULL DEFAULT '',
                "Region" TEXT NOT NULL DEFAULT '',
                "Bulstat" TEXT NOT NULL DEFAULT '',
                "NeispuoCode" TEXT NOT NULL DEFAULT '',
                "PackageName" TEXT NOT NULL DEFAULT '',
                "HostingSpace" TEXT NOT NULL DEFAULT '',
                "Salesperson" TEXT NOT NULL DEFAULT '',
                "ContractReference" TEXT NOT NULL DEFAULT '',
                "SelectedTemplate" TEXT NOT NULL DEFAULT '',
                "LastUpdatedText" TEXT NOT NULL DEFAULT '',
                "ManagementMode" TEXT NOT NULL DEFAULT '',
                "Phone" TEXT NOT NULL DEFAULT '',
                "ClientEmail" TEXT NOT NULL DEFAULT '',
                "OfficialDomainRaw" TEXT NOT NULL DEFAULT '',
                "TestDomain" TEXT NOT NULL DEFAULT '',
                "PreviousSite" TEXT NOT NULL DEFAULT '',
                "RenewalDate" TEXT NOT NULL DEFAULT '',
                "PaidUntil" TEXT NOT NULL DEFAULT '',
                "PaidThroughDate" TEXT NULL,
                "MonthlyFeeText" TEXT NOT NULL DEFAULT '',
                "RawDataJson" TEXT NOT NULL DEFAULT '',
                "ProtectedCredentials" TEXT NOT NULL DEFAULT '',
                "ImportedAtUtc" TEXT NOT NULL,
                CONSTRAINT "FK_ManagedSiteProfiles_Websites_WebsiteId" FOREIGN KEY ("WebsiteId") REFERENCES "Websites" ("Id") ON DELETE CASCADE
            );
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_ManagedSiteProfiles_WebsiteId" ON "ManagedSiteProfiles" ("WebsiteId");
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_ManagedSiteProfiles_SourceNumber" ON "ManagedSiteProfiles" ("SourceNumber");
            CREATE TABLE IF NOT EXISTS "PaymentRecords" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_PaymentRecords" PRIMARY KEY AUTOINCREMENT,
                "ManagedSiteProfileId" INTEGER NOT NULL,
                "PaidOn" TEXT NOT NULL,
                "PaidThroughDate" TEXT NOT NULL,
                "Amount" TEXT NULL,
                "Currency" TEXT NOT NULL DEFAULT 'BGN',
                "Note" TEXT NOT NULL DEFAULT '',
                "RecordedByUserId" TEXT NULL,
                "RecordedByName" TEXT NOT NULL DEFAULT '',
                "CreatedAtUtc" TEXT NOT NULL,
                CONSTRAINT "FK_PaymentRecords_ManagedSiteProfiles_ManagedSiteProfileId" FOREIGN KEY ("ManagedSiteProfileId") REFERENCES "ManagedSiteProfiles" ("Id") ON DELETE CASCADE
            );
            CREATE INDEX IF NOT EXISTS "IX_PaymentRecords_ManagedSiteProfileId_PaidThroughDate" ON "PaymentRecords" ("ManagedSiteProfileId", "PaidThroughDate");
            """);
        await EnsureColumnAsync(db, "ManagedSiteProfiles", "PaidThroughDate", "TEXT NULL");
        await EnsureColumnAsync(db, "ManagedSiteProfiles", "MonthlyFeeText", "TEXT NOT NULL DEFAULT ''");
    }

    private static async Task EnsureColumnAsync(ApplicationDbContext db, string tableName, string columnName, string definition)
    {
        var connection = db.Database.GetDbConnection();
        if (connection.State != System.Data.ConnectionState.Open)
            await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = $"PRAGMA table_info(\"{tableName}\")";
        var exists = false;
        await using (var reader = await command.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                if (string.Equals(reader.GetString(1), columnName, StringComparison.OrdinalIgnoreCase))
                {
                    exists = true;
                    break;
                }
            }
        }

        if (!exists)
        {
            await using var alter = connection.CreateCommand();
            alter.CommandText = $"ALTER TABLE \"{tableName}\" ADD COLUMN \"{columnName}\" {definition}";
            await alter.ExecuteNonQueryAsync();
        }
    }

    private static async Task<ApplicationUser> EnsureUserAsync(UserManager<ApplicationUser> userManager, string email, string? password, string displayName, string department, string jobTitle, string role, string? username = null)
    {
        var user = await userManager.FindByEmailAsync(email);
        if (user is null)
        {
            if (string.IsNullOrWhiteSpace(password))
                throw new InvalidOperationException($"Set the seed password environment variable before creating {email}.");
            user = new ApplicationUser { UserName = string.IsNullOrWhiteSpace(username) ? email : username, Email = email, EmailConfirmed = true, DisplayName = displayName, Department = department, JobTitle = jobTitle };
            var result = await userManager.CreateAsync(user, password);
            if (!result.Succeeded) throw new InvalidOperationException(string.Join("; ", result.Errors.Select(e => e.Description)));
        }
        else
        {
            user.UserName = string.IsNullOrWhiteSpace(username) ? email : username;
            user.DisplayName = displayName;
            user.Department = department;
            user.JobTitle = jobTitle;
            user.IsActive = true;
            var updated = await userManager.UpdateAsync(user);
            if (!updated.Succeeded) throw new InvalidOperationException(string.Join("; ", updated.Errors.Select(e => e.Description)));

            if (ResetPasswords && !string.IsNullOrWhiteSpace(password))
            {
                var token = await userManager.GeneratePasswordResetTokenAsync(user);
                var reset = await userManager.ResetPasswordAsync(user, token, password);
                if (!reset.Succeeded) throw new InvalidOperationException($"Password reset for {email} failed: " + string.Join("; ", reset.Errors.Select(e => e.Description)));
                await userManager.SetLockoutEndDateAsync(user, null);
                await userManager.ResetAccessFailedCountAsync(user);
                Console.WriteLine($"[SiteFlow] Password reset for {email}.");
            }
        }
        if (!await userManager.IsInRoleAsync(user, role)) await userManager.AddToRoleAsync(user, role);
        return user;
    }

    // Starter catalog. Only adds services whose Code is missing, so edits made in the admin are kept.
    // Prices are placeholders; nothing is locked (LocksFeature = false) until an admin enables it.
    private static async Task EnsureServiceCatalogAsync(ApplicationDbContext db)
    {
        var catalog = new[]
        {
            new ServiceOffering { Code = "addon-assistant", Name = "AI помощник Боби", Category = ServiceCategories.AddOn, BillingPeriod = BillingPeriods.Monthly, Price = 9m, SortOrder = 100, FeatureKey = ServiceFeatures.Assistant, Description = "AI помощник в портала, който пише и редактира текстове за новини, страници и събития." },
            new ServiceOffering { Code = "addon-seo", Name = "Разширено SEO", Category = ServiceCategories.AddOn, BillingPeriod = BillingPeriods.Monthly, Price = 12m, SortOrder = 110, FeatureKey = ServiceFeatures.Seo, Description = "SEO модул, месечен одит и отчет с препоръки." },
            new ServiceOffering { Code = "addon-forms", Name = "Онлайн формуляри и записвания", Category = ServiceCategories.AddOn, BillingPeriod = BillingPeriods.Monthly, Price = 5m, SortOrder = 120, FeatureKey = ServiceFeatures.Forms, Description = "Формуляри за контакт, прием и записване за събития с известия по имейл." },
            new ServiceOffering { Code = "addon-backups", Name = "Ежедневни бекъпи", Category = ServiceCategories.AddOn, BillingPeriod = BillingPeriods.Monthly, Price = 5m, SortOrder = 130, Description = "Автоматично копие всеки ден, пазено 30 дни, с възстановяване при нужда." },
            new ServiceOffering { Code = "addon-monitoring", Name = "Мониторинг 24/7", Category = ServiceCategories.AddOn, BillingPeriod = BillingPeriods.Monthly, Price = 4m, SortOrder = 140, Description = "Проверка на сайта на всеки няколко минути и известие при срив." },
            new ServiceOffering { Code = "addon-language", Name = "Допълнителен език", Category = ServiceCategories.AddOn, BillingPeriod = BillingPeriods.Monthly, Price = 6m, SortOrder = 150, Description = "Втора езикова версия на сайта (английски, немски и др.)." },
            new ServiceOffering { Code = "addon-storage", Name = "Допълнително място +5 GB", Category = ServiceCategories.AddOn, BillingPeriod = BillingPeriods.Monthly, Price = 3m, SortOrder = 160, Description = "Повече място за снимки, видео и документи." },
            new ServiceOffering { Code = "addon-users", Name = "Допълнителни потребители", Category = ServiceCategories.AddOn, BillingPeriod = BillingPeriods.Monthly, Price = 3m, SortOrder = 170, Description = "+5 потребителя в CMS с отделни права." },
            new ServiceOffering { Code = "addon-domain-mail", Name = "Домейн и имейл адреси", Category = ServiceCategories.AddOn, BillingPeriod = BillingPeriods.Yearly, Price = 30m, SortOrder = 180, Description = "Поддръжка на собствен домейн и до 10 имейл адреса." },
            new ServiceOffering { Code = "addon-support-hours", Name = "Часове поддръжка (5 ч./месец)", Category = ServiceCategories.AddOn, BillingPeriod = BillingPeriods.Monthly, Price = 50m, SortOrder = 190, Description = "Пакет часове за промени, нови страници и съдържание от нашия екип." },
            new ServiceOffering { Code = "addon-accessibility", Name = "Достъпност (WCAG)", Category = ServiceCategories.AddOn, BillingPeriod = BillingPeriods.Yearly, Price = 60m, SortOrder = 200, Description = "Годишна проверка и корекции за достъпност на сайта." },
            new ServiceOffering { Code = "once-redesign", Name = "Редизайн / смяна на шаблон", Category = ServiceCategories.OneTime, BillingPeriod = BillingPeriods.OneTime, Price = 250m, SortOrder = 300, Description = "Нов дизайн или преминаване към друг шаблон със запазване на съдържанието." },
            new ServiceOffering { Code = "once-migration", Name = "Миграция от стар сайт", Category = ServiceCategories.OneTime, BillingPeriod = BillingPeriods.OneTime, Price = 150m, SortOrder = 310, Description = "Пренасяне на страници, новини и документи от предишния сайт." },
            new ServiceOffering { Code = "once-training", Name = "Обучение на екипа", Category = ServiceCategories.OneTime, BillingPeriod = BillingPeriods.OneTime, Price = 80m, SortOrder = 320, Description = "Онлайн обучение (2 ч.) за работа с CMS." },
            new ServiceOffering { Code = "once-content", Name = "Снимки и текстове", Category = ServiceCategories.OneTime, BillingPeriod = BillingPeriods.OneTime, Price = 200m, SortOrder = 330, Description = "Професионални снимки и написване на текстове за основните страници." },
            // Extras outside the contract packages (чл. 3.5 и 7.3: модулите се заплащат еднократно, доработките – 36 € / 30 мин.).
            new ServiceOffering { Code = "once-module-news", Name = "Модул Новини", Category = ServiceCategories.OneTime, BillingPeriod = BillingPeriods.OneTime, Price = 72m, SortOrder = 340, FeatureKey = ServiceFeatures.News, Description = "Добавя раздел Новини към сайт с пакет Старт. Включен в Стандарт и Стандарт+." },
            new ServiceOffering { Code = "once-module-events", Name = "Модул Календар на събития", Category = ServiceCategories.OneTime, BillingPeriod = BillingPeriods.OneTime, Price = 72m, SortOrder = 350, FeatureKey = ServiceFeatures.Events, Description = "Календар на събитията в сайта. Включен в Стандарт+." },
            new ServiceOffering { Code = "once-extra-page", Name = "Нова страница извън пакета", Category = ServiceCategories.OneTime, BillingPeriod = BillingPeriods.OneTime, Price = 36m, SortOrder = 360, Description = "Нова страница или подстраница извън структурата на пакета. Цена за 30 мин. работа; по-сложните се оценяват предварително." },
            new ServiceOffering { Code = "once-extra-work", Name = "Извънредна поддръжка / доработка", Category = ServiceCategories.OneTime, BillingPeriod = BillingPeriods.OneTime, Price = 36m, SortOrder = 370, Description = "Редизайн, доработки и корекции над лимита на пакета: 36 € без ДДС за всеки започнати 30 минути." }
        };

        // Contract packages are kept per site (SitePackages), no longer as services in the catalog.
        await db.ServiceOfferings.Where(x => x.Code.StartsWith("pkg-") && x.IsActive).ExecuteUpdateAsync(s => s.SetProperty(x => x.IsActive, false));

        var existingCodes = (await db.ServiceOfferings.Select(x => x.Code).ToListAsync()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var missing = catalog.Where(x => !existingCodes.Contains(x.Code)).ToList();
        if (missing.Count == 0) return;
        db.ServiceOfferings.AddRange(missing);
        await db.SaveChangesAsync();
    }

    private static async Task EnsurePackagesAsync(ApplicationDbContext db)
    {
        var imported = await SiteFlow.Services.SitePackageService.ImportFromProfilesAsync(db);
        if (imported > 0) Console.WriteLine($"[SiteFlow] Imported {imported} site packages from the managed sites table.");

        var demo = await db.Websites.Include(x => x.ClientAccount).FirstOrDefaultAsync(x => x.ClientAccount.Slug == "demo-uchilishte");
        if (demo is null || await db.SitePackages.AnyAsync(x => x.WebsiteId == demo.Id)) return;
        var plan = PackagePlans.Get(PackagePlans.StandardPlus)!;
        var package = new SitePackage { WebsiteId = demo.Id, ClientAccountId = demo.ClientAccountId, ContractNumber = "DEMO-001", ContractDate = DateTime.Today.AddMonths(-3), MonthlyFee = PackagePlans.FeeEur(plan), Notes = "Демо договор", UpdatedByName = "Демо" };
        PackagePlans.ApplyDefaults(package, plan);
        db.SitePackages.Add(package);
        await db.SaveChangesAsync();
    }

    // Demo client with a live, published website. Login: demo-client / demo.client@siteflow.local,
    // password from SITEFLOW_DEMO_CLIENT_PASSWORD (falls back to SITEFLOW_CLIENT_PASSWORD).
    private static async Task EnsureDemoClientAsync(ApplicationDbContext db, UserManager<ApplicationUser> userManager, List<WebsiteTemplate> templates, string adminUserId)
    {
        const string demoEmail = "demo.client@siteflow.local";
        const string demoSlug = "demo-uchilishte";

        var password = Environment.GetEnvironmentVariable("SITEFLOW_DEMO_CLIENT_PASSWORD");
        if (string.IsNullOrWhiteSpace(password)) password = Environment.GetEnvironmentVariable("SITEFLOW_CLIENT_PASSWORD");
        if (await userManager.FindByEmailAsync(demoEmail) is null && string.IsNullOrWhiteSpace(password))
        {
            Console.WriteLine("[SiteFlow] Demo client skipped: set SITEFLOW_DEMO_CLIENT_PASSWORD to create it.");
            return;
        }

        var user = await EnsureUserAsync(userManager, demoEmail, password, "Демо Клиент", "Client", ClientRoles.Label(ClientRoles.SiteOwner), "Client", "demo-client");

        var client = await db.ClientAccounts.FirstOrDefaultAsync(x => x.Slug == demoSlug);
        if (client is null)
        {
            client = new ClientAccount { CompanyName = "СУ „Демо“ – примерно училище", Slug = demoSlug, ContactName = "Демо Клиент", ContactEmail = demoEmail, ContactPhone = "+359 2 000 0000" };
            db.ClientAccounts.Add(client);
            await db.SaveChangesAsync();

            var template = templates.FirstOrDefault(x => x.Slug == "uchilishten-portal-klasika") ?? templates.FirstOrDefault();
            var website = new Website
            {
                ClientAccountId = client.Id,
                WebsiteTemplateId = template?.Id,
                Name = "СУ „Демо“",
                Domain = "demo-uchilishte.siteflow.local",
                Status = WebsiteStatus.Healthy,
                IsMonitoringEnabled = false,
                UptimePercent = 100m,
                DefaultLanguage = "bg"
            };
            db.Websites.Add(website);
            await db.SaveChangesAsync();

            var now = DateTime.UtcNow;
            db.CmsPages.AddRange(
                new CmsPage { WebsiteId = website.Id, Title = "Начало", Slug = "", MenuOrder = 0, Status = ContentStatus.Published, MetaTitle = "СУ „Демо“", MetaDescription = "Примерен училищен сайт в SiteFlow.", UpdatedByUserId = adminUserId,
                    BodyHtml = "<h1>Добре дошли в СУ „Демо“</h1><p>Това е примерен сайт, създаден в SiteFlow. Редактирайте страниците, новините и събитията от клиентския портал.</p><h2>Защо да изберете нас</h2><ul><li>Профилирани паралелки по STEM и чужди езици</li><li>Модерна материална база и библиотека</li><li>Извънкласни клубове и спорт</li></ul>" },
                new CmsPage { WebsiteId = website.Id, Title = "За училището", Slug = "za-nas", MenuOrder = 1, Status = ContentStatus.Published, MetaTitle = "За училището | СУ „Демо“", MetaDescription = "История, мисия и екип.", UpdatedByUserId = adminUserId,
                    BodyHtml = "<h1>За училището</h1><p>СУ „Демо“ обучава ученици от 1. до 12. клас. Нашата мисия е да създаваме любознателни, отговорни и уверени млади хора.</p><h2>Екип</h2><p>Над 60 преподаватели с опит в иновативното обучение.</p>" },
                new CmsPage { WebsiteId = website.Id, Title = "Прием", Slug = "priem", MenuOrder = 2, Status = ContentStatus.Published, MetaTitle = "Прием | СУ „Демо“", MetaDescription = "Прием в 1., 5. и 8. клас.", UpdatedByUserId = adminUserId,
                    BodyHtml = "<h1>Прием</h1><p>Приемът в 1., 5. и 8. клас се извършва по графика на Министерството на образованието и науката.</p><ol><li>Подаване на заявление</li><li>Класиране</li><li>Записване</li></ol>" },
                new CmsPage { WebsiteId = website.Id, Title = "Контакти", Slug = "kontakti", MenuOrder = 3, Status = ContentStatus.Published, MetaTitle = "Контакти | СУ „Демо“", MetaDescription = "Адрес, телефон и имейл.", UpdatedByUserId = adminUserId,
                    BodyHtml = "<h1>Контакти</h1><p>гр. София, ул. „Примерна“ 1</p><p>Телефон: +359 2 000 0000</p><p>Имейл: demo.client@siteflow.local</p>" },
                new CmsPage { WebsiteId = website.Id, Title = "Кариери", Slug = "karieri", MenuOrder = 4, Status = ContentStatus.Draft, UpdatedByUserId = adminUserId,
                    BodyHtml = "<h1>Кариери</h1><p>Чернова: свободни позиции за учители.</p>" }
            );

            db.PortalContentItems.AddRange(
                new PortalContentItem { WebsiteId = website.Id, Type = "News", Title = "Започна новата учебна година", Slug = "nova-uchebna-godina", Category = "Новини", Summary = "Тържествено откриване на учебната година в двора на училището.", BodyHtml = "<p>С много усмивки посрещнахме учениците и родителите на 15 септември.</p>", Status = ContentStatus.Published, IsFeatured = true, PublishedAtUtc = now.AddDays(-5), UpdatedByUserId = adminUserId },
                new PortalContentItem { WebsiteId = website.Id, Type = "News", Title = "Отбор по роботика спечели първо място", Slug = "robotika-parvo-myasto", Category = "Постижения", Summary = "Нашите ученици спечелиха национално състезание по роботика.", BodyHtml = "<p>Поздравления за отбора и неговия ръководител!</p>", Status = ContentStatus.Published, PublishedAtUtc = now.AddDays(-2), UpdatedByUserId = adminUserId },
                new PortalContentItem { WebsiteId = website.Id, Type = "Event", Title = "Ден на отворените врати", Slug = "den-na-otvorenite-vrati", Category = "Прием", Summary = "Запознайте се с училището, преподавателите и програмите.", BodyHtml = "<p>Очакваме ви в 10:00 ч. във фоайето на училището.</p>", Status = ContentStatus.Published, EventStartUtc = now.AddDays(14).Date.AddHours(8), EventEndUtc = now.AddDays(14).Date.AddHours(12), PublishedAtUtc = now.AddDays(-1), UpdatedByUserId = adminUserId },
                new PortalContentItem { WebsiteId = website.Id, Type = "Document", Title = "Правилник за дейността на училището", Slug = "pravilnik", Category = "Документи", Summary = "Актуален правилник за учебната година.", Status = ContentStatus.Published, PublishedAtUtc = now.AddDays(-20), UpdatedByUserId = adminUserId }
            );
            await db.SaveChangesAsync();
            Console.WriteLine($"[SiteFlow] Demo client created: /site/{demoSlug}");
        }

        if (!await db.ClientMemberships.AnyAsync(x => x.ClientAccountId == client.Id && x.UserId == user.Id))
        {
            db.ClientMemberships.Add(new ClientMembership { ClientAccountId = client.Id, UserId = user.Id, ClientRole = ClientRoles.SiteOwner });
            await db.SaveChangesAsync();
        }
    }

    private static async Task EnsureRolesAsync(UserManager<ApplicationUser> userManager, ApplicationUser user, params string[] roles)
    {
        foreach (var role in roles)
            if (!await userManager.IsInRoleAsync(user, role))
                await userManager.AddToRoleAsync(user, role);
    }

    private static async Task ReassignLegacyDesignerWorkAsync(ApplicationDbContext db, string legacyDesignerId, string venceslavaId)
    {
        if (legacyDesignerId == venceslavaId) return;

        foreach (var request in await db.WebsiteRequests.Where(x => x.AssignedToUserId == legacyDesignerId).ToListAsync())
            request.AssignedToUserId = venceslavaId;

        foreach (var order in await db.TeamOrders.IgnoreQueryFilters().Where(x => x.AssignedToUserId == legacyDesignerId).ToListAsync())
            order.AssignedToUserId = venceslavaId;

        foreach (var incident in await db.MonitoringIncidents.Where(x => x.AssignedToUserId == legacyDesignerId).ToListAsync())
            incident.AssignedToUserId = venceslavaId;

        await db.SaveChangesAsync();
    }

    private static async Task DisableLegacyUsersAsync(ApplicationDbContext db, UserManager<ApplicationUser> userManager, string venceslavaId)
    {
        foreach (var email in new[] { "admin@siteflow.local", "designer@siteflow.local" })
        {
            var legacyUser = await userManager.FindByEmailAsync(email);
            if (legacyUser is null) continue;
            await ReassignLegacyDesignerWorkAsync(db, legacyUser.Id, venceslavaId);
            legacyUser.IsActive = false;
            var updated = await userManager.UpdateAsync(legacyUser);
            if (!updated.Succeeded) throw new InvalidOperationException(string.Join("; ", updated.Errors.Select(e => e.Description)));
        }
    }
}
