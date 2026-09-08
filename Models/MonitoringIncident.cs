using System.ComponentModel.DataAnnotations;

namespace SiteFlow.Models;

public class MonitoringIncident
{
    public int Id { get; set; }
    public int WebsiteId { get; set; }
    public Website Website { get; set; } = null!;
    [Required, MaxLength(220)] public string Title { get; set; } = string.Empty;
    [MaxLength(3000)] public string Description { get; set; } = string.Empty;
    [MaxLength(3000)] public string AiDiagnosis { get; set; } = string.Empty;
    [MaxLength(3000)] public string InternalNotes { get; set; } = string.Empty;
    [MaxLength(80)] public string Category { get; set; } = "General";
    public IncidentSeverity Severity { get; set; } = IncidentSeverity.Warning;
    public IncidentStatus Status { get; set; } = IncidentStatus.Open;
    public string? AssignedToUserId { get; set; }
    public ApplicationUser? AssignedToUser { get; set; }
    public DateTime DetectedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? ResolvedAtUtc { get; set; }
}
