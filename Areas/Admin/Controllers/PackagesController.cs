using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SiteFlow.Data;
using SiteFlow.Models;
using SiteFlow.Services;
using SiteFlow.ViewModels;

namespace SiteFlow.Areas.Admin.Controllers;

/// <summary>Contract packages of the sites, the corrections counted against them and the extras charged outside them.</summary>
[Area("Admin"), Authorize(Roles = "Admin,Staff")]
public class PackagesController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly ISitePackageService _packages;

    public PackagesController(ApplicationDbContext db, UserManager<ApplicationUser> userManager, ISitePackageService packages)
    {
        _db = db;
        _userManager = userManager;
        _packages = packages;
    }

    public async Task<IActionResult> Index(string? tab, string? q)
    {
        var query = (q ?? string.Empty).Trim();
        bool Matches(Website w) => query.Length == 0
            || w.ClientAccount.CompanyName.Contains(query, StringComparison.OrdinalIgnoreCase)
            || (w.Domain ?? string.Empty).Contains(query, StringComparison.OrdinalIgnoreCase);

        var packages = await _db.SitePackages.AsNoTracking().Include(x => x.Website).ThenInclude(x => x.ClientAccount)
            .Where(x => !x.Website.IsArchived && !x.Website.IsDeleted).ToListAsync();
        var packageBySite = packages.ToDictionary(x => x.WebsiteId);

        var openSubmissions = await _db.FormSubmissions.AsNoTracking().Include(x => x.Website).ThenInclude(x => x.ClientAccount)
            .Where(x => x.FormName == CorrectionRequests.FormName && x.Status == CorrectionRequests.New)
            .OrderBy(x => x.CreatedAtUtc).ToListAsync();
        var corrections = openSubmissions.Select(x =>
        {
            packageBySite.TryGetValue(x.WebsiteId, out var package);
            return new PackageCorrectionRow
            {
                Submission = x,
                Website = x.Website,
                Package = package,
                OverLimit = SitePackageService.IsOverLimit(x),
                DueDate = package is null ? null : SitePackageService.AddWorkDays(x.CreatedAtUtc.ToLocalTime(), package.CorrectionSlaDays)
            };
        }).ToList();

        var extras = await _db.SiteExtraCharges.AsNoTracking().Include(x => x.Website).Include(x => x.ClientAccount)
            .Where(x => ExtraStatuses.Unpaid.Contains(x.Status)).OrderBy(x => x.CreatedAtUtc).ToListAsync();

        var withoutPackage = await _db.Websites.AsNoTracking().Include(x => x.ClientAccount)
            .Where(x => !x.IsArchived && !x.IsDeleted && !_db.SitePackages.Any(p => p.WebsiteId == x.Id))
            .OrderBy(x => x.ClientAccount.CompanyName).ToListAsync();

        return View(new PackagesIndexViewModel
        {
            Tab = tab is "corrections" or "extras" or "none" ? tab : "packages",
            Query = query,
            Packages = packages.Where(x => Matches(x.Website)).OrderBy(x => x.Website.ClientAccount.CompanyName).ToList(),
            Usage = await _packages.GetUsageForAllAsync(),
            Corrections = corrections.Where(x => Matches(x.Website)).ToList(),
            Extras = extras.Where(x => query.Length == 0 || x.ClientAccount.CompanyName.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList(),
            WithoutPackage = withoutPackage.Where(Matches).ToList(),
            PlanCounts = packages.GroupBy(x => x.Plan).ToDictionary(x => x.Key, x => x.Count()),
            MonthlyTotal = packages.Sum(x => x.MonthlyFee),
            ExtrasUnpaid = extras.Sum(x => x.Amount),
            OpenCorrections = corrections.Count,
            LateCorrections = corrections.Count(x => x.IsLate)
        });
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "Admin")]
    public async Task<IActionResult> Save(int websiteId, SitePackageInput input, string? returnUrl)
        => Done(await _packages.SaveAsync(websiteId, input, _userManager.GetUserId(User), await UserNameAsync()), returnUrl);

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ResolveCorrection(int id, int? minutes, string? returnUrl)
        => Done(await _packages.ResolveCorrectionAsync(id, minutes, _userManager.GetUserId(User), await UserNameAsync()), returnUrl);

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> NotCounted(int id, string? returnUrl)
        => Done(await _packages.SetNotCountedAsync(id, _userManager.GetUserId(User), await UserNameAsync()), returnUrl);

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> AddExtra(int websiteId, string kind, string title, string? details, int? minutes, decimal? amount, string? returnUrl)
        => Done(await _packages.AddExtraAsync(websiteId, kind, title, details ?? string.Empty, minutes, amount, _userManager.GetUserId(User), await UserNameAsync()), returnUrl);

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateExtra(int id, string status, int? minutes, decimal? amount, string? returnUrl)
        => Done(await _packages.UpdateExtraAsync(id, status, minutes, amount, _userManager.GetUserId(User), await UserNameAsync()), returnUrl);

    private IActionResult Done(ServiceResult result, string? returnUrl)
    {
        TempData["Toast"] = result.Message;
        if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl)) return LocalRedirect(returnUrl);
        return RedirectToAction(nameof(Index));
    }

    private async Task<string> UserNameAsync()
    {
        var user = await _userManager.GetUserAsync(User);
        return user?.DisplayName ?? User.Identity?.Name ?? "Екип";
    }
}
