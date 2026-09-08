using System.ComponentModel.DataAnnotations;

namespace SiteFlow.Models;

public class SavedAdminSearch
{
    public int Id { get; set; }
    [Required] public string UserId { get; set; } = string.Empty;
    public ApplicationUser User { get; set; } = null!;
    [Required, MaxLength(80)] public string Name { get; set; } = string.Empty;
    [Required, MaxLength(180)] public string Query { get; set; } = string.Empty;
    [Required, MaxLength(30)] public string Scope { get; set; } = "all";
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
