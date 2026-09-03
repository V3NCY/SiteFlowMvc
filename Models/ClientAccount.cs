using System.ComponentModel.DataAnnotations;

namespace SiteFlow.Models;

public class ClientAccount
{
    public int Id { get; set; }
    [Required, MaxLength(160)] public string CompanyName { get; set; } = string.Empty;
    [Required, MaxLength(120)] public string Slug { get; set; } = string.Empty;
    [MaxLength(180)] public string ContactName { get; set; } = string.Empty;
    [MaxLength(180)] public string ContactEmail { get; set; } = string.Empty;
    [MaxLength(40)] public string ContactPhone { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public ICollection<Website> Websites { get; set; } = new List<Website>();
    public ICollection<ClientMembership> Memberships { get; set; } = new List<ClientMembership>();
}
