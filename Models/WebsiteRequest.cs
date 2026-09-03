using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SiteFlow.Models;

public class WebsiteRequest
{
    public int Id { get; set; }
    [Required, MaxLength(160)] public string CompanyName { get; set; } = string.Empty;
    [MaxLength(40)] public string NeispuoCode { get; set; } = string.Empty;
    [MaxLength(160)] public string ContactName { get; set; } = string.Empty;
    [Required, EmailAddress, MaxLength(180)] public string Email { get; set; } = string.Empty;
    [MaxLength(40)] public string Phone { get; set; } = string.Empty;
    [MaxLength(100)] public string WebsiteType { get; set; } = string.Empty;
    [MaxLength(80)] public string DomainChoice { get; set; } = string.Empty;
    [NotMapped]
    public bool NeedsDomainHelp =>
        DomainChoice.Contains("помощ", StringComparison.OrdinalIgnoreCase) ||
        DomainChoice.Contains("консултация", StringComparison.OrdinalIgnoreCase) ||
        DomainChoice.Contains("не съм сигур", StringComparison.OrdinalIgnoreCase);
    [MaxLength(180)] public string DomainName { get; set; } = string.Empty;
    [MaxLength(40)] public string Languages { get; set; } = "BG";
    [MaxLength(2000)] public string Notes { get; set; } = string.Empty;
    public int? WebsiteTemplateId { get; set; }
    public WebsiteTemplate? WebsiteTemplate { get; set; }
    public int? WebsiteId { get; set; }
    public RequestStatus Status { get; set; } = RequestStatus.Waiting;
    public string? AssignedToUserId { get; set; }
    public ApplicationUser? AssignedToUser { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public bool IsArchived { get; set; }
    public bool IsDeleted { get; set; }
    public DateTime? ArchivedAtUtc { get; set; }
    public string? ArchivedByUserId { get; set; }
    [MaxLength(500)] public string ArchiveReason { get; set; } = string.Empty;
    [MaxLength(20)] public string PendingArchiveAction { get; set; } = string.Empty;
    public DateTime? ArchiveRequestedAtUtc { get; set; }
    public string? ArchiveRequestedByUserId { get; set; }
}
