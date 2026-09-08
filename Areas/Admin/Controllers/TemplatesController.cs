using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SiteFlow.Data;
using SiteFlow.Models;
using SiteFlow.Services;
using SiteFlow.ViewModels;

namespace SiteFlow.Areas.Admin.Controllers;

[Area("Admin"), Authorize(Policy = TeamPolicies.ManageDesign)]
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

    [HttpGet]
    public async Task<IActionResult> Studio(int id)
    {
        if (!await CanManageTemplatesAsync()) return Forbid();
        var template = await _db.WebsiteTemplates.FirstOrDefaultAsync(x => x.Id == id);
        if (template is null) return NotFound();
        return View(new TemplateStudioViewModel
        {
            Template = template,
            Revisions = await _db.TemplateDesignRevisions.AsNoTracking()
                .Where(x => x.WebsiteTemplateId == id)
                .OrderByDescending(x => x.CreatedAtUtc)
                .Take(15)
                .ToListAsync()
        });
    }

    [HttpPost, ValidateAntiForgeryToken, RequestSizeLimit(6_000_000)]
    public async Task<IActionResult> SaveDesign(int id, string? designHtml, string? designCss, string? designJavaScript)
    {
        if (!await CanManageTemplatesAsync()) return Forbid();
        var template = await _db.WebsiteTemplates.FirstOrDefaultAsync(x => x.Id == id);
        if (template is null) return NotFound();
        if ((designHtml?.Length ?? 0) > 2_000_000 || (designCss?.Length ?? 0) > 1_000_000 || (designJavaScript?.Length ?? 0) > 1_000_000)
        {
            TempData["Toast"] = "Кодът е твърде голям. Разделете тежките ресурси като отделни файлове.";
            return RedirectToAction(nameof(Studio), new { id });
        }

        await CaptureDesignRevisionAsync(template);
        template.DesignHtml = designHtml?.Trim() ?? string.Empty;
        template.DesignCss = designCss ?? string.Empty;
        template.DesignJavaScript = designJavaScript ?? string.Empty;
        template.DesignUpdatedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Дизайнът на шаблона е записан и preview версията е обновена.";
        return RedirectToAction(nameof(Studio), new { id });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RestoreDesign(int id, int revisionId)
    {
        if (!await CanManageTemplatesAsync()) return Forbid();
        var template = await _db.WebsiteTemplates.FirstOrDefaultAsync(x => x.Id == id);
        var revision = await _db.TemplateDesignRevisions.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == revisionId && x.WebsiteTemplateId == id);
        if (template is null || revision is null) return NotFound();

        await CaptureDesignRevisionAsync(template);
        template.DesignHtml = revision.DesignHtml;
        template.DesignCss = revision.DesignCss;
        template.DesignJavaScript = revision.DesignJavaScript;
        template.DesignUpdatedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Версията на шаблона е възстановена.";
        return RedirectToAction(nameof(Studio), new { id });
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
        await Task.CompletedTask;
        return User.IsInRole("Admin") || User.IsInRole(TeamRoles.SuperAdmin) || User.IsInRole(TeamRoles.WebDesigner) || User.IsInRole(TeamRoles.SysAdmin);
    }

    private async Task CaptureDesignRevisionAsync(WebsiteTemplate template)
    {
        var user = await _userManager.GetUserAsync(User);
        _db.TemplateDesignRevisions.Add(new TemplateDesignRevision
        {
            WebsiteTemplateId = template.Id,
            DesignHtml = template.DesignHtml,
            DesignCss = template.DesignCss,
            DesignJavaScript = template.DesignJavaScript,
            CreatedByUserId = user?.Id,
            CreatedByName = user?.DisplayName ?? User.Identity?.Name ?? "Администратор"
        });
    }
}
