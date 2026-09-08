using System.ComponentModel.DataAnnotations;

namespace SiteFlow.Models;

public class CmsPage
{
    public int Id { get; set; }
    public int WebsiteId { get; set; }
    public Website Website { get; set; } = null!;
    [Required, MaxLength(180)] public string Title { get; set; } = string.Empty;
    [MaxLength(180)] public string Slug { get; set; } = string.Empty;
    [MaxLength(10000)] public string BodyHtml { get; set; } = string.Empty;
    public ContentStatus Status { get; set; } = ContentStatus.Draft;
    [MaxLength(180)] public string MetaTitle { get; set; } = string.Empty;
    [MaxLength(320)] public string MetaDescription { get; set; } = string.Empty;
    public bool NoIndex { get; set; }
    public int MenuOrder { get; set; }
    public int? ParentPageId { get; set; }
    public bool ShowInMenu { get; set; } = true;
    [MaxLength(10)] public string Language { get; set; } = "bg";
    [MaxLength(220)] public string MigrationSourceKey { get; set; } = string.Empty;
    [MaxLength(64)] public string MigrationSourceHash { get; set; } = string.Empty;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
    public string? UpdatedByUserId { get; set; }
}
