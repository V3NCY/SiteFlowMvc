using System.ComponentModel.DataAnnotations;

namespace SiteFlow.Models;

/// <summary>A service in the catalog that clients can request (package, add-on or one-time service).</summary>
public class ServiceOffering
{
    public int Id { get; set; }
    [Required, MaxLength(60)] public string Code { get; set; } = string.Empty;
    [Required, MaxLength(160)] public string Name { get; set; } = string.Empty;
    [MaxLength(30)] public string Category { get; set; } = ServiceCategories.AddOn;
    [MaxLength(1000)] public string Description { get; set; } = string.Empty;
    public decimal Price { get; set; }
    [MaxLength(10)] public string Currency { get; set; } = "EUR";
    [MaxLength(20)] public string BillingPeriod { get; set; } = BillingPeriods.Monthly;
    /// <summary>Portal feature unlocked by this service (see <see cref="ServiceFeatures"/>); empty when the service is not tied to a feature.</summary>
    [MaxLength(60)] public string FeatureKey { get; set; } = string.Empty;
    /// <summary>When true the feature is locked for clients without an active subscription.</summary>
    public bool LocksFeature { get; set; }
    public bool IsActive { get; set; } = true;
    public int SortOrder { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}

public class ClientServiceSubscription
{
    public int Id { get; set; }
    public int ClientAccountId { get; set; }
    public ClientAccount ClientAccount { get; set; } = null!;
    public int ServiceOfferingId { get; set; }
    public ServiceOffering ServiceOffering { get; set; } = null!;
    [MaxLength(30)] public string Status { get; set; } = SubscriptionStatuses.Requested;
    public decimal Price { get; set; }
    [MaxLength(10)] public string Currency { get; set; } = "EUR";
    [MaxLength(20)] public string BillingPeriod { get; set; } = BillingPeriods.Monthly;
    public DateTime RequestedAtUtc { get; set; } = DateTime.UtcNow;
    public string? RequestedByUserId { get; set; }
    public DateTime? ActivatedAtUtc { get; set; }
    public DateTime? PaidThroughDate { get; set; }
    public DateTime? CancelRequestedAtUtc { get; set; }
    public DateTime? EndedAtUtc { get; set; }
    [MaxLength(1000)] public string ClientNote { get; set; } = string.Empty;
    [MaxLength(1000)] public string InternalNote { get; set; } = string.Empty;
    public ICollection<ServiceSubscriptionEvent> Events { get; set; } = new List<ServiceSubscriptionEvent>();
}

public class ServiceSubscriptionEvent
{
    public int Id { get; set; }
    public int ClientServiceSubscriptionId { get; set; }
    public ClientServiceSubscription Subscription { get; set; } = null!;
    [MaxLength(60)] public string Action { get; set; } = string.Empty;
    [MaxLength(1000)] public string Details { get; set; } = string.Empty;
    public decimal? Amount { get; set; }
    [MaxLength(10)] public string Currency { get; set; } = "EUR";
    public string? UserId { get; set; }
    [MaxLength(160)] public string UserDisplayName { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}

public static class ServiceCategories
{
    public const string Package = "Package";
    public const string AddOn = "AddOn";
    public const string OneTime = "OneTime";
    public static readonly string[] All = { Package, AddOn, OneTime };
    public static string Label(string category) => category switch
    {
        Package => "Пакет",
        AddOn => "Добавка",
        OneTime => "Еднократна услуга",
        _ => category
    };
}

public static class BillingPeriods
{
    public const string Monthly = "Monthly";
    public const string Yearly = "Yearly";
    public const string OneTime = "OneTime";
    public static readonly string[] All = { Monthly, Yearly, OneTime };
    public static string Label(string period) => period switch
    {
        Monthly => "месечно",
        Yearly => "годишно",
        OneTime => "еднократно",
        _ => period
    };
    public static string PriceSuffix(string period) => period switch
    {
        Monthly => "/ месец",
        Yearly => "/ година",
        _ => ""
    };
    /// <summary>Default "paid through" date for one paid period starting at <paramref name="from"/>.</summary>
    public static DateTime? NextPaidThrough(string period, DateTime from) => period switch
    {
        Monthly => from.Date.AddMonths(1).AddDays(-1),
        Yearly => from.Date.AddYears(1).AddDays(-1),
        _ => null
    };
}

public static class SubscriptionStatuses
{
    public const string Requested = "Requested";           // client asked, waiting for the team
    public const string AwaitingPayment = "AwaitingPayment"; // accepted, invoice sent
    public const string Active = "Active";
    public const string Cancelling = "Cancelling";         // client cancelled, active until PaidThroughDate
    public const string Suspended = "Suspended";           // stopped (unpaid or manually), can be resumed
    public const string Cancelled = "Cancelled";           // ended
    public const string Rejected = "Rejected";
    public const string Completed = "Completed";           // one-time service delivered

    public static readonly string[] Open = { Requested, AwaitingPayment, Active, Cancelling, Suspended };
    // Completed one-time services (e.g. a module bought once) keep their feature unlocked.
    public static readonly string[] Unlocking = { Active, Cancelling, Completed };

    public static string Label(string status) => status switch
    {
        Requested => "Заявена",
        AwaitingPayment => "Чака плащане",
        Active => "Активна",
        Cancelling => "Активна до края на периода",
        Suspended => "Спряна",
        Cancelled => "Прекратена",
        Rejected => "Отказана",
        Completed => "Изпълнена",
        _ => status
    };

    public static string CssClass(string status) => status switch
    {
        Requested or AwaitingPayment => "svc-pending",
        Active or Completed => "svc-active",
        Cancelling => "svc-ending",
        Suspended => "svc-suspended",
        _ => "svc-ended"
    };
}

/// <summary>Portal features that a service can unlock.</summary>
public static class ServiceFeatures
{
    public const string Assistant = "assistant";
    public const string Seo = "seo";
    public const string News = "news";
    public const string Events = "events";
    public const string Documents = "documents";
    public const string Forms = "forms";

    public static readonly string[] All = { Assistant, Seo, News, Events, Documents, Forms };

    public static string Label(string key) => key switch
    {
        Assistant => "Боби помощник (AI)",
        Seo => "SEO модул",
        News => "Новини",
        Events => "Събития",
        Documents => "Документи",
        Forms => "Запитвания и формуляри",
        "" => "Без функция",
        _ => key
    };

    public static string? ForContentType(string? type) => type switch
    {
        "Event" => Events,
        "Document" => Documents,
        _ => News
    };
}
