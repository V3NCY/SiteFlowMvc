using System.ComponentModel.DataAnnotations;

namespace SiteFlow.Models;

public class ManagedSiteProfile
{
    public int Id { get; set; }
    public int WebsiteId { get; set; }
    public Website Website { get; set; } = null!;
    public int SourceNumber { get; set; }
    [MaxLength(180)] public string Location { get; set; } = string.Empty;
    [MaxLength(120)] public string Region { get; set; } = string.Empty;
    [MaxLength(60)] public string Bulstat { get; set; } = string.Empty;
    [MaxLength(60)] public string NeispuoCode { get; set; } = string.Empty;
    [MaxLength(120)] public string PackageName { get; set; } = string.Empty;
    [MaxLength(120)] public string HostingSpace { get; set; } = string.Empty;
    [MaxLength(160)] public string Salesperson { get; set; } = string.Empty;
    [MaxLength(180)] public string ContractReference { get; set; } = string.Empty;
    [MaxLength(180)] public string SelectedTemplate { get; set; } = string.Empty;
    [MaxLength(180)] public string LastUpdatedText { get; set; } = string.Empty;
    [MaxLength(120)] public string ManagementMode { get; set; } = string.Empty;
    [MaxLength(500)] public string Phone { get; set; } = string.Empty;
    [MaxLength(500)] public string ClientEmail { get; set; } = string.Empty;
    [MaxLength(500)] public string OfficialDomainRaw { get; set; } = string.Empty;
    [MaxLength(500)] public string TestDomain { get; set; } = string.Empty;
    [MaxLength(500)] public string PreviousSite { get; set; } = string.Empty;
    [MaxLength(180)] public string RenewalDate { get; set; } = string.Empty;
    [MaxLength(180)] public string PaidUntil { get; set; } = string.Empty;
    public DateTime? PaidThroughDate { get; set; }
    [MaxLength(180)] public string MonthlyFeeText { get; set; } = string.Empty;
    public string RawDataJson { get; set; } = "{}";
    public string ProtectedCredentials { get; set; } = string.Empty;
    public DateTime ImportedAtUtc { get; set; } = DateTime.UtcNow;
    public ICollection<PaymentRecord> PaymentRecords { get; set; } = new List<PaymentRecord>();
}
