using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SiteFlow.Data;
using SiteFlow.Models;
using SiteFlow.Services;
using SiteFlow.ViewModels;

namespace SiteFlow.Areas.Admin.Controllers;

[Area("Admin"), Authorize(Policy = TeamPolicies.ManageInfrastructure)]
public class SystemController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IWebsiteMonitoringService _monitor;
    public SystemController(ApplicationDbContext db, UserManager<ApplicationUser> userManager, IWebsiteMonitoringService monitor) { _db = db; _userManager = userManager; _monitor = monitor; }

    public async Task<IActionResult> Index()
    {
        var websites = await _db.Websites.Include(x => x.ClientAccount).Include(x => x.ManagedProfile).Where(x => !x.IsArchived && !x.IsDeleted).OrderBy(x => x.Status).ToListAsync();
        ViewBag.Staff = (await _userManager.GetUsersInRoleAsync("Staff")).Where(x => x.IsActive).OrderBy(x => x.DisplayName).ToList();
        ViewBag.CurrentUserId = _userManager.GetUserId(User);
        return View(new SystemViewModel
        {
            Total = websites.Count,
            Healthy = websites.Count(x => x.Status == WebsiteStatus.Healthy || x.Status == WebsiteStatus.ReadyToLaunch),
            Warning = websites.Count(x => x.Status == WebsiteStatus.Warning),
            Critical = websites.Count(x => x.Status == WebsiteStatus.Critical),
            Websites = websites,
            Incidents = await _db.MonitoringIncidents.Include(x => x.Website).ThenInclude(x => x.ClientAccount).Include(x => x.AssignedToUser).Where(x => x.Status != IncidentStatus.Resolved && x.Status != IncidentStatus.Ignored && !x.Website.IsArchived && !x.Website.IsDeleted).OrderByDescending(x => x.Severity).ThenByDescending(x => x.DetectedAtUtc).ToListAsync()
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
    public async Task<IActionResult> UpdateIncident(int id, IncidentStatus status, string? assignedToUserId, string? internalNotes)
    {
        var incident = await _db.MonitoringIncidents.FindAsync(id);
        if (incident is null) return NotFound();
        if (!string.IsNullOrWhiteSpace(assignedToUserId))
        {
            var assignee = await _userManager.FindByIdAsync(assignedToUserId);
            if (assignee is null || !assignee.IsActive || (!await _userManager.IsInRoleAsync(assignee, "Staff") && !await _userManager.IsInRoleAsync(assignee, TeamRoles.SuperAdmin)))
                return BadRequest();
        }
        incident.Status = status;
        incident.AssignedToUserId = string.IsNullOrWhiteSpace(assignedToUserId) ? null : assignedToUserId;
        incident.InternalNotes = internalNotes?.Trim() ?? string.Empty;
        incident.ResolvedAtUtc = status == IncidentStatus.Resolved ? DateTime.UtcNow : null;
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Сигналът е обновен.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> TakeIncident(int id)
    {
        var incident = await _db.MonitoringIncidents.FirstOrDefaultAsync(x => x.Id == id && x.Status != IncidentStatus.Resolved);
        if (incident is null) return NotFound();
        incident.AssignedToUserId = _userManager.GetUserId(User);
        incident.Status = IncidentStatus.Investigating;
        incident.ResolvedAtUtc = null;
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Поехте сигнала. Статусът е променен на „В проверка“.";
        return RedirectToAction(nameof(Index));
    }
}
