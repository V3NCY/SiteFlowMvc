using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SiteFlow.Data;
using SiteFlow.Models;
using SiteFlow.Services;

namespace SiteFlow.Areas.Client.Controllers;

[Area("Client"), Authorize(Roles = "Client")]
public class PagesController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly ICurrentClientService _currentClient;
    private readonly ICmsOperationsService _cmsOperations;
    public PagesController(ApplicationDbContext db, ICurrentClientService currentClient, ICmsOperationsService cmsOperations) { _db = db; _currentClient = currentClient; _cmsOperations = cmsOperations; }

    public async Task<IActionResult> Index()
    {
        var website = await _currentClient.GetPrimaryWebsiteAsync();
        if (website is null) return NotFound();
        ViewBag.CanEdit = await CanEditContentAsync(website.ClientAccountId);
        var pages = await _db.CmsPages.Where(x => x.WebsiteId == website.Id).OrderBy(x => x.Language).ThenBy(x => x.MenuOrder).ThenBy(x => x.Title).ToListAsync();
        ViewBag.RevisionCounts = await _db.CmsPageRevisions.Where(x => x.WebsiteId == website.Id).GroupBy(x => x.CmsPageId).ToDictionaryAsync(x => x.Key, x => x.Count());
        return View(pages);
    }

    [HttpGet]
    public async Task<IActionResult> Create()
    {
        var website = await _currentClient.GetPrimaryWebsiteAsync();
        if (website is null) return NotFound();
        if (!await CanEditContentAsync(website.ClientAccountId)) return Forbid();
        return View();
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(string title, string? slug, string? bodyHtml, ContentStatus status, string? metaTitle, string? metaDescription, bool noIndex, string? language, bool showInMenu = true)
    {
        var website = await _currentClient.GetPrimaryWebsiteAsync();
        if (website is null) return NotFound();
        if (!await CanEditContentAsync(website.ClientAccountId)) return Forbid();
        if (string.IsNullOrWhiteSpace(title))
        {
            TempData["Toast"] = "Името на страницата е задължително.";
            return RedirectToAction(nameof(Create));
        }

        var pageSlug = Slugify(string.IsNullOrWhiteSpace(slug) ? title : slug);
        var baseSlug = pageSlug;
        var suffix = 2;
        while (await _db.CmsPages.AnyAsync(x => x.WebsiteId == website.Id && x.Slug == pageSlug))
            pageSlug = $"{baseSlug}-{suffix++}";

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var newPage = new CmsPage
        {
            WebsiteId = website.Id,
            Title = title.Trim(),
            Slug = pageSlug,
            BodyHtml = bodyHtml ?? "",
            Status = status == ContentStatus.Published && await CanPublishAsync(website.ClientAccountId)
                ? ContentStatus.Published
                : ContentStatus.Draft,
            MetaTitle = metaTitle ?? "",
            MetaDescription = metaDescription ?? "",
            NoIndex = noIndex,
            Language = language == "en" ? "en" : "bg",
            ShowInMenu = showInMenu,
            UpdatedAtUtc = DateTime.UtcNow,
            MenuOrder = await _db.CmsPages.CountAsync(x => x.WebsiteId == website.Id),
            UpdatedByUserId = userId
        };
        _db.CmsPages.Add(newPage);
        await _cmsOperations.LogAsync(website.Id, userId, "Създадена страница", "Страница", newPage.Title, "Създадена от клиентския портал.");
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Страницата е създадена.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateMenuOrder(string orderedIds)
    {
        var website = await _currentClient.GetPrimaryWebsiteAsync();
        if (website is null) return NotFound();
        if (!await CanEditContentAsync(website.ClientAccountId)) return Forbid();
        var ids = (orderedIds ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries).Select(x => int.TryParse(x, out var id) ? id : 0).Where(x => x > 0).Distinct().ToList();
        var pages = await _db.CmsPages.Where(x => x.WebsiteId == website.Id && ids.Contains(x.Id)).ToListAsync();
        for (var index = 0; index < ids.Count; index++)
        {
            var page = pages.FirstOrDefault(x => x.Id == ids[index]);
            if (page is not null) page.MenuOrder = index;
        }
        await _cmsOperations.LogAsync(website.Id, User.FindFirstValue(ClaimTypes.NameIdentifier), "Подредено меню", "Меню", website.Name, $"{pages.Count} страници");
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Менюто е подредено.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> History(int id)
    {
        var website = await _currentClient.GetPrimaryWebsiteAsync();
        if (website is null) return NotFound();
        var page = await _db.CmsPages.FirstOrDefaultAsync(x => x.Id == id && x.WebsiteId == website.Id);
        if (page is null) return NotFound();
        ViewBag.Page = page;
        ViewBag.CanEdit = await CanEditContentAsync(website.ClientAccountId);
        return View(await _db.CmsPageRevisions.Where(x => x.CmsPageId == id).OrderByDescending(x => x.CreatedAtUtc).Take(30).ToListAsync());
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RestoreRevision(int id)
    {
        var website = await _currentClient.GetPrimaryWebsiteAsync();
        if (website is null) return NotFound();
        if (!await CanEditContentAsync(website.ClientAccountId)) return Forbid();
        var revision = await _db.CmsPageRevisions.FirstOrDefaultAsync(x => x.Id == id && x.WebsiteId == website.Id);
        if (revision is null) return NotFound();
        var page = await _cmsOperations.RestoreRevisionAsync(id, User.FindFirstValue(ClaimTypes.NameIdentifier));
        if (page is null) return NotFound();
        TempData["Toast"] = "Версията е възстановена.";
        return RedirectToAction(nameof(Edit), new { id = page.Id });
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var website = await _currentClient.GetPrimaryWebsiteAsync();
        if (website is null) return NotFound();
        if (!await CanEditContentAsync(website.ClientAccountId)) return Forbid();
        var page = await _db.CmsPages.FirstOrDefaultAsync(x => x.Id == id && x.WebsiteId == website.Id);
        return page is null ? NotFound() : View(page);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(CmsPage model)
    {
        var website = await _currentClient.GetPrimaryWebsiteAsync();
        if (website is null) return NotFound();
        if (!await CanEditContentAsync(website.ClientAccountId)) return Forbid();
        var page = await _db.CmsPages.FirstOrDefaultAsync(x => x.Id == model.Id && x.WebsiteId == website.Id);
        if (page is null) return NotFound();
        if (string.IsNullOrWhiteSpace(model.Title))
        {
            TempData["Toast"] = "Името на страницата е задължително.";
            return RedirectToAction(nameof(Edit), new { id = model.Id });
        }

        var requestedSlug = Slugify(string.IsNullOrWhiteSpace(model.Slug) ? model.Title : model.Slug);
        var duplicate = await _db.CmsPages.AnyAsync(x => x.WebsiteId == website.Id && x.Id != page.Id && x.Slug == requestedSlug);
        if (duplicate)
        {
            TempData["Toast"] = "Друга страница вече използва този адрес.";
            return RedirectToAction(nameof(Edit), new { id = model.Id });
        }

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        await _cmsOperations.CaptureRevisionAsync(page, userId, "Редакция от клиент");
        page.Title = model.Title.Trim();
        page.Slug = requestedSlug;
        page.BodyHtml = model.BodyHtml;
        page.MetaTitle = model.MetaTitle;
        page.MetaDescription = model.MetaDescription;
        page.NoIndex = model.NoIndex;
        page.Status = model.Status == ContentStatus.Published && await CanPublishAsync(website.ClientAccountId)
            ? ContentStatus.Published
            : ContentStatus.Draft;
        page.UpdatedAtUtc = DateTime.UtcNow;
        page.Language = model.Language == "en" ? "en" : "bg";
        page.ShowInMenu = model.ShowInMenu;
        page.UpdatedByUserId = userId;
        await _cmsOperations.LogAsync(website.Id, userId, "Редактирана страница", "Страница", page.Title, "Промяна от клиентския портал.");
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Страницата е запазена.";
        return RedirectToAction(nameof(Index));
    }

    private async Task<bool> CanEditContentAsync(int clientAccountId)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId)) return false;
        var role = await _db.ClientMemberships
            .Where(x => x.ClientAccountId == clientAccountId && x.UserId == userId)
            .Select(x => x.ClientRole)
            .FirstOrDefaultAsync();
        return role is not null && ClientRoles.CanEditContent(role);
    }

    private async Task<bool> CanPublishAsync(int clientAccountId)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId)) return false;
        var role = await _db.ClientMemberships
            .Where(x => x.ClientAccountId == clientAccountId && x.UserId == userId)
            .Select(x => x.ClientRole)
            .FirstOrDefaultAsync();
        return role is not null && ClientRoles.CanPublish(role);
    }

    private static string Slugify(string value)
    {
        var chars = value.Trim().Trim('/').ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray();
        var slug = new string(chars);
        while (slug.Contains("--")) slug = slug.Replace("--", "-");
        return slug.Trim('-');
    }
}
