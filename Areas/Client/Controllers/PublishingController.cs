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
public class PublishingController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly ICurrentClientService _currentClient;
    private readonly ICmsOperationsService _cmsOperations;

    public PublishingController(ApplicationDbContext db, ICurrentClientService currentClient, ICmsOperationsService cmsOperations)
    {
        _db = db;
        _currentClient = currentClient;
        _cmsOperations = cmsOperations;
    }

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var client = await _currentClient.GetCurrentClientAsync();
        var website = await _currentClient.GetPrimaryWebsiteAsync();
        if (client is null || website is null) return NotFound();
        var role = await GetRoleAsync(client.Id);

        return View(new ClientPublishingViewModel
        {
            Client = client,
            Website = website,
            CanPublish = role is not null && ClientRoles.CanPublish(role),
            RoleLabel = role is null ? "Клиентски потребител" : ClientRoles.Label(role),
            DraftPages = await _db.CmsPages.AsNoTracking()
                .Where(x => x.WebsiteId == website.Id && x.Status == ContentStatus.Draft)
                .OrderByDescending(x => x.UpdatedAtUtc).ToListAsync(),
            DraftContent = await _db.PortalContentItems.AsNoTracking()
                .Where(x => x.WebsiteId == website.Id && x.Status == ContentStatus.Draft)
                .OrderByDescending(x => x.UpdatedAtUtc).ToListAsync(),
            PublishedPages = await _db.CmsPages.AsNoTracking()
                .Where(x => x.WebsiteId == website.Id && x.Status == ContentStatus.Published)
                .OrderByDescending(x => x.UpdatedAtUtc).Take(8).ToListAsync(),
            PublishedContent = await _db.PortalContentItems.AsNoTracking()
                .Where(x => x.WebsiteId == website.Id && x.Status == ContentStatus.Published)
                .OrderByDescending(x => x.PublishedAtUtc ?? x.UpdatedAtUtc).Take(8).ToListAsync()
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> PublishSelected(int[]? pageIds, int[]? contentIds)
    {
        var client = await _currentClient.GetCurrentClientAsync();
        var website = await _currentClient.GetPrimaryWebsiteAsync();
        if (client is null || website is null) return NotFound();
        if (!await CanPublishAsync(client.Id)) return Forbid();
        pageIds ??= [];
        contentIds ??= [];

        var pages = await _db.CmsPages
            .Where(x => x.WebsiteId == website.Id && pageIds.Contains(x.Id) && x.Status == ContentStatus.Draft)
            .ToListAsync();
        var content = await _db.PortalContentItems
            .Where(x => x.WebsiteId == website.Id && contentIds.Contains(x.Id) && x.Status == ContentStatus.Draft)
            .ToListAsync();
        if (pages.Count == 0 && content.Count == 0)
        {
            TempData["Toast"] = "Изберете поне една чернова за публикуване.";
            return RedirectToAction(nameof(Index));
        }

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        foreach (var page in pages)
        {
            await _cmsOperations.CaptureRevisionAsync(page, userId, "Публикуване от клиентския център");
            page.Status = ContentStatus.Published;
            page.UpdatedAtUtc = DateTime.UtcNow;
            page.UpdatedByUserId = userId;
        }
        foreach (var item in content)
        {
            item.Status = ContentStatus.Published;
            item.PublishedAtUtc ??= DateTime.UtcNow;
            item.UpdatedAtUtc = DateTime.UtcNow;
            item.UpdatedByUserId = userId;
        }

        var total = pages.Count + content.Count;
        await _cmsOperations.LogAsync(website.Id, userId, "Групово публикуване", "Съдържание", $"{total} елемента", "Публикувани след преглед в центъра.");
        await _db.SaveChangesAsync();
        TempData["Toast"] = $"Публикувахте {total} елемента.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ReturnToDraft(string kind, int id)
    {
        var client = await _currentClient.GetCurrentClientAsync();
        var website = await _currentClient.GetPrimaryWebsiteAsync();
        if (client is null || website is null) return NotFound();
        if (!await CanPublishAsync(client.Id)) return Forbid();
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (kind == "page")
        {
            var page = await _db.CmsPages.FirstOrDefaultAsync(x => x.WebsiteId == website.Id && x.Id == id);
            if (page is null) return NotFound();
            await _cmsOperations.CaptureRevisionAsync(page, userId, "Връщане в чернова");
            page.Status = ContentStatus.Draft;
            page.UpdatedAtUtc = DateTime.UtcNow;
            page.UpdatedByUserId = userId;
            await _cmsOperations.LogAsync(website.Id, userId, "Върнато в чернова", "Страница", page.Title, string.Empty);
        }
        else
        {
            var item = await _db.PortalContentItems.FirstOrDefaultAsync(x => x.WebsiteId == website.Id && x.Id == id);
            if (item is null) return NotFound();
            item.Status = ContentStatus.Draft;
            item.PublishedAtUtc = null;
            item.UpdatedAtUtc = DateTime.UtcNow;
            item.UpdatedByUserId = userId;
            await _cmsOperations.LogAsync(website.Id, userId, "Върнато в чернова", TypeLabel(item.Type), item.Title, string.Empty);
        }
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Съдържанието е скрито от сайта и върнато в чернова.";
        return RedirectToAction(nameof(Index));
    }

    private async Task<string?> GetRoleAsync(int clientAccountId)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        return string.IsNullOrWhiteSpace(userId) ? null : await _db.ClientMemberships.AsNoTracking()
            .Where(x => x.ClientAccountId == clientAccountId && x.UserId == userId)
            .Select(x => x.ClientRole).FirstOrDefaultAsync();
    }

    private async Task<bool> CanPublishAsync(int clientAccountId)
    {
        var role = await GetRoleAsync(clientAccountId);
        return role is not null && ClientRoles.CanPublish(role);
    }

    private static string TypeLabel(string type) => type switch
    {
        "Event" => "Събитие",
        "Document" => "Документ",
        _ => "Новина"
    };
}
