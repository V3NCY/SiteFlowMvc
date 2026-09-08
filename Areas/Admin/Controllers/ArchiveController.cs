using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SiteFlow.Data;
using SiteFlow.Models;

namespace SiteFlow.Areas.Admin.Controllers;

[Area("Admin"), Authorize(Policy = TeamPolicies.ManageInfrastructure)]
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
            .Include(x => x.ManagedProfile)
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
            .Include(x => x.ManagedProfile)
            .Where(x => x.IsArchived)
            .OrderByDescending(x => x.ArchivedAtUtc)
            .ToListAsync();

        ViewBag.Requests = await _db.WebsiteRequests
            .Include(x => x.WebsiteTemplate)
            .Include(x => x.AssignedToUser)
            .Where(x => x.IsArchived)
            .OrderByDescending(x => x.ArchivedAtUtc)
            .ToListAsync();

        ViewBag.DeletedTeamOrders = await _db.TeamOrders
            .IgnoreQueryFilters()
            .Include(x => x.ClientAccount)
            .Include(x => x.AssignedToUser)
            .Where(x => x.IsDeleted)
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
        ViewBag.CanApprove = await IsSuperAdminAsync();

        return View();
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Approve(string entityType, int id)
    {
        if (!await IsSuperAdminAsync()) return Forbid();
        var currentUserId = _userManager.GetUserId(User);

        if (string.Equals(entityType, "website", StringComparison.OrdinalIgnoreCase))
        {
            var website = await _db.Websites
                .Include(x => x.ClientAccount)
                .FirstOrDefaultAsync(x => x.Id == id && !x.IsArchived && x.PendingArchiveAction != "");
            if (website is null) return NotFound();
            await ArchiveWebsiteGroupAsync(website, website.PendingArchiveAction, website.ArchiveReason, currentUserId);
        }
        else if (string.Equals(entityType, "request", StringComparison.OrdinalIgnoreCase))
        {
            var request = await _db.WebsiteRequests.FirstOrDefaultAsync(x => x.Id == id && !x.IsArchived && x.PendingArchiveAction != "");
            if (request is null) return NotFound();
            await ArchiveRequestGroupAsync(request, request.PendingArchiveAction, request.ArchiveReason, currentUserId);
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
        await Task.CompletedTask;
        return User.IsInRole("Admin") || User.IsInRole(TeamRoles.SuperAdmin) || User.IsInRole(TeamRoles.SysAdmin);
    }

    private async Task<bool> IsSuperAdminAsync()
    {
        await Task.CompletedTask;
        return User.IsInRole("Admin") || User.IsInRole(TeamRoles.SuperAdmin);
    }

    private async Task ArchiveWebsiteGroupAsync(Website website, string action, string reason, string? approvedByUserId)
    {
        var archivedAt = DateTime.UtcNow;
        ApplyArchive(website, action, reason, approvedByUserId, archivedAt);

        var companyName = website.ClientAccount?.CompanyName
            ?? await _db.ClientAccounts.Where(x => x.Id == website.ClientAccountId).Select(x => x.CompanyName).FirstAsync();
        var requests = await _db.WebsiteRequests
            .Where(x => !x.IsArchived &&
                (x.WebsiteId == website.Id ||
                 (!x.WebsiteId.HasValue && x.CompanyName == companyName) ||
                 (!x.WebsiteId.HasValue && x.DomainName != "" && x.DomainName == website.Domain)))
            .ToListAsync();
        foreach (var request in requests)
            ApplyArchive(request, action, reason, approvedByUserId, archivedAt);

        await CloseOperationalWorkAsync(website, requests, action, approvedByUserId, archivedAt);
    }

    private async Task ArchiveRequestGroupAsync(WebsiteRequest request, string action, string reason, string? approvedByUserId)
    {
        var website = request.WebsiteId.HasValue
            ? await _db.Websites.Include(x => x.ClientAccount).FirstOrDefaultAsync(x => x.Id == request.WebsiteId.Value)
            : await _db.Websites.Include(x => x.ClientAccount).FirstOrDefaultAsync(x => !x.IsArchived &&
                ((request.DomainName != "" && x.Domain == request.DomainName) || x.ClientAccount.CompanyName == request.CompanyName));

        if (website is not null)
        {
            await ArchiveWebsiteGroupAsync(website, action, reason, approvedByUserId);
            return;
        }

        ApplyArchive(request, action, reason, approvedByUserId, DateTime.UtcNow);
        await CloseRequestHandoffsAsync(new[] { request.Id });
        await ArchiveRequestTasksAsync(request, action == "Delete", approvedByUserId, DateTime.UtcNow);
    }

    private async Task CloseOperationalWorkAsync(Website website, IReadOnlyCollection<WebsiteRequest> requests, string action, string? approvedByUserId, DateTime archivedAt)
    {
        var delete = action == "Delete";
        var orders = await _db.TeamOrders
            .Where(x => x.ClientAccountId == website.ClientAccountId)
            .ToListAsync();
        foreach (var order in orders)
        {
            order.IsArchived = true;
            order.IsDeleted = delete;
            order.ArchivedAtUtc = archivedAt;
            order.ArchivedByUserId = approvedByUserId;
        }

        foreach (var request in requests)
            await ArchiveRequestTasksAsync(request, delete, approvedByUserId, archivedAt);

        var requestIds = requests.Select(x => x.Id).ToList();
        var handoffs = await _db.TeamHandoffs
            .Where(x => x.Status != HandoffStatus.Completed &&
                (x.WebsiteId == website.Id || x.ClientAccountId == website.ClientAccountId ||
                 (x.WebsiteRequestId.HasValue && requestIds.Contains(x.WebsiteRequestId.Value))))
            .ToListAsync();
        foreach (var handoff in handoffs)
        {
            handoff.Status = HandoffStatus.Completed;
            handoff.CompletedAtUtc = archivedAt;
            handoff.ResponseNote = AppendArchiveNote(handoff.ResponseNote);
        }
    }

    private async Task ArchiveRequestTasksAsync(WebsiteRequest request, bool delete, string? approvedByUserId, DateTime archivedAt)
    {
        var marker = $"REQ-{request.Id:0000}";
        var orders = await _db.TeamOrders.Where(x => x.Notes.Contains(marker)).ToListAsync();
        foreach (var order in orders)
        {
            order.IsArchived = true;
            order.IsDeleted = delete;
            order.ArchivedAtUtc = archivedAt;
            order.ArchivedByUserId = approvedByUserId;
        }
    }

    private async Task CloseRequestHandoffsAsync(IReadOnlyCollection<int> requestIds)
    {
        var handoffs = await _db.TeamHandoffs
            .Where(x => x.Status != HandoffStatus.Completed && x.WebsiteRequestId.HasValue && requestIds.Contains(x.WebsiteRequestId.Value))
            .ToListAsync();
        foreach (var handoff in handoffs)
        {
            handoff.Status = HandoffStatus.Completed;
            handoff.CompletedAtUtc = DateTime.UtcNow;
            handoff.ResponseNote = AppendArchiveNote(handoff.ResponseNote);
        }
    }

    private static void ApplyArchive(Website website, string action, string reason, string? approvedByUserId, DateTime archivedAt)
    {
        website.IsArchived = true;
        website.IsDeleted = action == "Delete";
        website.ArchivedAtUtc = archivedAt;
        website.ArchivedByUserId = approvedByUserId;
        website.ArchiveReason = reason;
        website.PendingArchiveAction = "";
        website.ArchiveRequestedAtUtc = null;
        website.ArchiveRequestedByUserId = null;
    }

    private static void ApplyArchive(WebsiteRequest request, string action, string reason, string? approvedByUserId, DateTime archivedAt)
    {
        request.IsArchived = true;
        request.IsDeleted = action == "Delete";
        request.ArchivedAtUtc = archivedAt;
        request.ArchivedByUserId = approvedByUserId;
        request.ArchiveReason = reason;
        request.PendingArchiveAction = "";
        request.ArchiveRequestedAtUtc = null;
        request.ArchiveRequestedByUserId = null;
    }

    private static string AppendArchiveNote(string current) => string.IsNullOrWhiteSpace(current)
        ? "Приключено автоматично при архивиране на обекта."
        : $"{current} · Приключено автоматично при архивиране на обекта.";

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
