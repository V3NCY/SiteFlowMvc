using System.ComponentModel.DataAnnotations;

namespace SiteFlow.Models;

public class LaunchChecklistItem
{
    public int Id { get; set; }
    public int WebsiteId { get; set; }
    public Website Website { get; set; } = null!;
    [Required, MaxLength(80)] public string Key { get; set; } = string.Empty;
    [Required, MaxLength(180)] public string Label { get; set; } = string.Empty;
    [MaxLength(40)] public string Team { get; set; } = string.Empty;
    public bool IsRequired { get; set; } = true;
    public bool IsComplete { get; set; }
    [MaxLength(500)] public string Notes { get; set; } = string.Empty;
    public string? CompletedByUserId { get; set; }
    public DateTime? CompletedAtUtc { get; set; }
    public int SortOrder { get; set; }
}
