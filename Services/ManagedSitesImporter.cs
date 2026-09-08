using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using SiteFlow.Data;
using SiteFlow.Models;

namespace SiteFlow.Services;

public sealed class ManagedSitesImporter
{
    private static readonly string[] SecretColumns =
    {
        "Client admin username", "Client admin password", "Admin username", "Admin password",
        "Стари логин данни", "Официален username", "Официален password"
    };

    private readonly ApplicationDbContext _db;
    private readonly IDataProtector _protector;

    public ManagedSitesImporter(ApplicationDbContext db, IDataProtectionProvider protectionProvider)
    {
        _db = db;
        _protector = protectionProvider.CreateProtector("SiteFlow.ManagedSiteCredentials.v1");
    }

    public async Task<ManagedSitesImportResult> ImportAsync(string path)
    {
        if (!File.Exists(path)) throw new FileNotFoundException("Файлът за импорт не е намерен.", path);

        var lines = await File.ReadAllLinesAsync(path, Encoding.UTF8);
        if (lines.Length < 2) return new ManagedSitesImportResult();
        var headers = SplitLine(lines[0]);
        var created = 0;
        var updated = 0;

        foreach (var line in lines.Skip(1).Where(x => !string.IsNullOrWhiteSpace(x)))
        {
            var values = SplitLine(line);
            var row = headers.Select((header, index) => new { header, value = index < values.Length ? values[index].Trim() : string.Empty })
                .ToDictionary(x => x.header, x => x.value, StringComparer.OrdinalIgnoreCase);
            if (!int.TryParse(Get(row, "№"), out var sourceNumber) || string.IsNullOrWhiteSpace(Get(row, "Обект"))) continue;

            var profile = await _db.ManagedSiteProfiles.Include(x => x.Website).ThenInclude(x => x.ClientAccount).Include(x => x.PaymentRecords)
                .FirstOrDefaultAsync(x => x.SourceNumber == sourceNumber);
            var isNew = profile is null;
            if (profile is null)
            {
                var institution = Get(row, "Обект");
                var slug = await UniqueSlugAsync(institution, sourceNumber);
                var client = new ClientAccount
                {
                    CompanyName = institution,
                    Slug = slug,
                    ContactEmail = FirstEmail(Get(row, "Client email"), Get(row, "Admin Email")),
                    ContactPhone = Truncate(Get(row, "Телефон"), 40)
                };
                var domain = NormalizeDomain(Get(row, "Официален домейн"));
                var website = new Website
                {
                    ClientAccount = client,
                    Name = institution,
                    Domain = domain,
                    CheckUrl = string.IsNullOrWhiteSpace(domain) ? string.Empty : $"https://{domain}",
                    Status = WebsiteStatus.Healthy,
                    UptimePercent = 100m,
                    IsMonitoringEnabled = false,
                    DefaultLanguage = "bg"
                };
                profile = new ManagedSiteProfile { Website = website, SourceNumber = sourceNumber };
                _db.ManagedSiteProfiles.Add(profile);
                created++;
            }
            else
            {
                updated++;
            }

            Apply(profile, row);
        }

        await _db.SaveChangesAsync();
        return new ManagedSitesImportResult { Created = created, Updated = updated };
    }

    private void Apply(ManagedSiteProfile profile, Dictionary<string, string> row)
    {
        var website = profile.Website;
        var client = website.ClientAccount;
        var institution = Get(row, "Обект");
        var domain = NormalizeDomain(Get(row, "Официален домейн"));
        website.Name = institution;
        website.Domain = domain;
        website.CheckUrl = string.IsNullOrWhiteSpace(domain) ? string.Empty : $"https://{domain}";
        website.Status = WebsiteStatus.Healthy;
        website.IsMonitoringEnabled = false;
        client.CompanyName = institution;
        client.ContactEmail = FirstEmail(Get(row, "Client email"), Get(row, "Admin Email"));
        client.ContactPhone = Truncate(Get(row, "Телефон"), 40);

        profile.Location = Truncate(Get(row, "Град/село"), 180);
        profile.Region = Truncate(Get(row, "Област"), 120);
        profile.Bulstat = Truncate(Get(row, "Булстат"), 60);
        profile.NeispuoCode = Truncate(Get(row, "Код по НЕИСПУО"), 60);
        profile.PackageName = Truncate(Get(row, "Пакет"), 120);
        profile.HostingSpace = Truncate(Get(row, "Хостинг пространство по договор"), 120);
        profile.Salesperson = Truncate(Get(row, "Търговец"), 160);
        profile.ContractReference = Truncate(Get(row, "Договор"), 180);
        profile.SelectedTemplate = Truncate(Get(row, "Избран темплейт"), 180);
        profile.LastUpdatedText = Truncate(Get(row, "Проверено и ъпдейтнато на:"), 180);
        profile.ManagementMode = Truncate(Get(row, "Управление"), 120);
        profile.Phone = Truncate(Get(row, "Телефон"), 500);
        profile.ClientEmail = Truncate(Get(row, "Client email"), 500);
        profile.OfficialDomainRaw = Truncate(Get(row, "Официален домейн"), 500);
        profile.TestDomain = Truncate(Get(row, "Тестов домейн"), 500);
        profile.PreviousSite = Truncate(Get(row, "Предишен сайт"), 500);
        profile.RenewalDate = Truncate(Get(row, "Следва да се поднови домейна на:"), 180);
        profile.PaidUntil = Truncate(Get(row, "Платено до м./г."), 180);
        profile.MonthlyFeeText = Truncate(FirstNotEmpty(Get(row, "Месечна такса"), Get(row, "Месечнa такса II/следваща година"), Get(row, "Месечна такса I година")), 180);
        if (!profile.PaymentRecords.Any()) profile.PaidThroughDate = TryParsePaidThrough(profile.PaidUntil);

        var publicData = row.Where(x => !SecretColumns.Contains(x.Key, StringComparer.OrdinalIgnoreCase))
            .ToDictionary(x => x.Key, x => x.Value);
        var secrets = row.Where(x => SecretColumns.Contains(x.Key, StringComparer.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(x.Value))
            .ToDictionary(x => x.Key, x => x.Value);
        profile.RawDataJson = JsonSerializer.Serialize(publicData);
        profile.ProtectedCredentials = secrets.Count == 0 ? string.Empty : _protector.Protect(JsonSerializer.Serialize(secrets));
        profile.ImportedAtUtc = DateTime.UtcNow;
    }

    private async Task<string> UniqueSlugAsync(string name, int sourceNumber)
    {
        var slug = Slugify(name);
        if (string.IsNullOrWhiteSpace(slug)) slug = $"institution-{sourceNumber}";
        if (!await _db.ClientAccounts.AnyAsync(x => x.Slug == slug)) return slug;
        return $"{slug}-{sourceNumber}";
    }

    private static string[] SplitLine(string line) => line.Split('\t');
    private static string Get(IReadOnlyDictionary<string, string> row, string key) => row.TryGetValue(key, out var value) ? value : string.Empty;
    private static string Truncate(string value, int length) => value.Length <= length ? value : value[..length];

    private static string FirstEmail(params string[] values) => values.SelectMany(x => x.Split(new[] { ';', ',', ' ' }, StringSplitOptions.RemoveEmptyEntries))
        .FirstOrDefault(x => x.Contains('@')) ?? string.Empty;

    private static string FirstNotEmpty(params string[] values) => values.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x)) ?? string.Empty;

    private static DateTime? TryParsePaidThrough(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var normalized = value.Trim().ToLowerInvariant();
        if (normalized.Contains("няма плащане") || normalized.Contains("не е плат")) return null;

        var fullDate = Regex.Match(normalized, @"(?<!\d)(?<d>\d{1,2})[./](?<m>\d{1,2})[./](?<y>\d{2,4})(?!\d)");
        if (fullDate.Success && !normalized.Contains("платена на") && !normalized.Contains("платено на"))
        {
            var year = int.Parse(fullDate.Groups["y"].Value);
            if (year < 100) year += 2000;
            if (DateTime.TryParse($"{year}-{fullDate.Groups["m"].Value}-{fullDate.Groups["d"].Value}", out var date)) return date.Date;
        }

        var monthYear = Regex.Match(normalized, @"(?:до\s*)?(?<m>0?[1-9]|1[0-2])[./](?<y>20\d{2}|\d{2})(?!\d)");
        if (!monthYear.Success || (normalized.Contains("платена на") && !normalized.Contains("до"))) return null;
        var parsedYear = int.Parse(monthYear.Groups["y"].Value);
        if (parsedYear < 100) parsedYear += 2000;
        var month = int.Parse(monthYear.Groups["m"].Value);
        return new DateTime(parsedYear, month, DateTime.DaysInMonth(parsedYear, month));
    }

    private static string NormalizeDomain(string value)
    {
        var candidate = value.Split(new[] { ' ', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? string.Empty;
        candidate = candidate.Trim().TrimEnd('/');
        if (Uri.TryCreate(candidate.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? candidate : $"https://{candidate}", UriKind.Absolute, out var uri))
            return uri.Host.ToLowerInvariant();
        return string.Empty;
    }

    private static string Slugify(string value)
    {
        var normalized = value.ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder();
        foreach (var ch in normalized)
        {
            if (char.IsLetterOrDigit(ch) && ch <= 127) builder.Append(ch);
            else if ((char.IsWhiteSpace(ch) || ch is '-' or '_') && builder.Length > 0 && builder[^1] != '-') builder.Append('-');
        }
        return builder.ToString().Trim('-');
    }
}

public sealed class ManagedSitesImportResult
{
    public int Created { get; init; }
    public int Updated { get; init; }
}
