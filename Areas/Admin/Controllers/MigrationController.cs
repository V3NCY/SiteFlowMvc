using System.Text;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using System.Xml;
using System.Xml.Linq;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SiteFlow.Data;
using SiteFlow.Models;
using SiteFlow.Services;
using SiteFlow.ViewModels;

namespace SiteFlow.Areas.Admin.Controllers;

[Area("Admin"), Authorize(Policy = TeamPolicies.ManageInfrastructure)]
public class MigrationController : Controller
{
    private const long MaxImportBytes = 50 * 1024 * 1024;
    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly ICmsOperationsService _cmsOperations;
    private readonly IRequestWorkflowService _workflow;

    public MigrationController(ApplicationDbContext db, UserManager<ApplicationUser> userManager, ICmsOperationsService cmsOperations, IRequestWorkflowService workflow)
    {
        _db = db;
        _userManager = userManager;
        _cmsOperations = cmsOperations;
        _workflow = workflow;
    }

    public async Task<IActionResult> Index(int? websiteId)
    {
        var websites = await _db.Websites
            .Include(x => x.ClientAccount)
            .Include(x => x.ManagedProfile)
            .Where(x => !x.IsArchived && !x.IsDeleted)
            .OrderBy(x => x.ClientAccount.CompanyName)
            .ToListAsync();
        var website = websiteId.HasValue
            ? websites.FirstOrDefault(x => x.Id == websiteId.Value)
            : websites.FirstOrDefault();
        if (website is null) return View(new MigrationLaunchViewModel { Websites = websites });

        var plan = await EnsurePlanAsync(website);
        await EnsureChecklistAsync(website.Id);
        var model = new MigrationLaunchViewModel
        {
            Website = website,
            Plan = plan,
            Websites = websites,
            Request = await _db.WebsiteRequests.FirstOrDefaultAsync(x => x.WebsiteId == website.Id && !x.IsArchived && !x.IsDeleted),
            Redirects = await _db.MigrationRedirects.Where(x => x.WebsiteId == website.Id).OrderBy(x => x.SourcePath).ToListAsync(),
            Checklist = await _db.LaunchChecklistItems.Where(x => x.WebsiteId == website.Id).OrderBy(x => x.SortOrder).ToListAsync(),
            AuditEntries = await _db.CmsAuditEntries.Where(x => x.WebsiteId == website.Id).OrderByDescending(x => x.CreatedAtUtc).Take(12).ToListAsync()
        };
        model.CanPublish = await CanManageLaunchAsync();
        return View(model);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdatePlan(int websiteId, string? sourceUrl, string? platform, string? testDomain, string? productionDomain, string? notes)
    {
        var website = await _db.Websites.FirstOrDefaultAsync(x => x.Id == websiteId && !x.IsArchived && !x.IsDeleted);
        if (website is null) return NotFound();
        var plan = await EnsurePlanAsync(website);
        plan.SourceUrl = CleanUrl(sourceUrl);
        plan.Platform = string.IsNullOrWhiteSpace(platform) ? "WordPress" : platform.Trim()[..Math.Min(platform.Trim().Length, 40)];
        plan.TestDomain = CleanDomain(testDomain);
        plan.ProductionDomain = CleanDomain(productionDomain);
        plan.Notes = TrimTo(notes, 2000);
        plan.Status = plan.LastImportAtUtc.HasValue ? "Преглед" : "Планиране";
        plan.UpdatedByUserId = _userManager.GetUserId(User);
        plan.UpdatedAtUtc = DateTime.UtcNow;
        await _cmsOperations.LogAsync(websiteId, plan.UpdatedByUserId, "Обновен миграционен план", "Миграция", website.Name, $"Източник: {plan.Platform}; официален домейн: {plan.ProductionDomain}");
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Миграционният план е запазен.";
        return RedirectToAction(nameof(Index), new { websiteId });
    }

    [HttpPost, ValidateAntiForgeryToken, RequestSizeLimit(MaxImportBytes)]
    public async Task<IActionResult> ImportWordPress(int websiteId, IFormFile? exportFile)
    {
        if (!await CanManageLaunchAsync()) return Forbid();
        var website = await _db.Websites.Include(x => x.ClientAccount).FirstOrDefaultAsync(x => x.Id == websiteId && !x.IsArchived && !x.IsDeleted);
        if (website is null) return NotFound();
        if (exportFile is null || exportFile.Length == 0)
        {
            TempData["Toast"] = "Изберете WordPress export файл във формат XML.";
            return RedirectToAction(nameof(Index), new { websiteId });
        }
        if (exportFile.Length > MaxImportBytes || !string.Equals(Path.GetExtension(exportFile.FileName), ".xml", StringComparison.OrdinalIgnoreCase))
        {
            TempData["Toast"] = "Позволен е XML файл до 50 MB.";
            return RedirectToAction(nameof(Index), new { websiteId });
        }

        XDocument document;
        try
        {
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = MaxImportBytes * 2 };
            await using var stream = exportFile.OpenReadStream();
            using var reader = XmlReader.Create(stream, settings);
            document = XDocument.Load(reader, LoadOptions.None);
        }
        catch (Exception ex) when (ex is XmlException or InvalidOperationException)
        {
            TempData["Toast"] = "Файлът не е валиден WordPress XML export.";
            return RedirectToAction(nameof(Index), new { websiteId });
        }

        var currentPages = await _db.CmsPages.Where(x => x.WebsiteId == websiteId).ToListAsync();
        var existingSlugs = currentPages.Select(x => x.Slug).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var pagesBySource = currentPages.Where(x => !string.IsNullOrWhiteSpace(x.MigrationSourceKey)).ToDictionary(x => x.MigrationSourceKey, StringComparer.OrdinalIgnoreCase);
        var existingMediaUrls = (await _db.MediaAssets.Where(x => x.WebsiteId == websiteId).Select(x => x.Url).ToListAsync()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var existingRedirects = (await _db.MigrationRedirects.Where(x => x.WebsiteId == websiteId).Select(x => x.SourcePath).ToListAsync()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var menuOrder = currentPages.Count == 0 ? 0 : currentPages.Max(x => x.MenuOrder) + 1;
        var importedPages = 0;
        var updatedPages = 0;
        var importedMedia = 0;

        foreach (var item in document.Descendants().Where(x => x.Name.LocalName == "item"))
        {
            var type = ChildValue(item, "post_type").ToLowerInvariant();
            var status = ChildValue(item, "status").ToLowerInvariant();
            if (type is "page" or "post")
            {
                if (status is not ("publish" or "draft" or "private")) continue;
                var title = TrimTo(ChildValue(item, "title"), 180);
                if (string.IsNullOrWhiteSpace(title)) title = type == "post" ? "Импортирана новина" : "Импортирана страница";
                var rawSlug = ChildValue(item, "post_name");
                var baseSlug = string.IsNullOrWhiteSpace(rawSlug) ? Slugify(title) : Slugify(rawSlug);
                var body = SanitizeHtml(ChildValue(item, "encoded"));
                var oldLink = ChildValue(item, "link");
                var sourceId = ChildValue(item, "post_id");
                var sourceKey = TrimTo($"wordpress:{(string.IsNullOrWhiteSpace(sourceId) ? oldLink : sourceId)}", 220);
                var sourceHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{title}\n{body}"))).ToLowerInvariant();
                pagesBySource.TryGetValue(sourceKey, out var page);
                page ??= currentPages.FirstOrDefault(x => string.Equals(x.Slug, baseSlug, StringComparison.OrdinalIgnoreCase) && string.IsNullOrWhiteSpace(x.MigrationSourceKey));
                if (page is not null)
                {
                    page.MigrationSourceKey = sourceKey;
                    if (page.MigrationSourceHash == sourceHash) continue;
                    page.Title = title;
                    page.BodyHtml = TrimTo(body, 10000);
                    page.MetaDescription = TrimTo(StripTags(body), 320);
                    page.MigrationSourceHash = sourceHash;
                    page.UpdatedAtUtc = DateTime.UtcNow;
                    page.UpdatedByUserId = _userManager.GetUserId(User);
                    updatedPages++;
                }
                else
                {
                    var slug = UniqueSlug(baseSlug, existingSlugs);
                    page = new CmsPage
                    {
                        WebsiteId = websiteId, Title = title, Slug = slug, BodyHtml = TrimTo(body, 10000),
                        Status = ContentStatus.Draft, MetaTitle = title, MetaDescription = TrimTo(StripTags(body), 320),
                        NoIndex = true, MenuOrder = menuOrder++, ShowInMenu = type == "page", Language = "bg",
                        MigrationSourceKey = sourceKey, MigrationSourceHash = sourceHash,
                        UpdatedAtUtc = DateTime.UtcNow, UpdatedByUserId = _userManager.GetUserId(User)
                    };
                    _db.CmsPages.Add(page);
                    pagesBySource[sourceKey] = page;
                    importedPages++;
                }

                var sourcePath = GetPath(oldLink);
                var targetPath = string.IsNullOrWhiteSpace(page.Slug) ? "/" : $"/{page.Slug}";
                if (!string.IsNullOrWhiteSpace(sourcePath) && !existingRedirects.Contains(sourcePath) && !string.Equals(sourcePath, targetPath, StringComparison.OrdinalIgnoreCase))
                {
                    _db.MigrationRedirects.Add(new MigrationRedirect { WebsiteId = websiteId, SourcePath = sourcePath, TargetPath = targetPath });
                    existingRedirects.Add(sourcePath);
                }
            }
            else if (type == "attachment")
            {
                var url = ChildValue(item, "attachment_url");
                if (string.IsNullOrWhiteSpace(url)) url = ChildValue(item, "guid");
                if (string.IsNullOrWhiteSpace(url) || existingMediaUrls.Contains(url)) continue;
                var title = TrimTo(ChildValue(item, "title"), 220);
                var fileName = Uri.TryCreate(url, UriKind.Absolute, out var mediaUri) ? Path.GetFileName(mediaUri.LocalPath) : title;
                if (string.IsNullOrWhiteSpace(fileName)) fileName = string.IsNullOrWhiteSpace(title) ? "wordpress-media" : title;
                _db.MediaAssets.Add(new MediaAsset
                {
                    WebsiteId = websiteId,
                    FileName = TrimTo(fileName, 220),
                    Url = TrimTo(url, 500),
                    ContentType = TrimTo(ChildValue(item, "post_mime_type"), 120),
                    Folder = "WordPress импорт",
                    Tags = "wordpress, импорт",
                    AltText = title,
                    UploadedAtUtc = DateTime.UtcNow
                });
                existingMediaUrls.Add(url);
                importedMedia++;
            }
        }

        var plan = await EnsurePlanAsync(website);
        plan.Platform = "WordPress";
        plan.Status = "Преглед";
        plan.ImportedPages += importedPages;
        plan.ImportedMedia += importedMedia;
        plan.LastImportAtUtc = DateTime.UtcNow;
        plan.UpdatedByUserId = _userManager.GetUserId(User);
        plan.UpdatedAtUtc = DateTime.UtcNow;
        await _cmsOperations.LogAsync(websiteId, plan.UpdatedByUserId, "WordPress Delta Sync", "Миграция", exportFile.FileName, $"{importedPages} нови, {updatedPages} обновени страници, {importedMedia} нови медии.");
        await _db.SaveChangesAsync();
        TempData["Toast"] = importedPages + updatedPages + importedMedia == 0
            ? "Delta Sync не откри промени спрямо последния импорт."
            : $"Delta Sync завърши: {importedPages} нови, {updatedPages} обновени страници и {importedMedia} нови медии.";
        return RedirectToAction(nameof(Index), new { websiteId });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> AddRedirect(int websiteId, string? sourcePath, string? targetPath, int httpStatus = 301)
    {
        var source = NormalizePath(sourcePath);
        var target = NormalizePath(targetPath);
        if (source == "/" || target == "/" && string.IsNullOrWhiteSpace(targetPath))
        {
            TempData["Toast"] = "Въведете стар и нов URL път.";
            return RedirectToAction(nameof(Index), new { websiteId });
        }
        var existing = await _db.MigrationRedirects.FirstOrDefaultAsync(x => x.WebsiteId == websiteId && x.SourcePath == source);
        if (existing is null)
            _db.MigrationRedirects.Add(new MigrationRedirect { WebsiteId = websiteId, SourcePath = source, TargetPath = target, HttpStatus = httpStatus == 302 ? 302 : 301 });
        else
        {
            existing.TargetPath = target;
            existing.HttpStatus = httpStatus == 302 ? 302 : 301;
            existing.IsActive = true;
        }
        await _db.SaveChangesAsync();
        TempData["Toast"] = "URL пренасочването е запазено.";
        return RedirectToAction(nameof(Index), new { websiteId });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteRedirect(int id)
    {
        var redirect = await _db.MigrationRedirects.FindAsync(id);
        if (redirect is null) return NotFound();
        var websiteId = redirect.WebsiteId;
        _db.MigrationRedirects.Remove(redirect);
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Пренасочването е премахнато.";
        return RedirectToAction(nameof(Index), new { websiteId });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateChecklist(int id, bool isComplete, string? notes)
    {
        var item = await _db.LaunchChecklistItems.FindAsync(id);
        if (item is null) return NotFound();
        item.IsComplete = isComplete;
        item.Notes = TrimTo(notes, 500);
        item.CompletedByUserId = isComplete ? _userManager.GetUserId(User) : null;
        item.CompletedAtUtc = isComplete ? DateTime.UtcNow : null;
        await _cmsOperations.LogAsync(item.WebsiteId, _userManager.GetUserId(User), isComplete ? "Завършена проверка" : "Върната проверка", "Публикуване", item.Label, item.Notes);
        await _db.SaveChangesAsync();
        TempData["Toast"] = isComplete ? "Проверката е отбелязана като завършена." : "Проверката е върната за работа.";
        return RedirectToAction(nameof(Index), new { websiteId = item.WebsiteId });
    }

    public async Task<IActionResult> ExportRedirects(int websiteId)
    {
        var rows = await _db.MigrationRedirects.Where(x => x.WebsiteId == websiteId && x.IsActive).OrderBy(x => x.SourcePath).ToListAsync();
        var csv = new StringBuilder("old_url,new_url,status\r\n");
        foreach (var row in rows) csv.AppendLine($"\"{Csv(row.SourcePath)}\",\"{Csv(row.TargetPath)}\",{row.HttpStatus}");
        var content = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray();
        return File(content, "text/csv", $"redirects-{websiteId}.csv");
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Publish(int websiteId)
    {
        if (!await CanManageLaunchAsync()) return Forbid();
        var website = await _db.Websites.Include(x => x.ClientAccount).FirstOrDefaultAsync(x => x.Id == websiteId && !x.IsArchived && !x.IsDeleted);
        if (website is null) return NotFound();
        var plan = await EnsurePlanAsync(website);
        var incomplete = await _db.LaunchChecklistItems.CountAsync(x => x.WebsiteId == websiteId && x.IsRequired && !x.IsComplete);
        if (incomplete > 0 || string.IsNullOrWhiteSpace(plan.ProductionDomain))
        {
            TempData["Toast"] = "Публикуването е блокирано. Завършете задължителните проверки и задайте официален домейн.";
            return RedirectToAction(nameof(Index), new { websiteId });
        }
        var request = await _db.WebsiteRequests.FirstOrDefaultAsync(x => x.WebsiteId == websiteId && !x.IsArchived && !x.IsDeleted);
        if (request is not null)
        {
            var marker = $"REQ-{request.Id:0000}:CUSTOM:";
            if (await _db.TeamOrders.AnyAsync(x => x.Notes.Contains(marker) && x.Status != WorkStatus.Done))
            {
                TempData["Toast"] = "Публикуването е блокирано. По заявката има незавършени уточнения или действия.";
                return RedirectToAction(nameof(Index), new { websiteId });
            }
        }

        var userId = _userManager.GetUserId(User);
        await _cmsOperations.CreateBackupAsync(websiteId, "Автоматичен архив преди публикуване", userId);
        website.Domain = plan.ProductionDomain;
        website.CheckUrl = $"https://{plan.ProductionDomain}";
        website.Status = WebsiteStatus.Healthy;
        website.IsMonitoringEnabled = true;
        website.MaintenanceMode = false;
        plan.Status = "Онлайн";
        plan.UpdatedByUserId = userId;
        plan.UpdatedAtUtc = DateTime.UtcNow;
        if (request is not null)
        {
            request.Status = RequestStatus.Online;
            await _workflow.EnsureTaskForRequestAsync(request, request.Status);
        }
        await _cmsOperations.LogAsync(websiteId, userId, "Публикуван сайт", "Публикуване", website.Name, $"Официален домейн: {website.Domain}; AI мониторингът е включен.");
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Сайтът е публикуван, архивът е създаден и AI мониторингът е включен.";
        return RedirectToAction(nameof(Index), new { websiteId });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ReturnToStaging(int websiteId)
    {
        if (!await CanManageLaunchAsync()) return Forbid();
        var website = await _db.Websites.FirstOrDefaultAsync(x => x.Id == websiteId);
        if (website is null) return NotFound();
        var plan = await EnsurePlanAsync(website);
        if (string.IsNullOrWhiteSpace(plan.TestDomain))
        {
            TempData["Toast"] = "Първо задайте тестов домейн.";
            return RedirectToAction(nameof(Index), new { websiteId });
        }
        var userId = _userManager.GetUserId(User);
        await _cmsOperations.CreateBackupAsync(websiteId, "Автоматичен архив преди връщане към тестов домейн", userId);
        website.Domain = plan.TestDomain;
        website.CheckUrl = string.Empty;
        website.Status = WebsiteStatus.Setup;
        website.IsMonitoringEnabled = false;
        plan.Status = "Преглед";
        plan.UpdatedByUserId = userId;
        plan.UpdatedAtUtc = DateTime.UtcNow;
        await _cmsOperations.LogAsync(websiteId, userId, "Върнат към тестов домейн", "Публикуване", website.Name, plan.TestDomain);
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Сайтът е върнат към тестовия домейн след автоматичен архив.";
        return RedirectToAction(nameof(Index), new { websiteId });
    }

    private async Task<WebsiteMigrationPlan> EnsurePlanAsync(Website website)
    {
        var plan = await _db.WebsiteMigrationPlans.FirstOrDefaultAsync(x => x.WebsiteId == website.Id);
        if (plan is not null) return plan;
        var isTest = IsTestDomain(website.Domain);
        plan = new WebsiteMigrationPlan
        {
            WebsiteId = website.Id,
            TestDomain = isTest ? website.Domain : $"{website.ClientAccount?.Slug ?? Slugify(website.Name)}-test.siteflow.local",
            ProductionDomain = isTest ? string.Empty : website.Domain,
            UpdatedAtUtc = DateTime.UtcNow
        };
        _db.WebsiteMigrationPlans.Add(plan);
        await _db.SaveChangesAsync();
        return plan;
    }

    private async Task EnsureChecklistAsync(int websiteId)
    {
        if (await _db.LaunchChecklistItems.AnyAsync(x => x.WebsiteId == websiteId)) return;
        var defaults = new[]
        {
            ("migration", "Импортът или миграцията са завършени", "Sys Admin"),
            ("content", "Съдържанието и правописът са прегледани", "Web Designer"),
            ("navigation", "Менютата и вътрешните връзки работят", "Web Designer"),
            ("responsive", "Проверени са desktop, tablet и mobile", "QA"),
            ("forms", "Формите и известията са тествани", "QA"),
            ("seo", "SEO данните и URL пренасочванията са готови", "QA"),
            ("dns", "DNS настройките са подготвени", "Sys Admin"),
            ("ssl", "SSL сертификатът е подготвен", "Sys Admin"),
            ("backup", "Създадена е финална точка за възстановяване", "Sys Admin"),
            ("approval", "Клиентът е одобрил финалния вариант", "Call Center")
        };
        _db.LaunchChecklistItems.AddRange(defaults.Select((x, i) => new LaunchChecklistItem { WebsiteId = websiteId, Key = x.Item1, Label = x.Item2, Team = x.Item3, SortOrder = i + 1 }));
        await _db.SaveChangesAsync();
    }

    private static string ChildValue(XElement item, string localName) =>
        item.Elements().FirstOrDefault(x => x.Name.LocalName == localName)?.Value?.Trim() ?? string.Empty;

    private static string SanitizeHtml(string html)
    {
        if (string.IsNullOrWhiteSpace(html)) return string.Empty;
        var clean = Regex.Replace(html, @"<\s*(script|style|iframe|object|embed|form)\b[^>]*>.*?<\s*/\s*\1\s*>", string.Empty, RegexOptions.IgnoreCase | RegexOptions.Singleline);
        clean = Regex.Replace(clean, @"\son\w+\s*=\s*(?:""[^""]*""|'[^']*'|[^\s>]+)", string.Empty, RegexOptions.IgnoreCase);
        clean = Regex.Replace(clean, @"javascript\s*:", string.Empty, RegexOptions.IgnoreCase);
        return clean.Trim();
    }

    private static string StripTags(string value) => Regex.Replace(value ?? string.Empty, "<[^>]+>", " ").Replace("&nbsp;", " ").Trim();
    private static string TrimTo(string? value, int length) { var clean = value?.Trim() ?? string.Empty; return clean.Length <= length ? clean : clean[..length]; }
    private static string CleanDomain(string? value)
    {
        var domain = (value ?? string.Empty).Trim().TrimEnd('/');
        domain = Regex.Replace(domain, @"^https?://", string.Empty, RegexOptions.IgnoreCase);
        return TrimTo(domain, 180);
    }
    private static string CleanUrl(string? value) => TrimTo(value, 500);
    private static bool IsTestDomain(string domain) => domain.Contains("test", StringComparison.OrdinalIgnoreCase) || domain.EndsWith(".local", StringComparison.OrdinalIgnoreCase) || domain.Contains("staging", StringComparison.OrdinalIgnoreCase);
    private static string NormalizePath(string? value)
    {
        var path = GetPath(value ?? string.Empty);
        if (string.IsNullOrWhiteSpace(path)) return "/";
        return path.StartsWith('/') ? path : $"/{path}";
    }
    private static string GetPath(string value)
    {
        if (Uri.TryCreate(value, UriKind.Absolute, out var uri)) return string.IsNullOrWhiteSpace(uri.PathAndQuery) ? "/" : uri.PathAndQuery;
        return value.Trim();
    }
    private static string UniqueSlug(string baseSlug, HashSet<string> existing)
    {
        if (string.IsNullOrWhiteSpace(baseSlug)) baseSlug = "importirana-stranica";
        var slug = baseSlug;
        var suffix = 2;
        while (!existing.Add(slug)) slug = $"{baseSlug}-{suffix++}";
        return slug;
    }
    private static string Slugify(string value)
    {
        var slug = Regex.Replace(value.ToLowerInvariant(), @"[^a-z0-9а-я]+", "-").Trim('-');
        return string.IsNullOrWhiteSpace(slug) ? "page" : slug;
    }
    private static string Csv(string value) => value.Replace("\"", "\"\"");

    private async Task<bool> CanManageLaunchAsync()
    {
        await Task.CompletedTask;
        return User.IsInRole("Admin") || User.IsInRole(TeamRoles.SuperAdmin) || User.IsInRole(TeamRoles.SysAdmin);
    }
}
