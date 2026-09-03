using SiteFlow.Models;

namespace SiteFlow.ViewModels;

public class ContentHubViewModel
{
    public ClientAccount Client { get; set; } = null!;
    public Website Website { get; set; } = null!;
    public string Type { get; set; } = "News";
    public PortalContentItem? EditingItem { get; set; }
    public List<PortalContentItem> Items { get; set; } = new();
    public List<MediaAsset> Images { get; set; } = new();
    public bool CanEdit { get; set; }
    public int NewsCount { get; set; }
    public int EventCount { get; set; }
    public int DocumentCount { get; set; }
}
