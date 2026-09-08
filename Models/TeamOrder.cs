using System.ComponentModel.DataAnnotations;

namespace SiteFlow.Models;

public class TeamOrder
{
    public int Id { get; set; }
    [Required, MaxLength(220)] public string Title { get; set; } = string.Empty;
    [MaxLength(2000)] public string Notes { get; set; } = string.Empty;
    public int? ClientAccountId { get; set; }
    public ClientAccount? ClientAccount { get; set; }
    [Required] public string AssignedToUserId { get; set; } = string.Empty;
    public ApplicationUser AssignedToUser { get; set; } = null!;
    public WorkPriority Priority { get; set; } = WorkPriority.Normal;
    public WorkStatus Status { get; set; } = WorkStatus.Queued;
    public DateTime? DueAtUtc { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public bool IsArchived { get; set; }
    public bool IsDeleted { get; set; }
    public DateTime? ArchivedAtUtc { get; set; }
    public string? ArchivedByUserId { get; set; }
}
