using Microsoft.EntityFrameworkCore;
using SiteFlow.Data;
using SiteFlow.Models;

namespace SiteFlow.Services;

public class RequestWorkflowService : IRequestWorkflowService
{
    private readonly ApplicationDbContext _db;

    public RequestWorkflowService(ApplicationDbContext db)
    {
        _db = db;
    }

    public async Task<string?> EnsureTaskForRequestAsync(WebsiteRequest request, RequestStatus status, string? preferredAssigneeId = null, CancellationToken cancellationToken = default)
    {
        var marker = RequestMarker(request);
        var statusMarker = StatusMarker(request, status);
        var customMarker = $"{marker}:CUSTOM:";
        var openTasks = await _db.TeamOrders
            .Where(x => x.Notes.Contains(marker) && !x.Notes.Contains(customMarker) && x.Status != WorkStatus.Done)
            .ToListAsync(cancellationToken);

        var task = await BuildTaskAsync(request, status, preferredAssigneeId, cancellationToken);
        if (task is null)
        {
            foreach (var openTask in openTasks)
                openTask.Status = WorkStatus.Done;
            return null;
        }

        foreach (var openTask in openTasks.Where(x => !x.Notes.Contains(statusMarker)))
            openTask.Status = WorkStatus.Done;

        var existing = openTasks.FirstOrDefault(x => x.Notes.Contains(statusMarker));
        if (existing is not null)
        {
            existing.Title = task.Title;
            existing.AssignedToUserId = task.AssignedToUserId;
            existing.Priority = task.Priority;
            existing.DueAtUtc = task.DueAtUtc;
            existing.Notes = task.Notes;
            if (existing.Status == WorkStatus.Done)
                existing.Status = WorkStatus.Queued;
            if (!string.IsNullOrWhiteSpace(preferredAssigneeId) && existing.Status == WorkStatus.Queued)
                existing.Status = WorkStatus.InProgress;
            return existing.AssignedToUserId;
        }

        _db.TeamOrders.Add(task);
        return task.AssignedToUserId;
    }

    private async Task<TeamOrder?> BuildTaskAsync(WebsiteRequest request, RequestStatus status, string? preferredAssigneeId, CancellationToken cancellationToken)
    {
        if (status is RequestStatus.Online or RequestStatus.Denied)
            return null;

        var assignee = !string.IsNullOrWhiteSpace(preferredAssigneeId)
            ? await _db.Users.FirstOrDefaultAsync(x => x.Id == preferredAssigneeId && x.IsActive, cancellationToken)
            : await FindDefaultAssigneeAsync(status, cancellationToken);
        if (assignee is null) return null;

        var marker = RequestMarker(request);
        var statusMarker = StatusMarker(request, status);
        var clientAccountId = await _db.ClientAccounts
            .Where(x => x.CompanyName == request.CompanyName ||
                (!string.IsNullOrWhiteSpace(request.DomainName) && _db.Websites.Any(w => w.ClientAccountId == x.Id && w.Domain == request.DomainName)))
            .Select(x => (int?)x.Id)
            .FirstOrDefaultAsync(cancellationToken);
        var needsDomainHelp = request.NeedsDomainHelp && status is RequestStatus.Waiting or RequestStatus.InContact;
        var title = status switch
        {
            RequestStatus.Waiting when needsDomainHelp => $"Помощ за домейн по {marker}: {request.CompanyName}",
            RequestStatus.Waiting => $"Първи контакт по {marker}: {request.CompanyName}",
            RequestStatus.InContact => $"Уточняване на бриф по {marker}: {request.CompanyName}",
            RequestStatus.ForAdmin => $"Тестов домейн и миграция по {marker}: {request.CompanyName}",
            RequestStatus.ForDesigner => $"Дизайн и структура по {marker}: {request.CompanyName}",
            RequestStatus.NeedsReview or RequestStatus.QA => $"QA проверка по {marker}: {request.CompanyName}",
            RequestStatus.ReadyToLaunch => $"Публикуване на официален домейн по {marker}: {request.CompanyName}",
            RequestStatus.NeedsAttention => $"Повторен контакт по {marker}: {request.CompanyName}",
            RequestStatus.Error => $"Проверка на проблем по {marker}: {request.CompanyName}",
            _ => $"Работа по {marker}: {request.CompanyName}"
        };
        var notes = status switch
        {
            RequestStatus.Waiting when needsDomainHelp => "Клиентът изрично е поискал помощ за домейна. Call Center трябва да поеме заявката и да уточни наличен домейн, желано име и следваща проверка.",
            RequestStatus.Waiting => "Нова заявка от чатбота. Call Center трябва да се свърже с клиента, да потвърди данните и да уточни липсваща информация.",
            RequestStatus.InContact => "Клиентът е поет. Потвърдете брифа, домейна, стария сайт, нужните материали и следващата стъпка към sys admin или дизайнер.",
            RequestStatus.ForAdmin => "Подгответе тестов домейн, проверете технически стария сайт и планирайте миграцията. Трансферен код се изисква едва след финално одобрение за пускане.",
            RequestStatus.ForDesigner => "Подгответе визуална посока, цветове, менюта, структура и начално оформление върху тестовия сайт.",
            RequestStatus.NeedsReview or RequestStatus.QA => "Проверете визуални, структурни, технически и правописни проблеми. Ако има забележки, върнете конкретна задача към точния човек.",
            RequestStatus.ReadyToLaunch => "Клиентът е дал финално потвърждение. Направете резервно копие, качете готовия сайт на официалния домейн, проверете DNS/SSL и едва тогава отбележете заявката като онлайн.",
            RequestStatus.NeedsAttention => "Клиентът има нужда от нов контакт или липсваща информация. Опишете какво е уточнено.",
            RequestStatus.Error => "Проверете проблема и решете дали е за sys admin, дизайнер или QA. Оставете конкретни бележки за следващата корекция.",
            _ => "Следваща конкретна стъпка по заявката."
        };

        return new TeamOrder
        {
            Title = title,
            ClientAccountId = clientAccountId,
            AssignedToUserId = assignee.Id,
            Priority = needsDomainHelp || status is RequestStatus.Error or RequestStatus.NeedsAttention ? WorkPriority.High : WorkPriority.Normal,
            Status = string.IsNullOrWhiteSpace(preferredAssigneeId) ? WorkStatus.Queued : WorkStatus.InProgress,
            DueAtUtc = DateTime.UtcNow.AddHours(needsDomainHelp ? 1 : DueHours(status)),
            Notes = $"{marker} · {statusMarker} · {notes}"
        };
    }

    private async Task<ApplicationUser?> FindDefaultAssigneeAsync(RequestStatus status, CancellationToken cancellationToken)
    {
        var role = status switch
        {
            RequestStatus.Waiting or RequestStatus.InContact or RequestStatus.NeedsAttention => TeamRoles.CallCenter,
            RequestStatus.ForAdmin or RequestStatus.Error or RequestStatus.ReadyToLaunch => TeamRoles.SysAdmin,
            RequestStatus.ForDesigner => TeamRoles.WebDesigner,
            RequestStatus.NeedsReview or RequestStatus.QA => TeamRoles.QA,
            _ => null
        };
        if (role is not null)
        {
            var byRole = await (from user in _db.Users
                                join userRole in _db.UserRoles on user.Id equals userRole.UserId
                                join identityRole in _db.Roles on userRole.RoleId equals identityRole.Id
                                where user.IsActive && identityRole.Name == role
                                orderby user.DisplayName
                                select user).FirstOrDefaultAsync(cancellationToken);
            if (byRole is not null) return byRole;
        }

        var users = await _db.Users.Where(x => x.IsActive).ToListAsync(cancellationToken);
        return status switch
        {
            RequestStatus.Waiting or RequestStatus.InContact or RequestStatus.NeedsAttention =>
                FindByProfile(users, "call", "call center"),
            RequestStatus.ForAdmin or RequestStatus.Error or RequestStatus.ReadyToLaunch =>
                FindByProfile(users, "sys", "system", "infrastructure"),
            RequestStatus.ForDesigner =>
                FindByProfile(users, "venceslava", "designer", "design"),
            RequestStatus.NeedsReview or RequestStatus.QA =>
                FindByProfile(users, "qa", "quality"),
            _ => null
        };
    }

    private static ApplicationUser? FindByProfile(IEnumerable<ApplicationUser> users, params string[] terms) =>
        users
            .OrderBy(x => x.DisplayName)
            .FirstOrDefault(user =>
            {
                var profile = $"{user.UserName} {user.Email} {user.DisplayName} {user.Department} {user.JobTitle}".ToLowerInvariant();
                return terms.Any(profile.Contains);
            });

    private static int DueHours(RequestStatus status) => status switch
    {
        RequestStatus.Waiting => 2,
        RequestStatus.InContact => 4,
        RequestStatus.ForAdmin => 8,
        RequestStatus.ForDesigner => 24,
        RequestStatus.NeedsReview or RequestStatus.QA => 8,
        RequestStatus.ReadyToLaunch => 4,
        RequestStatus.NeedsAttention or RequestStatus.Error => 3,
        _ => 8
    };

    private static string RequestMarker(WebsiteRequest request) => $"REQ-{request.Id:0000}";
    private static string StatusMarker(WebsiteRequest request, RequestStatus status) => $"{RequestMarker(request)}:{status}";
}
