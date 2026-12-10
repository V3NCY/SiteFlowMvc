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
public class ServicesController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IServiceSubscriptionService _services;

    public ServicesController(ApplicationDbContext db, UserManager<ApplicationUser> userManager, IServiceSubscriptionService services)
    {
        _db = db;
        _userManager = userManager;
        _services = services;
    }

    public async Task<IActionResult> Index(string tab = "requests", string? q = null)
    {
        await _services.ProcessExpirationsAsync();
        var today = DateTime.Today;
        var soon = today.AddDays(30);

        var all = _db.ClientServiceSubscriptions.AsNoTracking()
            .Include(x => x.ClientAccount)
            .Include(x => x.ServiceOffering)
            .Include(x => x.Events);

        IQueryable<ClientServiceSubscription> query = tab switch
        {
            "active" => all.Where(x => x.Status == SubscriptionStatuses.Active || x.Status == SubscriptionStatuses.Cancelling),
            "expiring" => all.Where(x => (x.Status == SubscriptionStatuses.Active || x.Status == SubscriptionStatuses.Cancelling) && x.PaidThroughDate != null && x.PaidThroughDate <= soon),
            "suspended" => all.Where(x => x.Status == SubscriptionStatuses.Suspended),
            "history" => all.Where(x => x.Status == SubscriptionStatuses.Cancelled || x.Status == SubscriptionStatuses.Rejected || x.Status == SubscriptionStatuses.Completed),
            "all" => all,
            _ => all.Where(x => x.Status == SubscriptionStatuses.Requested || x.Status == SubscriptionStatuses.AwaitingPayment)
        };
        if (tab is not ("active" or "expiring" or "suspended" or "history" or "all")) tab = "requests";

        if (!string.IsNullOrWhiteSpace(q))
        {
            q = q.Trim();
            query = query.Where(x => x.ClientAccount.CompanyName.Contains(q) || x.ServiceOffering.Name.Contains(q));
        }

        var subscriptions = await query.OrderBy(x => x.PaidThroughDate == null).ThenBy(x => x.PaidThroughDate).ThenByDescending(x => x.RequestedAtUtc).Take(300).ToListAsync();
        var clientIds = subscriptions.Select(x => x.ClientAccountId).Distinct().ToList();
        var websites = await _db.Websites.AsNoTracking()
            .Where(x => clientIds.Contains(x.ClientAccountId) && !x.IsArchived && !x.IsDeleted)
            .Select(x => new { x.ClientAccountId, x.Id }).ToListAsync();

        var activeForRevenue = await _db.ClientServiceSubscriptions.AsNoTracking()
            .Where(x => x.Status == SubscriptionStatuses.Active || x.Status == SubscriptionStatuses.Cancelling)
            .Select(x => new { x.Price, x.BillingPeriod }).ToListAsync();

        return View(new AdminServicesViewModel
        {
            Tab = tab,
            Query = q,
            Subscriptions = subscriptions,
            WebsiteByClient = websites.GroupBy(x => x.ClientAccountId).ToDictionary(x => x.Key, x => x.Min(w => w.Id)),
            RequestsCount = await _db.ClientServiceSubscriptions.CountAsync(x => x.Status == SubscriptionStatuses.Requested || x.Status == SubscriptionStatuses.AwaitingPayment),
            ActiveCount = activeForRevenue.Count,
            ExpiringCount = await _db.ClientServiceSubscriptions.CountAsync(x => (x.Status == SubscriptionStatuses.Active || x.Status == SubscriptionStatuses.Cancelling) && x.PaidThroughDate != null && x.PaidThroughDate <= soon),
            SuspendedCount = await _db.ClientServiceSubscriptions.CountAsync(x => x.Status == SubscriptionStatuses.Suspended),
            MonthlyRevenue = activeForRevenue.Sum(x => x.BillingPeriod == BillingPeriods.Yearly ? x.Price / 12m : x.BillingPeriod == BillingPeriods.Monthly ? x.Price : 0m),
            GraceDays = _services.GraceDays
        });
    }

    [HttpGet]
    public async Task<IActionResult> Catalog(int? editId)
    {
        var offerings = await _db.ServiceOfferings.AsNoTracking().OrderBy(x => x.SortOrder).ThenBy(x => x.Name).ToListAsync();
        var counts = await _db.ClientServiceSubscriptions.AsNoTracking()
            .Where(x => x.Status == SubscriptionStatuses.Active || x.Status == SubscriptionStatuses.Cancelling)
            .GroupBy(x => x.ServiceOfferingId).Select(x => new { x.Key, Count = x.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count);
        return View(new AdminServiceCatalogViewModel
        {
            Offerings = offerings,
            ActiveCounts = counts,
            Editing = editId.HasValue ? offerings.FirstOrDefault(x => x.Id == editId) : null
        });
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "Admin")]
    public async Task<IActionResult> SaveOffering(int? id, string code, string name, string category, string description, decimal price, string billingPeriod, string[]? features, bool locksFeature, bool isActive, int sortOrder)
    {
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(code))
        {
            TempData["Toast"] = "Код и име са задължителни.";
            return RedirectToAction(nameof(Catalog), new { editId = id });
        }

        code = code.Trim().ToLowerInvariant();
        if (await _db.ServiceOfferings.AnyAsync(x => x.Code == code && x.Id != (id ?? 0)))
        {
            TempData["Toast"] = "Вече има услуга с този код.";
            return RedirectToAction(nameof(Catalog), new { editId = id });
        }

        var offering = id.HasValue ? await _db.ServiceOfferings.FindAsync(id.Value) : null;
        if (id.HasValue && offering is null) return NotFound();
        if (offering is null)
        {
            offering = new ServiceOffering();
            _db.ServiceOfferings.Add(offering);
        }

        offering.Code = code;
        offering.Name = name.Trim();
        offering.Category = ServiceCategories.All.Contains(category) ? category : ServiceCategories.AddOn;
        offering.Description = (description ?? string.Empty).Trim();
        offering.Price = Math.Max(0, price);
        offering.BillingPeriod = BillingPeriods.All.Contains(billingPeriod) ? billingPeriod : BillingPeriods.Monthly;
        offering.FeatureKey = string.Join(",", (features ?? Array.Empty<string>()).Where(ServiceFeatures.All.Contains).Distinct());
        offering.LocksFeature = locksFeature && offering.FeatureKey.Length > 0;
        offering.IsActive = isActive;
        offering.SortOrder = sortOrder;
        await _db.SaveChangesAsync();

        TempData["Toast"] = $"Услугата „{offering.Name}“ е запазена. Промяната в цената важи за новите заявки.";
        return RedirectToAction(nameof(Catalog));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> AddForClient(int clientId, int[]? offeringIds, int? offeringId, string? note, string? returnUrl)
    {
        var ids = (offeringIds ?? Array.Empty<int>()).Concat(offeringId is int one ? new[] { one } : Array.Empty<int>()).Distinct().ToList();
        if (ids.Count == 0) return Done(ServiceResult.Fail("Изберете поне една услуга."), returnUrl);
        var userId = _userManager.GetUserId(User);
        var userName = await UserNameAsync();
        var results = new List<ServiceResult>();
        foreach (var id in ids) results.Add(await _services.AddByTeamAsync(clientId, id, userId, userName, note ?? string.Empty));
        if (ids.Count == 1) return Done(results[0], returnUrl);
        var ok = results.Count(x => x.Ok);
        return Done(new ServiceResult(ok > 0, $"Добавени услуги: {ok} от {ids.Count} (чакат плащане)." + string.Concat(results.Where(x => !x.Ok).Select(x => " " + x.Message))), returnUrl);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Accept(int id, string? note, string? returnUrl)
        => Done(await _services.MarkAwaitingPaymentAsync(id, _userManager.GetUserId(User), await UserNameAsync(), note ?? string.Empty), returnUrl);

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RecordPayment(int id, DateTime? paidOn, DateTime? paidThroughDate, decimal? amount, string? note, string? returnUrl)
        => Done(await _services.RecordPaymentAsync(id, paidOn ?? DateTime.Today, paidThroughDate, amount, note ?? string.Empty, _userManager.GetUserId(User), await UserNameAsync()), returnUrl);

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Suspend(int id, string? reason, string? returnUrl)
        => Done(await _services.SuspendAsync(id, reason ?? string.Empty, _userManager.GetUserId(User), await UserNameAsync()), returnUrl);

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Resume(int id, string? returnUrl)
        => Done(await _services.ResumeAsync(id, _userManager.GetUserId(User), await UserNameAsync()), returnUrl);

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> End(int id, string? reason, string? returnUrl)
        => Done(await _services.EndAsync(id, reason ?? string.Empty, _userManager.GetUserId(User), await UserNameAsync()), returnUrl);

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Reject(int id, string? reason, string? returnUrl)
        => Done(await _services.RejectAsync(id, reason ?? string.Empty, _userManager.GetUserId(User), await UserNameAsync()), returnUrl);

    private IActionResult Done(ServiceResult result, string? returnUrl)
    {
        TempData["Toast"] = result.Message;
        if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl)) return LocalRedirect(returnUrl);
        return RedirectToAction(nameof(Index));
    }

    private async Task<string> UserNameAsync()
    {
        var user = await _userManager.GetUserAsync(User);
        return user?.DisplayName ?? User.Identity?.Name ?? "Екип";
    }
}
