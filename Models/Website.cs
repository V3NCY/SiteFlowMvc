using System.ComponentModel.DataAnnotations;

namespace SiteFlow.Models;

public class Website
{
    public int Id { get; set; }
    public int ClientAccountId { get; set; }
    public ClientAccount ClientAccount { get; set; } = null!;
    public int? WebsiteTemplateId { get; set; }
    public WebsiteTemplate? WebsiteTemplate { get; set; }
    [Required, MaxLength(180)] public string Name { get; set; } = string.Empty;
    [MaxLength(180)] public string Domain { get; set; } = string.Empty;
    [MaxLength(500)] public string CheckUrl { get; set; } = string.Empty;
    public WebsiteStatus Status { get; set; } = WebsiteStatus.Setup;
    public decimal UptimePercent { get; set; } = 100m;
    public int? LastResponseMs { get; set; }
    public DateTime? LastScanAtUtc { get; set; }
    public bool IsMonitoringEnabled { get; set; } = true;
    [MaxLength(10)] public string DefaultLanguage { get; set; } = "bg";
    [MaxLength(30)] public string ClientEditingMode { get; set; } = "Safe";
    public bool MaintenanceMode { get; set; }
    public string CustomCss { get; set; } = string.Empty;
    public string CustomJavaScript { get; set; } = string.Empty;
    public bool IsArchived { get; set; }
    public bool IsDeleted { get; set; }
    public DateTime? ArchivedAtUtc { get; set; }
    public string? ArchivedByUserId { get; set; }
    [MaxLength(500)] public string ArchiveReason { get; set; } = string.Empty;
    [MaxLength(20)] public string PendingArchiveAction { get; set; } = string.Empty;
    public DateTime? ArchiveRequestedAtUtc { get; set; }
    public string? ArchiveRequestedByUserId { get; set; }
    public ICollection<CmsPage> Pages { get; set; } = new List<CmsPage>();
    public ICollection<MediaAsset> MediaAssets { get; set; } = new List<MediaAsset>();
    public ICollection<MonitoringIncident> Incidents { get; set; } = new List<MonitoringIncident>();
    public ManagedSiteProfile? ManagedProfile { get; set; }
}
