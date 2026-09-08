using System.ComponentModel.DataAnnotations;

namespace SiteFlow.Models;

public class PaymentRecord
{
    public int Id { get; set; }
    public int ManagedSiteProfileId { get; set; }
    public ManagedSiteProfile ManagedSiteProfile { get; set; } = null!;
    public DateTime PaidOn { get; set; }
    public DateTime PaidThroughDate { get; set; }
    public decimal? Amount { get; set; }
    [MaxLength(10)] public string Currency { get; set; } = "EUR";
    [MaxLength(500)] public string Note { get; set; } = string.Empty;
    public string? RecordedByUserId { get; set; }
    [MaxLength(160)] public string RecordedByName { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
