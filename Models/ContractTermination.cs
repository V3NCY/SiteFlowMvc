using System.ComponentModel.DataAnnotations;

namespace SiteFlow.Models;

/// <summary>A client's notice that their contract with us ends. The site keeps working until <see cref="EffectiveDate"/>.</summary>
public class ContractTermination
{
    public int Id { get; set; }
    public int WebsiteId { get; set; }
    public Website Website { get; set; } = null!;
    public int ClientAccountId { get; set; }
    public ClientAccount ClientAccount { get; set; } = null!;
    public DateTime ReceivedOn { get; set; } = DateTime.Today;
    public DateTime EffectiveDate { get; set; } = DateTime.Today.AddDays(30);
    [MaxLength(40)] public string Reason { get; set; } = TerminationReasons.Other;
    [MaxLength(1000)] public string ReasonDetails { get; set; } = string.Empty;
    [MaxLength(20)] public string EndAction { get; set; } = TerminationEndActions.Archive;
    [MaxLength(20)] public string Stage { get; set; } = TerminationStages.Received;
    [MaxLength(2000)] public string Notes { get; set; } = string.Empty;
    public string? CreatedByUserId { get; set; }
    [MaxLength(160)] public string CreatedByName { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? CompletedAtUtc { get; set; }
    public DateTime? WithdrawnAtUtc { get; set; }

    public bool IsOpen => Stage is TerminationStages.Received or TerminationStages.Retention or TerminationStages.Handover;
    public int DaysLeft => (EffectiveDate.Date - DateTime.Today).Days;
}

public static class TerminationStages
{
    public const string Received = "Received";
    public const string Retention = "Retention";
    public const string Handover = "Handover";
    public const string Completed = "Completed";
    public const string Withdrawn = "Withdrawn";

    public static readonly string[] Open = { Received, Retention, Handover };
    public static readonly string[] Board = { Received, Retention, Handover, Completed };

    public static string Label(string stage) => stage switch
    {
        Received => "Получени",
        Retention => "Задържане",
        Handover => "Предаване",
        Completed => "Приключени",
        Withdrawn => "Оттеглени",
        _ => stage
    };

    public static string Hint(string stage) => stage switch
    {
        Received => "Регистрирани, още не са обработени.",
        Retention => "Call Center се свързва с оферта.",
        Handover => "Бекъп, експорт и домейн.",
        Completed => "Сайтът е архивиран.",
        Withdrawn => "Клиентът остава.",
        _ => ""
    };
}

public static class TerminationReasons
{
    public const string Price = "Price";
    public const string Competitor = "Competitor";
    public const string Closing = "Closing";
    public const string Unhappy = "Unhappy";
    public const string InHouse = "InHouse";
    public const string Other = "Other";
    public static readonly string[] All = { Price, Competitor, Closing, Unhappy, InHouse, Other };

    public static string Label(string reason) => reason switch
    {
        Price => "Цена",
        Competitor => "Смяна на доставчик",
        Closing => "Закриване / сливане на институцията",
        Unhappy => "Недоволство от услугата",
        InHouse => "Поддържат сайта сами",
        _ => "Друго"
    };
}

public static class TerminationEndActions
{
    public const string Archive = "Archive";
    public const string Handover = "Handover";
    public const string Delete = "Delete";
    public static readonly string[] All = { Archive, Handover, Delete };

    public static string Label(string action) => action switch
    {
        Handover => "Предаване на клиента (експорт + домейн)",
        Delete => "Изтриване на данните",
        _ => "Архивиране"
    };
}
