using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SiteFlow.Data;
using SiteFlow.Models;
using SiteFlow.Services;

namespace SiteFlow.Areas.Client.Controllers;

[Area("Client"), Authorize(Roles = "Client")]
public class UsersController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly ICurrentClientService _currentClient;
    private readonly UserManager<ApplicationUser> _userManager;

    public UsersController(ApplicationDbContext db, ICurrentClientService currentClient, UserManager<ApplicationUser> userManager)
    {
        _db = db;
        _currentClient = currentClient;
        _userManager = userManager;
    }

    public async Task<IActionResult> Index()
    {
        var client = await _currentClient.GetCurrentClientAsync();
        if (client is null) return NotFound();
        if (!await CanManageUsersAsync(client.Id)) return Forbid();

        ViewBag.Client = client;
        ViewBag.Roles = ClientRoles.AssignableRoles;
        return View(await _db.ClientMemberships
            .Include(x => x.User)
            .Where(x => x.ClientAccountId == client.Id)
            .OrderBy(x => x.User.DisplayName)
            .ToListAsync());
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(string email, string? username, string displayName, string clientRole, string temporaryPassword)
    {
        var client = await _currentClient.GetCurrentClientAsync();
        if (client is null) return NotFound();
        if (!await CanManageUsersAsync(client.Id)) return Forbid();

        clientRole = NormalizeAssignableRole(clientRole);
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(temporaryPassword))
        {
            TempData["Toast"] = "Имейл и временна парола са задължителни.";
            return RedirectToAction(nameof(Index));
        }

        var user = await _userManager.FindByEmailAsync(email.Trim());
        if (user is null)
        {
            user = new ApplicationUser
            {
                UserName = string.IsNullOrWhiteSpace(username) ? email.Trim() : username.Trim(),
                Email = email.Trim(),
                EmailConfirmed = true,
                DisplayName = string.IsNullOrWhiteSpace(displayName) ? email.Trim() : displayName.Trim(),
                Department = "Client",
                JobTitle = ClientRoles.Label(clientRole),
                IsActive = true
            };
            var created = await _userManager.CreateAsync(user, temporaryPassword);
            if (!created.Succeeded)
            {
                TempData["Toast"] = string.Join(" ", created.Errors.Select(x => x.Description));
                return RedirectToAction(nameof(Index));
            }
        }

        if (!await _userManager.IsInRoleAsync(user, "Client")) await _userManager.AddToRoleAsync(user, "Client");

        var membership = await _db.ClientMemberships.FirstOrDefaultAsync(x => x.ClientAccountId == client.Id && x.UserId == user.Id);
        if (membership is null)
        {
            _db.ClientMemberships.Add(new ClientMembership { ClientAccountId = client.Id, UserId = user.Id, ClientRole = clientRole });
        }
        else if (membership.ClientRole != ClientRoles.SiteOwner)
        {
            membership.ClientRole = clientRole;
        }

        await _db.SaveChangesAsync();
        TempData["Toast"] = "Потребителят е добавен към клиентския портал.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Update(int membershipId, string clientRole, bool isActive)
    {
        var client = await _currentClient.GetCurrentClientAsync();
        if (client is null) return NotFound();
        if (!await CanManageUsersAsync(client.Id)) return Forbid();

        var membership = await _db.ClientMemberships.Include(x => x.User).FirstOrDefaultAsync(x => x.Id == membershipId && x.ClientAccountId == client.Id);
        if (membership is null) return NotFound();

        if (membership.ClientRole != ClientRoles.SiteOwner)
        {
            membership.ClientRole = NormalizeAssignableRole(clientRole);
            membership.User.JobTitle = ClientRoles.Label(membership.ClientRole);
            membership.User.IsActive = isActive;
            await _db.SaveChangesAsync();
            TempData["Toast"] = "Потребителят е обновен.";
        }
        else
        {
            TempData["Toast"] = "Главният клиентски админ не може да бъде понижен от клиентския портал.";
        }

        return RedirectToAction(nameof(Index));
    }

    private async Task<bool> CanManageUsersAsync(int clientAccountId)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId)) return false;
        var role = await _db.ClientMemberships
            .Where(x => x.ClientAccountId == clientAccountId && x.UserId == userId)
            .Select(x => x.ClientRole)
            .FirstOrDefaultAsync();
        return role is not null && ClientRoles.CanManageUsers(role);
    }

    private static string NormalizeAssignableRole(string role) => ClientRoles.AssignableRoles.Contains(role) ? role : ClientRoles.Editor;
}
