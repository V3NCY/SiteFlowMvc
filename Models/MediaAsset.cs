using System.ComponentModel.DataAnnotations;

namespace SiteFlow.Models;

public class MediaAsset
{
    public const string InternalDocumentsFolder = "Вътрешни документи";

    public int Id { get; set; }
    public int WebsiteId { get; set; }
    public Website Website { get; set; } = null!;
    [Required, MaxLength(220)] public string FileName { get; set; } = string.Empty;
    [MaxLength(500)] public string Url { get; set; } = string.Empty;
    [MaxLength(120)] public string ContentType { get; set; } = string.Empty;
    public long SizeBytes { get; set; }
    public bool IsOptimized { get; set; }
    [MaxLength(120)] public string Folder { get; set; } = "Общи";
    [MaxLength(300)] public string Tags { get; set; } = string.Empty;
    [MaxLength(300)] public string AltText { get; set; } = string.Empty;
    public DateTime UploadedAtUtc { get; set; } = DateTime.UtcNow;
}
