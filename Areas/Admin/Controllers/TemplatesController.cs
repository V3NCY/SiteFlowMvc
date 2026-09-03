using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SiteFlow.Data;
using SiteFlow.Models;
using SiteFlow.Services;

namespace SiteFlow.Areas.Admin.Controllers;

[Area("Admin"), Authorize(Roles = "Admin,Staff")]
public class TemplatesController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IWebsiteProvisioningService _provisioning;

    public TemplatesController(ApplicationDbContext db, UserManager<ApplicationUser> userManager, IWebsiteProvisioningService provisioning)
    {
        _db = db;
        _userManager = userManager;
        _provisioning = provisioning;
    }

    public async Task<IActionResult> Index()
    {
        if (!await CanManageTemplatesAsync()) return Forbid();
        return View(await _db.WebsiteTemplates.OrderByDescending(x => x.IsPublished).ThenBy(x => x.Industry).ThenBy(x => x.Name).ToListAsync());
    }

    [HttpGet]
    public async Task<IActionResult> Create()
    {
        if (!await CanManageTemplatesAsync()) return Forbid();
        return View(new WebsiteTemplate());
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(WebsiteTemplate model)
    {
        if (!await CanManageTemplatesAsync()) return Forbid();
        if (!ModelState.IsValid) return View(model);
        model.Slug = Slugify(string.IsNullOrWhiteSpace(model.Slug) ? model.Name : model.Slug);
        _db.WebsiteTemplates.Add(model);
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Шаблонът е създаден.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        if (!await CanManageTemplatesAsync()) return Forbid();
        var template = await _db.WebsiteTemplates.FindAsync(id);
        return template is null ? NotFound() : View(template);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(WebsiteTemplate model)
    {
        if (!await CanManageTemplatesAsync()) return Forbid();
        if (!ModelState.IsValid) return View(model);
        var existing = await _db.WebsiteTemplates.FindAsync(model.Id);
        if (existing is null) return NotFound();
        existing.Name = model.Name;
        existing.Slug = Slugify(string.IsNullOrWhiteSpace(model.Slug) ? model.Name : model.Slug);
        existing.Industry = model.Industry;
        existing.PreviewUrl = model.PreviewUrl;
        existing.Description = model.Description;
        existing.MatchingKeywords = model.MatchingKeywords;
        existing.Accent = model.Accent;
        existing.IsPublished = model.IsPublished;
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Шаблонът е обновен.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Preview(int id)
    {
        if (!await CanManageTemplatesAsync()) return Forbid();
        var template = await _db.WebsiteTemplates.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        return template is null ? NotFound() : View("~/Views/TemplatePreview/Index.cshtml", template);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> StartTestSite(int id, string? testDomain)
    {
        if (!await CanManageTemplatesAsync()) return Forbid();

        var template = await _db.WebsiteTemplates.FindAsync(id);
        if (template is null) return NotFound();

        var clientName = $"Тест - {template.Name}";
        var website = await _provisioning.CreateTestSiteAsync(
            clientName,
            "Вътрешен тест",
            "studio@siteflow.local",
            null,
            template.Id,
            testDomain,
            _userManager.GetUserId(User),
            reuseExistingClient: false);
        TempData["Toast"] = "Създаден е тестов CMS сайт от избрания шаблон.";
        return RedirectToAction("Index", "ClientCms", new { area = "Admin", clientId = website.ClientAccountId });
    }

    private static string Slugify(string value)
    {
        var chars = value.Trim().ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray();
        var slug = new string(chars);
        while (slug.Contains("--")) slug = slug.Replace("--", "-");
        return slug.Trim('-');
    }

    private async Task<bool> CanManageTemplatesAsync()
    {
        if (User.IsInRole("Admin")) return true;
        var user = await _userManager.GetUserAsync(User);
        if (user is null) return false;
        var accessText = $"{user.Department} {user.JobTitle}".ToLowerInvariant();
        return accessText.Contains("design") ||
               accessText.Contains("designer") ||
               accessText.Contains("infrastructure") ||
               accessText.Contains("system") ||
               accessText.Contains("admin");
    }
}
