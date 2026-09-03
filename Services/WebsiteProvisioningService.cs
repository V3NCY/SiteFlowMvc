using System.Net;
using System.Text;
using Microsoft.EntityFrameworkCore;
using SiteFlow.Data;
using SiteFlow.Models;

namespace SiteFlow.Services;

public class WebsiteProvisioningService : IWebsiteProvisioningService
{
    private readonly ApplicationDbContext _db;

    public WebsiteProvisioningService(ApplicationDbContext db)
    {
        _db = db;
    }

    public async Task<Website> CreateTestSiteAsync(
        string companyName,
        string? contactName,
        string? contactEmail,
        string? contactPhone,
        int? websiteTemplateId,
        string? requestedDomain,
        string? createdByUserId,
        bool reuseExistingClient = true,
        CancellationToken cancellationToken = default)
    {
        var cleanName = companyName.Trim();
        var client = reuseExistingClient
            ? await _db.ClientAccounts.FirstOrDefaultAsync(x => x.CompanyName == cleanName, cancellationToken)
            : null;

        if (client is null)
        {
            client = new ClientAccount
            {
                CompanyName = cleanName,
                Slug = await UniqueClientSlugAsync(cleanName, cancellationToken),
                ContactName = contactName?.Trim() ?? string.Empty,
                ContactEmail = contactEmail?.Trim() ?? string.Empty,
                ContactPhone = contactPhone?.Trim() ?? string.Empty
            };
            _db.ClientAccounts.Add(client);
            await _db.SaveChangesAsync(cancellationToken);
        }
        else
        {
            if (!string.IsNullOrWhiteSpace(contactName)) client.ContactName = contactName.Trim();
            if (!string.IsNullOrWhiteSpace(contactEmail)) client.ContactEmail = contactEmail.Trim();
            if (!string.IsNullOrWhiteSpace(contactPhone)) client.ContactPhone = contactPhone.Trim();
        }

        var domain = await UniqueTestDomainAsync(cleanName, requestedDomain, cancellationToken);
        var website = new Website
        {
            ClientAccountId = client.Id,
            WebsiteTemplateId = websiteTemplateId,
            Name = cleanName,
            Domain = domain,
            CheckUrl = string.Empty,
            Status = WebsiteStatus.Setup,
            UptimePercent = 100m,
            IsMonitoringEnabled = false,
            DefaultLanguage = "bg",
            ClientEditingMode = "Advanced"
        };
        _db.Websites.Add(website);
        await _db.SaveChangesAsync(cancellationToken);

        var encodedName = WebUtility.HtmlEncode(cleanName);
        _db.CmsPages.AddRange(
            new CmsPage
            {
                WebsiteId = website.Id,
                Title = "Начало",
                Slug = string.Empty,
                Status = ContentStatus.Published,
                BodyHtml = $"<h1>{encodedName}</h1><p>Новият портал е подготвен за визуално оформление и съдържание.</p>",
                MetaTitle = cleanName,
                MetaDescription = $"Официален сайт на {cleanName}.",
                UpdatedAtUtc = DateTime.UtcNow,
                UpdatedByUserId = createdByUserId
            },
            new CmsPage
            {
                WebsiteId = website.Id,
                Title = "За институцията",
                Slug = "za-instituciyata",
                Status = ContentStatus.Published,
                BodyHtml = "<h2>За институцията</h2><p>Добавете история, мисия, екип и полезна информация.</p>",
                UpdatedAtUtc = DateTime.UtcNow,
                UpdatedByUserId = createdByUserId
            },
            new CmsPage
            {
                WebsiteId = website.Id,
                Title = "Контакти",
                Slug = "kontakti",
                Status = ContentStatus.Published,
                BodyHtml = "<h2>Контакти</h2><p>Добавете адрес, телефони, работно време и карта.</p>",
                UpdatedAtUtc = DateTime.UtcNow,
                UpdatedByUserId = createdByUserId
            });

        await _db.SaveChangesAsync(cancellationToken);
        return website;
    }

    private async Task<string> UniqueClientSlugAsync(string companyName, CancellationToken cancellationToken)
    {
        var baseSlug = Slugify(companyName);
        if (string.IsNullOrWhiteSpace(baseSlug)) baseSlug = "client";
        var slug = baseSlug;
        var suffix = 2;
        while (await _db.ClientAccounts.AnyAsync(x => x.Slug == slug, cancellationToken))
            slug = $"{baseSlug}-{suffix++}";
        return slug;
    }

    private async Task<string> UniqueTestDomainAsync(string companyName, string? requestedDomain, CancellationToken cancellationToken)
    {
        var supplied = NormalizeDomain(requestedDomain);
        var baseDomain = string.IsNullOrWhiteSpace(supplied)
            ? $"{Slugify(companyName)}-test.siteflow.local"
            : supplied;
        if (baseDomain.StartsWith("-", StringComparison.Ordinal) || baseDomain == "-test.siteflow.local")
            baseDomain = "client-test.siteflow.local";

        var domain = baseDomain;
        var suffix = 2;
        var firstDot = baseDomain.IndexOf('.');
        var host = firstDot > 0 ? baseDomain[..firstDot] : baseDomain;
        var rest = firstDot > 0 ? baseDomain[firstDot..] : string.Empty;
        while (await _db.Websites.AnyAsync(x => x.Domain == domain && !x.IsArchived, cancellationToken))
            domain = $"{host}-{suffix++}{rest}";
        return domain;
    }

    private static string NormalizeDomain(string? value)
    {
        var domain = (value ?? string.Empty).Trim().ToLowerInvariant();
        if (Uri.TryCreate(domain, UriKind.Absolute, out var uri)) domain = uri.Host;
        domain = domain.Trim().Trim('/').Split('/')[0];
        return new string(domain.Where(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-').ToArray()).Trim('.');
    }

    public static string Slugify(string value)
    {
        var result = new StringBuilder();
        foreach (var source in value.Trim().ToLowerInvariant())
        {
            var replacement = source switch
            {
                'а' => "a", 'б' => "b", 'в' => "v", 'г' => "g", 'д' => "d", 'е' => "e", 'ж' => "zh",
                'з' => "z", 'и' => "i", 'й' => "y", 'к' => "k", 'л' => "l", 'м' => "m", 'н' => "n",
                'о' => "o", 'п' => "p", 'р' => "r", 'с' => "s", 'т' => "t", 'у' => "u", 'ф' => "f",
                'х' => "h", 'ц' => "ts", 'ч' => "ch", 'ш' => "sh", 'щ' => "sht", 'ъ' => "a",
                'ь' => "y", 'ю' => "yu", 'я' => "ya",
                _ when char.IsAsciiLetterOrDigit(source) => source.ToString(),
                _ => "-"
            };
            result.Append(replacement);
        }

        var slug = result.ToString();
        while (slug.Contains("--", StringComparison.Ordinal)) slug = slug.Replace("--", "-", StringComparison.Ordinal);
        return slug.Trim('-');
    }
}
