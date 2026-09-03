using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SiteFlow.Data;

namespace SiteFlow.Controllers;

[AllowAnonymous]
public class TemplatePreviewController : Controller
{
    private readonly ApplicationDbContext _db;

    public TemplatePreviewController(ApplicationDbContext db)
    {
        _db = db;
    }

    [HttpGet("/template-preview/{slug}")]
    public async Task<IActionResult> Index(string slug)
    {
        var template = await _db.WebsiteTemplates
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Slug == slug && x.IsPublished);

        if (template is null) return NotFound();
        return View(template);
    }
}
