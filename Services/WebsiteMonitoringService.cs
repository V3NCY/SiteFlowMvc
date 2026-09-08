using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using SiteFlow.Data;
using SiteFlow.Models;

namespace SiteFlow.Services;

public class WebsiteMonitoringService : IWebsiteMonitoringService
{
    private readonly HttpClient _http;
    private readonly ApplicationDbContext _db;

    public WebsiteMonitoringService(HttpClient http, ApplicationDbContext db)
    {
        _http = http;
        _db = db;
    }

    public async Task<int> RunAllAsync(CancellationToken cancellationToken = default)
    {
        var websites = await _db.Websites.Where(x => !x.IsArchived && !x.IsDeleted && !x.MaintenanceMode && x.IsMonitoringEnabled && x.CheckUrl != "").ToListAsync(cancellationToken);
        return await RunAsync(websites, cancellationToken);
    }

    public async Task<int> RunSelectedAsync(IReadOnlyCollection<int> websiteIds, CancellationToken cancellationToken = default)
    {
        if (websiteIds.Count == 0) return 0;
        var websites = await _db.Websites
            .Where(x => websiteIds.Contains(x.Id) && !x.IsArchived && !x.IsDeleted && !x.MaintenanceMode && x.IsMonitoringEnabled && x.CheckUrl != "")
            .ToListAsync(cancellationToken);
        return await RunAsync(websites, cancellationToken);
    }

    private async Task<int> RunAsync(IReadOnlyCollection<Website> websites, CancellationToken cancellationToken)
    {
        var checkedCount = 0;

        foreach (var website in websites)
        {
            checkedCount++;
            var sw = Stopwatch.StartNew();
            try
            {
                using var response = await _http.GetAsync(website.CheckUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
                sw.Stop();
                website.LastResponseMs = (int)Math.Min(sw.ElapsedMilliseconds, int.MaxValue);
                website.LastScanAtUtc = DateTime.UtcNow;

                if ((int)response.StatusCode >= 500)
                {
                    website.Status = WebsiteStatus.Critical;
                    await EnsureIncidentAsync(website, $"HTTP {(int)response.StatusCode}", IncidentSeverity.Critical, cancellationToken);
                }
                else if (!response.IsSuccessStatusCode)
                {
                    website.Status = WebsiteStatus.Warning;
                    await EnsureIncidentAsync(website, $"HTTP {(int)response.StatusCode}", IncidentSeverity.Warning, cancellationToken);
                }
                else if (website.Status is WebsiteStatus.Warning or WebsiteStatus.Critical)
                {
                    website.Status = WebsiteStatus.Healthy;
                }
            }
            catch (Exception ex)
            {
                sw.Stop();
                website.LastResponseMs = null;
                website.LastScanAtUtc = DateTime.UtcNow;
                website.Status = WebsiteStatus.Critical;
                await EnsureIncidentAsync(website, ex.GetType().Name, IncidentSeverity.Critical, cancellationToken);
            }
        }

        await _db.SaveChangesAsync(cancellationToken);
        return checkedCount;
    }

    private async Task EnsureIncidentAsync(Website website, string reason, IncidentSeverity severity, CancellationToken cancellationToken)
    {
        var exists = await _db.MonitoringIncidents.AnyAsync(x => x.WebsiteId == website.Id && x.Status != IncidentStatus.Resolved && x.Category == "HTTP health", cancellationToken);
        if (exists) return;

        _db.MonitoringIncidents.Add(new MonitoringIncident
        {
            WebsiteId = website.Id,
            Title = $"Сайтът {website.Domain} не отговаря",
            Description = $"Автоматичната HTTP проверка е неуспешна: {reason}.",
            AiDiagnosis = "Проверете достъпността на сървъра, DNS и SSL настройките, последните промени и системните логове. След отстраняване стартирайте нова проверка.",
            Category = "HTTP health",
            Severity = severity,
            Status = IncidentStatus.Open,
            DetectedAtUtc = DateTime.UtcNow
        });
    }
}
