using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SiteFlow.Data;
using SiteFlow.Models;

namespace SiteFlow.Services;

public interface IContractTerminationService
{
    Task<ServiceResult> RegisterAsync(int websiteId, DateTime receivedOn, DateTime effectiveDate, string reason, string details, string endAction, string notes, string? userId, string userName, string initialStage = TerminationStages.Received);
    Task<ServiceResult> UpdateAsync(int id, DateTime effectiveDate, string reason, string details, string endAction, string notes, string? userId, string userName);
    Task<ServiceResult> MoveAsync(int id, string stage, string? userId, string userName);
    Task<ServiceResult> WithdrawAsync(int id, string note, string? userId, string userName);
    Task<ServiceResult> CompleteAsync(int id, string? userId, string userName);
    Task<Dictionary<int, ContractTermination>> GetOpenByWebsiteAsync();
}

/// <summary>
/// Contract termination notices: Received → Retention → Handover → Completed (site archived), or Withdrawn (client stays).
/// Registering a notice marks the client's active services to end; withdrawing restores them.
/// </summary>
public sealed class ContractTerminationService : IContractTerminationService
{
    public const string AuditEntity = "Прекратяване";
    private const string ServiceEventAction = "Предизвестие за прекратяване";

    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;

    public ContractTerminationService(ApplicationDbContext db, UserManager<ApplicationUser> userManager)
    {
        _db = db;
        _userManager = userManager;
    }

    public async Task<ServiceResult> RegisterAsync(int websiteId, DateTime receivedOn, DateTime effectiveDate, string reason, string details, string endAction, string notes, string? userId, string userName, string initialStage = TerminationStages.Received)
    {
        var website = await _db.Websites.Include(x => x.ClientAccount).FirstOrDefaultAsync(x => x.Id == websiteId && !x.IsArchived && !x.IsDeleted);
        if (website is null) return ServiceResult.Fail("Сайтът не е намерен.");
        if (await _db.ContractTerminations.AnyAsync(x => x.WebsiteId == websiteId && TerminationStages.Open.Contains(x.Stage)))
            return ServiceResult.Fail("Този сайт вече има активно предизвестие.");
        if (effectiveDate.Date < receivedOn.Date) return ServiceResult.Fail("Датата на прекратяване не може да е преди датата на получаване.");

        var termination = new ContractTermination
        {
            WebsiteId = websiteId,
            ClientAccountId = website.ClientAccountId,
            ReceivedOn = receivedOn.Date,
            EffectiveDate = effectiveDate.Date,
            Reason = TerminationReasons.All.Contains(reason) ? reason : TerminationReasons.Other,
            ReasonDetails = (details ?? string.Empty).Trim(),
            EndAction = TerminationEndActions.All.Contains(endAction) ? endAction : TerminationEndActions.Archive,
            Notes = (notes ?? string.Empty).Trim(),
            CreatedByUserId = userId,
            CreatedByName = userName,
            // A notice that is already being handled can start at a later stage.
            Stage = TerminationStages.Open.Contains(initialStage) ? initialStage : TerminationStages.Received,
            ClientAccount = website.ClientAccount
        };
        _db.ContractTerminations.Add(termination);

        // Active services end with the contract: they stay active until their paid period ends.
        var subscriptions = await _db.ClientServiceSubscriptions
            .Where(x => x.ClientAccountId == website.ClientAccountId && x.Status == SubscriptionStatuses.Active).ToListAsync();
        foreach (var subscription in subscriptions)
        {
            subscription.Status = SubscriptionStatuses.Cancelling;
            subscription.CancelRequestedAtUtc = DateTime.UtcNow;
            AddServiceEvent(subscription, ServiceEventAction, $"Договорът се прекратява на {termination.EffectiveDate:dd.MM.yyyy}.", userId, userName);
        }

        Audit(websiteId, "Регистрирано предизвестие", $"Прекратяване на {termination.EffectiveDate:dd.MM.yyyy} · {TerminationReasons.Label(termination.Reason)} · етап: {TerminationStages.Label(termination.Stage)}", userId, userName);
        await _db.SaveChangesAsync();

        // Tasks need the termination id, so they are created after the first save. Starting at Handover skips the retention call.
        var tasks = termination.Stage switch
        {
            TerminationStages.Retention => await CreateRetentionTaskAsync(termination, userId),
            TerminationStages.Handover => await CreateHandoverTasksAsync(termination, userId),
            _ => 0
        };
        if (tasks > 0) await _db.SaveChangesAsync();
        var tasksNote = tasks > 0 ? $" Създадени задачи за екипа: {tasks}." : string.Empty;
        var servicesNote = subscriptions.Count > 0 ? $" {subscriptions.Count} активни услуги ще приключат с договора." : string.Empty;
        return ServiceResult.Success($"Предизвестието е регистрирано в етап „{TerminationStages.Label(termination.Stage)}“. Сайтът работи до {termination.EffectiveDate:dd.MM.yyyy}.{servicesNote}{tasksNote}");
    }

    public async Task<ServiceResult> UpdateAsync(int id, DateTime effectiveDate, string reason, string details, string endAction, string notes, string? userId, string userName)
    {
        var termination = await _db.ContractTerminations.FirstOrDefaultAsync(x => x.Id == id);
        if (termination is null || !termination.IsOpen) return ServiceResult.Fail("Предизвестието не е намерено или вече е приключено.");
        if (effectiveDate.Date < termination.ReceivedOn.Date) return ServiceResult.Fail("Датата на прекратяване не може да е преди датата на получаване.");

        var changedDate = termination.EffectiveDate.Date != effectiveDate.Date;
        termination.EffectiveDate = effectiveDate.Date;
        termination.Reason = TerminationReasons.All.Contains(reason) ? reason : termination.Reason;
        termination.ReasonDetails = (details ?? string.Empty).Trim();
        termination.EndAction = TerminationEndActions.All.Contains(endAction) ? endAction : termination.EndAction;
        termination.Notes = (notes ?? string.Empty).Trim();
        termination.UpdatedAtUtc = DateTime.UtcNow;
        Audit(termination.WebsiteId, "Редактирано предизвестие", changedDate ? $"Нова дата: {termination.EffectiveDate:dd.MM.yyyy}" : "Данните са обновени", userId, userName);
        await _db.SaveChangesAsync();
        return ServiceResult.Success("Предизвестието е обновено.");
    }

    public async Task<ServiceResult> MoveAsync(int id, string stage, string? userId, string userName)
    {
        var termination = await _db.ContractTerminations.Include(x => x.ClientAccount).FirstOrDefaultAsync(x => x.Id == id);
        if (termination is null || !termination.IsOpen) return ServiceResult.Fail("Предизвестието не е намерено или вече е приключено.");
        if (!TerminationStages.Open.Contains(stage)) return ServiceResult.Fail("Невалиден етап.");
        if (termination.Stage == stage) return ServiceResult.Success("Без промяна.");

        termination.Stage = stage;
        termination.UpdatedAtUtc = DateTime.UtcNow;
        Audit(termination.WebsiteId, $"Предизвестие → {TerminationStages.Label(stage)}", string.Empty, userId, userName);

        var tasks = 0;
        if (stage == TerminationStages.Retention) tasks = await CreateRetentionTaskAsync(termination, userId);
        if (stage == TerminationStages.Handover) tasks = await CreateHandoverTasksAsync(termination, userId);
        await _db.SaveChangesAsync();
        return ServiceResult.Success($"Преместено в „{TerminationStages.Label(stage)}“." + (tasks > 0 ? $" Създадени задачи за екипа: {tasks}." : string.Empty));
    }

    public async Task<ServiceResult> WithdrawAsync(int id, string note, string? userId, string userName)
    {
        var termination = await _db.ContractTerminations.FirstOrDefaultAsync(x => x.Id == id);
        if (termination is null || !termination.IsOpen) return ServiceResult.Fail("Предизвестието не е намерено или вече е приключено.");

        termination.Stage = TerminationStages.Withdrawn;
        termination.WithdrawnAtUtc = DateTime.UtcNow;
        termination.UpdatedAtUtc = DateTime.UtcNow;
        if (!string.IsNullOrWhiteSpace(note)) termination.Notes = (termination.Notes + Environment.NewLine + $"Оттеглено: {note.Trim()}").Trim();

        // Restore services that were set to end because of this notice.
        var restored = await _db.ClientServiceSubscriptions.Include(x => x.Events)
            .Where(x => x.ClientAccountId == termination.ClientAccountId && x.Status == SubscriptionStatuses.Cancelling).ToListAsync();
        var count = 0;
        foreach (var subscription in restored)
        {
            var lastCancel = subscription.Events.Where(e => e.CreatedAtUtc >= termination.CreatedAtUtc.AddMinutes(-1)).OrderByDescending(e => e.CreatedAtUtc).FirstOrDefault();
            if (lastCancel?.Action != ServiceEventAction) continue;
            subscription.Status = SubscriptionStatuses.Active;
            subscription.CancelRequestedAtUtc = null;
            AddServiceEvent(subscription, "Предизвестието е оттеглено", "Услугата продължава.", userId, userName);
            count++;
        }

        await CloseOpenTasksAsync(termination, userId);
        Audit(termination.WebsiteId, "Оттеглено предизвестие", note ?? string.Empty, userId, userName);
        await _db.SaveChangesAsync();
        return ServiceResult.Success("Предизвестието е оттеглено – клиентът остава." + (count > 0 ? $" Възстановени услуги: {count}." : string.Empty));
    }

    public async Task<ServiceResult> CompleteAsync(int id, string? userId, string userName)
    {
        var termination = await _db.ContractTerminations.Include(x => x.Website).FirstOrDefaultAsync(x => x.Id == id);
        if (termination is null || !termination.IsOpen) return ServiceResult.Fail("Предизвестието не е намерено или вече е приключено.");

        var now = DateTime.UtcNow;
        termination.Stage = TerminationStages.Completed;
        termination.CompletedAtUtc = now;
        termination.UpdatedAtUtc = now;

        // Archive through the normal archive fields, so the site can be restored from "Архив" if the client returns.
        var website = termination.Website;
        website.IsArchived = true;
        website.IsDeleted = termination.EndAction == TerminationEndActions.Delete;
        website.ArchivedAtUtc = now;
        website.ArchivedByUserId = userId;
        website.ArchiveReason = $"Прекратен договор от {termination.EffectiveDate:dd.MM.yyyy} · {TerminationReasons.Label(termination.Reason)} · {TerminationEndActions.Label(termination.EndAction)}";
        website.PendingArchiveAction = string.Empty;
        website.IsMonitoringEnabled = false;

        var subscriptions = await _db.ClientServiceSubscriptions
            .Where(x => x.ClientAccountId == termination.ClientAccountId && SubscriptionStatuses.Open.Contains(x.Status)).ToListAsync();
        foreach (var subscription in subscriptions)
        {
            subscription.Status = SubscriptionStatuses.Cancelled;
            subscription.EndedAtUtc = now;
            AddServiceEvent(subscription, "Прекратена с договора", string.Empty, userId, userName);
        }

        Audit(termination.WebsiteId, "Приключено прекратяване", website.ArchiveReason, userId, userName);
        await _db.SaveChangesAsync();
        return ServiceResult.Success($"Договорът е приключен. Сайтът е {(website.IsDeleted ? "маркиран за изтриване" : "архивиран")} и може да бъде възстановен от „Архив“.");
    }

    public async Task<Dictionary<int, ContractTermination>> GetOpenByWebsiteAsync()
    {
        var open = await _db.ContractTerminations.AsNoTracking().Where(x => TerminationStages.Open.Contains(x.Stage)).ToListAsync();
        return open.GroupBy(x => x.WebsiteId).ToDictionary(x => x.Key, x => x.OrderByDescending(t => t.CreatedAtUtc).First());
    }

    // ---------- team tasks ----------

    private string TaskMarker(ContractTermination termination) => $"[ПРЕДИЗВЕСТИЕ-{termination.Id}]";

    private async Task<int> CreateRetentionTaskAsync(ContractTermination termination, string? fallbackUserId)
    {
        var callCenter = await FirstActiveInRoleAsync(TeamRoles.CallCenter) ?? fallbackUserId;
        if (callCenter is null || await HasTaskAsync(termination, "Задържане")) return 0;
        AddTask(termination, callCenter, "Задържане: обаждане с оферта", "Свържете се с клиента, изяснете причината и предложете решение (отстъпка, друг пакет, поправка). Ако остане – „Оттегли предизвестието“.", WorkPriority.High, DateTime.UtcNow.AddDays(2));
        return 1;
    }

    private async Task<int> CreateHandoverTasksAsync(ContractTermination termination, string? fallbackUserId)
    {
        if (await HasTaskAsync(termination, "Предаване")) return 0;
        var sysAdmin = await FirstActiveInRoleAsync(TeamRoles.SysAdmin) ?? fallbackUserId;
        var qa = await FirstActiveInRoleAsync(TeamRoles.QA) ?? fallbackUserId;
        var due = termination.EffectiveDate.Date.AddDays(-3).ToUniversalTime();
        if (due < DateTime.UtcNow) due = DateTime.UtcNow.AddDays(1);
        var count = 0;
        if (sysAdmin is not null)
        {
            AddTask(termination, sysAdmin, "Предаване: финален бекъп и експорт", "Пълен бекъп на сайта и базата; експорт на съдържание и файлове. Качете архива във „Вътрешни документи“ на досието.", WorkPriority.High, due);
            count++;
            if (termination.EndAction == TerminationEndActions.Handover)
            {
                AddTask(termination, sysAdmin, "Предаване: домейн и DNS", "Подгответе трансфер или освобождаване на домейна (EPP код / смяна на DNS) и изпратете данните на клиента.", WorkPriority.High, due);
                count++;
            }
        }
        if (qa is not null)
        {
            AddTask(termination, qa, "Предаване: проверка на предаденото", "Проверете, че бекъпът се отваря, експортът е пълен и клиентът е получил всичко нужно.", WorkPriority.Normal, termination.EffectiveDate.Date.ToUniversalTime());
            count++;
        }
        return count;
    }

    private void AddTask(ContractTermination termination, string assignee, string title, string notes, WorkPriority priority, DateTime dueUtc) =>
        _db.TeamOrders.Add(new TeamOrder
        {
            Title = $"{title} – {termination.ClientAccount.CompanyName}".Length > 220 ? title : $"{title} – {termination.ClientAccount.CompanyName}",
            ClientAccountId = termination.ClientAccountId,
            AssignedToUserId = assignee,
            Priority = priority,
            Status = WorkStatus.Queued,
            DueAtUtc = dueUtc,
            Notes = $"{TaskMarker(termination)} {notes} Краен срок на договора: {termination.EffectiveDate:dd.MM.yyyy}."
        });

    private Task<bool> HasTaskAsync(ContractTermination termination, string titlePrefix)
    {
        var marker = TaskMarker(termination);
        return _db.TeamOrders.AnyAsync(x => x.Notes.StartsWith(marker) && x.Title.StartsWith(titlePrefix));
    }

    private async Task CloseOpenTasksAsync(ContractTermination termination, string? userId)
    {
        var marker = TaskMarker(termination);
        var open = await _db.TeamOrders.Where(x => x.Notes.StartsWith(marker) && x.Status != WorkStatus.Done).ToListAsync();
        foreach (var task in open)
        {
            task.IsArchived = true;
            task.ArchivedAtUtc = DateTime.UtcNow;
            task.ArchivedByUserId = userId;
        }
    }

    private async Task<string?> FirstActiveInRoleAsync(string role)
    {
        var users = await _userManager.GetUsersInRoleAsync(role);
        return users.Where(x => x.IsActive).OrderBy(x => x.DisplayName).Select(x => x.Id).FirstOrDefault();
    }

    // ---------- logging ----------

    private void AddServiceEvent(ClientServiceSubscription subscription, string action, string details, string? userId, string userName) =>
        _db.ServiceSubscriptionEvents.Add(new ServiceSubscriptionEvent
        {
            Subscription = subscription,
            Action = action,
            Details = details,
            Currency = subscription.Currency,
            UserId = userId,
            UserDisplayName = userName
        });

    private void Audit(int websiteId, string action, string details, string? userId, string userName) =>
        _db.CmsAuditEntries.Add(new CmsAuditEntry
        {
            WebsiteId = websiteId,
            UserId = userId,
            UserDisplayName = userName,
            Action = action,
            EntityType = AuditEntity,
            EntityName = "Договор",
            Details = details.Length > 1000 ? details[..1000] : details
        });
}
