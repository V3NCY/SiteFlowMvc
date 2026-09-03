using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SiteFlow.Data;
using SiteFlow.Models;
using SiteFlow.Services;
using SiteFlow.ViewModels;

namespace SiteFlow.Areas.Client.Controllers;

[Area("Client"), Authorize(Roles = "Client")]
public class BuilderController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly ICurrentClientService _currentClient;
    private readonly ICmsOperationsService _cmsOperations;

    public BuilderController(ApplicationDbContext db, ICurrentClientService currentClient, ICmsOperationsService cmsOperations)
    {
        _db = db;
        _currentClient = currentClient;
        _cmsOperations = cmsOperations;
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int? pageId, string? page)
    {
        var model = await BuildModelAsync(pageId, page);
        if (model is null) return NotFound();
        if (!await CanEditContentAsync(model.Website.ClientAccountId)) return Forbid();
        return View(model);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(int id, string title, string bodyHtml, ContentStatus status)
    {
        var website = await _currentClient.GetPrimaryWebsiteAsync();
        if (website is null) return NotFound();
        if (!await CanEditContentAsync(website.ClientAccountId)) return Forbid();

        var page = await _db.CmsPages.FirstOrDefaultAsync(x => x.Id == id && x.WebsiteId == website.Id);
        if (page is null) return NotFound();
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        await _cmsOperations.CaptureRevisionAsync(page, userId, "Визуална редакция от клиент");
        if (!string.IsNullOrWhiteSpace(title)) page.Title = title.Trim();
        page.BodyHtml = bodyHtml ?? "";
        page.Status = status;
        page.UpdatedAtUtc = DateTime.UtcNow;
        page.UpdatedByUserId = userId;
        await _cmsOperations.LogAsync(website.Id, userId, "Визуална редакция", "Страница", page.Title, "Промяна от клиентския портал.");
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Визуалните промени са запазени.";
        return RedirectToAction(nameof(Edit), new { pageId = page.Id });
    }

    private async Task<VisualEditorViewModel?> BuildModelAsync(int? pageId, string? pageSlug)
    {
        var client = await _currentClient.GetCurrentClientAsync();
        var website = await _currentClient.GetPrimaryWebsiteAsync();
        if (client is null || website is null) return null;

        var pages = await _db.CmsPages.Where(x => x.WebsiteId == website.Id).OrderBy(x => x.Language).ThenBy(x => x.MenuOrder).ThenBy(x => x.Title).ToListAsync();
        var normalizedSlug = (pageSlug ?? "").Trim('/');
        var currentPage = pageId.HasValue
            ? pages.FirstOrDefault(x => x.Id == pageId.Value)
            : pages.FirstOrDefault(x => x.Slug == normalizedSlug);
        currentPage ??= pages.FirstOrDefault();
        if (currentPage is null) return null;

        var media = await _db.MediaAssets.Where(x => x.WebsiteId == website.Id).OrderByDescending(x => x.UploadedAtUtc).ToListAsync();
        return new VisualEditorViewModel { Client = client, Website = website, Page = currentPage, Pages = pages, MediaAssets = media };
    }

    private async Task<bool> CanEditContentAsync(int clientAccountId)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId)) return false;
        var role = await _db.ClientMemberships
            .Where(x => x.ClientAccountId == clientAccountId && x.UserId == userId)
            .Select(x => x.ClientRole)
            .FirstOrDefaultAsync();
        return role is null || ClientRoles.CanEditContent(role);
    }
}
