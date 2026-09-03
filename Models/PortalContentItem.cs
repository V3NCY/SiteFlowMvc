using System.ComponentModel.DataAnnotations;

namespace SiteFlow.Models;

public class PortalContentItem
{
    public int Id { get; set; }
    public int WebsiteId { get; set; }
    public Website Website { get; set; } = null!;
    [Required, MaxLength(20)] public string Type { get; set; } = "News";
    [Required, MaxLength(180)] public string Title { get; set; } = string.Empty;
    [Required, MaxLength(180)] public string Slug { get; set; } = string.Empty;
    [MaxLength(100)] public string Category { get; set; } = string.Empty;
    [MaxLength(500)] public string Summary { get; set; } = string.Empty;
    [MaxLength(10000)] public string BodyHtml { get; set; } = string.Empty;
    [MaxLength(500)] public string FeaturedImageUrl { get; set; } = string.Empty;
    [MaxLength(500)] public string AttachmentUrl { get; set; } = string.Empty;
    [MaxLength(220)] public string AttachmentName { get; set; } = string.Empty;
    public DateTime? EventStartUtc { get; set; }
    public DateTime? EventEndUtc { get; set; }
    public DateTime? PublishedAtUtc { get; set; }
    public ContentStatus Status { get; set; } = ContentStatus.Draft;
    public bool IsFeatured { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
    public string? UpdatedByUserId { get; set; }
}
