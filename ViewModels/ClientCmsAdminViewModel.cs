using SiteFlow.Models;
namespace SiteFlow.ViewModels;
public class ClientCmsAdminViewModel
{
    public List<ClientAccount> Clients { get; set; } = new();
    public List<WebsiteTemplate> Templates { get; set; } = new();
    public ClientAccount? SelectedClient { get; set; }
    public Website? Website { get; set; }
    public int PublishedPages { get; set; }
    public int MediaCount { get; set; }
    public int ClientUsers { get; set; }
    public List<ClientMembership> Memberships { get; set; } = new();
    public List<CmsPage> Pages { get; set; } = new();
    public List<MediaAsset> MediaAssets { get; set; } = new();
    public List<FormSubmission> RecentSubmissions { get; set; } = new();
    public List<BackupSnapshot> Backups { get; set; } = new();
    public List<CmsAuditEntry> AuditEntries { get; set; } = new();
    public Dictionary<int, int> RevisionCounts { get; set; } = new();
}
