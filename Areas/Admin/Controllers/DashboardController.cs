using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SiteFlow.Data;
using SiteFlow.Models;
using SiteFlow.Services;
using SiteFlow.ViewModels;

namespace SiteFlow.Areas.Admin.Controllers;

[Area("Admin"), Authorize(Roles = "Admin,Staff")]
public class DashboardController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly IWebsiteMonitoringService _monitor;
    private readonly UserManager<ApplicationUser> _userManager;
    public DashboardController(ApplicationDbContext db, IWebsiteMonitoringService monitor, UserManager<ApplicationUser> userManager) { _db = db; _monitor = monitor; _userManager = userManager; }

    public async Task<IActionResult> Index()
    {
        var model = await BuildDashboardModelAsync();
        ViewBag.CurrentUserId = _userManager.GetUserId(User);
        ViewBag.ReturnUrl = Url.Action(nameof(Index), "Dashboard", new { area = "Admin" }) ?? "/Admin";
        return View(model);
    }

    public async Task<IActionResult> StatsLive()
    {
        var model = await BuildDashboardModelAsync();
        return PartialView("_DashboardStats", model);
    }

    public async Task<IActionResult> RequestsLive()
    {
        var model = await BuildDashboardModelAsync();
        ViewBag.ReturnUrl = Url.Action(nameof(Index), "Dashboard", new { area = "Admin" }) ?? "/Admin";
        return PartialView("_DashboardRequests", model);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RunScan()
    {
        var count = await _monitor.RunAllAsync();
        TempData["Toast"] = $"Monitoring scan completed for {count} websites.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateTeamOrder(int id, WorkStatus status)
    {
        var order = await _db.TeamOrders.FindAsync(id);
        if (order is null) return NotFound();

        order.Status = status;
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Статусът на задачата е обновен.";
        return RedirectToAction(nameof(Index));
    }

    private async Task<AdminDashboardViewModel> BuildDashboardModelAsync()
    {
        var websites = await _db.Websites.AsNoTracking().Where(x => !x.IsArchived).ToListAsync();
        return new AdminDashboardViewModel
        {
            ActiveSites = websites.Count,
            OpenIncidents = await _db.MonitoringIncidents.CountAsync(x => x.Status != IncidentStatus.Resolved),
            CriticalIncidents = await _db.MonitoringIncidents.CountAsync(x => x.Status != IncidentStatus.Resolved && x.Severity == IncidentSeverity.Critical),
            NewRequests = await _db.WebsiteRequests.CountAsync(x => !x.IsArchived && x.AssignedToUserId == null && x.Status != RequestStatus.Online && x.Status != RequestStatus.Denied),
            AverageUptime = websites.Count == 0 ? 100m : Math.Round(websites.Average(x => x.UptimePercent), 2),
            LatestRequests = await _db.WebsiteRequests.Include(x => x.WebsiteTemplate).Include(x => x.AssignedToUser).Where(x => !x.IsArchived && x.AssignedToUserId == null && x.Status != RequestStatus.Online && x.Status != RequestStatus.Denied).OrderByDescending(x => x.CreatedAtUtc).Take(6).ToListAsync(),
            ActiveAssignedRequests = await _db.WebsiteRequests.Include(x => x.WebsiteTemplate).Include(x => x.AssignedToUser).Where(x => !x.IsArchived && x.AssignedToUserId != null && x.Status != RequestStatus.Online && x.Status != RequestStatus.Denied).OrderByDescending(x => x.CreatedAtUtc).Take(6).ToListAsync(),
            LatestIncidents = await _db.MonitoringIncidents.Include(x => x.Website).Include(x => x.AssignedToUser).Where(x => x.Status != IncidentStatus.Resolved).OrderByDescending(x => x.DetectedAtUtc).Take(3).ToListAsync(),
            TeamOrders = await _db.TeamOrders.Include(x => x.ClientAccount).Include(x => x.AssignedToUser).Where(x => x.Status != WorkStatus.Done && x.AssignedToUserId != "").OrderBy(x => x.DueAtUtc).Take(6).ToListAsync(),
            Websites = await _db.Websites.Include(x => x.ClientAccount).Include(x => x.WebsiteTemplate).Where(x => !x.IsArchived).OrderBy(x => x.ClientAccount.CompanyName).Take(8).ToListAsync()
        };
    }
}
