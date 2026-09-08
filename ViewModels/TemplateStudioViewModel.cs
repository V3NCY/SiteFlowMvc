using SiteFlow.Models;

namespace SiteFlow.ViewModels;

public class TemplateStudioViewModel
{
    public WebsiteTemplate Template { get; set; } = null!;
    public List<TemplateDesignRevision> Revisions { get; set; } = new();
}
