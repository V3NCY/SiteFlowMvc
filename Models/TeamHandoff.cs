using System.ComponentModel.DataAnnotations;

namespace SiteFlow.Models;

public class TeamHandoff
{
    public int Id { get; set; }
    public int? WebsiteRequestId { get; set; }
    public WebsiteRequest? WebsiteRequest { get; set; }
    public int? WebsiteId { get; set; }
    public Website? Website { get; set; }
    public int? ClientAccountId { get; set; }
    public ClientAccount? ClientAccount { get; set; }
    [Required] public string FromUserId { get; set; } = string.Empty;
    public ApplicationUser FromUser { get; set; } = null!;
    [Required] public string ToUserId { get; set; } = string.Empty;
    public ApplicationUser ToUser { get; set; } = null!;
    [MaxLength(40)] public string FromRole { get; set; } = string.Empty;
    [MaxLength(40)] public string ToRole { get; set; } = string.Empty;
    [Required, MaxLength(220)] public string Title { get; set; } = string.Empty;
    [MaxLength(2000)] public string Instructions { get; set; } = string.Empty;
    [MaxLength(1000)] public string ResponseNote { get; set; } = string.Empty;
    public WorkPriority Priority { get; set; } = WorkPriority.Normal;
    public HandoffStatus Status { get; set; } = HandoffStatus.Pending;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? DueAtUtc { get; set; }
    public DateTime? AcceptedAtUtc { get; set; }
    public DateTime? CompletedAtUtc { get; set; }
}
