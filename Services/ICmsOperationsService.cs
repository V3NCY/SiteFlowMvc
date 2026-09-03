using SiteFlow.Models;

namespace SiteFlow.Services;

public interface ICmsOperationsService
{
    Task CaptureRevisionAsync(CmsPage page, string? userId, string action, CancellationToken cancellationToken = default);
    Task LogAsync(int websiteId, string? userId, string action, string entityType, string entityName, string details, CancellationToken cancellationToken = default);
    Task<BackupSnapshot> CreateBackupAsync(int websiteId, string reason, string? userId, CancellationToken cancellationToken = default);
    Task<bool> RestoreBackupAsync(int backupId, string? userId, CancellationToken cancellationToken = default);
    Task<CmsPage?> RestoreRevisionAsync(int revisionId, string? userId, CancellationToken cancellationToken = default);
}
