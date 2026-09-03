using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SiteFlow.Data;
using SiteFlow.Models;
using SiteFlow.ViewModels;

namespace SiteFlow.Areas.Admin.Controllers;

[Area("Admin"), Authorize(Roles = "Admin")]
public class TeamController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;
    public TeamController(ApplicationDbContext db, UserManager<ApplicationUser> userManager) { _db = db; _userManager = userManager; }

    public async Task<IActionResult> Index()
    {
        var staff = (await _userManager.GetUsersInRoleAsync("Staff")).Where(x => x.IsActive).OrderBy(x => x.DisplayName).ToList();
        return View(new TeamViewModel
        {
            Staff = staff,
            Orders = await _db.TeamOrders.Include(x => x.ClientAccount).Include(x => x.AssignedToUser).Where(x => x.Status != WorkStatus.Done).OrderBy(x => x.Status).ThenBy(x => x.DueAtUtc).ToListAsync(),
            Clients = await _db.ClientAccounts.OrderBy(x => x.CompanyName).ToListAsync()
        });
    }


    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateMember(string email, string displayName, string department, string jobTitle, string temporaryPassword)
    {
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(temporaryPassword))
        {
            TempData["Toast"] = "Email and temporary password are required.";
            return RedirectToAction(nameof(Index));
        }
        if (await _userManager.FindByEmailAsync(email.Trim()) is not null)
        {
            TempData["Toast"] = "A user with that email already exists.";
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
        TempData["Toast"] = "Team member created.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateMember(string id, string displayName, string department, string jobTitle, bool isActive)
    {
        var user = await _userManager.FindByIdAsync(id);
        if (user is null) return NotFound();
        user.DisplayName = displayName; user.Department = department; user.JobTitle = jobTitle; user.IsActive = isActive;
        await _userManager.UpdateAsync(user);
        TempData["Toast"] = "Team member updated.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateOrder(string title, string assignedToUserId, int? clientAccountId, WorkPriority priority, DateTime? dueAtUtc, string? notes)
    {
        if (string.IsNullOrWhiteSpace(title)) { TempData["Toast"] = "Task title is required."; return RedirectToAction(nameof(Index)); }
        _db.TeamOrders.Add(new TeamOrder { Title = title.Trim(), AssignedToUserId = assignedToUserId, ClientAccountId = clientAccountId, Priority = priority, DueAtUtc = dueAtUtc, Notes = notes ?? "", Status = WorkStatus.Queued });
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Order assigned.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateOrder(int id, WorkStatus status)
    {
        var order = await _db.TeamOrders.FindAsync(id);
        if (order is null) return NotFound();
        order.Status = status;
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Order status updated.";
        return RedirectToAction(nameof(Index));
    }
}
