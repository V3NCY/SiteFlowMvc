using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SiteFlow.Data;
using SiteFlow.Models;

namespace SiteFlow.Services;

public class CmsOperationsService : ICmsOperationsService
{
    private readonly ApplicationDbContext _db;

    public CmsOperationsService(ApplicationDbContext db)
    {
        _db = db;
    }

    public Task CaptureRevisionAsync(CmsPage page, string? userId, string action, CancellationToken cancellationToken = default)
    {
        _db.CmsPageRevisions.Add(new CmsPageRevision
        {
            WebsiteId = page.WebsiteId,
            CmsPageId = page.Id,
            Title = page.Title,
            Slug = page.Slug,
            BodyHtml = page.BodyHtml,
            Status = page.Status,
            MetaTitle = page.MetaTitle,
            MetaDescription = page.MetaDescription,
            NoIndex = page.NoIndex,
            Language = page.Language,
            Action = action,
            CreatedByUserId = userId,
            CreatedAtUtc = DateTime.UtcNow
        });
        return Task.CompletedTask;
    }

    public async Task LogAsync(int websiteId, string? userId, string action, string entityType, string entityName, string details, CancellationToken cancellationToken = default)
    {
        var displayName = string.IsNullOrWhiteSpace(userId)
            ? "Система"
            : await _db.Users.Where(x => x.Id == userId).Select(x => x.DisplayName).FirstOrDefaultAsync(cancellationToken) ?? "Потребител";
        _db.CmsAuditEntries.Add(new CmsAuditEntry
        {
            WebsiteId = websiteId,
            UserId = userId,
            UserDisplayName = displayName,
            Action = action,
            EntityType = entityType,
            EntityName = entityName,
            Details = details,
            CreatedAtUtc = DateTime.UtcNow
        });
    }

    public async Task<BackupSnapshot> CreateBackupAsync(int websiteId, string reason, string? userId, CancellationToken cancellationToken = default)
    {
        var website = await _db.Websites.AsNoTracking().FirstAsync(x => x.Id == websiteId, cancellationToken);
        var pages = await _db.CmsPages.AsNoTracking().Where(x => x.WebsiteId == websiteId).OrderBy(x => x.MenuOrder).ThenBy(x => x.Id).ToListAsync(cancellationToken);
        var snapshot = new WebsiteSnapshot(
            website.Name,
            website.Domain,
            website.CheckUrl,
            website.WebsiteTemplateId,
            website.Status,
            website.DefaultLanguage,
            website.ClientEditingMode,
            website.MaintenanceMode,
            website.IsMonitoringEnabled,
            pages.Select(x => new PageSnapshot(x.Id, x.Title, x.Slug, x.BodyHtml, x.Status, x.MetaTitle, x.MetaDescription, x.NoIndex, x.MenuOrder, x.ParentPageId, x.ShowInMenu, x.Language)).ToList());

        var backup = new BackupSnapshot
        {
            WebsiteId = websiteId,
            Label = $"CMS-{DateTime.Now:yyyyMMdd-HHmmss}",
            Reason = string.IsNullOrWhiteSpace(reason) ? "Ръчно създаден архив" : reason.Trim(),
            SnapshotJson = JsonSerializer.Serialize(snapshot),
            PageCount = pages.Count,
            CreatedByUserId = userId,
            CreatedAtUtc = DateTime.UtcNow
        };
        _db.BackupSnapshots.Add(backup);
        await LogAsync(websiteId, userId, "Създаден архив", "Архив", backup.Label, backup.Reason, cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);
        return backup;
    }

    public async Task<bool> RestoreBackupAsync(int backupId, string? userId, CancellationToken cancellationToken = default)
    {
        var backup = await _db.BackupSnapshots.FirstOrDefaultAsync(x => x.Id == backupId, cancellationToken);
        if (backup is null || string.IsNullOrWhiteSpace(backup.SnapshotJson)) return false;
        var snapshot = JsonSerializer.Deserialize<WebsiteSnapshot>(backup.SnapshotJson);
        if (snapshot is null) return false;

        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        await CreateBackupAsync(backup.WebsiteId, $"Автоматичен архив преди възстановяване на {backup.Label}", userId, cancellationToken);

        var website = await _db.Websites.FirstAsync(x => x.Id == backup.WebsiteId, cancellationToken);
        website.Name = snapshot.Name;
        website.Domain = snapshot.Domain;
        website.CheckUrl = snapshot.CheckUrl;
        website.WebsiteTemplateId = snapshot.WebsiteTemplateId;
        website.Status = snapshot.Status;
        website.DefaultLanguage = snapshot.DefaultLanguage;
        website.ClientEditingMode = snapshot.ClientEditingMode;
        website.MaintenanceMode = snapshot.MaintenanceMode;
        website.IsMonitoringEnabled = snapshot.IsMonitoringEnabled;

        var currentPages = await _db.CmsPages.Where(x => x.WebsiteId == backup.WebsiteId).ToListAsync(cancellationToken);
        _db.CmsPages.RemoveRange(currentPages);
        await _db.SaveChangesAsync(cancellationToken);
        var restoredPages = snapshot.Pages.Select(x => new CmsPage
        {
            WebsiteId = backup.WebsiteId,
            Title = x.Title,
            Slug = x.Slug,
            BodyHtml = x.BodyHtml,
            Status = x.Status,
            MetaTitle = x.MetaTitle,
            MetaDescription = x.MetaDescription,
            NoIndex = x.NoIndex,
            MenuOrder = x.MenuOrder,
            ParentPageId = null,
            ShowInMenu = x.ShowInMenu,
            Language = x.Language,
            UpdatedAtUtc = DateTime.UtcNow,
            UpdatedByUserId = userId
        }).ToList();
        _db.CmsPages.AddRange(restoredPages);
        await _db.SaveChangesAsync(cancellationToken);
        var restoredIds = snapshot.Pages.Zip(restoredPages).ToDictionary(x => x.First.Id, x => x.Second.Id);
        for (var index = 0; index < snapshot.Pages.Count; index++)
        {
            var oldParentId = snapshot.Pages[index].ParentPageId;
            if (oldParentId.HasValue && restoredIds.TryGetValue(oldParentId.Value, out var newParentId))
                restoredPages[index].ParentPageId = newParentId;
        }
        await LogAsync(backup.WebsiteId, userId, "Възстановен архив", "Архив", backup.Label, $"Възстановени {snapshot.Pages.Count} страници.", cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task<CmsPage?> RestoreRevisionAsync(int revisionId, string? userId, CancellationToken cancellationToken = default)
    {
        var revision = await _db.CmsPageRevisions.FirstOrDefaultAsync(x => x.Id == revisionId, cancellationToken);
        if (revision is null) return null;
        var page = await _db.CmsPages.FirstOrDefaultAsync(x => x.Id == revision.CmsPageId && x.WebsiteId == revision.WebsiteId, cancellationToken);
        if (page is null) return null;

        await CaptureRevisionAsync(page, userId, "Преди възстановяване");
        page.Title = revision.Title;
        page.Slug = revision.Slug;
        page.BodyHtml = revision.BodyHtml;
        page.Status = revision.Status;
        page.MetaTitle = revision.MetaTitle;
        page.MetaDescription = revision.MetaDescription;
        page.NoIndex = revision.NoIndex;
        page.Language = revision.Language;
        page.UpdatedAtUtc = DateTime.UtcNow;
        page.UpdatedByUserId = userId;
        await LogAsync(page.WebsiteId, userId, "Възстановена версия", "Страница", page.Title, $"Версия от {revision.CreatedAtUtc.ToLocalTime():g}", cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);
        return page;
    }

    private sealed record WebsiteSnapshot(
        string Name,
        string Domain,
        string CheckUrl,
        int? WebsiteTemplateId,
        WebsiteStatus Status,
        string DefaultLanguage,
        string ClientEditingMode,
        bool MaintenanceMode,
        bool IsMonitoringEnabled,
        List<PageSnapshot> Pages);

    private sealed record PageSnapshot(
        int Id,
        string Title,
        string Slug,
        string BodyHtml,
        ContentStatus Status,
        string MetaTitle,
        string MetaDescription,
        bool NoIndex,
        int MenuOrder,
        int? ParentPageId,
        bool ShowInMenu,
        string Language);
}
