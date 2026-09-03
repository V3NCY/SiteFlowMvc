using System.ComponentModel.DataAnnotations;

namespace SiteFlow.Models;

public class BackupSnapshot
{
    public int Id { get; set; }
    public int WebsiteId { get; set; }
    public Website Website { get; set; } = null!;
    [Required, MaxLength(140)] public string Label { get; set; } = string.Empty;
    [MaxLength(300)] public string Reason { get; set; } = string.Empty;
    public string SnapshotJson { get; set; } = string.Empty;
    public int PageCount { get; set; }
    public string? CreatedByUserId { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
