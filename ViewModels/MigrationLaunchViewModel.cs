using SiteFlow.Models;

namespace SiteFlow.ViewModels;

public class MigrationLaunchViewModel
{
    public Website Website { get; set; } = null!;
    public WebsiteMigrationPlan Plan { get; set; } = null!;
    public WebsiteRequest? Request { get; set; }
    public List<Website> Websites { get; set; } = new();
    public List<MigrationRedirect> Redirects { get; set; } = new();
    public List<LaunchChecklistItem> Checklist { get; set; } = new();
    public List<CmsAuditEntry> AuditEntries { get; set; } = new();
    public bool CanPublish { get; set; }
    public int RequiredCount => Checklist.Count(x => x.IsRequired);
    public int CompletedRequiredCount => Checklist.Count(x => x.IsRequired && x.IsComplete);
    public bool IsReadyToPublish => RequiredCount > 0 && CompletedRequiredCount == RequiredCount && !string.IsNullOrWhiteSpace(Plan.ProductionDomain);
}
