using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SiteFlow.Data;
using SiteFlow.Models;
using SiteFlow.Services;
using SiteFlow.ViewModels;

namespace SiteFlow.Areas.Client.Controllers;

[Area("Client"), Authorize(Roles = "Client")]
public class ServicesController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly ICurrentClientService _currentClient;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IServiceSubscriptionService _services;

    public ServicesController(ApplicationDbContext db, ICurrentClientService currentClient, UserManager<ApplicationUser> userManager, IServiceSubscriptionService services)
    {
        _db = db;
        _currentClient = currentClient;
        _userManager = userManager;
        _services = services;
    }

    public async Task<IActionResult> Index(string? feature)
    {
        var client = await _currentClient.GetCurrentClientAsync();
        if (client is null) return NotFound();
        await _services.ProcessExpirationsAsync();

        return View(new ClientServicesViewModel
        {
            Client = client,
            Catalog = await _db.ServiceOfferings.AsNoTracking().Where(x => x.IsActive).OrderBy(x => x.SortOrder).ThenBy(x => x.Name).ToListAsync(),
            Subscriptions = await _db.ClientServiceSubscriptions.AsNoTracking().Include(x => x.ServiceOffering)
                .Where(x => x.ClientAccountId == client.Id)
                .OrderByDescending(x => x.RequestedAtUtc).ToListAsync(),
            CanManage = await CanManageAsync(client.Id),
            HighlightFeature = feature
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Order(int[]? offeringIds, int? offeringId, string? note)
    {
        var client = await _currentClient.GetCurrentClientAsync();
        if (client is null) return NotFound();
        if (!await CanManageAsync(client.Id)) return Forbid();
        var ids = (offeringIds ?? Array.Empty<int>()).Concat(offeringId is int one ? new[] { one } : Array.Empty<int>()).Distinct().ToList();
        if (ids.Count == 0)
        {
            TempData["Toast"] = "Изберете поне една услуга.";
            return RedirectToAction(nameof(Index));
        }
        var userId = _userManager.GetUserId(User);
        var userName = await UserNameAsync();
        var results = new List<ServiceResult>();
        foreach (var id in ids) results.Add(await _services.RequestAsync(client.Id, id, userId, userName, note ?? string.Empty));
        var ok = results.Count(x => x.Ok);
        TempData["Toast"] = ids.Count == 1 ? results[0].Message
            : $"Изпратени заявки: {ok} от {ids.Count}. Ще се свържем с вас за плащането." + string.Concat(results.Where(x => !x.Ok).Select(x => " " + x.Message));
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(int id)
    {
        var client = await _currentClient.GetCurrentClientAsync();
        if (client is null) return NotFound();
        if (!await CanManageAsync(client.Id)) return Forbid();
        TempData["Toast"] = (await _services.CancelByClientAsync(id, client.Id, _userManager.GetUserId(User), await UserNameAsync())).Message;
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> KeepActive(int id)
    {
        var client = await _currentClient.GetCurrentClientAsync();
        if (client is null) return NotFound();
        if (!await CanManageAsync(client.Id)) return Forbid();
        TempData["Toast"] = (await _services.UndoCancelByClientAsync(id, client.Id, _userManager.GetUserId(User), await UserNameAsync())).Message;
        return RedirectToAction(nameof(Index));
    }

    // Only the site owner and client admins can order or cancel paid services.
    private async Task<bool> CanManageAsync(int clientId)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var role = await _db.ClientMemberships.Where(x => x.ClientAccountId == clientId && x.UserId == userId).Select(x => x.ClientRole).FirstOrDefaultAsync();
        return role is not null && ClientRoles.CanManageUsers(role);
    }

    private async Task<string> UserNameAsync()
    {
        var user = await _userManager.GetUserAsync(User);
        return user?.DisplayName ?? User.Identity?.Name ?? "Клиент";
    }
}
