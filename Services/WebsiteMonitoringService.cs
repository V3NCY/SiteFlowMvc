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
            Title = $"{website.Domain} health check failed",
            Description = $"Automated HTTP monitoring failed: {reason}.",
            AiDiagnosis = "Start with availability, DNS, recent deployments and server logs. This is a rule-based diagnostic placeholder ready to be replaced with your preferred AI provider.",
            Category = "HTTP health",
            Severity = severity,
            Status = IncidentStatus.Open,
            DetectedAtUtc = DateTime.UtcNow
        });
    }
}
