using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using SiteFlow.Data;
using SiteFlow.Models;
using SiteFlow.ViewModels;

namespace SiteFlow.Controllers;

[AllowAnonymous]
public class SiteController : Controller
{
    private readonly ApplicationDbContext _db;

    public SiteController(ApplicationDbContext db)
    {
        _db = db;
    }

    [HttpGet("/site/{clientSlug}")]
    [HttpGet("/site/{clientSlug}/{*pageSlug}")]
    public async Task<IActionResult> Index(string clientSlug, string? pageSlug, bool edit = false)
    {
        var client = await _db.ClientAccounts
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Slug == clientSlug);

        if (client is null)
            return NotFound();

        var website = await _db.Websites
            .AsNoTracking()
            .Include(x => x.WebsiteTemplate)
            .Where(x => x.ClientAccountId == client.Id && !x.IsArchived && !x.IsDeleted)
            .OrderBy(x => x.Id)
            .FirstOrDefaultAsync();

        if (website is null)
            return NotFound();

        if (website.MaintenanceMode && !await CanPreviewMaintenanceAsync(client.Id))
        {
            Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            Response.Headers.RetryAfter = "3600";
            return View("Maintenance", new MaintenanceViewModel { Client = client, Website = website });
        }

        var normalizedSlug = (pageSlug ?? string.Empty).Trim('/');

        var canEdit = edit && await CanEditSiteAsync(client.Id);
        var publishedPages = await _db.CmsPages
            .AsNoTracking()
            .Where(x => x.WebsiteId == website.Id && (x.Status == ContentStatus.Published || canEdit && x.Status == ContentStatus.Draft))
            .OrderBy(x => x.MenuOrder)
            .ThenBy(x => x.Title)
            .ToListAsync();

        var currentPage = publishedPages.FirstOrDefault(x => x.Slug == normalizedSlug);
        if (currentPage is null && string.IsNullOrEmpty(normalizedSlug))
            currentPage = publishedPages.FirstOrDefault(x => x.Language == website.DefaultLanguage) ?? publishedPages.FirstOrDefault();

        if (currentPage is null)
            return NotFound();

        return View(new PublicWebsiteViewModel
        {
            Client = client,
            Website = website,
            CurrentPage = currentPage,
            NavigationPages = publishedPages.Where(x => x.ShowInMenu && x.Language == currentPage.Language).OrderBy(x => x.MenuOrder).ThenBy(x => x.Title).ToList(),
            LanguagePages = publishedPages.GroupBy(x => x.Language).Select(x => x.OrderBy(p => p.ParentPageId.HasValue).ThenBy(p => p.MenuOrder).First()).ToList(),
            IsPreview = false,
            AvailableModules = await GetAvailableModulesAsync(website.Id)
        });
    }

    [HttpGet("/site/{clientSlug}/novini")]
    public Task<IActionResult> News(string clientSlug) => RenderModuleAsync(clientSlug, "News", null);

    [HttpGet("/site/{clientSlug}/novini/{itemSlug}")]
    public Task<IActionResult> NewsDetails(string clientSlug, string itemSlug) => RenderModuleAsync(clientSlug, "News", itemSlug);

    [HttpGet("/site/{clientSlug}/subitia")]
    public Task<IActionResult> Events(string clientSlug) => RenderModuleAsync(clientSlug, "Event", null);

    [HttpGet("/site/{clientSlug}/subitia/{itemSlug}")]
    public Task<IActionResult> EventDetails(string clientSlug, string itemSlug) => RenderModuleAsync(clientSlug, "Event", itemSlug);

    [HttpGet("/site/{clientSlug}/dokumenti")]
    public Task<IActionResult> Documents(string clientSlug) => RenderModuleAsync(clientSlug, "Document", null);

    [HttpGet("/site/{clientSlug}/dokumenti/{itemSlug}")]
    public Task<IActionResult> DocumentDetails(string clientSlug, string itemSlug) => RenderModuleAsync(clientSlug, "Document", itemSlug);

    private async Task<IActionResult> RenderModuleAsync(string clientSlug, string type, string? itemSlug)
    {
        var client = await _db.ClientAccounts.AsNoTracking().FirstOrDefaultAsync(x => x.Slug == clientSlug);
        if (client is null) return NotFound();
        var website = await _db.Websites.AsNoTracking().Include(x => x.WebsiteTemplate)
            .Where(x => x.ClientAccountId == client.Id && !x.IsArchived && !x.IsDeleted)
            .OrderBy(x => x.Id).FirstOrDefaultAsync();
        if (website is null) return NotFound();
        if (website.MaintenanceMode && !await CanPreviewMaintenanceAsync(client.Id))
        {
            Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            Response.Headers.RetryAfter = "3600";
            return View("Maintenance", new MaintenanceViewModel { Client = client, Website = website });
        }

        var items = await _db.PortalContentItems.AsNoTracking()
            .Where(x => x.WebsiteId == website.Id && x.Type == type && x.Status == ContentStatus.Published)
            .OrderByDescending(x => x.IsFeatured)
            .ThenByDescending(x => type == "Event" ? x.EventStartUtc : x.PublishedAtUtc ?? x.UpdatedAtUtc)
            .ToListAsync();
        var current = string.IsNullOrWhiteSpace(itemSlug) ? null : items.FirstOrDefault(x => x.Slug == itemSlug.Trim('/'));
        if (!string.IsNullOrWhiteSpace(itemSlug) && current is null) return NotFound();
        var navigationPages = await _db.CmsPages.AsNoTracking()
            .Where(x => x.WebsiteId == website.Id && x.Status == ContentStatus.Published && x.ShowInMenu && x.Language == website.DefaultLanguage)
            .OrderBy(x => x.MenuOrder).ThenBy(x => x.Title).ToListAsync();

        return View("Module", new PublicModuleViewModel
        {
            Client = client,
            Website = website,
            Type = type,
            Items = items,
            CurrentItem = current,
            NavigationPages = navigationPages,
            AvailableModules = await GetAvailableModulesAsync(website.Id)
        });
    }

    private async Task<List<string>> GetAvailableModulesAsync(int websiteId) =>
        await _db.PortalContentItems.AsNoTracking()
            .Where(x => x.WebsiteId == websiteId && x.Status == ContentStatus.Published)
            .Select(x => x.Type).Distinct().ToListAsync();

    private async Task<bool> CanPreviewMaintenanceAsync(int clientAccountId)
    {
        if (User.IsInRole("Admin") || User.IsInRole("Staff")) return true;
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        return !string.IsNullOrWhiteSpace(userId) &&
               await _db.ClientMemberships.AsNoTracking().AnyAsync(x => x.ClientAccountId == clientAccountId && x.UserId == userId);
    }

    private async Task<bool> CanEditSiteAsync(int clientAccountId)
    {
        if (User.IsInRole("Admin") || User.IsInRole("Staff")) return true;
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId)) return false;
        var role = await _db.ClientMemberships.AsNoTracking()
            .Where(x => x.ClientAccountId == clientAccountId && x.UserId == userId)
            .Select(x => x.ClientRole)
            .FirstOrDefaultAsync();
        return role is not null && ClientRoles.CanEditContent(role);
    }
}
