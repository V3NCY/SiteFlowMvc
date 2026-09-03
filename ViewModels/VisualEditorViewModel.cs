using SiteFlow.Models;

namespace SiteFlow.ViewModels;

public class VisualEditorViewModel
{
    public ClientAccount Client { get; set; } = null!;
    public Website Website { get; set; } = null!;
    public CmsPage Page { get; set; } = null!;
    public List<CmsPage> Pages { get; set; } = new();
    public List<MediaAsset> MediaAssets { get; set; } = new();
    public List<WebsiteTemplate> Templates { get; set; } = new();
    public bool IsSuperAdmin { get; set; }
    public int ClientUsersCount { get; set; }
    public int OpenIncidentsCount { get; set; }
}
