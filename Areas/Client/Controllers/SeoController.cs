using SiteFlow.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SiteFlow.Data;
using SiteFlow.Services;

namespace SiteFlow.Areas.Client.Controllers;

[Area("Client"), Authorize(Roles = "Client"), RequiresService(ServiceFeatures.Seo)]
public class SeoController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly ICurrentClientService _currentClient;
    public SeoController(ApplicationDbContext db, ICurrentClientService currentClient) { _db = db; _currentClient = currentClient; }
    public async Task<IActionResult> Index()
    {
        var website = await _currentClient.GetPrimaryWebsiteAsync();
        if (website is null) return NotFound();
        return View(await _db.CmsPages.Where(x => x.WebsiteId == website.Id).OrderBy(x => x.Title).ToListAsync());
    }
}
