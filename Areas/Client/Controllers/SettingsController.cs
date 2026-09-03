using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using SiteFlow.Data;
using SiteFlow.Models;
using SiteFlow.Services;

namespace SiteFlow.Areas.Client.Controllers;

[Area("Client"), Authorize(Roles = "Client")]
public class SettingsController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly ICurrentClientService _currentClient;
    public SettingsController(ApplicationDbContext db, ICurrentClientService currentClient) { _db = db; _currentClient = currentClient; }

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var website = await _currentClient.GetPrimaryWebsiteAsync();
        if (website is not null) ViewBag.CanManage = await CanManageSettingsAsync(website.ClientAccountId);
        return website is null ? NotFound() : View(website);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Index(int id, string defaultLanguage)
    {
        var website = await _currentClient.GetPrimaryWebsiteAsync();
        if (website is null || website.Id != id) return NotFound();
        if (!await CanManageSettingsAsync(website.ClientAccountId)) return Forbid();
        website.DefaultLanguage = defaultLanguage;
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Настройките са запазени.";
        return RedirectToAction(nameof(Index));
    }

    private async Task<bool> CanManageSettingsAsync(int clientAccountId)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId)) return false;
        var role = await _db.ClientMemberships
            .Where(x => x.ClientAccountId == clientAccountId && x.UserId == userId)
            .Select(x => x.ClientRole)
            .FirstOrDefaultAsync();
        return role is null || ClientRoles.CanManageUsers(role);
    }
}
