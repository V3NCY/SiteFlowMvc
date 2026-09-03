using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SiteFlow.Data;
using SiteFlow.Models;

namespace SiteFlow.Areas.Admin.Controllers;

[Area("Admin"), Authorize(Roles = "Admin,Staff")]
public class ArchiveController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;

    public ArchiveController(ApplicationDbContext db, UserManager<ApplicationUser> userManager)
    {
        _db = db;
        _userManager = userManager;
    }

    public async Task<IActionResult> Index()
    {
        if (!await CanSeeArchiveAsync()) return Forbid();

        ViewBag.PendingWebsites = await _db.Websites
            .Include(x => x.ClientAccount)
            .Where(x => !x.IsArchived && x.PendingArchiveAction != "")
            .OrderBy(x => x.ArchiveRequestedAtUtc)
            .ToListAsync();

        ViewBag.PendingRequests = await _db.WebsiteRequests
            .Where(x => !x.IsArchived && x.PendingArchiveAction != "")
            .OrderBy(x => x.ArchiveRequestedAtUtc)
            .ToListAsync();

        ViewBag.Websites = await _db.Websites
            .Include(x => x.ClientAccount)
            .Include(x => x.WebsiteTemplate)
            .Where(x => x.IsArchived)
            .OrderByDescending(x => x.ArchivedAtUtc)
            .ToListAsync();

        ViewBag.Requests = await _db.WebsiteRequests
            .Include(x => x.WebsiteTemplate)
            .Include(x => x.AssignedToUser)
            .Where(x => x.IsArchived)
            .OrderByDescending(x => x.ArchivedAtUtc)
            .ToListAsync();

        var requesterIds = ((List<Website>)ViewBag.PendingWebsites).Select(x => x.ArchiveRequestedByUserId)
            .Concat(((List<WebsiteRequest>)ViewBag.PendingRequests).Select(x => x.ArchiveRequestedByUserId))
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Distinct()
            .ToList();
        ViewBag.RequesterNames = await _db.Users
            .Where(x => requesterIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.DisplayName);
        ViewBag.CurrentUserId = _userManager.GetUserId(User);

        return View();
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Approve(string entityType, int id)
    {
        if (!await IsSuperAdminAsync()) return Forbid();
        var currentUserId = _userManager.GetUserId(User);

        if (string.Equals(entityType, "website", StringComparison.OrdinalIgnoreCase))
        {
            var website = await _db.Websites.FirstOrDefaultAsync(x => x.Id == id && !x.IsArchived && x.PendingArchiveAction != "");
            if (website is null) return NotFound();
            if (website.ArchiveRequestedByUserId == currentUserId) return RejectOwnApproval();
            ApproveWebsite(website, currentUserId);
        }
        else if (string.Equals(entityType, "request", StringComparison.OrdinalIgnoreCase))
        {
            var request = await _db.WebsiteRequests.FirstOrDefaultAsync(x => x.Id == id && !x.IsArchived && x.PendingArchiveAction != "");
            if (request is null) return NotFound();
            if (request.ArchiveRequestedByUserId == currentUserId) return RejectOwnApproval();
            ApproveRequest(request, currentUserId);
        }
        else return BadRequest();

        await _db.SaveChangesAsync();
        TempData["Toast"] = "Действието е одобрено и записът е преместен в скрития архив.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Reject(string entityType, int id)
    {
        if (!await IsSuperAdminAsync()) return Forbid();

        if (string.Equals(entityType, "website", StringComparison.OrdinalIgnoreCase))
        {
            var website = await _db.Websites.FirstOrDefaultAsync(x => x.Id == id && !x.IsArchived && x.PendingArchiveAction != "");
            if (website is null) return NotFound();
            ClearPending(website);
        }
        else if (string.Equals(entityType, "request", StringComparison.OrdinalIgnoreCase))
        {
            var request = await _db.WebsiteRequests.FirstOrDefaultAsync(x => x.Id == id && !x.IsArchived && x.PendingArchiveAction != "");
            if (request is null) return NotFound();
            ClearPending(request);
        }
        else return BadRequest();

        await _db.SaveChangesAsync();
        TempData["Toast"] = "Действието е отхвърлено. Записът остава активен.";
        return RedirectToAction(nameof(Index));
    }

    private async Task<bool> CanSeeArchiveAsync()
    {
        var user = await _userManager.GetUserAsync(User);
        if (user is null) return false;
        if (User.IsInRole("Admin")) return true;
        var access = $"{user.UserName} {user.Email} {user.Department} {user.JobTitle}".ToLowerInvariant();
        return access.Contains("super administrator") || access.Contains("sysadmin") || access.Contains("infrastructure") || access.Contains("system administrator");
    }

    private async Task<bool> IsSuperAdminAsync()
    {
        if (User.IsInRole("Admin")) return true;
        var user = await _userManager.GetUserAsync(User);
        if (user is null) return false;
        var access = $"{user.UserName} {user.Email} {user.Department} {user.JobTitle}".ToLowerInvariant();
        return access.Contains("super administrator") || access.Contains("sysadmin") || access.Contains("infrastructure") || access.Contains("system administrator");
    }

    private IActionResult RejectOwnApproval()
    {
        TempData["Toast"] = "Не може да одобрите собственото си искане. Необходим е друг супер админ.";
        return RedirectToAction(nameof(Index));
    }

    private static void ApproveWebsite(Website website, string? approvedByUserId)
    {
        website.IsArchived = true;
        website.IsDeleted = website.PendingArchiveAction == "Delete";
        website.ArchivedAtUtc = DateTime.UtcNow;
        website.ArchivedByUserId = approvedByUserId;
        website.PendingArchiveAction = "";
    }

    private static void ApproveRequest(WebsiteRequest request, string? approvedByUserId)
    {
        request.IsArchived = true;
        request.IsDeleted = request.PendingArchiveAction == "Delete";
        request.ArchivedAtUtc = DateTime.UtcNow;
        request.ArchivedByUserId = approvedByUserId;
        request.PendingArchiveAction = "";
    }

    private static void ClearPending(Website website)
    {
        website.PendingArchiveAction = "";
        website.ArchiveRequestedAtUtc = null;
        website.ArchiveRequestedByUserId = null;
        website.ArchiveReason = "";
    }

    private static void ClearPending(WebsiteRequest request)
    {
        request.PendingArchiveAction = "";
        request.ArchiveRequestedAtUtc = null;
        request.ArchiveRequestedByUserId = null;
        request.ArchiveReason = "";
    }
}
