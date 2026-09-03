using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SiteFlow.Data;

namespace SiteFlow.Areas.Admin.Controllers;

[Area("Admin"), Authorize(Roles = "Admin,Staff")]
public class PreviewController : Controller
{
    private readonly ApplicationDbContext _db;

    public PreviewController(ApplicationDbContext db)
    {
        _db = db;
    }

    public async Task<IActionResult> Website(int id, string device = "desktop")
    {
        var website = await _db.Websites
            .AsNoTracking()
            .Include(x => x.ClientAccount)
            .Include(x => x.WebsiteTemplate)
            .FirstOrDefaultAsync(x => x.Id == id && !x.IsArchived);

        if (website is null) return NotFound();

        ViewBag.Device = NormalizeDevice(device);
        return View(website);
    }

    private static string NormalizeDevice(string device)
    {
        device = (device ?? "desktop").Trim().ToLowerInvariant();
        return device is "tablet" or "mobile" ? device : "desktop";
    }
}
