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
public class SystemController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IWebsiteMonitoringService _monitor;
    public SystemController(ApplicationDbContext db, UserManager<ApplicationUser> userManager, IWebsiteMonitoringService monitor) { _db = db; _userManager = userManager; _monitor = monitor; }

    public async Task<IActionResult> Index()
    {
        var websites = await _db.Websites.Include(x => x.ClientAccount).Where(x => !x.IsArchived).OrderBy(x => x.Status).ToListAsync();
        ViewBag.Staff = (await _userManager.GetUsersInRoleAsync("Staff")).Where(x => x.IsActive).OrderBy(x => x.DisplayName).ToList();
        return View(new SystemViewModel
        {
            Total = websites.Count,
            Healthy = websites.Count(x => x.Status == WebsiteStatus.Healthy || x.Status == WebsiteStatus.ReadyToLaunch),
            Warning = websites.Count(x => x.Status == WebsiteStatus.Warning),
            Critical = websites.Count(x => x.Status == WebsiteStatus.Critical),
            Websites = websites,
            Incidents = await _db.MonitoringIncidents.Include(x => x.Website).ThenInclude(x => x.ClientAccount).Include(x => x.AssignedToUser).Where(x => x.Status != IncidentStatus.Resolved && !x.Website.IsArchived).OrderByDescending(x => x.Severity).ThenByDescending(x => x.DetectedAtUtc).ToListAsync()
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RunScan()
    {
        var count = await _monitor.RunAllAsync();
        TempData["Toast"] = $"Проверени са {count} сайта.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateIncident(int id, IncidentStatus status, string? assignedToUserId)
    {
        var incident = await _db.MonitoringIncidents.FindAsync(id);
        if (incident is null) return NotFound();
        incident.Status = status;
        incident.AssignedToUserId = string.IsNullOrWhiteSpace(assignedToUserId) ? null : assignedToUserId;
        incident.ResolvedAtUtc = status == IncidentStatus.Resolved ? DateTime.UtcNow : null;
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Сигналът е обновен.";
        return RedirectToAction(nameof(Index));
    }
}
