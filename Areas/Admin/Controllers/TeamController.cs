using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SiteFlow.Data;
using SiteFlow.Models;
using SiteFlow.ViewModels;

namespace SiteFlow.Areas.Admin.Controllers;

[Area("Admin"), Authorize(Policy = TeamPolicies.ManageTeam)]
public class TeamController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;
    public TeamController(ApplicationDbContext db, UserManager<ApplicationUser> userManager) { _db = db; _userManager = userManager; }

    public async Task<IActionResult> Index()
    {
        var staff = (await _userManager.GetUsersInRoleAsync("Staff")).Where(x => x.IsActive).OrderBy(x => x.DisplayName).ToList();
        var roleByUserId = new Dictionary<string, string>();
        var superAdminUserIds = new HashSet<string>();
        foreach (var person in staff)
        {
            var roles = await _userManager.GetRolesAsync(person);
            roleByUserId[person.Id] = roles.FirstOrDefault(TeamRoles.JobRoles.Contains) ?? "Staff";
            if (roles.Contains("Admin") || roles.Contains(TeamRoles.SuperAdmin)) superAdminUserIds.Add(person.Id);
        }
        return View(new TeamViewModel
        {
            CanManageRights = User.IsInRole(TeamRoles.SuperAdmin),
            Staff = staff,
            RoleByUserId = roleByUserId,
            SuperAdminUserIds = superAdminUserIds,
            Orders = await _db.TeamOrders.Include(x => x.ClientAccount).Include(x => x.AssignedToUser).Where(x => x.Status != WorkStatus.Done).OrderBy(x => x.Status).ThenBy(x => x.DueAtUtc).ToListAsync(),
            ArchivedOrders = await _db.TeamOrders.IgnoreQueryFilters().Include(x => x.ClientAccount).Include(x => x.AssignedToUser).Where(x => x.IsArchived && !x.IsDeleted).OrderByDescending(x => x.ArchivedAtUtc).Take(30).ToListAsync(),
            Clients = await _db.ClientAccounts.Include(x => x.Websites).ThenInclude(x => x.ManagedProfile).OrderBy(x => x.CompanyName).ToListAsync()
        });
    }


    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = TeamRoles.SuperAdmin)]
    public async Task<IActionResult> CreateMember(string email, string displayName, string department, string jobTitle, string temporaryPassword, string functionalRole, bool isSuperAdmin)
    {
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(temporaryPassword))
        {
            TempData["Toast"] = "Имейлът и временната парола са задължителни.";
            return RedirectToAction(nameof(Index));
        }
        if (await _userManager.FindByEmailAsync(email.Trim()) is not null)
        {
            TempData["Toast"] = "Вече има потребител с този имейл.";
            return RedirectToAction(nameof(Index));
        }

        var user = new ApplicationUser
        {
            UserName = email.Trim(),
            Email = email.Trim(),
            EmailConfirmed = true,
            DisplayName = string.IsNullOrWhiteSpace(displayName) ? email.Trim() : displayName.Trim(),
            Department = department?.Trim() ?? "",
            JobTitle = jobTitle?.Trim() ?? "Staff",
            IsActive = true
        };
        var created = await _userManager.CreateAsync(user, temporaryPassword);
        if (!created.Succeeded)
        {
            TempData["Toast"] = string.Join(" ", created.Errors.Select(x => x.Description));
            return RedirectToAction(nameof(Index));
        }
        await _userManager.AddToRoleAsync(user, "Staff");
        functionalRole = NormalizeFunctionalRole(functionalRole);
        await _userManager.AddToRoleAsync(user, functionalRole);
        if (isSuperAdmin)
        {
            await _userManager.AddToRoleAsync(user, "Admin");
            await _userManager.AddToRoleAsync(user, TeamRoles.SuperAdmin);
        }
        TempData["Toast"] = "Потребителят е създаден с конкретни права.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = TeamRoles.SuperAdmin)]
    public async Task<IActionResult> UpdateMember(string id, string displayName, string department, string jobTitle, bool isActive, string functionalRole, bool isSuperAdmin)
    {
        var user = await _userManager.FindByIdAsync(id);
        if (user is null) return NotFound();
        functionalRole = NormalizeFunctionalRole(functionalRole);
        var currentUserId = _userManager.GetUserId(User);
        if (id == currentUserId && !isSuperAdmin)
        {
            TempData["Toast"] = "Не можете да премахнете собствените си права на супер администратор.";
            return RedirectToAction(nameof(Index));
        }
        user.DisplayName = displayName; user.Department = department; user.JobTitle = jobTitle; user.IsActive = isActive;
        await _userManager.UpdateAsync(user);
        var currentRoles = await _userManager.GetRolesAsync(user);
        var removable = currentRoles.Where(TeamRoles.JobRoles.Contains).ToList();
        if (removable.Count > 0) await _userManager.RemoveFromRolesAsync(user, removable);
        await _userManager.AddToRoleAsync(user, functionalRole);
        if (!await _userManager.IsInRoleAsync(user, "Staff")) await _userManager.AddToRoleAsync(user, "Staff");
        if (isSuperAdmin)
        {
            if (!await _userManager.IsInRoleAsync(user, "Admin")) await _userManager.AddToRoleAsync(user, "Admin");
            if (!await _userManager.IsInRoleAsync(user, TeamRoles.SuperAdmin)) await _userManager.AddToRoleAsync(user, TeamRoles.SuperAdmin);
        }
        else
        {
            if (await _userManager.IsInRoleAsync(user, "Admin")) await _userManager.RemoveFromRoleAsync(user, "Admin");
            if (await _userManager.IsInRoleAsync(user, TeamRoles.SuperAdmin)) await _userManager.RemoveFromRoleAsync(user, TeamRoles.SuperAdmin);
        }
        TempData["Toast"] = "Профилът и правата са обновени.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateOrder(string title, string assignedToUserId, int? clientAccountId, WorkPriority priority, DateTime? dueAtUtc, string? notes)
    {
        if (string.IsNullOrWhiteSpace(title)) { TempData["Toast"] = "Заглавието на задачата е задължително."; return RedirectToAction(nameof(Index)); }
        _db.TeamOrders.Add(new TeamOrder { Title = title.Trim(), AssignedToUserId = assignedToUserId, ClientAccountId = clientAccountId, Priority = priority, DueAtUtc = dueAtUtc, Notes = notes ?? "", Status = WorkStatus.Queued });
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Задачата е възложена.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateOrder(int id, WorkStatus status)
    {
        var order = await _db.TeamOrders.FindAsync(id);
        if (order is null) return NotFound();
        order.Status = status;
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Статусът на задачата е обновен.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = TeamRoles.SuperAdmin)]
    public async Task<IActionResult> ArchiveOrder(int id)
    {
        var order = await _db.TeamOrders.FirstOrDefaultAsync(x => x.Id == id);
        if (order is null) return NotFound();
        order.IsArchived = true;
        order.IsDeleted = false;
        order.ArchivedAtUtc = DateTime.UtcNow;
        order.ArchivedByUserId = _userManager.GetUserId(User);
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Задачата е архивирана и може да бъде възстановена.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = TeamRoles.SuperAdmin)]
    public async Task<IActionResult> DeleteOrder(int id)
    {
        var order = await _db.TeamOrders.IgnoreQueryFilters().FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted);
        if (order is null) return NotFound();
        order.IsArchived = true;
        order.IsDeleted = true;
        order.ArchivedAtUtc = DateTime.UtcNow;
        order.ArchivedByUserId = _userManager.GetUserId(User);
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Задачата е преместена в скрития архив.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = TeamRoles.SuperAdmin)]
    public async Task<IActionResult> RestoreOrder(int id, string? returnTo = null)
    {
        var order = await _db.TeamOrders.IgnoreQueryFilters().FirstOrDefaultAsync(x => x.Id == id && x.IsArchived);
        if (order is null) return NotFound();
        order.IsArchived = false;
        order.IsDeleted = false;
        order.ArchivedAtUtc = null;
        order.ArchivedByUserId = null;
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Задачата е възстановена.";
        return string.Equals(returnTo, "archive", StringComparison.OrdinalIgnoreCase)
            ? RedirectToAction("Index", "Archive", new { area = "Admin" })
            : RedirectToAction(nameof(Index));
    }

    private static string NormalizeFunctionalRole(string? role) =>
        TeamRoles.JobRoles.Contains(role ?? string.Empty) ? role! : TeamRoles.CallCenter;
}
