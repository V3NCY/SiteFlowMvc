using System.ComponentModel.DataAnnotations;

namespace SiteFlow.Models;

public class FormSubmission
{
    public int Id { get; set; }
    public int WebsiteId { get; set; }
    public Website Website { get; set; } = null!;
    [Required, MaxLength(120)] public string FormName { get; set; } = "Contact";
    [MaxLength(160)] public string SubmitterName { get; set; } = string.Empty;
    [MaxLength(180)] public string Email { get; set; } = string.Empty;
    [MaxLength(5000)] public string PayloadJson { get; set; } = "{}";
    public bool IsSpam { get; set; }
    [MaxLength(30)] public string Status { get; set; } = "New";
    [MaxLength(1000)] public string InternalNotes { get; set; } = string.Empty;
    public DateTime? HandledAtUtc { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
