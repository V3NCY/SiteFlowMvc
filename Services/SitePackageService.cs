using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using SiteFlow.Data;
using SiteFlow.Models;

namespace SiteFlow.Services;

public sealed record CorrectionUsage(int Used, int? Limit, DateTime YearStart, DateTime YearEnd, int SlaDays)
{
    public bool Unlimited => Limit is null;
    public int? Left => Limit is null ? null : Math.Max(0, Limit.Value - Used);
    public bool Exhausted => Limit is not null && Used >= Limit.Value;
}

public sealed class SitePackageInput
{
    public string Plan { get; set; } = PackagePlans.Standard;
    public string? ContractNumber { get; set; }
    public DateTime? ContractDate { get; set; }
    public int TermMonths { get; set; } = 24;
    public decimal MonthlyFee { get; set; }
    public string? CorrectionsPerYear { get; set; }
    public int CorrectionSlaDays { get; set; }
    public int EduBoxProfiles { get; set; }
    public int HostingGb { get; set; }
    public bool IncludesTraining { get; set; }
    public bool IncludesDomainMail { get; set; }
    public bool VipPhoneSupport { get; set; }
    public decimal ExtraRatePer30Min { get; set; } = PackagePlans.DefaultExtraRate;
    public string? Notes { get; set; }
}

public interface ISitePackageService
{
    Task<SitePackage?> GetAsync(int websiteId);
    Task<ServiceResult> SaveAsync(int websiteId, SitePackageInput input, string? userId, string userName);
    Task<CorrectionUsage?> GetUsageAsync(int websiteId);
    Task<Dictionary<int, CorrectionUsage>> GetUsageForAllAsync();
    Task<ServiceResult> SubmitCorrectionAsync(int websiteId, string submitterName, string email, string page, string message);
    Task<ServiceResult> ResolveCorrectionAsync(int submissionId, int? minutes, string? userId, string userName);
    Task<ServiceResult> SetNotCountedAsync(int submissionId, string? userId, string userName);
    Task<ServiceResult> AddExtraAsync(int websiteId, string kind, string title, string details, int? minutes, decimal? amount, string? userId, string userName);
    Task<ServiceResult> UpdateExtraAsync(int id, string status, int? minutes, decimal? amount, string? userId, string userName);
    Task<HashSet<string>> GetIncludedFeaturesAsync(int clientId);
}

/// <summary>Contract packages, the yearly correction quota and work charged outside the package.</summary>
public sealed class SitePackageService : ISitePackageService
{
    private const string AuditEntity = "Пакет";
    private readonly ApplicationDbContext _db;
    public SitePackageService(ApplicationDbContext db) { _db = db; }

    public Task<SitePackage?> GetAsync(int websiteId) => _db.SitePackages.FirstOrDefaultAsync(x => x.WebsiteId == websiteId);

    public async Task<ServiceResult> SaveAsync(int websiteId, SitePackageInput input, string? userId, string userName)
    {
        var plan = PackagePlans.Get(input.Plan);
        if (plan is null) return ServiceResult.Fail("Изберете пакет.");
        var website = await _db.Websites.FirstOrDefaultAsync(x => x.Id == websiteId);
        if (website is null) return ServiceResult.Fail("Сайтът не е намерен.");

        var package = await GetAsync(websiteId);
        var isNew = package is null;
        var oldPlan = package?.Plan;
        package ??= new SitePackage { WebsiteId = websiteId, ClientAccountId = website.ClientAccountId, CreatedAtUtc = DateTime.UtcNow };

        package.Plan = plan.Code;
        package.ContractNumber = (input.ContractNumber ?? string.Empty).Trim();
        package.ContractDate = input.ContractDate?.Date;
        package.TermMonths = input.TermMonths <= 0 ? 24 : input.TermMonths;
        package.MonthlyFee = Math.Max(0, input.MonthlyFee);
        package.CorrectionsPerYear = int.TryParse(input.CorrectionsPerYear, out var corrections) && corrections > 0 ? corrections : null;
        package.CorrectionSlaDays = Math.Max(1, input.CorrectionSlaDays);
        package.EduBoxProfiles = Math.Max(0, input.EduBoxProfiles);
        package.HostingGb = Math.Max(0, input.HostingGb);
        package.IncludesTraining = input.IncludesTraining;
        package.IncludesDomainMail = input.IncludesDomainMail;
        package.VipPhoneSupport = input.VipPhoneSupport;
        package.Features = plan.Features;
        package.ExtraRatePer30Min = input.ExtraRatePer30Min <= 0 ? PackagePlans.DefaultExtraRate : input.ExtraRatePer30Min;
        package.Notes = (input.Notes ?? string.Empty).Trim();
        package.UpdatedAtUtc = DateTime.UtcNow;
        package.UpdatedByName = userName;
        if (isNew) _db.SitePackages.Add(package);

        var action = isNew ? "Зададен пакет" : oldPlan != plan.Code ? "Смяна на пакет" : "Редактиран пакет";
        var details = oldPlan is not null && oldPlan != plan.Code
            ? $"{PackagePlans.Label(oldPlan)} → {plan.Label} · {package.MonthlyFee:0.00} €/мес."
            : $"{plan.Label} · {package.MonthlyFee:0.00} €/мес.";
        Audit(websiteId, action, details, userId, userName);
        await _db.SaveChangesAsync();
        return ServiceResult.Success($"{action}: {plan.Label}.");
    }

    public async Task<CorrectionUsage?> GetUsageAsync(int websiteId)
    {
        var package = await _db.SitePackages.AsNoTracking().FirstOrDefaultAsync(x => x.WebsiteId == websiteId);
        if (package is null) return null;
        var (start, end) = ContractYear(package.ContractDate, DateTime.Today);
        var used = await _db.FormSubmissions.CountAsync(x => x.WebsiteId == websiteId && x.FormName == CorrectionRequests.FormName
            && x.Status != CorrectionRequests.NotCounted && x.CreatedAtUtc >= start.ToUniversalTime());
        return new CorrectionUsage(used, package.CorrectionsPerYear, start, end, package.CorrectionSlaDays);
    }

    public async Task<Dictionary<int, CorrectionUsage>> GetUsageForAllAsync()
    {
        var packages = await _db.SitePackages.AsNoTracking().ToListAsync();
        var oldest = DateTime.Today.AddYears(-1).ToUniversalTime();
        var submissions = await _db.FormSubmissions.AsNoTracking()
            .Where(x => x.FormName == CorrectionRequests.FormName && x.Status != CorrectionRequests.NotCounted && x.CreatedAtUtc >= oldest)
            .Select(x => new { x.WebsiteId, x.CreatedAtUtc }).ToListAsync();
        return packages.ToDictionary(p => p.WebsiteId, p =>
        {
            var (start, end) = ContractYear(p.ContractDate, DateTime.Today);
            var startUtc = start.ToUniversalTime();
            return new CorrectionUsage(submissions.Count(s => s.WebsiteId == p.WebsiteId && s.CreatedAtUtc >= startUtc), p.CorrectionsPerYear, start, end, p.CorrectionSlaDays);
        });
    }

    public async Task<ServiceResult> SubmitCorrectionAsync(int websiteId, string submitterName, string email, string page, string message)
    {
        var text = (message ?? string.Empty).Trim();
        if (text.Length == 0) return ServiceResult.Fail("Опишете какво да променим.");
        if (text.Length > 2000) text = text[..2000];

        var package = await _db.SitePackages.AsNoTracking().FirstOrDefaultAsync(x => x.WebsiteId == websiteId);
        var usage = await GetUsageAsync(websiteId);
        var overLimit = usage?.Exhausted == true;

        var submission = new FormSubmission
        {
            WebsiteId = websiteId,
            FormName = CorrectionRequests.FormName,
            SubmitterName = submitterName,
            Email = email,
            Status = CorrectionRequests.New,
            PayloadJson = JsonSerializer.Serialize(new { page = (page ?? string.Empty).Trim(), message = text, overLimit }),
            CreatedAtUtc = DateTime.UtcNow
        };
        _db.FormSubmissions.Add(submission);
        await _db.SaveChangesAsync();

        if (package is null) return ServiceResult.Success("Заявката за корекция е изпратена към екипа.");
        if (overLimit)
        {
            _db.SiteExtraCharges.Add(new SiteExtraCharge
            {
                WebsiteId = websiteId,
                ClientAccountId = package.ClientAccountId,
                Kind = ExtraKinds.OverLimit,
                Title = "Корекция над лимита: " + Shorten(text, 120),
                Details = text,
                Status = ExtraStatuses.ToEstimate,
                FormSubmissionId = submission.Id,
                CreatedByName = submitterName
            });
            await _db.SaveChangesAsync();
            return ServiceResult.Success($"Заявката е изпратена. Корекциите, включени в пакета за тази година ({usage!.Limit}), са изчерпани, затова тази се таксува извън пакета: {package.ExtraRatePer30Min:0.##} € без ДДС за 30 минути. Екипът ще ви изпрати оценка преди да започне.");
        }

        var left = usage?.Left is int l ? $" Остават {l - 1} от {usage.Limit} корекции до {usage.YearEnd:dd.MM.yyyy}." : string.Empty;
        return ServiceResult.Success($"Заявката е изпратена. Срок за изпълнение: до {package.CorrectionSlaDays} раб. дни.{left}");
    }

    public async Task<ServiceResult> ResolveCorrectionAsync(int submissionId, int? minutes, string? userId, string userName)
    {
        var item = await _db.FormSubmissions.FirstOrDefaultAsync(x => x.Id == submissionId && x.FormName == CorrectionRequests.FormName);
        if (item is null) return ServiceResult.Fail("Заявката не е намерена.");
        item.Status = CorrectionRequests.Done;
        item.HandledAtUtc = DateTime.UtcNow;

        var charge = await _db.SiteExtraCharges.FirstOrDefaultAsync(x => x.FormSubmissionId == submissionId && x.Status == ExtraStatuses.ToEstimate);
        var note = string.Empty;
        if (charge is not null && minutes is > 0)
        {
            var rate = (await GetAsync(item.WebsiteId))?.ExtraRatePer30Min ?? PackagePlans.DefaultExtraRate;
            charge.Minutes = minutes;
            charge.Amount = Price(minutes.Value, rate);
            charge.Status = ExtraStatuses.Open;
            note = $" Извън пакета: {minutes} мин. = {charge.Amount:0.00} € за фактуриране.";
        }
        else if (charge is not null) note = " Въведете времето в „Екстри“, за да се изчисли сумата.";

        Audit(item.WebsiteId, "Изпълнена корекция", Shorten(MessageOf(item), 300) + note, userId, userName);
        await _db.SaveChangesAsync();
        return ServiceResult.Success("Корекцията е отбелязана като изпълнена." + note);
    }

    public async Task<ServiceResult> SetNotCountedAsync(int submissionId, string? userId, string userName)
    {
        var item = await _db.FormSubmissions.FirstOrDefaultAsync(x => x.Id == submissionId && x.FormName == CorrectionRequests.FormName);
        if (item is null) return ServiceResult.Fail("Заявката не е намерена.");
        item.Status = CorrectionRequests.NotCounted;
        item.HandledAtUtc = DateTime.UtcNow;
        var charges = await _db.SiteExtraCharges.Where(x => x.FormSubmissionId == submissionId && ExtraStatuses.Unpaid.Contains(x.Status)).ToListAsync();
        foreach (var charge in charges) charge.Status = ExtraStatuses.Cancelled;
        Audit(item.WebsiteId, "Корекция извън лимита (не се брои)", Shorten(MessageOf(item), 300), userId, userName);
        await _db.SaveChangesAsync();
        return ServiceResult.Success("Заявката не се брои към лимита (гаранция или грешка от наша страна).");
    }

    public async Task<ServiceResult> AddExtraAsync(int websiteId, string kind, string title, string details, int? minutes, decimal? amount, string? userId, string userName)
    {
        if (string.IsNullOrWhiteSpace(title)) return ServiceResult.Fail("Въведете какво е извършено.");
        var website = await _db.Websites.FirstOrDefaultAsync(x => x.Id == websiteId);
        if (website is null) return ServiceResult.Fail("Сайтът не е намерен.");
        var rate = (await GetAsync(websiteId))?.ExtraRatePer30Min ?? PackagePlans.DefaultExtraRate;
        var total = amount is > 0 ? amount.Value : minutes is > 0 ? Price(minutes.Value, rate) : 0m;
        _db.SiteExtraCharges.Add(new SiteExtraCharge
        {
            WebsiteId = websiteId,
            ClientAccountId = website.ClientAccountId,
            Kind = ExtraKinds.All.Contains(kind) ? kind : ExtraKinds.OneTime,
            Title = title.Trim()[..Math.Min(title.Trim().Length, 200)],
            Details = (details ?? string.Empty).Trim(),
            Minutes = minutes is > 0 ? minutes : null,
            Amount = total,
            Status = total > 0 ? ExtraStatuses.Open : ExtraStatuses.ToEstimate,
            CreatedByName = userName
        });
        Audit(websiteId, "Добавена екстра", $"{title.Trim()} · {total:0.00} €", userId, userName);
        await _db.SaveChangesAsync();
        return ServiceResult.Success(total > 0 ? $"Екстрата е добавена: {total:0.00} € без ДДС." : "Екстрата е добавена и чака оценка.");
    }

    public async Task<ServiceResult> UpdateExtraAsync(int id, string status, int? minutes, decimal? amount, string? userId, string userName)
    {
        var charge = await _db.SiteExtraCharges.FirstOrDefaultAsync(x => x.Id == id);
        if (charge is null) return ServiceResult.Fail("Екстрата не е намерена.");
        if (minutes is > 0)
        {
            var rate = (await GetAsync(charge.WebsiteId))?.ExtraRatePer30Min ?? PackagePlans.DefaultExtraRate;
            charge.Minutes = minutes;
            charge.Amount = Price(minutes.Value, rate);
        }
        if (amount is > 0) charge.Amount = amount.Value;
        var known = new[] { ExtraStatuses.ToEstimate, ExtraStatuses.Open, ExtraStatuses.Invoiced, ExtraStatuses.Paid, ExtraStatuses.Cancelled };
        if (known.Contains(status)) charge.Status = status;
        if (charge.Status == ExtraStatuses.ToEstimate && charge.Amount > 0) charge.Status = ExtraStatuses.Open;
        charge.PaidAtUtc = charge.Status == ExtraStatuses.Paid ? charge.PaidAtUtc ?? DateTime.UtcNow : null;
        Audit(charge.WebsiteId, "Екстра: " + ExtraStatuses.Label(charge.Status), $"{charge.Title} · {charge.Amount:0.00} €", userId, userName);
        await _db.SaveChangesAsync();
        return ServiceResult.Success($"„{Shorten(charge.Title, 60)}“: {ExtraStatuses.Label(charge.Status)} · {charge.Amount:0.00} €.");
    }

    public async Task<HashSet<string>> GetIncludedFeaturesAsync(int clientId)
    {
        var features = await _db.SitePackages.AsNoTracking().Where(x => x.ClientAccountId == clientId).Select(x => x.Features).ToListAsync();
        return features.SelectMany(ServiceSubscriptionService.SplitFeatures).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    public static DateTime AddWorkDays(DateTime start, int days)
    {
        var date = start.Date;
        while (days > 0)
        {
            date = date.AddDays(1);
            if (date.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday)) days--;
        }
        return date;
    }

    public static bool IsOverLimit(FormSubmission item) => item.PayloadJson.Contains("\"overLimit\":true", StringComparison.Ordinal);

    public static decimal Price(int minutes, decimal ratePer30Min) => Math.Ceiling(minutes / 30m) * ratePer30Min;

    /// <summary>The contract year that contains <paramref name="today"/>: from the last anniversary of the contract date (or 1 January).</summary>
    public static (DateTime Start, DateTime End) ContractYear(DateTime? contractDate, DateTime today)
    {
        if (contractDate is null) return (new DateTime(today.Year, 1, 1), new DateTime(today.Year, 12, 31));
        var start = contractDate.Value.Date;
        if (start > today) return (start, start.AddYears(1).AddDays(-1));
        while (start.AddYears(1) <= today) start = start.AddYears(1);
        return (start, start.AddYears(1).AddDays(-1));
    }

    public static string MessageOf(FormSubmission item)
    {
        try
        {
            using var json = JsonDocument.Parse(item.PayloadJson);
            var page = json.RootElement.TryGetProperty("page", out var p) ? p.GetString() : null;
            var message = json.RootElement.TryGetProperty("message", out var m) ? m.GetString() : null;
            return string.IsNullOrWhiteSpace(page) ? message ?? string.Empty : $"{page}: {message}";
        }
        catch (JsonException) { return item.PayloadJson; }
    }

    /// <summary>
    /// Creates packages for imported sites from the old spreadsheet (package name, monthly fee, hosting, contract number).
    /// Only sites without a package and with a recognised package name are touched.
    /// </summary>
    public static async Task<int> ImportFromProfilesAsync(ApplicationDbContext db)
    {
        var existing = (await db.SitePackages.Select(x => x.WebsiteId).ToListAsync()).ToHashSet();
        var profiles = await db.ManagedSiteProfiles.Include(x => x.Website).AsNoTracking().ToListAsync();
        var added = 0;
        foreach (var profile in profiles.Where(x => !existing.Contains(x.WebsiteId)))
        {
            var plan = PackagePlans.Get(PackagePlans.Normalize(profile.PackageName));
            if (plan is null) continue;
            var package = new SitePackage { WebsiteId = profile.WebsiteId, ClientAccountId = profile.Website.ClientAccountId, Source = "Import", UpdatedByName = "Импорт от таблицата" };
            PackagePlans.ApplyDefaults(package, plan);
            package.MonthlyFee = ParseFeeEur(profile.MonthlyFeeText) ?? PackagePlans.FeeEur(plan);
            if (FirstNumber(profile.HostingSpace) is decimal gb && gb > 0) package.HostingGb = (int)gb;
            var contract = Regex.Match(profile.ContractReference ?? string.Empty, @"(\d{2,})\s*/\s*(\d{1,2})\.(\d{1,2})\.(\d{2,4})");
            if (contract.Success)
            {
                package.ContractNumber = contract.Groups[1].Value;
                var year = int.Parse(contract.Groups[4].Value, CultureInfo.InvariantCulture);
                if (year < 100) year += 2000;
                try { package.ContractDate = new DateTime(year, int.Parse(contract.Groups[3].Value), int.Parse(contract.Groups[2].Value)); }
                catch (ArgumentOutOfRangeException) { }
            }
            var raw = new[] { profile.PackageName, profile.MonthlyFeeText, profile.HostingSpace, profile.ContractReference }.Where(x => !string.IsNullOrWhiteSpace(x));
            package.Notes = "От таблицата: " + string.Join(" · ", raw);
            db.SitePackages.Add(package);
            added++;
        }
        if (added > 0) await db.SaveChangesAsync();
        return added;
    }

    private static decimal? ParseFeeEur(string? text)
    {
        if (FirstNumber(text) is not decimal value || value <= 0) return null;
        var lower = (text ?? string.Empty).ToLowerInvariant();
        var isEur = lower.Contains("евро") || lower.Contains("eur") || lower.Contains('€');
        return isEur ? value : Math.Round(value / PackagePlans.BgnPerEur, 2);
    }

    private static decimal? FirstNumber(string? text)
    {
        var match = Regex.Match(text ?? string.Empty, @"\d+(?:[.,]\d+)?");
        return match.Success && decimal.TryParse(match.Value.Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var value) ? value : null;
    }

    private static string Shorten(string text, int max) => text.Length <= max ? text : text[..(max - 1)] + "…";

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
