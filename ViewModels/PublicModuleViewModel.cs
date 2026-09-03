using SiteFlow.Models;

namespace SiteFlow.ViewModels;

public class PublicModuleViewModel
{
    public ClientAccount Client { get; set; } = null!;
    public Website Website { get; set; } = null!;
    public string Type { get; set; } = "News";
    public List<CmsPage> NavigationPages { get; set; } = new();
    public List<string> AvailableModules { get; set; } = new();
    public List<PortalContentItem> Items { get; set; } = new();
    public PortalContentItem? CurrentItem { get; set; }
}
