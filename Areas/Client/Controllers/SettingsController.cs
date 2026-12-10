using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using SiteFlow.Data;
using SiteFlow.Models;
using SiteFlow.Services;

namespace SiteFlow.Areas.Client.Controllers;

[Area("Client"), Authorize(Roles = "Client")]
public class SettingsController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly ICurrentClientService _currentClient;
    public SettingsController(ApplicationDbContext db, ICurrentClientService currentClient) { _db = db; _currentClient = currentClient; }

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var website = await _currentClient.GetPrimaryWebsiteAsync();
        if (website is not null)
        {
            ViewBag.CanManage = await CanManageSettingsAsync(website.ClientAccountId);
            ViewBag.HasEnglish = await _db.CmsPages.AnyAsync(x => x.WebsiteId == website.Id && x.Language == "en");
        }
        return website is null ? NotFound() : View(website);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Index(int id, string defaultLanguage)
    {
        var website = await _currentClient.GetPrimaryWebsiteAsync();
        if (website is null || website.Id != id) return NotFound();
        if (!await CanManageSettingsAsync(website.ClientAccountId)) return Forbid();
        website.DefaultLanguage = defaultLanguage;
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Настройките са запазени.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateEnglishVersion(int id)
    {
        var website = await _currentClient.GetPrimaryWebsiteAsync();
        if (website is null || website.Id != id) return NotFound();
        if (!await CanManageSettingsAsync(website.ClientAccountId)) return Forbid();

        var pages = await _db.CmsPages.Where(x => x.WebsiteId == website.Id).OrderBy(x => x.MenuOrder).ToListAsync();
        var bulgarianPages = pages.Where(x => x.Language != "en").ToList();
        var created = 0;
        foreach (var source in bulgarianPages)
        {
            if (pages.Any(x => x.Language == "en" && x.MenuOrder == source.MenuOrder)) continue;
            var baseSlug = string.IsNullOrWhiteSpace(source.Slug) ? "home-en" : $"{source.Slug}-en";
            var slug = baseSlug;
            var suffix = 2;
            while (pages.Any(x => x.Slug == slug) || await _db.CmsPages.AnyAsync(x => x.WebsiteId == website.Id && x.Slug == slug))
                slug = $"{baseSlug}-{suffix++}";
            _db.CmsPages.Add(new CmsPage
            {
                WebsiteId = website.Id,
                Title = $"{source.Title} (EN)",
                Slug = slug,
                BodyHtml = source.BodyHtml,
                Status = ContentStatus.Draft,
                MetaTitle = source.MetaTitle,
                MetaDescription = source.MetaDescription,
                NoIndex = true,
                MenuOrder = source.MenuOrder,
                ShowInMenu = source.ShowInMenu,
                Language = "en",
                UpdatedAtUtc = DateTime.UtcNow,
                UpdatedByUserId = User.FindFirstValue(ClaimTypes.NameIdentifier)
            });
            created++;
        }
        await _db.SaveChangesAsync();
        TempData["Toast"] = created == 0
            ? "Английската версия вече е създадена."
            : $"Създадени са {created} английски страници като чернови. Преведете ги и ги публикувайте.";
        return RedirectToAction(nameof(Index));
    }

    private async Task<bool> CanManageSettingsAsync(int clientAccountId)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId)) return false;
        var role = await _db.ClientMemberships
            .Where(x => x.ClientAccountId == clientAccountId && x.UserId == userId)
            .Select(x => x.ClientRole)
            .FirstOrDefaultAsync();
        return role is not null && ClientRoles.CanManageUsers(role);
    }
}
