using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SiteFlow.Data;
using SiteFlow.Models;
using SiteFlow.ViewModels;

namespace SiteFlow.Areas.Admin.Controllers;

[Area("Admin"), Authorize(Roles = "Admin,Staff")]
public class PaymentsController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;

    public PaymentsController(ApplicationDbContext db, UserManager<ApplicationUser> userManager)
    {
        _db = db;
        _userManager = userManager;
    }

    public async Task<IActionResult> Index(string? q, string status = "all")
    {
        var profiles = await _db.ManagedSiteProfiles
            .AsNoTracking()
            .Include(x => x.Website).ThenInclude(x => x.ClientAccount)
            .Include(x => x.PaymentRecords)
            .Where(x => !x.Website.IsArchived && !x.Website.IsDeleted)
            .OrderBy(x => x.Website.ClientAccount.CompanyName)
            .ToListAsync();

        var allRows = profiles.Select(BuildRow).ToList();
        var rows = allRows.AsEnumerable();
        if (!string.IsNullOrWhiteSpace(q))
        {
            q = q.Trim();
            rows = rows.Where(x => x.Profile.Website.ClientAccount.CompanyName.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                                   x.Profile.Website.Domain.Contains(q, StringComparison.OrdinalIgnoreCase));
        }
        var terminations = await HttpContext.RequestServices.GetRequiredService<SiteFlow.Services.IContractTerminationService>().GetOpenByWebsiteAsync();
        if (status == "notice") rows = rows.Where(x => terminations.ContainsKey(x.Profile.WebsiteId));
        else if (!string.IsNullOrWhiteSpace(status) && status != "all") rows = rows.Where(x => x.Status == status);

        return View(new PaymentsViewModel
        {
            Sites = rows.ToList(),
            Query = q ?? string.Empty,
            Status = status,
            PaidCount = allRows.Count(x => x.Status == "paid"),
            DueSoonCount = allRows.Count(x => x.Status == "due-soon"),
            OverdueCount = allRows.Count(x => x.Status == "overdue"),
            UnknownCount = allRows.Count(x => x.Status == "unknown"),
            Terminations = terminations
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Record(int profileId, DateTime paidThroughDate, DateTime? paidOn, decimal? amount, string currency = "EUR", string? note = null)
    {
        var profile = await _db.ManagedSiteProfiles.Include(x => x.Website)
            .FirstOrDefaultAsync(x => x.Id == profileId && !x.Website.IsArchived && !x.Website.IsDeleted);
        if (profile is null) return NotFound();
        if (paidThroughDate.Year < 2020 || paidThroughDate.Year > DateTime.Today.Year + 10)
        {
            TempData["Toast"] = "Проверете датата, до която е платено.";
            return RedirectToAction(nameof(Index));
        }

        var user = await _userManager.GetUserAsync(User);
        profile.PaidThroughDate = paidThroughDate.Date;
        profile.PaidUntil = $"Платено до {paidThroughDate:dd.MM.yyyy}";
        _db.PaymentRecords.Add(new PaymentRecord
        {
            ManagedSiteProfileId = profile.Id,
            PaidOn = (paidOn ?? DateTime.Today).Date,
            PaidThroughDate = paidThroughDate.Date,
            Amount = amount,
            Currency = currency is "BGN" ? "BGN" : "EUR",
            Note = (note ?? string.Empty).Trim(),
            RecordedByUserId = user?.Id,
            RecordedByName = user?.DisplayName ?? User.Identity?.Name ?? "Администратор"
        });
        await _db.SaveChangesAsync();
        TempData["Toast"] = $"Плащането за {profile.Website.Name} е отбелязано.";
        return RedirectToAction(nameof(Index));
    }

    private static PaymentSiteRowViewModel BuildRow(ManagedSiteProfile profile)
    {
        if (!profile.PaidThroughDate.HasValue)
            return new PaymentSiteRowViewModel { Profile = profile, Status = "unknown", StatusLabel = "За проверка" };

        var days = (profile.PaidThroughDate.Value.Date - DateTime.Today).Days;
        if (days < 0) return new PaymentSiteRowViewModel { Profile = profile, Status = "overdue", StatusLabel = $"Просрочено с {Math.Abs(days)} дни", DaysUntilDue = days };
        if (days <= 30) return new PaymentSiteRowViewModel { Profile = profile, Status = "due-soon", StatusLabel = days == 0 ? "Изтича днес" : $"До {days} дни", DaysUntilDue = days };
        return new PaymentSiteRowViewModel { Profile = profile, Status = "paid", StatusLabel = "Платено", DaysUntilDue = days };
    }
}
