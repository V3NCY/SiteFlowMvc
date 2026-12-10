using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SiteFlow.Data;
using SiteFlow.Models;
using SiteFlow.Services;
using SiteFlow.ViewModels;

namespace SiteFlow.Areas.Admin.Controllers;

[Area("Admin"), Authorize(Policy = TeamPolicies.ManageDesign)]
public class ClientCmsController : Controller
{
    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase) { ".jpg", ".jpeg", ".png", ".webp", ".gif", ".svg", ".mp4", ".webm", ".mov", ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx", ".txt", ".zip" };
    private const long MaxUploadBytes = 100 * 1024 * 1024;

    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IWebHostEnvironment _environment;
    private readonly ICmsOperationsService _cmsOperations;

    public ClientCmsController(ApplicationDbContext db, UserManager<ApplicationUser> userManager, IWebHostEnvironment environment, ICmsOperationsService cmsOperations)
    {
        _db = db;
        _userManager = userManager;
        _environment = environment;
        _cmsOperations = cmsOperations;
    }

    public async Task<IActionResult> Index(int? clientId)
    {
        var clients = await _db.ClientAccounts
            .Where(x => x.Websites.Any(site => !site.IsArchived && !site.IsDeleted))
            .Include(x => x.Websites.Where(site => !site.IsArchived && !site.IsDeleted)).ThenInclude(x => x.ManagedProfile)
            .OrderBy(x => x.CompanyName).ToListAsync();
        var templates = await _db.WebsiteTemplates.Where(x => x.IsPublished).OrderBy(x => x.Name).ToListAsync();
        var selected = clientId.HasValue ? clients.FirstOrDefault(x => x.Id == clientId) : clients.FirstOrDefault();
        if (selected is null) return View(new ClientCmsAdminViewModel { Clients = clients, Templates = templates });

        var website = await _db.Websites.Include(x => x.WebsiteTemplate).Include(x => x.ManagedProfile).FirstOrDefaultAsync(x => x.ClientAccountId == selected.Id && !x.IsArchived && !x.IsDeleted);
        var model = new ClientCmsAdminViewModel { Clients = clients, Templates = templates, SelectedClient = selected, Website = website };

        model.Memberships = await _db.ClientMemberships.Include(x => x.User).Where(x => x.ClientAccountId == selected.Id).OrderBy(x => x.User.DisplayName).ToListAsync();
        model.ClientUsers = model.Memberships.Count;

        if (website is not null)
        {
            model.PublishedPages = await _db.CmsPages.CountAsync(x => x.WebsiteId == website.Id && x.Status == ContentStatus.Published);
            model.MediaCount = await _db.MediaAssets.CountAsync(x => x.WebsiteId == website.Id && x.Folder != MediaAsset.InternalDocumentsFolder);
            model.Pages = await _db.CmsPages.Where(x => x.WebsiteId == website.Id).OrderBy(x => x.Language).ThenBy(x => x.MenuOrder).ThenBy(x => x.Title).ToListAsync();
            model.MediaAssets = await _db.MediaAssets.Where(x => x.WebsiteId == website.Id && x.Folder != MediaAsset.InternalDocumentsFolder).OrderByDescending(x => x.UploadedAtUtc).ToListAsync();
            model.RecentSubmissions = await _db.FormSubmissions.Where(x => x.WebsiteId == website.Id).OrderByDescending(x => x.CreatedAtUtc).Take(10).ToListAsync();
            model.Backups = await _db.BackupSnapshots.Where(x => x.WebsiteId == website.Id).OrderByDescending(x => x.CreatedAtUtc).Take(10).ToListAsync();
            model.AuditEntries = await _db.CmsAuditEntries.Where(x => x.WebsiteId == website.Id).OrderByDescending(x => x.CreatedAtUtc).Take(30).ToListAsync();
            model.RevisionCounts = await _db.CmsPageRevisions.Where(x => x.WebsiteId == website.Id).GroupBy(x => x.CmsPageId).ToDictionaryAsync(x => x.Key, x => x.Count());
        }
        return View(model);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateClient(string companyName, string? contactName, string? contactEmail, string? domain, int? websiteTemplateId)
    {
        if (string.IsNullOrWhiteSpace(companyName))
        {
            TempData["Toast"] = "Името на институцията е задължително.";
            return RedirectToAction(nameof(Index));
        }

        var baseSlug = Slugify(companyName);
        var slug = baseSlug;
        var suffix = 2;
        while (await _db.ClientAccounts.AnyAsync(x => x.Slug == slug)) slug = $"{baseSlug}-{suffix++}";

        var client = new ClientAccount
        {
            CompanyName = companyName.Trim(),
            Slug = slug,
            ContactName = contactName?.Trim() ?? "",
            ContactEmail = contactEmail?.Trim() ?? ""
        };
        _db.ClientAccounts.Add(client);
        await _db.SaveChangesAsync();

        var cleanDomain = (domain ?? "").Trim().TrimEnd('/');
        var website = new Website
        {
            ClientAccountId = client.Id,
            WebsiteTemplateId = websiteTemplateId,
            Name = client.CompanyName,
            Domain = cleanDomain,
            CheckUrl = string.IsNullOrWhiteSpace(cleanDomain) ? "" : (cleanDomain.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? cleanDomain : $"https://{cleanDomain}"),
            Status = WebsiteStatus.Setup,
            UptimePercent = 100m
        };
        _db.Websites.Add(website);
        await _db.SaveChangesAsync();

        _db.CmsPages.Add(new CmsPage
        {
            WebsiteId = website.Id,
            Title = "Начало",
            Slug = "",
            BodyHtml = $"<h1>{System.Net.WebUtility.HtmlEncode(client.CompanyName)}</h1><p>Новият сайт е готов за редакция през SiteFlow CMS.</p>",
            Status = ContentStatus.Published,
            MetaTitle = client.CompanyName,
            MetaDescription = $"Официален сайт на {client.CompanyName}.",
            UpdatedAtUtc = DateTime.UtcNow,
            UpdatedByUserId = _userManager.GetUserId(User)
        });
        await _db.SaveChangesAsync();

        TempData["Toast"] = "Клиентският CMS е създаден със стартова начална страница.";
        return RedirectToAction(nameof(Index), new { clientId = client.Id });
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "Admin")]
    public async Task<IActionResult> CreateClientUser(int clientId, string email, string? username, string displayName, string clientRole, string temporaryPassword)
    {
        var client = await _db.ClientAccounts.FindAsync(clientId);
        if (client is null) return NotFound();

        clientRole = NormalizeClientRole(clientRole);
        if (clientRole == ClientRoles.SiteOwner && await _db.ClientMemberships.AnyAsync(x => x.ClientAccountId == clientId && x.ClientRole == ClientRoles.SiteOwner))
        {
            TempData["Toast"] = "Този сайт вече има главен клиентски администратор.";
            return Redirect($"{Url.Action(nameof(Index), new { clientId })}#tab-users");
        }

        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(temporaryPassword))
        {
            TempData["Toast"] = "Имейл и временна парола са задължителни.";
            return RedirectToAction(nameof(Index), new { clientId });
        }

        var user = await _userManager.FindByEmailAsync(email.Trim());
        if (user is null)
        {
            user = new ApplicationUser
            {
                UserName = string.IsNullOrWhiteSpace(username) ? email.Trim() : username.Trim(),
                Email = email.Trim(),
                EmailConfirmed = true,
                DisplayName = string.IsNullOrWhiteSpace(displayName) ? email.Trim() : displayName.Trim(),
                Department = "Client",
                JobTitle = ClientRoles.Label(clientRole),
                IsActive = true
            };
            var created = await _userManager.CreateAsync(user, temporaryPassword);
            if (!created.Succeeded)
            {
                TempData["Toast"] = string.Join(" ", created.Errors.Select(x => x.Description));
                return RedirectToAction(nameof(Index), new { clientId });
            }
        }

        if (!await _userManager.IsInRoleAsync(user, "Client")) await _userManager.AddToRoleAsync(user, "Client");

        var exists = await _db.ClientMemberships.AnyAsync(x => x.ClientAccountId == clientId && x.UserId == user.Id);
        if (!exists)
        {
            _db.ClientMemberships.Add(new ClientMembership
            {
                ClientAccountId = clientId,
                UserId = user.Id,
                ClientRole = clientRole
            });
            await _db.SaveChangesAsync();
        }

        TempData["Toast"] = "Клиентският вход е създаден и свързан с този CMS.";
        return Redirect($"{Url.Action(nameof(Index), new { clientId })}#tab-users");
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "Admin")]
    public async Task<IActionResult> UpdateClientUser(int membershipId, string clientRole, bool isActive)
    {
        var membership = await _db.ClientMemberships.Include(x => x.User).FirstOrDefaultAsync(x => x.Id == membershipId);
        if (membership is null) return NotFound();

        if (membership.ClientRole != ClientRoles.SiteOwner)
        {
            membership.ClientRole = NormalizeClientRole(clientRole);
            membership.User.JobTitle = ClientRoles.Label(membership.ClientRole);
            membership.User.IsActive = isActive;
            await _db.SaveChangesAsync();
            TempData["Toast"] = "Клиентският потребител е обновен.";
        }
        else
        {
            TempData["Toast"] = "Главният клиентски админ се контролира само от SiteFlow super admin процес.";
        }

        return Redirect($"{Url.Action(nameof(Index), new { clientId = membership.ClientAccountId })}#tab-users");
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateDesign(int websiteId, int? websiteTemplateId, WebsiteStatus status)
    {
        var website = await _db.Websites.FirstOrDefaultAsync(x => x.Id == websiteId && !x.IsArchived);
        if (website is null) return NotFound();
        website.WebsiteTemplateId = websiteTemplateId;
        website.Status = status;
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Дизайнът и статусът на сайта са обновени.";
        return RedirectToAction(nameof(Index), new { clientId = website.ClientAccountId });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CreatePage(int websiteId, string title, string? slug, ContentStatus status, string? language, int? parentPageId, bool showInMenu = true)
    {
        var website = await _db.Websites.FirstOrDefaultAsync(x => x.Id == websiteId && !x.IsArchived);
        if (website is null) return NotFound();
        if (string.IsNullOrWhiteSpace(title))
        {
            TempData["Toast"] = "Името на страницата е задължително.";
            return RedirectToAction(nameof(Index), new { clientId = website.ClientAccountId });
        }

        var requestedSlug = Slugify(string.IsNullOrWhiteSpace(slug) ? title : slug);
        if (await _db.CmsPages.AnyAsync(x => x.WebsiteId == websiteId && x.Slug == requestedSlug))
        {
            TempData["Toast"] = "Вече има страница с този адрес.";
            return RedirectToAction(nameof(Index), new { clientId = website.ClientAccountId });
        }

        var page = new CmsPage
        {
            WebsiteId = websiteId,
            Title = title.Trim(),
            Slug = requestedSlug,
            Status = status,
            BodyHtml = $"<h1>{System.Net.WebUtility.HtmlEncode(title.Trim())}</h1><p>Добавете съдържание за тази страница.</p>",
            MetaTitle = title.Trim(),
            MetaDescription = "",
            Language = NormalizeLanguage(language),
            ParentPageId = await ValidParentPageIdAsync(websiteId, parentPageId),
            ShowInMenu = showInMenu,
            MenuOrder = await _db.CmsPages.CountAsync(x => x.WebsiteId == websiteId),
            UpdatedAtUtc = DateTime.UtcNow,
            UpdatedByUserId = _userManager.GetUserId(User)
        };
        _db.CmsPages.Add(page);
        await _cmsOperations.LogAsync(websiteId, _userManager.GetUserId(User), "Създадена страница", "Страница", page.Title, $"Език: {page.Language}");
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Страницата е добавена към менюто.";
        return RedirectToAction(nameof(EditPage), new { id = page.Id });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> AddMediaAsset(int websiteId, string fileName, string url, string? contentType)
    {
        var website = await _db.Websites.FirstOrDefaultAsync(x => x.Id == websiteId && !x.IsArchived);
        if (website is null) return NotFound();
        if (string.IsNullOrWhiteSpace(url))
        {
            TempData["Toast"] = "Адресът на снимката или файла е задължителен.";
            return RedirectToAction(nameof(Index), new { clientId = website.ClientAccountId });
        }

        var cleanUrl = url.Trim();
        var inferredName = string.IsNullOrWhiteSpace(fileName) ? cleanUrl.Split('/', StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? "media" : fileName.Trim();
        _db.MediaAssets.Add(new MediaAsset
        {
            WebsiteId = websiteId,
            FileName = inferredName,
            Url = cleanUrl,
            ContentType = string.IsNullOrWhiteSpace(contentType) ? "image/*" : contentType.Trim(),
            Folder = "Общи",
            IsOptimized = false,
            UploadedAtUtc = DateTime.UtcNow
        });
        await _cmsOperations.LogAsync(websiteId, _userManager.GetUserId(User), "Добавена медия", "Галерия", inferredName, cleanUrl);
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Медията е добавена към сайта.";
        return RedirectToAction(nameof(Index), new { clientId = website.ClientAccountId });
    }

    [HttpPost, ValidateAntiForgeryToken]
    [RequestSizeLimit(MaxUploadBytes)]
    public async Task<IActionResult> UploadMediaAsset(int websiteId, IFormFile? file)
    {
        var website = await _db.Websites.FirstOrDefaultAsync(x => x.Id == websiteId && !x.IsArchived);
        if (website is null) return NotFound();
        if (file is null || file.Length == 0)
        {
            TempData["Toast"] = "Изберете файл за качване.";
            return RedirectToAction(nameof(Index), new { clientId = website.ClientAccountId });
        }
        if (file.Length > MaxUploadBytes)
        {
            TempData["Toast"] = "Максималният размер е 100 MB.";
            return RedirectToAction(nameof(Index), new { clientId = website.ClientAccountId });
        }

        var extension = Path.GetExtension(file.FileName);
        if (!AllowedExtensions.Contains(extension))
        {
            TempData["Toast"] = "Позволени са снимки, видео, PDF, Office документи, текст и ZIP файлове.";
            return RedirectToAction(nameof(Index), new { clientId = website.ClientAccountId });
        }

        var webRoot = _environment.WebRootPath ?? Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");
        var relativeFolder = Path.Combine("uploads", website.Id.ToString());
        var folder = Path.Combine(webRoot, relativeFolder);
        Directory.CreateDirectory(folder);
        var storedName = $"{Guid.NewGuid():N}{extension.ToLowerInvariant()}";
        var physicalPath = Path.Combine(folder, storedName);
        await using (var stream = System.IO.File.Create(physicalPath)) await file.CopyToAsync(stream);

        _db.MediaAssets.Add(new MediaAsset
        {
            WebsiteId = website.Id,
            FileName = Path.GetFileName(file.FileName),
            Url = $"/uploads/{website.Id}/{storedName}",
            ContentType = file.ContentType ?? "application/octet-stream",
            SizeBytes = file.Length,
            IsOptimized = false,
            Folder = "Общи",
            UploadedAtUtc = DateTime.UtcNow
        });
        await _cmsOperations.LogAsync(website.Id, _userManager.GetUserId(User), "Качен файл", "Галерия", Path.GetFileName(file.FileName), $"{file.Length} bytes");
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Файлът е качен в галерията.";
        return RedirectToAction(nameof(Index), new { clientId = website.ClientAccountId });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteMediaAsset(int id)
    {
        var asset = await _db.MediaAssets.Include(x => x.Website).FirstOrDefaultAsync(x => x.Id == id);
        if (asset is null) return NotFound();
        var clientId = asset.Website.ClientAccountId;
        await _cmsOperations.LogAsync(asset.WebsiteId, _userManager.GetUserId(User), "Премахната медия", "Галерия", asset.FileName, asset.Folder);
        _db.MediaAssets.Remove(asset);
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Медията е премахната.";
        return RedirectToAction(nameof(Index), new { clientId });
    }

    [HttpGet]
    public async Task<IActionResult> EditPage(int id)
    {
        var page = await _db.CmsPages.Include(x => x.Website).ThenInclude(x => x.ClientAccount).FirstOrDefaultAsync(x => x.Id == id);
        if (page is null) return NotFound();
        ViewBag.SiblingPages = await _db.CmsPages.Where(x => x.WebsiteId == page.WebsiteId && x.Id != page.Id).OrderBy(x => x.MenuOrder).ToListAsync();
        return View(page);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> EditPage(CmsPage model)
    {
        var page = await _db.CmsPages.Include(x => x.Website).FirstOrDefaultAsync(x => x.Id == model.Id);
        if (page is null) return NotFound();
        if (string.IsNullOrWhiteSpace(model.Title))
        {
            TempData["Toast"] = "Името на страницата е задължително.";
            return RedirectToAction(nameof(EditPage), new { id = model.Id });
        }

        var requestedSlug = Slugify(string.IsNullOrWhiteSpace(model.Slug) ? model.Title : model.Slug);
        var duplicate = await _db.CmsPages.AnyAsync(x => x.WebsiteId == page.WebsiteId && x.Id != page.Id && x.Slug == requestedSlug);
        if (duplicate)
        {
            TempData["Toast"] = "Друга страница вече използва този адрес.";
            return RedirectToAction(nameof(EditPage), new { id = model.Id });
        }

        await _cmsOperations.CaptureRevisionAsync(page, _userManager.GetUserId(User), "Редакция през CMS");
        page.Title = model.Title.Trim();
        page.Slug = requestedSlug;
        page.BodyHtml = model.BodyHtml;
        page.Status = model.Status;
        page.MetaTitle = model.MetaTitle;
        page.MetaDescription = model.MetaDescription;
        page.NoIndex = model.NoIndex;
        page.Language = NormalizeLanguage(model.Language);
        page.ParentPageId = await ValidParentPageIdAsync(page.WebsiteId, model.ParentPageId, page.Id);
        page.ShowInMenu = model.ShowInMenu;
        page.UpdatedAtUtc = DateTime.UtcNow;
        page.UpdatedByUserId = _userManager.GetUserId(User);
        await _cmsOperations.LogAsync(page.WebsiteId, page.UpdatedByUserId, "Редактирана страница", "Страница", page.Title, $"Статус: {page.Status}");
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Страницата е обновена.";
        return RedirectToAction(nameof(Index), new { clientId = page.Website.ClientAccountId });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateSettings(int websiteId, string domain, string defaultLanguage, string clientEditingMode, bool maintenanceMode)
    {
        var website = await _db.Websites.FirstOrDefaultAsync(x => x.Id == websiteId && !x.IsArchived);
        if (website is null) return NotFound();
        var cleanDomain = (domain ?? "").Trim().TrimEnd('/');
        website.Domain = cleanDomain;
        website.CheckUrl = string.IsNullOrWhiteSpace(cleanDomain) ? "" : (cleanDomain.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? cleanDomain : $"https://{cleanDomain}");
        website.DefaultLanguage = defaultLanguage;
        website.ClientEditingMode = clientEditingMode;
        website.MaintenanceMode = maintenanceMode;
        await _cmsOperations.LogAsync(website.Id, _userManager.GetUserId(User), "Обновени настройки", "Сайт", website.Name, $"Домейн: {cleanDomain}; език: {defaultLanguage}");
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Настройките на сайта са запазени.";
        return RedirectToAction(nameof(Index), new { clientId = website.ClientAccountId });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateMenuOrder(int websiteId, string orderedIds)
    {
        var website = await _db.Websites.FirstOrDefaultAsync(x => x.Id == websiteId && !x.IsArchived);
        if (website is null) return NotFound();
        var ids = (orderedIds ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries).Select(x => int.TryParse(x, out var id) ? id : 0).Where(x => x > 0).Distinct().ToList();
        var pages = await _db.CmsPages.Where(x => x.WebsiteId == websiteId && ids.Contains(x.Id)).ToListAsync();
        for (var index = 0; index < ids.Count; index++)
        {
            var page = pages.FirstOrDefault(x => x.Id == ids[index]);
            if (page is not null) page.MenuOrder = index;
        }
        await _cmsOperations.LogAsync(websiteId, _userManager.GetUserId(User), "Подредено меню", "Меню", website.Name, $"{pages.Count} страници");
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Новата подредба на менюто е запазена.";
        return RedirectToAction(nameof(Index), new { clientId = website.ClientAccountId });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdatePageMenu(int pageId, int? parentPageId, bool showInMenu, string? language)
    {
        var page = await _db.CmsPages.Include(x => x.Website).FirstOrDefaultAsync(x => x.Id == pageId);
        if (page is null) return NotFound();
        page.ParentPageId = await ValidParentPageIdAsync(page.WebsiteId, parentPageId, page.Id);
        page.ShowInMenu = showInMenu;
        page.Language = NormalizeLanguage(language);
        await _cmsOperations.LogAsync(page.WebsiteId, _userManager.GetUserId(User), "Обновено меню", "Страница", page.Title, showInMenu ? "Видима в менюто" : "Скрита от менюто");
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Настройките на страницата в менюто са обновени.";
        return RedirectToAction(nameof(Index), new { clientId = page.Website.ClientAccountId });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateTranslation(int pageId)
    {
        var source = await _db.CmsPages.Include(x => x.Website).FirstOrDefaultAsync(x => x.Id == pageId);
        if (source is null) return NotFound();
        var targetLanguage = source.Language == "en" ? "bg" : "en";
        var baseSlug = source.Slug.Trim('/');
        if (baseSlug.StartsWith("en/", StringComparison.OrdinalIgnoreCase)) baseSlug = baseSlug[3..];
        var slug = targetLanguage == "en" ? $"en/{(string.IsNullOrWhiteSpace(baseSlug) ? "home" : baseSlug)}" : baseSlug;
        var suffix = 2;
        var candidate = slug;
        while (await _db.CmsPages.AnyAsync(x => x.WebsiteId == source.WebsiteId && x.Slug == candidate)) candidate = $"{slug}-{suffix++}";
        var copy = new CmsPage
        {
            WebsiteId = source.WebsiteId,
            Title = targetLanguage == "en" ? $"{source.Title} (EN)" : source.Title.Replace(" (EN)", string.Empty),
            Slug = candidate,
            BodyHtml = source.BodyHtml,
            Status = ContentStatus.Draft,
            MetaTitle = source.MetaTitle,
            MetaDescription = source.MetaDescription,
            NoIndex = true,
            Language = targetLanguage,
            ShowInMenu = source.ShowInMenu,
            MenuOrder = await _db.CmsPages.CountAsync(x => x.WebsiteId == source.WebsiteId && x.Language == targetLanguage),
            UpdatedAtUtc = DateTime.UtcNow,
            UpdatedByUserId = _userManager.GetUserId(User)
        };
        _db.CmsPages.Add(copy);
        await _cmsOperations.LogAsync(source.WebsiteId, copy.UpdatedByUserId, "Създаден превод", "Страница", copy.Title, $"Език: {targetLanguage}");
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Създадена е езикова чернова за редакция.";
        return RedirectToAction(nameof(EditPage), new { id = copy.Id });
    }

    [HttpGet]
    public async Task<IActionResult> PageHistory(int id)
    {
        var page = await _db.CmsPages.Include(x => x.Website).ThenInclude(x => x.ClientAccount).FirstOrDefaultAsync(x => x.Id == id);
        if (page is null) return NotFound();
        ViewBag.Page = page;
        return View(await _db.CmsPageRevisions.Where(x => x.CmsPageId == id).OrderByDescending(x => x.CreatedAtUtc).Take(50).ToListAsync());
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RestoreRevision(int id)
    {
        var page = await _cmsOperations.RestoreRevisionAsync(id, _userManager.GetUserId(User));
        if (page is null) return NotFound();
        TempData["Toast"] = "Избраната версия е възстановена.";
        return RedirectToAction(nameof(EditPage), new { id = page.Id });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateMediaMetadata(int id, string? folder, string? tags, string? altText)
    {
        var asset = await _db.MediaAssets.Include(x => x.Website).FirstOrDefaultAsync(x => x.Id == id);
        if (asset is null) return NotFound();
        asset.Folder = string.IsNullOrWhiteSpace(folder) ? "Общи" : folder.Trim();
        asset.Tags = tags?.Trim() ?? string.Empty;
        asset.AltText = altText?.Trim() ?? string.Empty;
        await _cmsOperations.LogAsync(asset.WebsiteId, _userManager.GetUserId(User), "Организирана медия", "Галерия", asset.FileName, $"Папка: {asset.Folder}");
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Данните за файла са обновени.";
        return RedirectToAction(nameof(Index), new { clientId = asset.Website.ClientAccountId });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateSubmission(int id, string status, string? internalNotes, bool isSpam)
    {
        var submission = await _db.FormSubmissions.Include(x => x.Website).FirstOrDefaultAsync(x => x.Id == id);
        if (submission is null) return NotFound();
        submission.Status = NormalizeSubmissionStatus(status);
        submission.InternalNotes = internalNotes?.Trim() ?? string.Empty;
        submission.IsSpam = isSpam;
        submission.HandledAtUtc = submission.Status == "Done" ? DateTime.UtcNow : null;
        await _cmsOperations.LogAsync(submission.WebsiteId, _userManager.GetUserId(User), "Обработено запитване", "Запитване", submission.SubmitterName, submission.Status);
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Запитването е обновено.";
        return RedirectToAction(nameof(Index), new { clientId = submission.Website.ClientAccountId });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateBackup(int websiteId, string? reason)
    {
        var website = await _db.Websites.FirstOrDefaultAsync(x => x.Id == websiteId && !x.IsArchived);
        if (website is null) return NotFound();
        await _cmsOperations.CreateBackupAsync(websiteId, reason ?? "Ръчен архив от супер админ", _userManager.GetUserId(User));
        TempData["Toast"] = "Създадена е нова точка за възстановяване.";
        return RedirectToAction(nameof(Index), new { clientId = website.ClientAccountId });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RestoreBackup(int id)
    {
        var backup = await _db.BackupSnapshots.Include(x => x.Website).FirstOrDefaultAsync(x => x.Id == id);
        if (backup is null) return NotFound();
        var restored = await _cmsOperations.RestoreBackupAsync(id, _userManager.GetUserId(User));
        TempData["Toast"] = restored ? "Архивът е възстановен успешно." : "Този стар архив няма данни за възстановяване.";
        return RedirectToAction(nameof(Index), new { clientId = backup.Website.ClientAccountId });
    }

    private static string Slugify(string value)
    {
        var chars = value.Trim().ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray();
        var slug = new string(chars);
        while (slug.Contains("--")) slug = slug.Replace("--", "-");
        return slug.Trim('-');
    }

    private static string NormalizeClientRole(string role)
    {
        if (role == ClientRoles.SiteOwner) return ClientRoles.SiteOwner;
        return ClientRoles.AssignableRoles.Contains(role) ? role : ClientRoles.Editor;
    }

    private async Task<int?> ValidParentPageIdAsync(int websiteId, int? parentPageId, int? currentPageId = null)
    {
        if (!parentPageId.HasValue || parentPageId == currentPageId) return null;
        return await _db.CmsPages.AnyAsync(x => x.Id == parentPageId && x.WebsiteId == websiteId) ? parentPageId : null;
    }

    private static string NormalizeLanguage(string? language) => language?.Trim().ToLowerInvariant() == "en" ? "en" : "bg";
    private static string NormalizeSubmissionStatus(string? status) => status is "InProgress" or "Done" or "Waiting" ? status : "New";
}
