using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SiteFlow.Data;
using SiteFlow.Models;
using SiteFlow.ViewModels;

namespace SiteFlow.Areas.Admin.Controllers;

[Area("Admin"), Authorize(Policy = TeamPolicies.Operations)]
public class AiOperationsController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;

    public AiOperationsController(ApplicationDbContext db, UserManager<ApplicationUser> userManager)
    {
        _db = db;
        _userManager = userManager;
    }

    public async Task<IActionResult> Index(int? requestId)
    {
        var now = DateTime.UtcNow;
        var requests = await _db.WebsiteRequests
            .Include(x => x.AssignedToUser)
            .Include(x => x.WebsiteTemplate)
            .Where(x => !x.IsArchived && !x.IsDeleted && x.Status != RequestStatus.Denied)
            .OrderByDescending(x => x.CreatedAtUtc)
            .Take(80)
            .ToListAsync();
        var websites = await _db.Websites
            .Include(x => x.ClientAccount)
            .Where(x => !x.IsArchived && !x.IsDeleted)
            .ToListAsync();
        var tasks = await _db.TeamOrders
            .Include(x => x.AssignedToUser)
            .Include(x => x.ClientAccount)
            .Where(x => x.Status != WorkStatus.Done)
            .ToListAsync();
        var incidents = await _db.MonitoringIncidents
            .Include(x => x.Website).ThenInclude(x => x.ClientAccount)
            .Include(x => x.AssignedToUser)
            .Where(x => x.Status != IncidentStatus.Resolved && x.Status != IncidentStatus.Ignored && !x.Website.IsArchived)
            .ToListAsync();
        var handoffs = await _db.TeamHandoffs
            .Include(x => x.ToUser)
            .Where(x => x.Status != HandoffStatus.Completed)
            .ToListAsync();

        var staff = (await _userManager.GetUsersInRoleAsync("Staff")).Where(x => x.IsActive).ToList();
        var roleOwners = await BuildRoleOwnersAsync(staff);
        var selected = requests.FirstOrDefault(x => x.Id == requestId)
            ?? requests.FirstOrDefault(x => x.Status is not RequestStatus.Online)
            ?? requests.FirstOrDefault();

        var attention = BuildAttention(requests, tasks, incidents, handoffs, now);
        var projects = requests
            .OrderBy(x => x.Status == RequestStatus.Online)
            .ThenByDescending(x => x.CreatedAtUtc)
            .Take(10)
            .Select(x => BuildProjectRow(x, tasks, selected?.Id == x.Id, now))
            .ToList();

        var model = new AiOperationsViewModel
        {
            AttentionCount = attention.Count,
            InProgressCount = tasks.Count(x => x.Status == WorkStatus.InProgress),
            ReadyForQaCount = requests.Count(x => x.Status is RequestStatus.NeedsReview or RequestStatus.QA),
            ReadyToLaunchCount = websites.Count(x => x.Status == WebsiteStatus.ReadyToLaunch) + requests.Count(x => x.Status == RequestStatus.Online),
            CanManageDesign = User.IsInRole("Admin") || User.IsInRole(TeamRoles.SuperAdmin) || User.IsInRole(TeamRoles.WebDesigner) || User.IsInRole(TeamRoles.SysAdmin),
            CanManageInfrastructure = User.IsInRole("Admin") || User.IsInRole(TeamRoles.SuperAdmin) || User.IsInRole(TeamRoles.SysAdmin),
            AttentionItems = attention.OrderByDescending(x => x.Priority).Take(5).ToList(),
            Projects = projects
        };

        if (selected is not null)
        {
            var website = selected.WebsiteId.HasValue ? websites.FirstOrDefault(x => x.Id == selected.WebsiteId.Value) : null;
            model.Focus = await BuildFocusAsync(selected, website, roleOwners, tasks);
        }

        return View(model);
    }

    private List<AiAttentionItem> BuildAttention(
        IReadOnlyCollection<WebsiteRequest> requests,
        IReadOnlyCollection<TeamOrder> tasks,
        IReadOnlyCollection<MonitoringIncident> incidents,
        IReadOnlyCollection<TeamHandoff> handoffs,
        DateTime now)
    {
        var items = new List<AiAttentionItem>();
        items.AddRange(incidents.Where(x => x.Severity == IncidentSeverity.Critical).OrderByDescending(x => x.DetectedAtUtc).Take(2).Select(x => new AiAttentionItem
        {
            Level = "critical", Kind = "Системен сигнал", Priority = 100,
            Title = $"{x.Website.Domain} не отговаря",
            Detail = $"{x.Website.ClientAccount.CompanyName} · {CategoryLabel(x.Category)}",
            Owner = x.AssignedToUser?.DisplayName ?? "Системен администратор",
            Timing = AgeLabel(x.DetectedAtUtc, now),
            Url = Url.Action("Index", "System", new { area = "Admin" }) ?? "/Admin/System"
        }));
        items.AddRange(tasks.Where(x => x.Status == WorkStatus.Blocked).OrderBy(x => x.DueAtUtc).Take(2).Select(x => new AiAttentionItem
        {
            Level = "critical", Kind = "Блокирана задача", Priority = 95,
            Title = x.Title, Detail = x.ClientAccount?.CompanyName ?? "Вътрешна задача",
            Owner = x.AssignedToUser.DisplayName, Timing = DueLabel(x.DueAtUtc, now),
            Url = Url.Action("Index", "Team", new { area = "Admin" }) ?? "/Admin/Team"
        }));
        items.AddRange(handoffs.Where(x => x.DueAtUtc < now).OrderBy(x => x.DueAtUtc).Take(2).Select(x => new AiAttentionItem
        {
            Level = "warning", Kind = "Просрочено предаване", Priority = 85,
            Title = x.Title, Detail = "Работата чака приемане или завършване",
            Owner = x.ToUser.DisplayName, Timing = DueLabel(x.DueAtUtc, now),
            Url = Url.Action("Index", "Handoffs", new { area = "Admin" }) ?? "/Admin/Handoffs"
        }));
        items.AddRange(requests.Where(x => x.AssignedToUserId == null || x.Status is RequestStatus.Waiting or RequestStatus.NeedsAttention).OrderBy(x => x.CreatedAtUtc).Take(2).Select(x => new AiAttentionItem
        {
            Level = "warning", Kind = x.Status == RequestStatus.NeedsAttention ? "Нужен повторен контакт" : "Чака клиентски контакт", Priority = 75,
            Title = x.CompanyName, Detail = x.NeedsDomainHelp ? "Клиентът е поискал помощ за домейна" : "Заявката още няма потвърден бриф",
            Owner = x.AssignedToUser?.DisplayName ?? "Кол център",
            Timing = AgeLabel(x.CreatedAtUtc, now),
            Url = Url.Action("Details", "Requests", new { area = "Admin", id = x.Id }) ?? $"/Admin/Requests/Details/{x.Id}"
        }));
        items.AddRange(requests.Where(x => x.Status == RequestStatus.ForDesigner).OrderBy(x => x.CreatedAtUtc).Take(2).Select(x => new AiAttentionItem
        {
            Level = "info", Kind = "Готово за дизайнер", Priority = 60,
            Title = x.CompanyName, Detail = $"Избран шаблон: {x.WebsiteTemplate?.Name ?? "няма"}",
            Owner = x.AssignedToUser?.DisplayName ?? "Уеб дизайнер",
            Timing = AgeLabel(x.CreatedAtUtc, now), ActionLabel = "Стартирай",
            Url = Url.Action("Details", "Requests", new { area = "Admin", id = x.Id }) ?? $"/Admin/Requests/Details/{x.Id}"
        }));
        return items;
    }

    private async Task<AiProjectFocus> BuildFocusAsync(WebsiteRequest request, Website? website, IReadOnlyDictionary<string, string> roleOwners, IReadOnlyCollection<TeamOrder> tasks)
    {
        var websiteId = website?.Id;
        var pages = websiteId.HasValue ? await _db.CmsPages.Where(x => x.WebsiteId == websiteId.Value).ToListAsync() : new List<CmsPage>();
        var media = websiteId.HasValue ? await _db.MediaAssets.Where(x => x.WebsiteId == websiteId.Value && x.Folder != MediaAsset.InternalDocumentsFolder).ToListAsync() : new List<MediaAsset>();
        var documents = websiteId.HasValue ? await _db.PortalContentItems.CountAsync(x => x.WebsiteId == websiteId.Value && x.Type == "Document") : 0;
        var plan = websiteId.HasValue ? await _db.WebsiteMigrationPlans.FirstOrDefaultAsync(x => x.WebsiteId == websiteId.Value) : null;
        var progress = ProgressFor(request.Status);
        var focus = new AiProjectFocus
        {
            RequestId = request.Id,
            WebsiteId = websiteId,
            Reference = $"REQ-{request.Id:0000}",
            Name = request.CompanyName,
            Owner = request.AssignedToUser?.DisplayName ?? "Няма отговорник",
            Template = request.WebsiteTemplate?.Name ?? "Шаблонът не е избран",
            Progress = progress,
            PageCount = pages.Count,
            MediaCount = media.Count,
            DocumentCount = documents,
            DraftCount = pages.Count(x => x.Status == ContentStatus.Draft),
            MissingSeoCount = pages.Count(x => string.IsNullOrWhiteSpace(x.MetaTitle) || string.IsNullOrWhiteSpace(x.MetaDescription)),
            MissingAltCount = media.Count(x => x.ContentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase) && string.IsNullOrWhiteSpace(x.AltText)),
            ProjectUrl = websiteId.HasValue
                ? Url.Action("Dossier", "Websites", new { area = "Admin", id = websiteId.Value }) ?? $"/Admin/Websites/Dossier/{websiteId.Value}"
                : Url.Action("Details", "Requests", new { area = "Admin", id = request.Id }) ?? $"/Admin/Requests/Details/{request.Id}",
            BriefUrl = Url.Action("Details", "Requests", new { area = "Admin", id = request.Id }) ?? $"/Admin/Requests/Details/{request.Id}",
            MigrationUrl = websiteId.HasValue ? Url.Action("Index", "Migration", new { area = "Admin", websiteId = websiteId.Value }) : null,
            CmsUrl = websiteId.HasValue ? Url.Action("Index", "ClientCms", new { area = "Admin", clientId = website!.ClientAccountId }) : null,
            EditorUrl = websiteId.HasValue ? Url.Action("Edit", "Builder", new { area = "Admin", websiteId = websiteId.Value }) : null
        };
        focus.Stages = BuildStages(request, website, plan, roleOwners);
        focus.NextAction = NextAction(request, website, plan);
        focus.Recommendation = Recommendation(focus, request, website, tasks);
        return focus;
    }

    private static List<AiProjectStage> BuildStages(WebsiteRequest request, Website? website, WebsiteMigrationPlan? plan, IReadOnlyDictionary<string, string> owners)
    {
        var activeIndex = request.Status switch
        {
            RequestStatus.Waiting or RequestStatus.InContact or RequestStatus.NeedsAttention => 0,
            RequestStatus.ForAdmin when website is null || string.IsNullOrWhiteSpace(website.Domain) => 1,
            RequestStatus.ForAdmin => 2,
            RequestStatus.ForDesigner => 3,
            RequestStatus.NeedsReview or RequestStatus.QA => 4,
            RequestStatus.Online => 5,
            _ => 0
        };
        if (plan?.LastImportAtUtc.HasValue == true && activeIndex < 3) activeIndex = 3;
        var names = new[] { "Заявка", "Тестов домейн", "Миграция", "Дизайн", "QA", "Онлайн" };
        var roleKeys = new[] { TeamRoles.CallCenter, TeamRoles.SysAdmin, TeamRoles.SysAdmin, TeamRoles.WebDesigner, TeamRoles.QA, TeamRoles.SysAdmin };
        return names.Select((name, index) => new AiProjectStage
        {
            Name = name,
            State = index < activeIndex || request.Status == RequestStatus.Online ? "done" : index == activeIndex ? "active" : "next",
            StateLabel = index < activeIndex || request.Status == RequestStatus.Online ? "Завършено" : index == activeIndex ? "В работа" : "Предстои",
            Owner = owners.GetValueOrDefault(roleKeys[index], TeamRoles.Label(roleKeys[index]))
        }).ToList();
    }

    private static AiProjectRow BuildProjectRow(WebsiteRequest request, IReadOnlyCollection<TeamOrder> tasks, bool selected, DateTime now)
    {
        var marker = $"REQ-{request.Id:0000}";
        var due = tasks.Where(x => x.Notes.Contains(marker)).Select(x => x.DueAtUtc).Where(x => x.HasValue).OrderBy(x => x).FirstOrDefault();
        return new AiProjectRow
        {
            RequestId = request.Id,
            Client = request.CompanyName,
            Stage = StageLabel(request.Status),
            StageClass = StageClass(request.Status),
            Progress = ProgressFor(request.Status),
            Due = due.HasValue ? DueLabel(due, now) : "Без зададен срок",
            Owner = request.AssignedToUser?.DisplayName ?? "Няма отговорник",
            Status = DisplayLabels.RequestStatusLabel(request.Status),
            IsSelected = selected
        };
    }

    private async Task<Dictionary<string, string>> BuildRoleOwnersAsync(IEnumerable<ApplicationUser> staff)
    {
        var result = new Dictionary<string, string>();
        foreach (var person in staff)
        {
            var roles = await _userManager.GetRolesAsync(person);
            foreach (var role in roles.Where(TeamRoles.JobRoles.Contains)) result.TryAdd(role, person.DisplayName);
        }
        return result;
    }

    private static string Recommendation(AiProjectFocus focus, WebsiteRequest request, Website? website, IReadOnlyCollection<TeamOrder> tasks)
    {
        if (request.AssignedToUserId is null) return "Заявката няма отговорник. Кол центърът трябва да я поеме и да потвърди брифа с клиента.";
        if (website is null) return "Все още няма тестов сайт. Следва системен администратор да създаде тестов домейн и да подготви средата за миграция.";
        if (focus.MissingSeoCount > 0 && request.Status == RequestStatus.Online) return $"Сайтът е онлайн, но {focus.MissingSeoCount} страници имат непълни SEO данни. Допълнете ги при следващата редакция.";
        if (focus.MissingSeoCount > 0) return $"Открити са {focus.MissingSeoCount} страници с непълни SEO данни. Попълнете заглавията и описанията преди QA.";
        if (focus.MissingAltCount > 0) return $"{focus.MissingAltCount} изображения нямат алтернативен текст. Добавете описания за достъпност преди публикуване.";
        if (tasks.Any(x => x.Status == WorkStatus.Blocked && x.Notes.Contains($"REQ-{request.Id:0000}"))) return "Проектът има блокирана задача. Отворете заявката и уточнете липсващата информация преди следващото предаване.";
        if (request.Status is RequestStatus.NeedsReview or RequestStatus.QA) return "Съдържанието е готово за QA. Проверете мобилния изглед, формите, линковете, правописа и достъпността.";
        return "Проектът се движи нормално. Завършете активния етап и го предайте към следващата роля с конкретна бележка.";
    }

    private static string NextAction(WebsiteRequest request, Website? website, WebsiteMigrationPlan? plan) => request.Status switch
    {
        RequestStatus.Waiting => "Поемане от кол центъра и първи контакт",
        RequestStatus.InContact => "Потвърждение на брифа и липсващите материали",
        RequestStatus.ForAdmin when website is null => "Създаване на тестов сайт и домейн",
        RequestStatus.ForAdmin when plan?.LastImportAtUtc is null => "Импорт на съдържанието от стария сайт",
        RequestStatus.ForDesigner => "Изграждане на структурата и визуалния облик",
        RequestStatus.NeedsReview or RequestStatus.QA => "Пълна QA проверка и корекции",
        RequestStatus.Online => "Наблюдение на сайта и текуща поддръжка",
        RequestStatus.NeedsAttention => "Повторен контакт с клиента",
        RequestStatus.Error => "Техническа диагностика от системен администратор",
        _ => "Преглед на проекта"
    };

    private static int ProgressFor(RequestStatus status) => status switch
    {
        RequestStatus.Waiting => 8,
        RequestStatus.InContact => 18,
        RequestStatus.ForAdmin => 38,
        RequestStatus.ForDesigner => 62,
        RequestStatus.NeedsReview => 76,
        RequestStatus.QA => 86,
        RequestStatus.Online => 100,
        RequestStatus.NeedsAttention => 15,
        RequestStatus.Error => 35,
        _ => 5
    };

    private static string StageLabel(RequestStatus status) => status switch
    {
        RequestStatus.Waiting or RequestStatus.InContact or RequestStatus.NeedsAttention => "Бриф",
        RequestStatus.ForAdmin => "Миграция",
        RequestStatus.ForDesigner => "Дизайн",
        RequestStatus.NeedsReview or RequestStatus.QA => "QA",
        RequestStatus.Online => "Онлайн",
        RequestStatus.Error => "Проблем",
        _ => "Заявка"
    };

    private static string StageClass(RequestStatus status) => status switch
    {
        RequestStatus.ForAdmin => "migration",
        RequestStatus.ForDesigner => "design",
        RequestStatus.NeedsReview or RequestStatus.QA => "qa",
        RequestStatus.Online => "online",
        RequestStatus.Error => "error",
        _ => "brief"
    };

    private static string AgeLabel(DateTime date, DateTime now)
    {
        var span = now - date;
        return span.TotalDays >= 1 ? $"Чака от {(int)span.TotalDays} дни" : $"Чака от {Math.Max(1, (int)span.TotalHours)} ч.";
    }

    private static string DueLabel(DateTime? due, DateTime now)
    {
        if (!due.HasValue) return "Без срок";
        if (due.Value < now) return $"Просрочено с {Math.Max(1, (int)(now - due.Value).TotalDays)} дни";
        return $"Срок {due.Value.ToLocalTime():dd.MM, HH:mm}";
    }

    private static string CategoryLabel(string category) => category.Contains("HTTP", StringComparison.OrdinalIgnoreCase) ? "HTTP достъпност" : category;
}
