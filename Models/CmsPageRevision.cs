using System.ComponentModel.DataAnnotations;

namespace SiteFlow.Models;

public class CmsPageRevision
{
    public int Id { get; set; }
    public int WebsiteId { get; set; }
    public int CmsPageId { get; set; }
    [MaxLength(180)] public string Title { get; set; } = string.Empty;
    [MaxLength(180)] public string Slug { get; set; } = string.Empty;
    [MaxLength(10000)] public string BodyHtml { get; set; } = string.Empty;
    public ContentStatus Status { get; set; }
    [MaxLength(180)] public string MetaTitle { get; set; } = string.Empty;
    [MaxLength(320)] public string MetaDescription { get; set; } = string.Empty;
    public bool NoIndex { get; set; }
    [MaxLength(10)] public string Language { get; set; } = "bg";
    [MaxLength(80)] public string Action { get; set; } = "Редакция";
    public string? CreatedByUserId { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
