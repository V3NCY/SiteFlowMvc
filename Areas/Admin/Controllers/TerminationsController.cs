using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SiteFlow.Data;
using SiteFlow.Models;
using SiteFlow.Services;
using SiteFlow.ViewModels;

namespace SiteFlow.Areas.Admin.Controllers;

/// <summary>Board for contract termination notices: Received → Retention → Handover → Completed.</summary>
[Area("Admin"), Authorize(Roles = "Admin,Staff")]
public class TerminationsController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IContractTerminationService _terminations;

    public TerminationsController(ApplicationDbContext db, UserManager<ApplicationUser> userManager, IContractTerminationService terminations)
    {
        _db = db;
        _userManager = userManager;
        _terminations = terminations;
    }

    public async Task<IActionResult> Index(bool showWithdrawn = false)
    {
        var recentCutoff = DateTime.UtcNow.AddDays(-90);
        var items = await _db.ContractTerminations.AsNoTracking()
            .Include(x => x.ClientAccount)
            .Include(x => x.Website)
            .Where(x => TerminationStages.Open.Contains(x.Stage)
                || (x.Stage == TerminationStages.Completed && x.CompletedAtUtc >= recentCutoff)
                || (showWithdrawn && x.Stage == TerminationStages.Withdrawn))
            .OrderBy(x => x.EffectiveDate)
            .ToListAsync();

        var clientIds = items.Select(x => x.ClientAccountId).Distinct().ToList();
        var monthly = await _db.ClientServiceSubscriptions.AsNoTracking()
            .Where(x => clientIds.Contains(x.ClientAccountId) && (x.Status == SubscriptionStatuses.Active || x.Status == SubscriptionStatuses.Cancelling))
            .Select(x => new { x.ClientAccountId, x.Price, x.BillingPeriod }).ToListAsync();
        var profiles = await _db.ManagedSiteProfiles.AsNoTracking()
            .Where(x => items.Select(i => i.WebsiteId).Contains(x.WebsiteId))
            .Select(x => new { x.WebsiteId, x.MonthlyFeeText }).ToListAsync();

        var open = items.Where(x => x.IsOpen).ToList();
        return View(new TerminationsBoardViewModel
        {
            Items = items,
            ShowWithdrawn = showWithdrawn,
            OpenCount = open.Count,
            DueIn14 = open.Count(x => x.DaysLeft <= 14),
            Overdue = open.Count(x => x.DaysLeft < 0),
            WithdrawnLast90 = await _db.ContractTerminations.CountAsync(x => x.Stage == TerminationStages.Withdrawn && x.WithdrawnAtUtc >= recentCutoff),
            MonthlyAtRisk = monthly.Where(x => open.Any(o => o.ClientAccountId == x.ClientAccountId))
                .Sum(x => x.BillingPeriod == BillingPeriods.Yearly ? x.Price / 12m : x.BillingPeriod == BillingPeriods.Monthly ? x.Price : 0m),
            FeeText = profiles.Where(x => !string.IsNullOrWhiteSpace(x.MonthlyFeeText)).GroupBy(x => x.WebsiteId).ToDictionary(x => x.Key, x => x.First().MonthlyFeeText)
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Register(int websiteId, DateTime? receivedOn, DateTime? effectiveDate, string? reason, string? reasonDetails, string? endAction, string? notes, string? initialStage, IFormFile? letter)
    {
        var received = receivedOn ?? DateTime.Today;
        var result = await _terminations.RegisterAsync(websiteId, received, effectiveDate ?? received.AddDays(30), reason ?? TerminationReasons.Other,
            reasonDetails ?? string.Empty, endAction ?? TerminationEndActions.Archive, notes ?? string.Empty, _userManager.GetUserId(User), await UserNameAsync(),
            initialStage ?? TerminationStages.Received);
        if (result.Ok && letter is { Length: > 0 }) await SaveLetterAsync(websiteId, letter);
        TempData["Toast"] = result.Message;
        return Redirect(Url.Action("Dossier", "Websites", new { id = websiteId }) + "#termination");
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Update(int id, DateTime effectiveDate, string reason, string? reasonDetails, string endAction, string? notes, string? returnUrl)
        => Done(await _terminations.UpdateAsync(id, effectiveDate, reason, reasonDetails ?? string.Empty, endAction, notes ?? string.Empty, _userManager.GetUserId(User), await UserNameAsync()), returnUrl);

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Move(int id, string stage, string? returnUrl)
        => Done(await _terminations.MoveAsync(id, stage, _userManager.GetUserId(User), await UserNameAsync()), returnUrl);

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Withdraw(int id, string? note, string? returnUrl)
        => Done(await _terminations.WithdrawAsync(id, note ?? string.Empty, _userManager.GetUserId(User), await UserNameAsync()), returnUrl);

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "Admin")]
    public async Task<IActionResult> Complete(int id, string? returnUrl)
    {
        var result = await _terminations.CompleteAsync(id, _userManager.GetUserId(User), await UserNameAsync());
        // The dossier of an archived site is no longer reachable, so go back to the board.
        return Done(result, result.Ok ? null : returnUrl);
    }

    private async Task SaveLetterAsync(int websiteId, IFormFile letter)
    {
        const long maxBytes = 20 * 1024 * 1024;
        var extension = Path.GetExtension(letter.FileName).ToLowerInvariant();
        if (letter.Length > maxBytes || extension is not (".pdf" or ".jpg" or ".jpeg" or ".png" or ".doc" or ".docx")) return;

        var environment = HttpContext.RequestServices.GetRequiredService<IWebHostEnvironment>();
        var folder = Path.Combine(environment.ContentRootPath, "App_Data", "dossiers", websiteId.ToString());
        Directory.CreateDirectory(folder);
        var storedName = $"{Guid.NewGuid():N}{extension}";
        await using (var stream = System.IO.File.Create(Path.Combine(folder, storedName)))
            await letter.CopyToAsync(stream);

        _db.MediaAssets.Add(new MediaAsset
        {
            WebsiteId = websiteId,
            FileName = "Предизвестие - " + Path.GetFileName(letter.FileName),
            Url = $"internal/{websiteId}/{storedName}",
            ContentType = string.IsNullOrWhiteSpace(letter.ContentType) ? "application/octet-stream" : letter.ContentType,
            SizeBytes = letter.Length,
            Folder = MediaAsset.InternalDocumentsFolder,
            UploadedAtUtc = DateTime.UtcNow
        });
        await _db.SaveChangesAsync();
    }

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
