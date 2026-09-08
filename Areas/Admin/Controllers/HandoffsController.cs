using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SiteFlow.Data;
using SiteFlow.Models;
using SiteFlow.ViewModels;

namespace SiteFlow.Areas.Admin.Controllers;

[Area("Admin"), Authorize(Policy = TeamPolicies.Operations)]
public class HandoffsController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;

    public HandoffsController(ApplicationDbContext db, UserManager<ApplicationUser> userManager)
    {
        _db = db;
        _userManager = userManager;
    }

    public async Task<IActionResult> Index(string filter = "active", int? requestId = null)
    {
        var currentUserId = _userManager.GetUserId(User) ?? string.Empty;
        var query = _db.TeamHandoffs
            .Include(x => x.FromUser).Include(x => x.ToUser)
            .Include(x => x.WebsiteRequest).Include(x => x.Website)
            .Include(x => x.ClientAccount).AsQueryable();

        query = filter switch
        {
            "mine" => query.Where(x => x.ToUserId == currentUserId && x.Status != HandoffStatus.Completed),
            "sent" => query.Where(x => x.FromUserId == currentUserId && x.Status != HandoffStatus.Completed),
            "completed" => query.Where(x => x.Status == HandoffStatus.Completed),
            _ => query.Where(x => x.Status != HandoffStatus.Completed)
        };

        var staff = (await _userManager.GetUsersInRoleAsync("Staff"))
            .Where(x => x.IsActive).OrderBy(x => x.DisplayName).ToList();
        var roleByUserId = new Dictionary<string, string>();
        foreach (var person in staff)
        {
            var roles = await _userManager.GetRolesAsync(person);
            roleByUserId[person.Id] = roles.FirstOrDefault(TeamRoles.JobRoles.Contains) ?? roles.FirstOrDefault(x => x == TeamRoles.SuperAdmin) ?? "Staff";
        }

        var now = DateTime.UtcNow;
        var radar = new List<OperationsRadarItem>();
        var overdue = await _db.TeamHandoffs
            .Where(x => x.Status != HandoffStatus.Completed && x.DueAtUtc < now)
            .OrderBy(x => x.DueAtUtc).Take(3)
            .Include(x => x.ToUser).ToListAsync();
        radar.AddRange(overdue.Select(x => new OperationsRadarItem
        {
            Level = "critical",
            Title = $"Просрочено предаване към {x.ToUser.DisplayName}",
            Detail = x.Title,
            Url = Url.Action(nameof(Index), new { filter = "active" }) ?? "/Admin/Handoffs"
        }));

        var waiting = await _db.TeamHandoffs
            .Where(x => x.Status == HandoffStatus.Pending && x.CreatedAtUtc < now.AddHours(-4) && !overdue.Select(o => o.Id).Contains(x.Id))
            .OrderBy(x => x.CreatedAtUtc).Take(2).Include(x => x.ToUser).ToListAsync();
        radar.AddRange(waiting.Select(x => new OperationsRadarItem
        {
            Level = "warning",
            Title = $"Неприето от {x.ToUser.DisplayName}",
            Detail = $"Чака от {(int)(now - x.CreatedAtUtc).TotalHours} ч. · {x.Title}",
            Url = Url.Action(nameof(Index), new { filter = "active" }) ?? "/Admin/Handoffs"
        }));

        var unassigned = await _db.WebsiteRequests.CountAsync(x => !x.IsArchived && !x.IsDeleted && x.AssignedToUserId == null && x.Status != RequestStatus.Online && x.Status != RequestStatus.Denied);
        if (unassigned > 0) radar.Add(new OperationsRadarItem
        {
            Level = "info", Title = $"{unassigned} заявки чакат собственик",
            Detail = "Кол центърът трябва да започне първи контакт.",
            Url = Url.Action("Index", "Requests", new { area = "Admin", status = RequestStatus.Waiting }) ?? "/Admin/Requests"
        });

        var handoffs = await query.OrderBy(x => x.Status).ThenBy(x => x.DueAtUtc).ThenByDescending(x => x.CreatedAtUtc).Take(80).ToListAsync();
        return View(new HandoffCenterViewModel
        {
            Handoffs = handoffs,
            Staff = staff,
            RoleByUserId = roleByUserId,
            Requests = await _db.WebsiteRequests.Where(x => !x.IsArchived && !x.IsDeleted && x.Status != RequestStatus.Online && x.Status != RequestStatus.Denied).OrderByDescending(x => x.CreatedAtUtc).Take(80).ToListAsync(),
            CurrentUserId = currentUserId,
            Filter = filter,
            SelectedRequestId = requestId,
            PendingCount = await _db.TeamHandoffs.CountAsync(x => x.Status == HandoffStatus.Pending),
            MineCount = await _db.TeamHandoffs.CountAsync(x => x.ToUserId == currentUserId && x.Status != HandoffStatus.Completed),
            OverdueCount = await _db.TeamHandoffs.CountAsync(x => x.Status != HandoffStatus.Completed && x.DueAtUtc < now),
            Radar = radar.Take(5).ToList()
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(int? websiteRequestId, string toUserId, string title, string? instructions, WorkPriority priority, DateTime? dueAt)
    {
        var fromUser = await _userManager.GetUserAsync(User);
        var toUser = await _db.Users.FirstOrDefaultAsync(x => x.Id == toUserId && x.IsActive);
        if (fromUser is null || toUser is null) return Forbid();
        if (string.IsNullOrWhiteSpace(title))
        {
            TempData["Toast"] = "Опишете ясно какво предавате.";
            return RedirectToAction(nameof(Index), new { requestId = websiteRequestId });
        }

        var request = websiteRequestId.HasValue
            ? await _db.WebsiteRequests.FirstOrDefaultAsync(x => x.Id == websiteRequestId && !x.IsArchived && !x.IsDeleted)
            : null;
        Website? website = null;
        if (request?.WebsiteId is int websiteId) website = await _db.Websites.FindAsync(websiteId);
        var roles = await GetFunctionalRolesAsync(fromUser, toUser);
        var handoff = new TeamHandoff
        {
            WebsiteRequestId = request?.Id,
            WebsiteId = website?.Id,
            ClientAccountId = website?.ClientAccountId,
            FromUserId = fromUser.Id,
            ToUserId = toUser.Id,
            FromRole = roles.GetValueOrDefault(fromUser.Id, "Staff"),
            ToRole = roles.GetValueOrDefault(toUser.Id, "Staff"),
            Title = title.Trim(),
            Instructions = (instructions ?? string.Empty).Trim(),
            Priority = priority,
            DueAtUtc = dueAt.HasValue ? DateTime.SpecifyKind(dueAt.Value, DateTimeKind.Local).ToUniversalTime() : DateTime.UtcNow.AddHours(8)
        };
        _db.TeamHandoffs.Add(handoff);
        await _db.SaveChangesAsync();
        _db.TeamOrders.Add(new TeamOrder
        {
            Title = handoff.Title,
            Notes = $"HANDOFF-{handoff.Id} · {handoff.Instructions}",
            ClientAccountId = handoff.ClientAccountId,
            AssignedToUserId = handoff.ToUserId,
            Priority = handoff.Priority,
            Status = WorkStatus.Queued,
            DueAtUtc = handoff.DueAtUtc
        });
        await _db.SaveChangesAsync();
        TempData["Toast"] = $"Работата е предадена на {toUser.DisplayName}.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> Accept(int id) => ChangeStatusAsync(id, HandoffStatus.Accepted, null);

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> Complete(int id, string? responseNote) => ChangeStatusAsync(id, HandoffStatus.Completed, responseNote);

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Return(int id, string? responseNote)
    {
        if (string.IsNullOrWhiteSpace(responseNote))
        {
            TempData["Toast"] = "При връщане опишете какво липсва или трябва да се коригира.";
            return RedirectToAction(nameof(Index));
        }
        return await ChangeStatusAsync(id, HandoffStatus.Returned, responseNote);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> TakeOver(int id)
    {
        var handoff = await _db.TeamHandoffs.FindAsync(id);
        var currentUser = await _userManager.GetUserAsync(User);
        if (handoff is null || currentUser is null || handoff.Status == HandoffStatus.Completed) return NotFound();
        handoff.ToUserId = currentUser.Id;
        handoff.ToRole = await GetFunctionalRoleAsync(currentUser);
        handoff.Status = HandoffStatus.Accepted;
        handoff.AcceptedAtUtc = DateTime.UtcNow;
        handoff.ResponseNote = AppendNote(handoff.ResponseNote, $"Поето от {currentUser.DisplayName} поради заместване.");
        await SyncTaskAsync(handoff, WorkStatus.InProgress);
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Предаването вече е при вас и е отбелязано „В работа“.";
        return RedirectToAction(nameof(Index), new { filter = "mine" });
    }

    private async Task<IActionResult> ChangeStatusAsync(int id, HandoffStatus status, string? responseNote)
    {
        var handoff = await _db.TeamHandoffs.FindAsync(id);
        var currentUserId = _userManager.GetUserId(User);
        var canOverride = User.IsInRole("Admin") || User.IsInRole(TeamRoles.SuperAdmin);
        if (handoff is null) return NotFound();
        if (handoff.ToUserId != currentUserId && !canOverride) return Forbid();

        handoff.Status = status;
        if (!string.IsNullOrWhiteSpace(responseNote)) handoff.ResponseNote = responseNote.Trim();
        if (status == HandoffStatus.Accepted) handoff.AcceptedAtUtc = DateTime.UtcNow;
        if (status == HandoffStatus.Completed) handoff.CompletedAtUtc = DateTime.UtcNow;
        await SyncTaskAsync(handoff, status switch
        {
            HandoffStatus.Accepted => WorkStatus.InProgress,
            HandoffStatus.Returned => WorkStatus.Blocked,
            HandoffStatus.Completed => WorkStatus.Done,
            _ => WorkStatus.Queued
        });
        await _db.SaveChangesAsync();
        TempData["Toast"] = status switch
        {
            HandoffStatus.Accepted => "Работата е приета и вече е в изпълнение.",
            HandoffStatus.Returned => "Работата е върната с конкретна бележка.",
            HandoffStatus.Completed => "Предаването е завършено.",
            _ => "Статусът е обновен."
        };
        return RedirectToAction(nameof(Index));
    }

    private async Task SyncTaskAsync(TeamHandoff handoff, WorkStatus status)
    {
        var marker = $"HANDOFF-{handoff.Id}";
        var task = await _db.TeamOrders.FirstOrDefaultAsync(x => x.Notes.Contains(marker));
        if (task is null) return;
        task.AssignedToUserId = handoff.ToUserId;
        task.Status = status;
    }

    private async Task<Dictionary<string, string>> GetFunctionalRolesAsync(params ApplicationUser[] users)
    {
        var result = new Dictionary<string, string>();
        foreach (var user in users) result[user.Id] = await GetFunctionalRoleAsync(user);
        return result;
    }

    private async Task<string> GetFunctionalRoleAsync(ApplicationUser user)
    {
        var roles = await _userManager.GetRolesAsync(user);
        return roles.FirstOrDefault(TeamRoles.JobRoles.Contains) ?? roles.FirstOrDefault(x => x == TeamRoles.SuperAdmin) ?? "Staff";
    }

    private static string AppendNote(string current, string note) =>
        string.IsNullOrWhiteSpace(current) ? note : $"{current} · {note}";
}
