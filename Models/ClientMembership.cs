using System.ComponentModel.DataAnnotations;

namespace SiteFlow.Models;

public class ClientMembership
{
    public int Id { get; set; }
    public int ClientAccountId { get; set; }
    public ClientAccount ClientAccount { get; set; } = null!;
    [Required] public string UserId { get; set; } = string.Empty;
    public ApplicationUser User { get; set; } = null!;
    [MaxLength(40)] public string ClientRole { get; set; } = "Editor";
}
