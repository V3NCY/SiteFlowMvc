using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SiteFlow.Data;
using SiteFlow.Models;
using SiteFlow.Services;
using SiteFlow.ViewModels;
using System.Security.Claims;

namespace SiteFlow.Areas.Client.Controllers;

[Area("Client"), Authorize(Roles = "Client")]
public class DashboardController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly ICurrentClientService _currentClient;
    public DashboardController(ApplicationDbContext db, ICurrentClientService currentClient) { _db = db; _currentClient = currentClient; }

    public async Task<IActionResult> Index()
    {
        var client = await _currentClient.GetCurrentClientAsync();
        var website = await _currentClient.GetPrimaryWebsiteAsync();
        if (client is null || website is null) return View("NoWebsite");

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var user = await _db.Users.AsNoTracking().FirstOrDefaultAsync(x => x.Id == userId);
        var membershipRole = await _db.ClientMemberships.AsNoTracking().Where(x => x.ClientAccountId == client.Id && x.UserId == userId).Select(x => x.ClientRole).FirstOrDefaultAsync();
        var contentCounts = await _db.PortalContentItems.Where(x => x.WebsiteId == website.Id && x.Status != ContentStatus.Archived)
            .GroupBy(x => x.Type).Select(x => new { x.Key, Count = x.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count);

        return View(new ClientDashboardViewModel
        {
            Client = client,
            Website = website,
            PublishedPages = await _db.CmsPages.CountAsync(x => x.WebsiteId == website.Id && x.Status == ContentStatus.Published),
            DraftPages = await _db.CmsPages.CountAsync(x => x.WebsiteId == website.Id && x.Status == ContentStatus.Draft),
            MediaCount = await _db.MediaAssets.CountAsync(x => x.WebsiteId == website.Id && x.Folder != MediaAsset.InternalDocumentsFolder),
            FormSubmissions = await _db.FormSubmissions.CountAsync(x => x.WebsiteId == website.Id && !x.IsSpam),
            UnprocessedSubmissions = await _db.FormSubmissions.CountAsync(x => x.WebsiteId == website.Id && !x.IsSpam && x.Status != "Done" && x.Status != "Resolved"),
            NewsCount = contentCounts.GetValueOrDefault("News"),
            EventCount = contentCounts.GetValueOrDefault("Event"),
            DocumentCount = contentCounts.GetValueOrDefault("Document"),
            StructuredDrafts = await _db.PortalContentItems.CountAsync(x => x.WebsiteId == website.Id && x.Status == ContentStatus.Draft),
            CurrentUserName = user?.DisplayName ?? User.Identity?.Name ?? "Потребител",
            CurrentRole = ClientRoles.Label(membershipRole ?? ClientRoles.Editor),
            RecentPages = await _db.CmsPages.Where(x => x.WebsiteId == website.Id).OrderByDescending(x => x.UpdatedAtUtc).Take(5).ToListAsync(),
            RecentSubmissions = await _db.FormSubmissions.Where(x => x.WebsiteId == website.Id && !x.IsSpam).OrderByDescending(x => x.CreatedAtUtc).Take(5).ToListAsync(),
            RecentContent = await _db.PortalContentItems.Where(x => x.WebsiteId == website.Id && x.Status != ContentStatus.Archived).OrderByDescending(x => x.UpdatedAtUtc).Take(5).ToListAsync(),
            RecentActivity = await _db.CmsAuditEntries.Where(x => x.WebsiteId == website.Id).OrderByDescending(x => x.CreatedAtUtc).Take(6).ToListAsync()
        });
    }
}
