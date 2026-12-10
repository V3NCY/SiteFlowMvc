using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;

namespace SiteFlow.Models;

/// <summary>
/// The contract package of one website (Старт / Стандарт / Стандарт+). Limits are copied from the plan when the
/// package is set, so older contracts keep their own terms when the standard plans change.
/// </summary>
public class SitePackage
{
    public int Id { get; set; }
    public int WebsiteId { get; set; }
    public Website Website { get; set; } = null!;
    public int ClientAccountId { get; set; }
    public ClientAccount ClientAccount { get; set; } = null!;
    [MaxLength(30)] public string Plan { get; set; } = PackagePlans.Standard;
    [MaxLength(80)] public string ContractNumber { get; set; } = string.Empty;
    public DateTime? ContractDate { get; set; }
    public int TermMonths { get; set; } = 24;
    public decimal MonthlyFee { get; set; }
    [MaxLength(3)] public string Currency { get; set; } = "EUR";
    /// <summary>Corrections by the team per contract year; null means unlimited.</summary>
    public int? CorrectionsPerYear { get; set; }
    public int CorrectionSlaDays { get; set; } = 2;
    public int EduBoxProfiles { get; set; }
    public int HostingGb { get; set; }
    public bool IncludesTraining { get; set; }
    public bool IncludesDomainMail { get; set; }
    public bool VipPhoneSupport { get; set; }
    /// <summary>Comma list of ServiceFeatures keys the package unlocks.</summary>
    [MaxLength(200)] public string Features { get; set; } = string.Empty;
    /// <summary>Price of 30 minutes of work outside the package (чл. 3.5).</summary>
    public decimal ExtraRatePer30Min { get; set; } = PackagePlans.DefaultExtraRate;
    [MaxLength(1000)] public string Notes { get; set; } = string.Empty;
    [MaxLength(20)] public string Source { get; set; } = "Manual";
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
    [MaxLength(160)] public string UpdatedByName { get; set; } = string.Empty;

    public DateTime? ContractEndDate => ContractDate?.AddMonths(TermMonths);
}

/// <summary>Work outside the package: one-time jobs, hourly work and corrections over the yearly limit.</summary>
public class SiteExtraCharge
{
    public int Id { get; set; }
    public int WebsiteId { get; set; }
    public Website Website { get; set; } = null!;
    public int ClientAccountId { get; set; }
    public ClientAccount ClientAccount { get; set; } = null!;
    [MaxLength(20)] public string Kind { get; set; } = ExtraKinds.OneTime;
    [Required, MaxLength(200)] public string Title { get; set; } = string.Empty;
    [MaxLength(1000)] public string Details { get; set; } = string.Empty;
    public int? Minutes { get; set; }
    public decimal Amount { get; set; }
    [MaxLength(3)] public string Currency { get; set; } = "EUR";
    [MaxLength(20)] public string Status { get; set; } = ExtraStatuses.Open;
    public int? FormSubmissionId { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    [MaxLength(160)] public string CreatedByName { get; set; } = string.Empty;
    public DateTime? PaidAtUtc { get; set; }
}

public sealed record PackagePlanDefinition(
    string Code, string Label, decimal FeeBgn, int? CorrectionsPerYear, int SlaDays, int EduBoxProfiles, int HostingGb,
    bool Training, bool DomainMail, bool VipPhone, string Features, string[] Includes);

public static class PackagePlans
{
    public const string Start = "Start";
    public const string Standard = "Standard";
    public const string StandardPlus = "StandardPlus";
    public const decimal BgnPerEur = 1.95583m;
    public const decimal DefaultExtraRate = 36m;

    public static readonly string[] BasePages =
        { "Начало", "За училището", "Прием", "Програма", "Ръководство", "Преподаватели", "Галерия", "Контакти", "Профил на купувача" };

    // Terms from the standard offer (Приложение № 1, 2025). Fees there are in BGN without VAT.
    public static readonly PackagePlanDefinition[] All =
    {
        new(Start, "Старт", 50m, 7, 3, 1, 10, false, false, false, "",
            new[] { "9 основни страници", "Самостоятелна редакция на съдържанието", "7 корекции на година (за 3 раб. дни)", "1 EduBox профил", "Домейн, хостинг 10 GB, SSL" }),
        new(Standard, "Стандарт", 85m, 20, 2, 10, 25, true, true, false, ServiceFeatures.News,
            new[] { "9 основни страници + Новини", "Самостоятелна администрация", "Въвеждащо обучение", "20 корекции на година (за 2 раб. дни)", "До 10 EduBox профила", "Домейн мейли", "Домейн, хостинг 25 GB, SSL" }),
        new(StandardPlus, "Стандарт+", 115m, null, 1, 100, 50, true, true, true, ServiceFeatures.News + "," + ServiceFeatures.Events,
            new[] { "9 основни страници + Новини + Календар на събития", "Самостоятелна администрация", "Въвеждащо обучение", "Неограничени корекции (за 1 раб. ден)", "ВИП телефонна поддръжка в работно време", "До 100 EduBox профила", "Домейн мейли", "Домейн, хостинг 50 GB, SSL" })
    };

    public static PackagePlanDefinition? Get(string? code) => All.FirstOrDefault(x => x.Code == code);
    public static string Label(string? code) => Get(code)?.Label ?? "Без пакет";
    public static decimal FeeEur(PackagePlanDefinition plan) => Math.Round(plan.FeeBgn / BgnPerEur, 2);

    /// <summary>Recognises names typed in the old spreadsheet: "Стандарт +", "Стандарт+", "Стандарт (според ...)", "Старт".</summary>
    public static string? Normalize(string? raw)
    {
        var text = (raw ?? string.Empty).Trim().ToLowerInvariant();
        if (text.Length == 0) return null;
        if (text.StartsWith("стандарт") && Regex.IsMatch(text, @"^стандарт\s*\+")) return StandardPlus;
        if (text.StartsWith("стандарт")) return Standard;
        if (text.StartsWith("старт")) return Start;
        return null;
    }

    public static void ApplyDefaults(SitePackage package, PackagePlanDefinition plan)
    {
        package.Plan = plan.Code;
        package.CorrectionsPerYear = plan.CorrectionsPerYear;
        package.CorrectionSlaDays = plan.SlaDays;
        package.EduBoxProfiles = plan.EduBoxProfiles;
        package.HostingGb = plan.HostingGb;
        package.IncludesTraining = plan.Training;
        package.IncludesDomainMail = plan.DomainMail;
        package.VipPhoneSupport = plan.VipPhone;
        package.Features = plan.Features;
    }
}

public static class ExtraKinds
{
    public const string OneTime = "OneTime";
    public const string Hourly = "Hourly";
    public const string OverLimit = "OverLimit";
    public static readonly string[] All = { OneTime, Hourly, OverLimit };

    public static string Label(string kind) => kind switch
    {
        OneTime => "Еднократна работа",
        Hourly => "Почасова работа",
        OverLimit => "Корекция над лимита",
        _ => kind
    };
}

public static class ExtraStatuses
{
    public const string ToEstimate = "ToEstimate";
    public const string Open = "Open";
    public const string Invoiced = "Invoiced";
    public const string Paid = "Paid";
    public const string Cancelled = "Cancelled";
    public static readonly string[] Unpaid = { ToEstimate, Open, Invoiced };

    public static string Label(string status) => status switch
    {
        ToEstimate => "Чака оценка",
        Open => "За фактуриране",
        Invoiced => "Фактурирано",
        Paid => "Платено",
        Cancelled => "Отказано",
        _ => status
    };

    public static string CssClass(string status) => status switch
    {
        ToEstimate => "svc-requested",
        Open => "svc-awaitingpayment",
        Invoiced => "svc-cancelling",
        Paid => "svc-active",
        _ => "svc-cancelled"
    };
}

/// <summary>Correction requests the client sends after launch; counted against the package's yearly limit.</summary>
public static class CorrectionRequests
{
    public const string FormName = "Заявка за корекция";
    public const string New = "New";
    public const string Done = "Resolved";
    public const string NotCounted = "NotCounted";

    public static string Label(string status) => status switch
    {
        Done => "Изпълнена",
        NotCounted => "Не се брои",
        _ => "Изпратена"
    };
}
