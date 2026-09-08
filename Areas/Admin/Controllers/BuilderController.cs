using System.Security.Claims;
using System.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SiteFlow.Data;
using SiteFlow.Models;
using SiteFlow.Services;
using SiteFlow.ViewModels;

namespace SiteFlow.Areas.Admin.Controllers;

[Area("Admin"), Authorize(Policy = TeamPolicies.ManageDesign)]
public class BuilderController : Controller
{
    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".webp", ".gif", ".svg", ".mp4", ".webm", ".mov",
        ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx", ".txt", ".zip"
    };

    private const long MaxUploadBytes = 100 * 1024 * 1024;
    private readonly ApplicationDbContext _db;
    private readonly IWebHostEnvironment _environment;
    private readonly ICmsOperationsService _cmsOperations;

    public BuilderController(ApplicationDbContext db, IWebHostEnvironment environment, ICmsOperationsService cmsOperations)
    {
        _db = db;
        _environment = environment;
        _cmsOperations = cmsOperations;
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int websiteId, int? pageId, string? page)
    {
        var model = await BuildModelAsync(websiteId, pageId, page);
        return model is null
            ? NotFound()
            : View("~/Areas/Client/Views/Builder/Edit.cshtml", model);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(
        int websiteId,
        int id,
        string title,
        string bodyHtml,
        ContentStatus status,
        string? slug,
        string? metaTitle,
        string? metaDescription,
        bool noIndex,
        string? domain,
        int? websiteTemplateId,
        WebsiteStatus websiteStatus,
        string? defaultLanguage,
        string? clientEditingMode,
        bool maintenanceMode,
        bool isMonitoringEnabled,
        string? customCss,
        string? customJavaScript)
    {
        var website = await _db.Websites.FirstOrDefaultAsync(x => x.Id == websiteId && !x.IsArchived);
        if (website is null) return NotFound();

        var contentPage = await _db.CmsPages.FirstOrDefaultAsync(x => x.Id == id && x.WebsiteId == website.Id);
        if (contentPage is null) return NotFound();

        if (string.IsNullOrWhiteSpace(title))
        {
            TempData["Toast"] = "Името на страницата е задължително.";
            return RedirectToAction(nameof(Edit), new { websiteId, pageId = id });
        }

        var requestedSlug = string.IsNullOrWhiteSpace(slug) ? contentPage.Slug : Slugify(slug);
        var duplicateSlug = await _db.CmsPages.AnyAsync(x => x.WebsiteId == website.Id && x.Id != id && x.Slug == requestedSlug);
        if (duplicateSlug)
        {
            TempData["Toast"] = "Друга страница вече използва този адрес.";
            return RedirectToAction(nameof(Edit), new { websiteId, pageId = id });
        }

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        await _cmsOperations.CaptureRevisionAsync(contentPage, userId, "Визуална редакция");
        contentPage.Title = title.Trim();
        contentPage.Slug = requestedSlug;
        contentPage.BodyHtml = bodyHtml ?? string.Empty;
        contentPage.Status = status;
        contentPage.MetaTitle = metaTitle?.Trim() ?? string.Empty;
        contentPage.MetaDescription = metaDescription?.Trim() ?? string.Empty;
        contentPage.NoIndex = noIndex;
        contentPage.UpdatedAtUtc = DateTime.UtcNow;
        contentPage.UpdatedByUserId = userId;

        var cleanDomain = (domain ?? string.Empty).Trim().TrimEnd('/');
        website.Domain = cleanDomain;
        website.CheckUrl = string.IsNullOrWhiteSpace(cleanDomain)
            ? string.Empty
            : cleanDomain.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? cleanDomain : $"https://{cleanDomain}";
        website.WebsiteTemplateId = websiteTemplateId;
        website.Status = websiteStatus;
        website.DefaultLanguage = NormalizeLanguage(defaultLanguage);
        website.ClientEditingMode = clientEditingMode == "Advanced" ? "Advanced" : "Safe";
        website.MaintenanceMode = maintenanceMode;
        website.IsMonitoringEnabled = isMonitoringEnabled;
        website.CustomCss = TrimCode(customCss, 1_000_000);
        website.CustomJavaScript = TrimCode(customJavaScript, 1_000_000);
        await _cmsOperations.LogAsync(website.Id, userId, "Дизайн и код", "Страница", contentPage.Title, "HTML съдържанието, стиловете и настройките са запазени.");

        await _db.SaveChangesAsync();
        TempData["Toast"] = "Съдържанието и супер админ настройките са запазени.";
        return RedirectToAction(nameof(Edit), new { websiteId, pageId = contentPage.Id });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CreatePage(int websiteId)
    {
        var website = await _db.Websites.FirstOrDefaultAsync(x => x.Id == websiteId && !x.IsArchived);
        if (website is null) return NotFound();

        var number = 1;
        string slug;
        do slug = $"nova-stranica-{number++}";
        while (await _db.CmsPages.AnyAsync(x => x.WebsiteId == websiteId && x.Slug == slug));

        var contentPage = new CmsPage
        {
            WebsiteId = websiteId,
            Title = "Нова страница",
            Slug = slug,
            Status = ContentStatus.Draft,
            BodyHtml = "<section class=\"sf-block sf-text\" data-sf-block=\"text\"><h2>Нова страница</h2><p>Добавете съдържание чрез блоковете вляво.</p></section>",
            UpdatedAtUtc = DateTime.UtcNow,
            UpdatedByUserId = User.FindFirstValue(ClaimTypes.NameIdentifier)
        };
        _db.CmsPages.Add(contentPage);
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Създадена е нова чернова.";
        return RedirectToAction(nameof(Edit), new { websiteId, pageId = contentPage.Id });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DuplicatePage(int websiteId, int id)
    {
        var source = await _db.CmsPages.FirstOrDefaultAsync(x => x.Id == id && x.WebsiteId == websiteId);
        if (source is null) return NotFound();

        var baseSlug = string.IsNullOrWhiteSpace(source.Slug) ? "nachalo-kopie" : $"{source.Slug}-kopie";
        var slug = baseSlug;
        var suffix = 2;
        while (await _db.CmsPages.AnyAsync(x => x.WebsiteId == websiteId && x.Slug == slug)) slug = $"{baseSlug}-{suffix++}";

        var copy = new CmsPage
        {
            WebsiteId = websiteId,
            Title = $"{source.Title} - копие",
            Slug = slug,
            BodyHtml = source.BodyHtml,
            Status = ContentStatus.Draft,
            MetaTitle = source.MetaTitle,
            MetaDescription = source.MetaDescription,
            NoIndex = true,
            UpdatedAtUtc = DateTime.UtcNow,
            UpdatedByUserId = User.FindFirstValue(ClaimTypes.NameIdentifier)
        };
        _db.CmsPages.Add(copy);
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Страницата е копирана като чернова.";
        return RedirectToAction(nameof(Edit), new { websiteId, pageId = copy.Id });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DeletePage(int websiteId, int id)
    {
        var pages = await _db.CmsPages.Where(x => x.WebsiteId == websiteId).OrderBy(x => x.Id).ToListAsync();
        var contentPage = pages.FirstOrDefault(x => x.Id == id);
        if (contentPage is null) return NotFound();
        if (pages.Count == 1)
        {
            TempData["Toast"] = "Сайтът трябва да има поне една страница.";
            return RedirectToAction(nameof(Edit), new { websiteId, pageId = id });
        }

        var nextPageId = pages.First(x => x.Id != id).Id;
        _db.CmsPages.Remove(contentPage);
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Страницата е изтрита.";
        return RedirectToAction(nameof(Edit), new { websiteId, pageId = nextPageId });
    }

    [HttpPost, ValidateAntiForgeryToken, RequestSizeLimit(MaxUploadBytes)]
    public async Task<IActionResult> UploadMedia(int websiteId, int id, IFormFile? mediaFile)
    {
        var website = await _db.Websites.FirstOrDefaultAsync(x => x.Id == websiteId && !x.IsArchived);
        if (website is null) return NotFound();
        if (mediaFile is null || mediaFile.Length == 0)
        {
            TempData["Toast"] = "Изберете файл за качване.";
            return RedirectToAction(nameof(Edit), new { websiteId, pageId = id });
        }
        if (mediaFile.Length > MaxUploadBytes)
        {
            TempData["Toast"] = "Максималният размер е 100 MB.";
            return RedirectToAction(nameof(Edit), new { websiteId, pageId = id });
        }

        var extension = Path.GetExtension(mediaFile.FileName);
        if (!AllowedExtensions.Contains(extension))
        {
            TempData["Toast"] = "Този файлов формат не е позволен.";
            return RedirectToAction(nameof(Edit), new { websiteId, pageId = id });
        }

        var webRoot = _environment.WebRootPath ?? Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");
        var relativeFolder = Path.Combine("uploads", website.Id.ToString());
        var folder = Path.Combine(webRoot, relativeFolder);
        Directory.CreateDirectory(folder);
        var storedName = $"{Guid.NewGuid():N}{extension.ToLowerInvariant()}";
        await using (var stream = System.IO.File.Create(Path.Combine(folder, storedName)))
            await mediaFile.CopyToAsync(stream);

        _db.MediaAssets.Add(new MediaAsset
        {
            WebsiteId = website.Id,
            FileName = Path.GetFileName(mediaFile.FileName),
            Url = $"/uploads/{website.Id}/{storedName}",
            ContentType = mediaFile.ContentType ?? "application/octet-stream",
            SizeBytes = mediaFile.Length,
            UploadedAtUtc = DateTime.UtcNow
        });
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Файлът е качен и е готов за поставяне в страницата.";
        return RedirectToAction(nameof(Edit), new { websiteId, pageId = id });
    }

    private async Task<VisualEditorViewModel?> BuildModelAsync(int websiteId, int? pageId, string? pageSlug)
    {
        var website = await _db.Websites
            .Include(x => x.ClientAccount)
            .Include(x => x.WebsiteTemplate)
            .Include(x => x.ManagedProfile)
            .FirstOrDefaultAsync(x => x.Id == websiteId && !x.IsArchived);
        if (website is null) return null;

        var pages = await _db.CmsPages
            .Where(x => x.WebsiteId == website.Id)
            .OrderBy(x => x.Slug == string.Empty ? 0 : 1)
            .ThenBy(x => x.Title)
            .ToListAsync();
        if (pages.Count == 0)
        {
            var companyName = WebUtility.HtmlEncode(website.ClientAccount.CompanyName);
            var starterPage = new CmsPage
            {
                WebsiteId = website.Id,
                Title = "Начало",
                Slug = string.Empty,
                Status = ContentStatus.Draft,
                BodyHtml = $"<section class=\"sf-block sf-hero tone-soft\" data-sf-block=\"hero\"><div><span>Работна версия</span><h2>{companyName}</h2><p>Добавете съдържанието, снимките и структурата на началната страница.</p><a href=\"#contacts\">Научете повече</a></div></section><section class=\"sf-block sf-text\" data-sf-block=\"text\"><h2>За институцията</h2><p>Тази чернова е създадена в SiteFlow и не променя реалния сайт, докато не бъде публикувана чрез процеса за миграция и пускане.</p></section>",
                MetaTitle = website.ClientAccount.CompanyName,
                NoIndex = true,
                UpdatedAtUtc = DateTime.UtcNow,
                UpdatedByUserId = User.FindFirstValue(ClaimTypes.NameIdentifier)
            };
            _db.CmsPages.Add(starterPage);
            await _db.SaveChangesAsync();
            await _cmsOperations.LogAsync(website.Id, starterPage.UpdatedByUserId, "Създадено работно копие", "Страница", starterPage.Title, "Начална CMS чернова за редакция на управляван реален сайт.");
            await _db.SaveChangesAsync();
            pages.Add(starterPage);
        }
        var normalizedSlug = (pageSlug ?? string.Empty).Trim('/');
        var currentPage = pageId.HasValue
            ? pages.FirstOrDefault(x => x.Id == pageId.Value)
            : pages.FirstOrDefault(x => x.Slug == normalizedSlug);
        currentPage ??= pages.FirstOrDefault();
        if (currentPage is null) return null;

        return new VisualEditorViewModel
        {
            Client = website.ClientAccount,
            Website = website,
            Page = currentPage,
            Pages = pages,
            MediaAssets = await _db.MediaAssets.Where(x => x.WebsiteId == website.Id && x.Folder != MediaAsset.InternalDocumentsFolder).OrderByDescending(x => x.UploadedAtUtc).ToListAsync(),
            Templates = await _db.WebsiteTemplates.Where(x => x.IsPublished).OrderBy(x => x.Name).ToListAsync(),
            IsSuperAdmin = true,
            ClientUsersCount = await _db.ClientMemberships.CountAsync(x => x.ClientAccountId == website.ClientAccountId),
            OpenIncidentsCount = await _db.MonitoringIncidents.CountAsync(x => x.WebsiteId == website.Id && x.Status != IncidentStatus.Resolved && x.Status != IncidentStatus.Ignored)
        };
    }

    private static string Slugify(string value)
    {
        var chars = value.Trim().ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray();
        var slug = new string(chars);
        while (slug.Contains("--")) slug = slug.Replace("--", "-");
        return slug.Trim('-');
    }

    private static string NormalizeLanguage(string? language) => language?.Trim().ToLowerInvariant() == "en" ? "en" : "bg";

    private static string TrimCode(string? value, int maxLength)
    {
        var code = value ?? string.Empty;
        return code.Length <= maxLength ? code : code[..maxLength];
    }
}
