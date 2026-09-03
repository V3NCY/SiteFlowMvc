using SiteFlow.Models;
namespace SiteFlow.ViewModels;
public class ClientDashboardViewModel
{
    public ClientAccount Client { get; set; } = null!;
    public Website Website { get; set; } = null!;
    public int PublishedPages { get; set; }
    public int DraftPages { get; set; }
    public int MediaCount { get; set; }
    public int FormSubmissions { get; set; }
    public int UnprocessedSubmissions { get; set; }
    public int NewsCount { get; set; }
    public int EventCount { get; set; }
    public int DocumentCount { get; set; }
    public int StructuredDrafts { get; set; }
    public string CurrentUserName { get; set; } = string.Empty;
    public string CurrentRole { get; set; } = string.Empty;
    public List<CmsPage> RecentPages { get; set; } = new();
    public List<FormSubmission> RecentSubmissions { get; set; } = new();
    public List<PortalContentItem> RecentContent { get; set; } = new();
    public List<CmsAuditEntry> RecentActivity { get; set; } = new();
}
