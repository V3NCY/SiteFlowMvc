using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SiteFlow.Data;
using SiteFlow.Models;
using SiteFlow.ViewModels;

namespace SiteFlow.Areas.Admin.Controllers;

[Area("Admin"), Authorize(Policy = TeamPolicies.Operations)]
public class SearchController : Controller
{
    private static readonly string[] Scopes = { "all", "requests", "sites", "tasks", "team", "incidents" };
    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;

    public SearchController(ApplicationDbContext db, UserManager<ApplicationUser> userManager)
    {
        _db = db;
        _userManager = userManager;
    }

    public async Task<IActionResult> Index(string? q, string scope = "all")
    {
        q = (q ?? string.Empty).Trim();
        scope = Scopes.Contains(scope) ? scope : "all";
        var model = new AdminSearchViewModel { Query = q, Scope = scope };
        var userId = _userManager.GetUserId(User) ?? string.Empty;
        model.SavedSearches = await _db.SavedAdminSearches.Where(x => x.UserId == userId).OrderBy(x => x.Name).ToListAsync();
        if (q.Length < 2) return View(model);

        var term = $"%{q}%";
        if (scope is "all" or "requests")
        {
            var rows = await _db.WebsiteRequests.Include(x => x.AssignedToUser)
                .Where(x => !x.IsArchived && !x.IsDeleted &&
                    (EF.Functions.Like(x.CompanyName, term) || EF.Functions.Like(x.ContactName, term) ||
                     EF.Functions.Like(x.Email, term) || EF.Functions.Like(x.Phone, term) ||
                     EF.Functions.Like(x.DomainName, term) || EF.Functions.Like(x.NeispuoCode, term) ||
                     EF.Functions.Like(x.Notes, term)))
                .OrderByDescending(x => x.CreatedAtUtc).Take(15).ToListAsync();
            model.Results.AddRange(rows.Select(x => new AdminSearchResult
            {
                Type = "requests", TypeLabel = "Заявка", Title = $"REQ-{x.Id:0000} · {x.CompanyName}",
                Subtitle = $"{x.ContactName} · {x.Phone} · {x.DomainName}", Status = DisplayLabels.RequestStatusLabel(x.Status),
                Url = Url.Action("Details", "Requests", new { area = "Admin", id = x.Id }) ?? "#", Accent = "blue"
            }));
        }

        if (scope is "all" or "sites")
        {
            var rows = await _db.Websites.Include(x => x.ClientAccount)
                .Where(x => !x.IsArchived && !x.IsDeleted &&
                    (EF.Functions.Like(x.Name, term) || EF.Functions.Like(x.Domain, term) || EF.Functions.Like(x.ClientAccount.CompanyName, term)))
                .OrderBy(x => x.Name).Take(15).ToListAsync();
            model.Results.AddRange(rows.Select(x => new AdminSearchResult
            {
                Type = "sites", TypeLabel = "Сайт", Title = x.Name, Subtitle = $"{x.Domain} · {x.ClientAccount.CompanyName}",
                Status = DisplayLabels.WebsiteStatusLabel(x.Status), Url = Url.Action("Dossier", "Websites", new { area = "Admin", id = x.Id }) ?? "#", Accent = "green"
            }));
        }

        if (scope is "all" or "tasks")
        {
            var rows = await _db.TeamOrders.Include(x => x.ClientAccount).Include(x => x.AssignedToUser)
                .Where(x => EF.Functions.Like(x.Title, term) || EF.Functions.Like(x.Notes, term) ||
                    (x.ClientAccount != null && EF.Functions.Like(x.ClientAccount.CompanyName, term)) || EF.Functions.Like(x.AssignedToUser.DisplayName, term))
                .OrderBy(x => x.Status).ThenBy(x => x.DueAtUtc).Take(15).ToListAsync();
            model.Results.AddRange(rows.Select(x => new AdminSearchResult
            {
                Type = "tasks", TypeLabel = "Задача", Title = x.Title,
                Subtitle = $"{x.AssignedToUser.DisplayName} · {x.ClientAccount?.CompanyName ?? "Вътрешна"}",
                Status = DisplayLabels.WorkStatusLabel(x.Status), Url = Url.Action("Index", "Handoffs", new { area = "Admin" }) ?? "#", Accent = "orange"
            }));
        }

        if (scope is "all" or "team")
        {
            var rows = await _db.Users.Where(x => x.IsActive &&
                    (EF.Functions.Like(x.DisplayName, term) || EF.Functions.Like(x.Email!, term) ||
                     EF.Functions.Like(x.Department, term) || EF.Functions.Like(x.JobTitle, term)))
                .OrderBy(x => x.DisplayName).Take(15).ToListAsync();
            model.Results.AddRange(rows.Select(x => new AdminSearchResult
            {
                Type = "team", TypeLabel = "Екип", Title = x.DisplayName, Subtitle = $"{x.JobTitle} · {x.Email}",
                Status = x.Department, Url = Url.Action("Index", "Team", new { area = "Admin" }) ?? "#", Accent = "purple"
            }));
        }

        if (scope is "all" or "incidents")
        {
            var rows = await _db.MonitoringIncidents.Include(x => x.Website).Include(x => x.AssignedToUser)
                .Where(x => EF.Functions.Like(x.Title, term) || EF.Functions.Like(x.Description, term) ||
                    EF.Functions.Like(x.Category, term) || EF.Functions.Like(x.Website.Name, term) || EF.Functions.Like(x.Website.Domain, term))
                .OrderByDescending(x => x.DetectedAtUtc).Take(15).ToListAsync();
            model.Results.AddRange(rows.Select(x => new AdminSearchResult
            {
                Type = "incidents", TypeLabel = "AI сигнал", Title = x.Title,
                Subtitle = $"{x.Website.Name} · {x.Category}", Status = x.Status == IncidentStatus.Resolved ? "Решен" : "Активен",
                Url = Url.Action("Index", "System", new { area = "Admin" }) ?? "#", Accent = x.Severity == IncidentSeverity.Critical ? "red" : "orange"
            }));
        }

        return View(model);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(string name, string query, string scope = "all")
    {
        var userId = _userManager.GetUserId(User);
        name = (name ?? string.Empty).Trim();
        query = (query ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(userId) || name.Length < 2 || query.Length < 2)
        {
            TempData["Toast"] = "Въведете име и поне два символа за търсене.";
            return RedirectToAction(nameof(Index), new { q = query, scope });
        }
        scope = Scopes.Contains(scope) ? scope : "all";
        var existing = await _db.SavedAdminSearches.FirstOrDefaultAsync(x => x.UserId == userId && x.Name == name);
        if (existing is null) _db.SavedAdminSearches.Add(new SavedAdminSearch { UserId = userId, Name = name, Query = query, Scope = scope });
        else { existing.Query = query; existing.Scope = scope; }
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Търсенето е запазено само за вашия профил.";
        return RedirectToAction(nameof(Index), new { q = query, scope });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteSaved(int id)
    {
        var userId = _userManager.GetUserId(User);
        var item = await _db.SavedAdminSearches.FirstOrDefaultAsync(x => x.Id == id && x.UserId == userId);
        if (item is not null) { _db.SavedAdminSearches.Remove(item); await _db.SaveChangesAsync(); }
        return RedirectToAction(nameof(Index));
    }
}
