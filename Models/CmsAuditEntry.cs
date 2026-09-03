using System.ComponentModel.DataAnnotations;

namespace SiteFlow.Models;

public class CmsAuditEntry
{
    public int Id { get; set; }
    public int WebsiteId { get; set; }
    public string? UserId { get; set; }
    [MaxLength(120)] public string UserDisplayName { get; set; } = string.Empty;
    [MaxLength(80)] public string Action { get; set; } = string.Empty;
    [MaxLength(80)] public string EntityType { get; set; } = string.Empty;
    [MaxLength(180)] public string EntityName { get; set; } = string.Empty;
    [MaxLength(1000)] public string Details { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
