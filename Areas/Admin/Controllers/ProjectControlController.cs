using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SiteFlow.Data;
using SiteFlow.Models;
using SiteFlow.Services;
using SiteFlow.ViewModels;

namespace SiteFlow.Areas.Admin.Controllers;

[Area("Admin"), Authorize(Policy = TeamPolicies.Operations)]
public class ProjectControlController : Controller
{
    private const string FeedbackForm = "Одобрение на проект";
    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly ICmsOperationsService _cmsOperations;

    public ProjectControlController(ApplicationDbContext db, UserManager<ApplicationUser> userManager, ICmsOperationsService cmsOperations)
    {
        _db = db;
        _userManager = userManager;
        _cmsOperations = cmsOperations;
    }

    public async Task<IActionResult> Index(int? websiteId)
    {
        var websites = await _db.Websites.Include(x => x.ClientAccount).Include(x => x.ManagedProfile).Where(x => !x.IsArchived && !x.IsDeleted).OrderBy(x => x.ClientAccount.CompanyName).ToListAsync();
        var website = websiteId.HasValue ? websites.FirstOrDefault(x => x.Id == websiteId.Value) : websites.FirstOrDefault();
        if (website is null) return View(new ProjectControlViewModel { Websites = websites });

        var pages = await _db.CmsPages.Where(x => x.WebsiteId == website.Id).ToListAsync();
        var media = await _db.MediaAssets.Where(x => x.WebsiteId == website.Id && x.Folder != MediaAsset.InternalDocumentsFolder).ToListAsync();
        var plan = await _db.WebsiteMigrationPlans.FirstOrDefaultAsync(x => x.WebsiteId == website.Id);
        var checklist = await _db.LaunchChecklistItems.Where(x => x.WebsiteId == website.Id).ToListAsync();
        var request = await _db.WebsiteRequests.Include(x => x.AssignedToUser).Where(x => x.WebsiteId == website.Id && !x.IsArchived && !x.IsDeleted).OrderByDescending(x => x.CreatedAtUtc).FirstOrDefaultAsync();
        var tasks = await _db.TeamOrders.Include(x => x.AssignedToUser).Where(x => x.ClientAccountId == website.ClientAccountId && !x.IsArchived && !x.IsDeleted).ToListAsync();
        var incidents = await _db.MonitoringIncidents.Include(x => x.AssignedToUser).Where(x => x.WebsiteId == website.Id && x.Status != IncidentStatus.Resolved && x.Status != IncidentStatus.Ignored).ToListAsync();
        var handoffs = await _db.TeamHandoffs.Include(x => x.FromUser).Include(x => x.ToUser).Where(x => (x.WebsiteId == website.Id || x.ClientAccountId == website.ClientAccountId) && x.Status != HandoffStatus.Completed).ToListAsync();
        var feedback = await _db.FormSubmissions.Where(x => x.WebsiteId == website.Id && x.FormName == FeedbackForm).OrderByDescending(x => x.CreatedAtUtc).ToListAsync();
        var checks = BuildChecks(website, pages, media, plan, checklist, incidents);
        var staff = (await _userManager.GetUsersInRoleAsync("Staff")).Where(x => x.IsActive).OrderBy(x => x.DisplayName).ToList();
        var audit = await _db.CmsAuditEntries.Where(x => x.WebsiteId == website.Id).OrderByDescending(x => x.CreatedAtUtc).Take(40).ToListAsync();
        var latestRehearsal = audit.FirstOrDefault(x => x.Action == "Репетиция преди пускане");

        return View(new ProjectControlViewModel
        {
            Website = website,
            Request = request,
            Websites = websites,
            Staff = staff,
            Checks = checks,
            Score = Score(checks),
            ClientFeedback = feedback,
            ActiveCoverages = handoffs.Where(x => x.Title.StartsWith("Заместване:", StringComparison.OrdinalIgnoreCase)).ToList(),
            Blockers = BuildBlockers(checks, tasks, incidents, handoffs, feedback),
            Protocol = BuildProtocol(audit, tasks, incidents, handoffs, feedback),
            LastRehearsalAtUtc = latestRehearsal?.CreatedAtUtc,
            CanRunRehearsal = User.IsInRole("Admin") || User.IsInRole(TeamRoles.SuperAdmin) || User.IsInRole(TeamRoles.SysAdmin) || User.IsInRole(TeamRoles.WebDesigner) || User.IsInRole(TeamRoles.QA),
            CanManageCoverage = User.IsInRole("Admin") || User.IsInRole(TeamRoles.SuperAdmin),
            PreviewUrl = $"/site/{website.ClientAccount.Slug}",
            SourceUrl = plan?.SourceUrl ?? string.Empty
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RunRehearsal(int websiteId)
    {
        if (!(User.IsInRole("Admin") || User.IsInRole(TeamRoles.SuperAdmin) || User.IsInRole(TeamRoles.SysAdmin) || User.IsInRole(TeamRoles.WebDesigner) || User.IsInRole(TeamRoles.QA))) return Forbid();
        var website = await _db.Websites.Include(x => x.ClientAccount).FirstOrDefaultAsync(x => x.Id == websiteId && !x.IsArchived && !x.IsDeleted);
        if (website is null) return NotFound();
        var pages = await _db.CmsPages.Where(x => x.WebsiteId == website.Id).ToListAsync();
        var media = await _db.MediaAssets.Where(x => x.WebsiteId == website.Id && x.Folder != MediaAsset.InternalDocumentsFolder).ToListAsync();
        var plan = await _db.WebsiteMigrationPlans.FirstOrDefaultAsync(x => x.WebsiteId == website.Id);
        var checklist = await _db.LaunchChecklistItems.Where(x => x.WebsiteId == website.Id).ToListAsync();
        var incidents = await _db.MonitoringIncidents.Where(x => x.WebsiteId == website.Id && x.Status != IncidentStatus.Resolved && x.Status != IncidentStatus.Ignored).ToListAsync();
        var checks = BuildChecks(website, pages, media, plan, checklist, incidents);
        var score = Score(checks);
        var userId = _userManager.GetUserId(User);

        await _cmsOperations.CreateBackupAsync(website.Id, "Автоматична точка преди репетиция за пускане", userId);
        foreach (var failed in checks.Where(x => !x.Passed))
        {
            var marker = $"REHEARSAL-{website.Id}:{failed.Key}";
            if (await _db.TeamOrders.AnyAsync(x => x.ClientAccountId == website.ClientAccountId && x.Notes.Contains(marker) && x.Status != WorkStatus.Done)) continue;
            var assignee = await FindRoleOwnerAsync(failed.Team);
            if (assignee is null) continue;
            _db.TeamOrders.Add(new TeamOrder
            {
                Title = $"Репетиция: {failed.Label}",
                ClientAccountId = website.ClientAccountId,
                AssignedToUserId = assignee.Id,
                Priority = failed.IsCritical ? WorkPriority.Critical : WorkPriority.High,
                Status = WorkStatus.Queued,
                DueAtUtc = DateTime.UtcNow.AddHours(failed.IsCritical ? 4 : 12),
                Notes = $"{marker} · {failed.Detail}"
            });
        }
        await _cmsOperations.LogAsync(website.Id, userId, "Репетиция преди пускане", "Контрол", website.Name, $"Резултат {score}%. Неуспешни проверки: {checks.Count(x => !x.Passed)}.");
        await _db.SaveChangesAsync();
        TempData["Toast"] = $"Репетицията завърши с {score}%. Създадени са задачи за нерешените проверки.";
        return RedirectToAction(nameof(Index), new { websiteId });
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = TeamPolicies.ManageTeam)]
    public async Task<IActionResult> StartCoverage(int websiteId, string fromUserId, string toUserId, DateTime until, string? notes)
    {
        if (fromUserId == toUserId) { TempData["Toast"] = "Изберете различен заместващ колега."; return RedirectToAction(nameof(Index), new { websiteId }); }
        var from = await _db.Users.FirstOrDefaultAsync(x => x.Id == fromUserId && x.IsActive);
        var to = await _db.Users.FirstOrDefaultAsync(x => x.Id == toUserId && x.IsActive);
        var website = await _db.Websites.Include(x => x.ClientAccount).FirstOrDefaultAsync(x => x.Id == websiteId);
        if (from is null || to is null || website is null) return NotFound();

        var handoff = new TeamHandoff
        {
            WebsiteId = website.Id, ClientAccountId = website.ClientAccountId,
            FromUserId = from.Id, ToUserId = to.Id,
            FromRole = from.JobTitle, ToRole = to.JobTitle,
            Title = $"Заместване: {from.DisplayName}",
            Instructions = string.IsNullOrWhiteSpace(notes) ? $"Временно покритие до {until:dd.MM.yyyy}." : notes.Trim(),
            Priority = WorkPriority.High, Status = HandoffStatus.Accepted,
            DueAtUtc = DateTime.SpecifyKind(until.Date.AddDays(1).AddTicks(-1), DateTimeKind.Local).ToUniversalTime(),
            AcceptedAtUtc = DateTime.UtcNow
        };
        _db.TeamHandoffs.Add(handoff);
        await _db.SaveChangesAsync();
        var tasks = await _db.TeamOrders.Where(x => x.AssignedToUserId == from.Id && x.Status != WorkStatus.Done).ToListAsync();
        foreach (var task in tasks)
        {
            task.AssignedToUserId = to.Id;
            task.Notes = $"COVERAGE-{handoff.Id};ORIGINAL-{from.Id} · {task.Notes}";
        }
        await _cmsOperations.LogAsync(website.Id, _userManager.GetUserId(User), "Активирано заместване", "Екип", from.DisplayName, $"{to.DisplayName} поема {tasks.Count} задачи до {until:dd.MM.yyyy}.");
        await _db.SaveChangesAsync();
        TempData["Toast"] = $"{to.DisplayName} поема текущата работа на {from.DisplayName}.";
        return RedirectToAction(nameof(Index), new { websiteId });
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = TeamPolicies.ManageTeam)]
    public async Task<IActionResult> EndCoverage(int id)
    {
        var handoff = await _db.TeamHandoffs.Include(x => x.FromUser).Include(x => x.ToUser).FirstOrDefaultAsync(x => x.Id == id && x.Title.StartsWith("Заместване:"));
        if (handoff is null) return NotFound();
        var marker = $"COVERAGE-{handoff.Id};ORIGINAL-{handoff.FromUserId}";
        var tasks = await _db.TeamOrders.Where(x => x.Notes.Contains(marker) && x.Status != WorkStatus.Done).ToListAsync();
        foreach (var task in tasks)
        {
            task.AssignedToUserId = handoff.FromUserId;
            task.Notes = task.Notes.Replace($"{marker} · ", string.Empty, StringComparison.Ordinal);
        }
        handoff.Status = HandoffStatus.Completed;
        handoff.CompletedAtUtc = DateTime.UtcNow;
        handoff.ResponseNote = $"Заместването е приключено. Върнати задачи: {tasks.Count}.";
        if (handoff.WebsiteId.HasValue) await _cmsOperations.LogAsync(handoff.WebsiteId.Value, _userManager.GetUserId(User), "Приключено заместване", "Екип", handoff.FromUser.DisplayName, $"Върнати {tasks.Count} активни задачи от {handoff.ToUser.DisplayName}.");
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Заместването приключи и активните задачи са върнати.";
        return RedirectToAction(nameof(Index), new { websiteId = handoff.WebsiteId });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ResolveFeedback(int id)
    {
        var item = await _db.FormSubmissions.FirstOrDefaultAsync(x => x.Id == id && x.FormName == FeedbackForm);
        if (item is null) return NotFound();
        item.Status = "Resolved";
        item.HandledAtUtc = DateTime.UtcNow;
        await _cmsOperations.LogAsync(item.WebsiteId, _userManager.GetUserId(User), "Приключена клиентска бележка", "Одобрение", item.SubmitterName, FeedbackMessage(item));
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Клиентската бележка е отбелязана като приключена.";
        return RedirectToAction(nameof(Index), new { websiteId = item.WebsiteId });
    }

    private static List<RehearsalCheckViewModel> BuildChecks(Website website, IReadOnlyCollection<CmsPage> pages, IReadOnlyCollection<MediaAsset> media, WebsiteMigrationPlan? plan, IReadOnlyCollection<LaunchChecklistItem> checklist, IReadOnlyCollection<MonitoringIncident> incidents)
    {
        var required = checklist.Where(x => x.IsRequired).ToList();
        return new()
        {
            Check("pages", "Структура и съдържание", pages.Count > 0 && pages.All(x => !string.IsNullOrWhiteSpace(x.BodyHtml)), $"{pages.Count} страници; {pages.Count(x => string.IsNullOrWhiteSpace(x.BodyHtml))} без съдържание", TeamRoles.WebDesigner, true),
            Check("drafts", "Публикуване на страниците", pages.Count > 0 && pages.All(x => x.Status == ContentStatus.Published), $"{pages.Count(x => x.Status != ContentStatus.Published)} страници още не са публикувани", TeamRoles.WebDesigner, true),
            Check("seo", "SEO заглавия и описания", pages.Count > 0 && pages.All(x => !string.IsNullOrWhiteSpace(x.MetaTitle) && !string.IsNullOrWhiteSpace(x.MetaDescription)), $"{pages.Count(x => string.IsNullOrWhiteSpace(x.MetaTitle) || string.IsNullOrWhiteSpace(x.MetaDescription))} SEO пропуска", TeamRoles.WebDesigner, false),
            Check("media", "Достъпност на изображенията", media.Where(x => x.ContentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase)).All(x => !string.IsNullOrWhiteSpace(x.AltText)), $"{media.Count(x => x.ContentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase) && string.IsNullOrWhiteSpace(x.AltText))} изображения без ALT", TeamRoles.WebDesigner, false),
            Check("menu", "Меню и адреси", pages.Select(x => x.Slug).Distinct(StringComparer.OrdinalIgnoreCase).Count() == pages.Count && pages.Any(x => x.ShowInMenu), "Уникални URL адреси и видимо главно меню", TeamRoles.QA, true),
            Check("migration", "Миграция и пренасочвания", plan is not null && (plan.Platform == "Нов сайт" || plan.LastImportAtUtc.HasValue), plan is null ? "Няма миграционен план" : plan.LastImportAtUtc.HasValue ? $"Последен импорт {plan.LastImportAtUtc.Value.ToLocalTime():dd.MM, HH:mm}" : "Импортът не е изпълнен", TeamRoles.SysAdmin, true),
            Check("domain", "Официален домейн и SSL", plan is not null && !string.IsNullOrWhiteSpace(plan.ProductionDomain), string.IsNullOrWhiteSpace(plan?.ProductionDomain) ? "Официалният домейн още не е зададен" : plan.ProductionDomain, TeamRoles.SysAdmin, true),
            Check("qa", "Launch checklist", required.Count > 0 && required.All(x => x.IsComplete), $"{required.Count(x => x.IsComplete)}/{required.Count} задължителни проверки", TeamRoles.QA, true),
            Check("monitoring", "AI мониторинг", website.IsMonitoringEnabled, website.IsMonitoringEnabled ? "Мониторингът е включен" : "Мониторингът е изключен", TeamRoles.SysAdmin, true),
            Check("health", "Критични системни сигнали", !incidents.Any(x => x.Severity == IncidentSeverity.Critical), $"{incidents.Count(x => x.Severity == IncidentSeverity.Critical)} критични сигнала", TeamRoles.SysAdmin, true)
        };
    }

    private static RehearsalCheckViewModel Check(string key, string label, bool passed, string detail, string team, bool critical) => new() { Key = key, Label = label, Passed = passed, Detail = detail, Team = team, IsCritical = critical };
    private static int Score(IReadOnlyCollection<RehearsalCheckViewModel> checks) => checks.Count == 0 ? 0 : (int)Math.Round(checks.Count(x => x.Passed) * 100d / checks.Count);

    private static List<ProjectBlockerViewModel> BuildBlockers(IEnumerable<RehearsalCheckViewModel> checks, IEnumerable<TeamOrder> tasks, IEnumerable<MonitoringIncident> incidents, IEnumerable<TeamHandoff> handoffs, IEnumerable<FormSubmission> feedback)
    {
        var result = checks.Where(x => !x.Passed).Select(x => new ProjectBlockerViewModel { Level = x.IsCritical ? "critical" : "warning", Title = x.Label, Reason = x.Detail, Owner = TeamRoles.Label(x.Team), Action = "Поправете проверката и стартирайте нова репетиция" }).ToList();
        result.AddRange(tasks.Where(x => x.Status == WorkStatus.Blocked).Select(x => new ProjectBlockerViewModel { Level = "critical", Title = x.Title, Reason = "Задачата е отбелязана като блокирана", Owner = x.AssignedToUser.DisplayName, Action = "Уточнете липсващата информация" }));
        result.AddRange(incidents.Where(x => x.Severity == IncidentSeverity.Critical).Select(x => new ProjectBlockerViewModel { Level = "critical", Title = x.Title, Reason = x.AiDiagnosis, Owner = x.AssignedToUser?.DisplayName ?? "Системен администратор", Action = "Отворете системната диагностика" }));
        result.AddRange(handoffs.Where(x => x.DueAtUtc < DateTime.UtcNow).Select(x => new ProjectBlockerViewModel { Level = "warning", Title = x.Title, Reason = "Предаването е просрочено", Owner = x.ToUser.DisplayName, Action = "Приемете, върнете или приключете работата" }));
        result.AddRange(feedback.Where(x => x.Status != "Resolved" && x.Status != "Approved").Select(x => new ProjectBlockerViewModel { Level = "info", Title = "Клиентска корекция", Reason = FeedbackMessage(x), Owner = "Уеб дизайнер", Action = "Прегледайте бележката и отбележете изпълнението" }));
        return result.OrderBy(x => x.Level == "critical" ? 0 : x.Level == "warning" ? 1 : 2).Take(12).ToList();
    }

    private static List<ProjectProtocolItemViewModel> BuildProtocol(IEnumerable<CmsAuditEntry> audit, IEnumerable<TeamOrder> tasks, IEnumerable<MonitoringIncident> incidents, IEnumerable<TeamHandoff> handoffs, IEnumerable<FormSubmission> feedback)
    {
        var result = audit.Select(x => new ProjectProtocolItemViewModel { Kind = x.EntityType, Title = x.Action, Detail = $"{x.EntityName} · {x.Details}", Actor = x.UserDisplayName, OccurredAtUtc = x.CreatedAtUtc }).ToList();
        result.AddRange(tasks.Select(x => new ProjectProtocolItemViewModel { Kind = "Задача", Title = x.Title, Detail = DisplayLabels.WorkStatusLabel(x.Status), Actor = x.AssignedToUser.DisplayName, OccurredAtUtc = x.CreatedAtUtc }));
        result.AddRange(incidents.Select(x => new ProjectProtocolItemViewModel { Kind = "AI мониторинг", Title = x.Title, Detail = x.AiDiagnosis, Actor = x.AssignedToUser?.DisplayName ?? "Система", OccurredAtUtc = x.DetectedAtUtc }));
        result.AddRange(handoffs.Select(x => new ProjectProtocolItemViewModel { Kind = "Предаване", Title = x.Title, Detail = $"{x.FromUser.DisplayName} → {x.ToUser.DisplayName}", Actor = x.FromUser.DisplayName, OccurredAtUtc = x.CreatedAtUtc }));
        result.AddRange(feedback.Select(x => new ProjectProtocolItemViewModel { Kind = "Клиент", Title = x.Status == "Approved" ? "Финално одобрение" : "Клиентска бележка", Detail = FeedbackMessage(x), Actor = x.SubmitterName, OccurredAtUtc = x.CreatedAtUtc }));
        return result.OrderByDescending(x => x.OccurredAtUtc).Take(30).ToList();
    }

    private async Task<ApplicationUser?> FindRoleOwnerAsync(string role) => await (from user in _db.Users join userRole in _db.UserRoles on user.Id equals userRole.UserId join identityRole in _db.Roles on userRole.RoleId equals identityRole.Id where user.IsActive && identityRole.Name == role orderby user.DisplayName select user).FirstOrDefaultAsync();

    public static string FeedbackMessage(FormSubmission item)
    {
        try
        {
            using var json = JsonDocument.Parse(item.PayloadJson);
            return json.RootElement.TryGetProperty("message", out var message) ? message.GetString() ?? "Без текст" : "Без текст";
        }
        catch (JsonException) { return "Бележката не може да бъде прочетена."; }
    }
}
