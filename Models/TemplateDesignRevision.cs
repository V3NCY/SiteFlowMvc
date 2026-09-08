using System.ComponentModel.DataAnnotations;

namespace SiteFlow.Models;

public class TemplateDesignRevision
{
    public int Id { get; set; }
    public int WebsiteTemplateId { get; set; }
    public WebsiteTemplate WebsiteTemplate { get; set; } = null!;
    public string DesignHtml { get; set; } = string.Empty;
    public string DesignCss { get; set; } = string.Empty;
    public string DesignJavaScript { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public string? CreatedByUserId { get; set; }
    [MaxLength(160)] public string CreatedByName { get; set; } = string.Empty;
}
