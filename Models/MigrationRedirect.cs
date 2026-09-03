using System.ComponentModel.DataAnnotations;

namespace SiteFlow.Models;

public class MigrationRedirect
{
    public int Id { get; set; }
    public int WebsiteId { get; set; }
    public Website Website { get; set; } = null!;
    [Required, MaxLength(500)] public string SourcePath { get; set; } = string.Empty;
    [Required, MaxLength(500)] public string TargetPath { get; set; } = string.Empty;
    public int HttpStatus { get; set; } = 301;
    public bool IsActive { get; set; } = true;
}
