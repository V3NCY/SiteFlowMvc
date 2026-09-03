using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SiteFlow.Data;
using SiteFlow.Models;
using SiteFlow.Services;
using SiteFlow.ViewModels;

namespace SiteFlow.Areas.Client.Controllers;

[Area("Client"), Authorize(Roles = "Client")]
public class WebsiteController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly ICurrentClientService _currentClient;

    public WebsiteController(ApplicationDbContext db, ICurrentClientService currentClient)
    {
        _db = db;
        _currentClient = currentClient;
    }

    [HttpGet]
    public async Task<IActionResult> ViewSite(string? page)
    {
        var client = await _currentClient.GetCurrentClientAsync();
        if (client is null)
            return NotFound();

        var slug = (page ?? string.Empty).Trim('/');
        var target = string.IsNullOrWhiteSpace(slug)
            ? $"/site/{Uri.EscapeDataString(client.Slug)}"
            : $"/site/{Uri.EscapeDataString(client.Slug)}/{Uri.EscapeDataString(slug)}";

        return LocalRedirect(target);
    }

    [HttpGet]
    public async Task<IActionResult> Preview(string? page)
    {
        var client = await _currentClient.GetCurrentClientAsync();
        var primaryWebsite = await _currentClient.GetPrimaryWebsiteAsync();
        if (client is null || primaryWebsite is null)
            return NotFound();

        var website = await _db.Websites
            .AsNoTracking()
            .Include(x => x.WebsiteTemplate)
            .FirstOrDefaultAsync(x => x.Id == primaryWebsite.Id && x.ClientAccountId == client.Id);

        if (website is null)
            return NotFound();

        var normalizedSlug = (page ?? string.Empty).Trim('/');
        var navigationPages = await _db.CmsPages
            .AsNoTracking()
            .Where(x => x.WebsiteId == website.Id)
            .OrderBy(x => x.Slug == string.Empty ? 0 : 1)
            .ThenBy(x => x.Title)
            .ToListAsync();

        var currentPage = navigationPages.FirstOrDefault(x => x.Slug == normalizedSlug);
        if (currentPage is null && string.IsNullOrEmpty(normalizedSlug))
            currentPage = navigationPages.FirstOrDefault();

        if (currentPage is null)
            return NotFound();

        return View("~/Views/Site/Index.cshtml", new PublicWebsiteViewModel
        {
            Client = client,
            Website = website,
            CurrentPage = currentPage,
            NavigationPages = navigationPages,
            IsPreview = true,
            AvailableModules = await _db.PortalContentItems.AsNoTracking().Where(x => x.WebsiteId == website.Id && x.Status == ContentStatus.Published).Select(x => x.Type).Distinct().ToListAsync()
        });
    }
}
