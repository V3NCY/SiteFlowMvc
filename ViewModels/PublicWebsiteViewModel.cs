using SiteFlow.Models;

namespace SiteFlow.ViewModels;

public class PublicWebsiteViewModel
{
    public ClientAccount Client { get; set; } = null!;
    public Website Website { get; set; } = null!;
    public CmsPage CurrentPage { get; set; } = null!;
    public List<CmsPage> NavigationPages { get; set; } = new();
    public List<CmsPage> LanguagePages { get; set; } = new();
    public bool IsPreview { get; set; }
    public List<string> AvailableModules { get; set; } = new();
}
