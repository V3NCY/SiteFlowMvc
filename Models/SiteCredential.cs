using System.ComponentModel.DataAnnotations;

namespace SiteFlow.Models;

/// <summary>A stored login for a client's site (hosting, WordPress, domain, e-mail...). The password is encrypted with ASP.NET Data Protection.</summary>
public class SiteCredential
{
    public int Id { get; set; }
    public int WebsiteId { get; set; }
    public Website Website { get; set; } = null!;
    [Required, MaxLength(120)] public string Label { get; set; } = string.Empty;
    [MaxLength(500)] public string LoginUrl { get; set; } = string.Empty;
    [MaxLength(200)] public string Username { get; set; } = string.Empty;
    public string ProtectedPassword { get; set; } = string.Empty;
    [MaxLength(1000)] public string Notes { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
    [MaxLength(160)] public string UpdatedByName { get; set; } = string.Empty;
}
