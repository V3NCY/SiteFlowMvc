using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SiteFlow.Data;
using SiteFlow.Models;
using SiteFlow.Services;
using SiteFlow.ViewModels;

namespace SiteFlow.Areas.Client.Controllers;

/// <summary>The client's package and the correction requests counted against its yearly limit.</summary>
[Area("Client"), Authorize(Roles = "Client")]
public class CorrectionsController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly ICurrentClientService _currentClient;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly ISitePackageService _packages;

    public CorrectionsController(ApplicationDbContext db, ICurrentClientService currentClient, UserManager<ApplicationUser> userManager, ISitePackageService packages)
    {
        _db = db;
        _currentClient = currentClient;
        _userManager = userManager;
        _packages = packages;
    }

    public async Task<IActionResult> Index()
    {
        var client = await _currentClient.GetCurrentClientAsync();
        var website = await _currentClient.GetPrimaryWebsiteAsync();
        if (client is null || website is null) return NotFound();
        return View(new ClientCorrectionsViewModel
        {
            Client = client,
            Website = website,
            Package = await _packages.GetAsync(website.Id),
            Usage = await _packages.GetUsageAsync(website.Id),
            History = await _db.FormSubmissions.AsNoTracking().Where(x => x.WebsiteId == website.Id && x.FormName == CorrectionRequests.FormName)
                .OrderByDescending(x => x.CreatedAtUtc).Take(50).ToListAsync(),
            Extras = await _db.SiteExtraCharges.AsNoTracking().Where(x => x.WebsiteId == website.Id && x.Status != ExtraStatuses.Cancelled)
                .OrderByDescending(x => x.CreatedAtUtc).Take(20).ToListAsync()
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Submit(string? page, string? message)
    {
        var website = await _currentClient.GetPrimaryWebsiteAsync();
        var user = await _userManager.GetUserAsync(User);
        if (website is null || user is null) return NotFound();
        var result = await _packages.SubmitCorrectionAsync(website.Id, user.DisplayName, user.Email ?? string.Empty, page ?? string.Empty, message ?? string.Empty);
        TempData["Toast"] = result.Message;
        return RedirectToAction(nameof(Index));
    }
}
