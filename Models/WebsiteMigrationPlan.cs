using System.ComponentModel.DataAnnotations;

namespace SiteFlow.Models;

public class WebsiteMigrationPlan
{
    public int Id { get; set; }
    public int WebsiteId { get; set; }
    public Website Website { get; set; } = null!;
    [MaxLength(500)] public string SourceUrl { get; set; } = string.Empty;
    [MaxLength(40)] public string Platform { get; set; } = "WordPress";
    [MaxLength(40)] public string Status { get; set; } = "Планиране";
    [MaxLength(180)] public string TestDomain { get; set; } = string.Empty;
    [MaxLength(180)] public string ProductionDomain { get; set; } = string.Empty;
    public int ImportedPages { get; set; }
    public int ImportedMedia { get; set; }
    public DateTime? LastImportAtUtc { get; set; }
    [MaxLength(2000)] public string Notes { get; set; } = string.Empty;
    public string? UpdatedByUserId { get; set; }
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}
