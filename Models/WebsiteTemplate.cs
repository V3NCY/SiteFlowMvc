using System.ComponentModel.DataAnnotations;

namespace SiteFlow.Models;

public class WebsiteTemplate
{
    public int Id { get; set; }
    [Required, MaxLength(120)] public string Name { get; set; } = string.Empty;
    [Required, MaxLength(120)] public string Slug { get; set; } = string.Empty;
    [MaxLength(100)] public string Industry { get; set; } = string.Empty;
    [MaxLength(500)] public string PreviewUrl { get; set; } = string.Empty;
    [MaxLength(1000)] public string Description { get; set; } = string.Empty;
    [MaxLength(500)] public string MatchingKeywords { get; set; } = string.Empty;
    [MaxLength(30)] public string Accent { get; set; } = "#4f46e5";
    public bool IsPublished { get; set; } = true;
    public int SelectionCount { get; set; }
}
