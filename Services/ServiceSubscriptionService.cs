using Microsoft.EntityFrameworkCore;
using SiteFlow.Data;
using SiteFlow.Models;

namespace SiteFlow.Services;

public sealed record ServiceResult(bool Ok, string Message)
{
    public static ServiceResult Success(string message) => new(true, message);
    public static ServiceResult Fail(string message) => new(false, message);
}

/// <summary>Lifecycle of client services: request → payment → active → cancel / suspend / expire.</summary>
public interface IServiceSubscriptionService
{
    /// <summary>Days after "paid through" before an unpaid service is suspended automatically.</summary>
    int GraceDays { get; }
    Task<ServiceResult> RequestAsync(int clientId, int offeringId, string? userId, string userName, string note);
    Task<ServiceResult> AddByTeamAsync(int clientId, int offeringId, string? userId, string userName, string note);
    Task<ServiceResult> MarkAwaitingPaymentAsync(int subscriptionId, string? userId, string userName, string note);
    Task<ServiceResult> RecordPaymentAsync(int subscriptionId, DateTime paidOn, DateTime? paidThrough, decimal? amount, string note, string? userId, string userName);
    Task<ServiceResult> SuspendAsync(int subscriptionId, string reason, string? userId, string userName);
    Task<ServiceResult> ResumeAsync(int subscriptionId, string? userId, string userName);
    Task<ServiceResult> CancelByClientAsync(int subscriptionId, int clientId, string? userId, string userName);
    Task<ServiceResult> UndoCancelByClientAsync(int subscriptionId, int clientId, string? userId, string userName);
    Task<ServiceResult> EndAsync(int subscriptionId, string reason, string? userId, string userName);
    Task<ServiceResult> RejectAsync(int subscriptionId, string reason, string? userId, string userName);
    Task<int> ProcessExpirationsAsync();
    Task<bool> IsFeatureUnlockedAsync(int clientId, string featureKey);
    Task<HashSet<string>> GetLockedFeaturesAsync(int clientId);
}

public sealed class ServiceSubscriptionService : IServiceSubscriptionService
{
    private readonly ApplicationDbContext _db;
    public ServiceSubscriptionService(ApplicationDbContext db) { _db = db; }

    public int GraceDays => 7;

    public async Task<ServiceResult> RequestAsync(int clientId, int offeringId, string? userId, string userName, string note)
    {
        var offering = await _db.ServiceOfferings.FirstOrDefaultAsync(x => x.Id == offeringId && x.IsActive);
        if (offering is null) return ServiceResult.Fail("Услугата не е налична.");
        if (await HasOpenAsync(clientId, offeringId)) return ServiceResult.Fail("Тази услуга вече е заявена или активна.");

        var subscription = NewSubscription(clientId, offering, userId, note);
        AddEvent(subscription, "Заявена от клиента", note, null, userId, userName);
        _db.ClientServiceSubscriptions.Add(subscription);
        await _db.SaveChangesAsync();
        return ServiceResult.Success($"Заявката за „{offering.Name}“ е изпратена. Ще се свържем с вас за плащането.");
    }

    public async Task<ServiceResult> AddByTeamAsync(int clientId, int offeringId, string? userId, string userName, string note)
    {
        var offering = await _db.ServiceOfferings.FirstOrDefaultAsync(x => x.Id == offeringId);
        if (offering is null) return ServiceResult.Fail("Услугата не е намерена.");
        if (await HasOpenAsync(clientId, offeringId)) return ServiceResult.Fail("Клиентът вече има тази услуга (заявена или активна).");

        var subscription = NewSubscription(clientId, offering, null, string.Empty);
        subscription.Status = SubscriptionStatuses.AwaitingPayment;
        subscription.InternalNote = note;
        AddEvent(subscription, "Добавена от екипа", note, null, userId, userName);
        _db.ClientServiceSubscriptions.Add(subscription);
        await _db.SaveChangesAsync();
        return ServiceResult.Success($"„{offering.Name}“ е добавена и чака плащане.");
    }

    public async Task<ServiceResult> MarkAwaitingPaymentAsync(int subscriptionId, string? userId, string userName, string note)
    {
        var subscription = await LoadAsync(subscriptionId);
        if (subscription is null) return ServiceResult.Fail("Услугата не е намерена.");
        if (subscription.Status != SubscriptionStatuses.Requested) return ServiceResult.Fail("Само нова заявка може да се приеме.");
        subscription.Status = SubscriptionStatuses.AwaitingPayment;
        AddEvent(subscription, "Приета – чака плащане", note, null, userId, userName);
        await _db.SaveChangesAsync();
        return ServiceResult.Success("Заявката е приета и чака плащане.");
    }

    public async Task<ServiceResult> RecordPaymentAsync(int subscriptionId, DateTime paidOn, DateTime? paidThrough, decimal? amount, string note, string? userId, string userName)
    {
        var subscription = await LoadAsync(subscriptionId);
        if (subscription is null) return ServiceResult.Fail("Услугата не е намерена.");
        if (subscription.Status is SubscriptionStatuses.Cancelled or SubscriptionStatuses.Rejected)
            return ServiceResult.Fail("Услугата е прекратена. Добавете я отново, ако клиентът я иска.");

        var isOneTime = subscription.BillingPeriod == BillingPeriods.OneTime;
        if (!isOneTime)
        {
            // Extend from the current paid period, or from the payment date when there is none / it has lapsed.
            var start = subscription.PaidThroughDate.HasValue && subscription.PaidThroughDate.Value.Date >= paidOn.Date.AddDays(-1)
                ? subscription.PaidThroughDate.Value.Date.AddDays(1)
                : paidOn.Date;
            paidThrough ??= BillingPeriods.NextPaidThrough(subscription.BillingPeriod, start);
            if (paidThrough is null || paidThrough.Value.Date < paidOn.Date) return ServiceResult.Fail("Посочете валидна дата „платено до“.");
            subscription.PaidThroughDate = paidThrough.Value.Date;
        }

        var wasActive = subscription.Status is SubscriptionStatuses.Active or SubscriptionStatuses.Cancelling;
        subscription.Status = isOneTime ? SubscriptionStatuses.Completed : wasActive ? subscription.Status : SubscriptionStatuses.Active;
        subscription.ActivatedAtUtc ??= DateTime.UtcNow;
        var details = isOneTime ? note : $"Платено до {subscription.PaidThroughDate:dd.MM.yyyy}. {note}".Trim();
        AddEvent(subscription, wasActive ? "Плащане – удължена" : isOneTime ? "Платена – изпълнена" : "Платена и активирана", details, amount, userId, userName);
        await _db.SaveChangesAsync();
        return ServiceResult.Success(isOneTime ? "Плащането е отбелязано." : $"Услугата е активна до {subscription.PaidThroughDate:dd.MM.yyyy}.");
    }

    public async Task<ServiceResult> SuspendAsync(int subscriptionId, string reason, string? userId, string userName)
    {
        var subscription = await LoadAsync(subscriptionId);
        if (subscription is null) return ServiceResult.Fail("Услугата не е намерена.");
        if (subscription.Status is not (SubscriptionStatuses.Active or SubscriptionStatuses.Cancelling)) return ServiceResult.Fail("Може да се спре само активна услуга.");
        subscription.Status = SubscriptionStatuses.Suspended;
        AddEvent(subscription, "Спряна", reason, null, userId, userName);
        await _db.SaveChangesAsync();
        return ServiceResult.Success("Услугата е спряна.");
    }

    public async Task<ServiceResult> ResumeAsync(int subscriptionId, string? userId, string userName)
    {
        var subscription = await LoadAsync(subscriptionId);
        if (subscription is null) return ServiceResult.Fail("Услугата не е намерена.");
        if (subscription.Status != SubscriptionStatuses.Suspended) return ServiceResult.Fail("Може да се възобнови само спряна услуга.");
        subscription.Status = SubscriptionStatuses.Active;
        AddEvent(subscription, "Възобновена", string.Empty, null, userId, userName);
        await _db.SaveChangesAsync();
        var warning = subscription.PaidThroughDate is { } paid && paid.Date < DateTime.Today ? " Внимание: платеният период е изтекъл – отбележете плащане." : string.Empty;
        return ServiceResult.Success("Услугата е възобновена." + warning);
    }

    public async Task<ServiceResult> CancelByClientAsync(int subscriptionId, int clientId, string? userId, string userName)
    {
        var subscription = await LoadAsync(subscriptionId);
        if (subscription is null || subscription.ClientAccountId != clientId) return ServiceResult.Fail("Услугата не е намерена.");

        if (subscription.Status is SubscriptionStatuses.Requested or SubscriptionStatuses.AwaitingPayment)
        {
            subscription.Status = SubscriptionStatuses.Cancelled;
            subscription.EndedAtUtc = DateTime.UtcNow;
            AddEvent(subscription, "Заявката е оттеглена от клиента", string.Empty, null, userId, userName);
            await _db.SaveChangesAsync();
            return ServiceResult.Success("Заявката е оттеглена.");
        }

        if (subscription.Status == SubscriptionStatuses.Active)
        {
            subscription.CancelRequestedAtUtc = DateTime.UtcNow;
            if (subscription.PaidThroughDate is { } paid && paid.Date >= DateTime.Today)
            {
                subscription.Status = SubscriptionStatuses.Cancelling;
                AddEvent(subscription, "Отказана от клиента", $"Остава активна до {paid:dd.MM.yyyy}.", null, userId, userName);
                await _db.SaveChangesAsync();
                return ServiceResult.Success($"Услугата ще бъде спряна след {paid:dd.MM.yyyy}. Дотогава остава активна.");
            }

            subscription.Status = SubscriptionStatuses.Cancelled;
            subscription.EndedAtUtc = DateTime.UtcNow;
            AddEvent(subscription, "Отказана от клиента", "Прекратена веднага (няма платен период напред).", null, userId, userName);
            await _db.SaveChangesAsync();
            return ServiceResult.Success("Услугата е прекратена.");
        }

        if (subscription.Status == SubscriptionStatuses.Suspended)
        {
            subscription.Status = SubscriptionStatuses.Cancelled;
            subscription.CancelRequestedAtUtc = DateTime.UtcNow;
            subscription.EndedAtUtc = DateTime.UtcNow;
            AddEvent(subscription, "Отказана от клиента", string.Empty, null, userId, userName);
            await _db.SaveChangesAsync();
            return ServiceResult.Success("Услугата е прекратена.");
        }

        return ServiceResult.Fail("Тази услуга не може да бъде отказана.");
    }

    public async Task<ServiceResult> UndoCancelByClientAsync(int subscriptionId, int clientId, string? userId, string userName)
    {
        var subscription = await LoadAsync(subscriptionId);
        if (subscription is null || subscription.ClientAccountId != clientId) return ServiceResult.Fail("Услугата не е намерена.");
        if (subscription.Status != SubscriptionStatuses.Cancelling) return ServiceResult.Fail("Няма отказ, който да се отмени.");
        subscription.Status = SubscriptionStatuses.Active;
        subscription.CancelRequestedAtUtc = null;
        AddEvent(subscription, "Отказът е оттеглен от клиента", string.Empty, null, userId, userName);
        await _db.SaveChangesAsync();
        return ServiceResult.Success("Услугата остава активна.");
    }

    public async Task<ServiceResult> EndAsync(int subscriptionId, string reason, string? userId, string userName)
    {
        var subscription = await LoadAsync(subscriptionId);
        if (subscription is null) return ServiceResult.Fail("Услугата не е намерена.");
        if (subscription.Status is SubscriptionStatuses.Cancelled or SubscriptionStatuses.Rejected) return ServiceResult.Fail("Услугата вече е прекратена.");
        subscription.Status = SubscriptionStatuses.Cancelled;
        subscription.EndedAtUtc = DateTime.UtcNow;
        AddEvent(subscription, "Прекратена от екипа", reason, null, userId, userName);
        await _db.SaveChangesAsync();
        return ServiceResult.Success("Услугата е прекратена.");
    }

    public async Task<ServiceResult> RejectAsync(int subscriptionId, string reason, string? userId, string userName)
    {
        var subscription = await LoadAsync(subscriptionId);
        if (subscription is null) return ServiceResult.Fail("Услугата не е намерена.");
        if (subscription.Status is not (SubscriptionStatuses.Requested or SubscriptionStatuses.AwaitingPayment)) return ServiceResult.Fail("Може да се откаже само заявка.");
        subscription.Status = SubscriptionStatuses.Rejected;
        subscription.EndedAtUtc = DateTime.UtcNow;
        AddEvent(subscription, "Заявката е отказана", reason, null, userId, userName);
        await _db.SaveChangesAsync();
        return ServiceResult.Success("Заявката е отказана.");
    }

    public async Task<int> ProcessExpirationsAsync()
    {
        var today = DateTime.Today;
        var suspendBefore = today.AddDays(-GraceDays);
        var due = await _db.ClientServiceSubscriptions
            .Where(x => x.PaidThroughDate != null &&
                ((x.Status == SubscriptionStatuses.Cancelling && x.PaidThroughDate < today) ||
                 (x.Status == SubscriptionStatuses.Active && x.PaidThroughDate < suspendBefore)))
            .ToListAsync();

        foreach (var subscription in due)
        {
            if (subscription.Status == SubscriptionStatuses.Cancelling)
            {
                subscription.Status = SubscriptionStatuses.Cancelled;
                subscription.EndedAtUtc = DateTime.UtcNow;
                AddEvent(subscription, "Прекратена автоматично", "Изтече платеният период след отказ.", null, null, "Система");
            }
            else
            {
                subscription.Status = SubscriptionStatuses.Suspended;
                AddEvent(subscription, "Спряна автоматично", $"Няма плащане {GraceDays} дни след {subscription.PaidThroughDate:dd.MM.yyyy}.", null, null, "Система");
            }
        }

        if (due.Count > 0) await _db.SaveChangesAsync();
        return due.Count;
    }

    public async Task<bool> IsFeatureUnlockedAsync(int clientId, string featureKey) => !(await GetLockedFeaturesAsync(clientId)).Contains(featureKey);

    public async Task<HashSet<string>> GetLockedFeaturesAsync(int clientId)
    {
        var lockingOfferings = await _db.ServiceOfferings.AsNoTracking()
            .Where(x => x.IsActive && x.LocksFeature && x.FeatureKey != "")
            .Select(x => x.FeatureKey).ToListAsync();
        var locked = lockingOfferings.SelectMany(SplitFeatures).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (locked.Count == 0) return locked;

        var unlocked = await _db.ClientServiceSubscriptions.AsNoTracking()
            .Where(x => x.ClientAccountId == clientId && SubscriptionStatuses.Unlocking.Contains(x.Status))
            .Select(x => x.ServiceOffering.FeatureKey).ToListAsync();
        foreach (var feature in unlocked.SelectMany(SplitFeatures)) locked.Remove(feature);

        // Modules included in the site's contract package (e.g. Новини in Стандарт) are never locked.
        var packageFeatures = await _db.SitePackages.AsNoTracking().Where(x => x.ClientAccountId == clientId).Select(x => x.Features).ToListAsync();
        foreach (var feature in packageFeatures.SelectMany(SplitFeatures)) locked.Remove(feature);
        return locked;
    }

    public static IEnumerable<string> SplitFeatures(string? featureKey) =>
        (featureKey ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private Task<bool> HasOpenAsync(int clientId, int offeringId) =>
        _db.ClientServiceSubscriptions.AnyAsync(x => x.ClientAccountId == clientId && x.ServiceOfferingId == offeringId && SubscriptionStatuses.Open.Contains(x.Status));

    private Task<ClientServiceSubscription?> LoadAsync(int id) =>
        _db.ClientServiceSubscriptions.Include(x => x.ServiceOffering).FirstOrDefaultAsync(x => x.Id == id);

    private static ClientServiceSubscription NewSubscription(int clientId, ServiceOffering offering, string? userId, string note) => new()
    {
        ClientAccountId = clientId,
        ServiceOfferingId = offering.Id,
        ServiceOffering = offering,
        Price = offering.Price,
        Currency = offering.Currency,
        BillingPeriod = offering.BillingPeriod,
        RequestedByUserId = userId,
        ClientNote = note ?? string.Empty,
        Status = SubscriptionStatuses.Requested
    };

    private void AddEvent(ClientServiceSubscription subscription, string action, string? details, decimal? amount, string? userId, string userName)
    {
        var entry = new ServiceSubscriptionEvent
        {
            Subscription = subscription,
            Action = action,
            Details = (details ?? string.Empty).Trim(),
            Amount = amount,
            Currency = subscription.Currency,
            UserId = userId,
            UserDisplayName = string.IsNullOrWhiteSpace(userName) ? "Потребител" : userName
        };
        _db.ServiceSubscriptionEvents.Add(entry);
    }
}

/// <summary>Runs the expiry check at start-up and then every hour.</summary>
public sealed class ServiceExpirationWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<ServiceExpirationWorker> _logger;
    public ServiceExpirationWorker(IServiceScopeFactory scopeFactory, ILogger<ServiceExpirationWorker> logger) { _scopeFactory = scopeFactory; _logger = logger; }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var changed = await scope.ServiceProvider.GetRequiredService<IServiceSubscriptionService>().ProcessExpirationsAsync();
                if (changed > 0) _logger.LogInformation("Service expirations processed: {Count}", changed);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                _logger.LogError(ex, "Service expiration check failed");
            }

            try { await Task.Delay(TimeSpan.FromHours(1), stoppingToken); }
            catch (TaskCanceledException) { break; }
        }
    }
}
