using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SiteFlow.Data;
using SiteFlow.Models;
using SiteFlow.Services;
using SiteFlow.ViewModels;

namespace SiteFlow.Areas.Client.Controllers;

[Area("Client"), Authorize(Roles = "Client"), RequiresService(RequiresServiceAttribute.ContentTypeFeature)]
public class ContentController : Controller
{
    private static readonly HashSet<string> DocumentExtensions = new(StringComparer.OrdinalIgnoreCase) { ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx", ".txt", ".zip" };
    private const long MaxDocumentBytes = 50 * 1024 * 1024;
    private readonly ApplicationDbContext _db;
    private readonly ICurrentClientService _currentClient;
    private readonly ICmsOperationsService _cmsOperations;
    private readonly IWebHostEnvironment _environment;

    public ContentController(ApplicationDbContext db, ICurrentClientService currentClient, ICmsOperationsService cmsOperations, IWebHostEnvironment environment)
    {
        _db = db;
        _currentClient = currentClient;
        _cmsOperations = cmsOperations;
        _environment = environment;
    }

    public async Task<IActionResult> Index(string? type, int? editId)
    {
        var client = await _currentClient.GetCurrentClientAsync();
        var website = await _currentClient.GetPrimaryWebsiteAsync();
        if (client is null || website is null) return NotFound();
        var normalizedType = NormalizeType(type);
        var items = await _db.PortalContentItems
            .Where(x => x.WebsiteId == website.Id && x.Type == normalizedType && x.Status != ContentStatus.Archived)
            .OrderByDescending(x => x.IsFeatured)
            .ThenByDescending(x => x.Type == "Event" ? x.EventStartUtc : x.PublishedAtUtc ?? x.UpdatedAtUtc)
            .ToListAsync();
        var counts = await _db.PortalContentItems
            .Where(x => x.WebsiteId == website.Id && x.Status != ContentStatus.Archived)
            .GroupBy(x => x.Type)
            .Select(x => new { x.Key, Count = x.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count);

        return View(new ContentHubViewModel
        {
            Client = client,
            Website = website,
            Type = normalizedType,
            Items = items,
            EditingItem = editId.HasValue ? items.FirstOrDefault(x => x.Id == editId.Value) : null,
            Images = await _db.MediaAssets.Where(x => x.WebsiteId == website.Id && x.Folder != MediaAsset.InternalDocumentsFolder && x.ContentType.StartsWith("image")).OrderByDescending(x => x.UploadedAtUtc).Take(60).ToListAsync(),
            CanEdit = await CanEditContentAsync(client.Id),
            NewsCount = counts.GetValueOrDefault("News"),
            EventCount = counts.GetValueOrDefault("Event"),
            DocumentCount = counts.GetValueOrDefault("Document")
        });
    }

    [HttpPost, ValidateAntiForgeryToken, RequestSizeLimit(MaxDocumentBytes)]
    public async Task<IActionResult> Save(int id, string type, string title, string? slug, string? category, string? summary, string? bodyHtml,
        string? featuredImageUrl, IFormFile? documentFile, DateTime? eventStart, DateTime? eventEnd, ContentStatus status, bool isFeatured)
    {
        var client = await _currentClient.GetCurrentClientAsync();
        var website = await _currentClient.GetPrimaryWebsiteAsync();
        if (client is null || website is null) return NotFound();
        if (!await CanEditContentAsync(client.Id)) return Forbid();
        type = NormalizeType(type);
        if (string.IsNullOrWhiteSpace(title))
        {
            TempData["Toast"] = "Заглавието е задължително.";
            return RedirectToAction(nameof(Index), new { type, editId = id == 0 ? (int?)null : id });
        }

        var item = id == 0
            ? new PortalContentItem { WebsiteId = website.Id, Type = type, CreatedAtUtc = DateTime.UtcNow }
            : await _db.PortalContentItems.FirstOrDefaultAsync(x => x.Id == id && x.WebsiteId == website.Id && x.Type == type);
        if (item is null) return NotFound();

        var requestedSlug = Slugify(string.IsNullOrWhiteSpace(slug) ? title : slug);
        var baseSlug = requestedSlug;
        var suffix = 2;
        while (await _db.PortalContentItems.AnyAsync(x => x.WebsiteId == website.Id && x.Type == type && x.Id != id && x.Slug == requestedSlug))
            requestedSlug = $"{baseSlug}-{suffix++}";

        if (type == "Document" && documentFile is not null)
        {
            if (documentFile.Length == 0 || documentFile.Length > MaxDocumentBytes || !DocumentExtensions.Contains(Path.GetExtension(documentFile.FileName)))
            {
                TempData["Toast"] = "Документът трябва да е PDF, Office, TXT или ZIP файл до 50 MB.";
                return RedirectToAction(nameof(Index), new { type, editId = id == 0 ? (int?)null : id });
            }
            var extension = Path.GetExtension(documentFile.FileName).ToLowerInvariant();
            var relativeFolder = Path.Combine("uploads", website.Id.ToString(), "documents");
            var physicalFolder = Path.Combine(_environment.WebRootPath ?? Path.Combine(Directory.GetCurrentDirectory(), "wwwroot"), relativeFolder);
            Directory.CreateDirectory(physicalFolder);
            var storedName = $"{Guid.NewGuid():N}{extension}";
            await using var stream = System.IO.File.Create(Path.Combine(physicalFolder, storedName));
            await documentFile.CopyToAsync(stream);
            item.AttachmentUrl = $"/uploads/{website.Id}/documents/{storedName}";
            item.AttachmentName = TrimTo(Path.GetFileName(documentFile.FileName), 220);
        }

        var wasPublished = item.Status == ContentStatus.Published;
        item.Title = TrimTo(title, 180);
        item.Slug = requestedSlug;
        item.Category = TrimTo(category, 100);
        item.Summary = TrimTo(summary, 500);
        item.BodyHtml = TrimTo(SanitizeHtml(bodyHtml), 10000);
        item.FeaturedImageUrl = TrimTo(featuredImageUrl, 500);
        item.EventStartUtc = type == "Event" ? eventStart?.ToUniversalTime() : null;
        item.EventEndUtc = type == "Event" ? eventEnd?.ToUniversalTime() : null;
        item.Status = status is ContentStatus.Published && await CanPublishAsync(client.Id)
            ? ContentStatus.Published
            : ContentStatus.Draft;
        item.IsFeatured = isFeatured;
        item.UpdatedAtUtc = DateTime.UtcNow;
        item.UpdatedByUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (item.Status == ContentStatus.Published && !wasPublished) item.PublishedAtUtc = DateTime.UtcNow;
        if (id == 0) _db.PortalContentItems.Add(item);

        await _cmsOperations.LogAsync(website.Id, item.UpdatedByUserId, id == 0 ? $"Създадено: {TypeLabel(type)}" : $"Редактирано: {TypeLabel(type)}", TypeLabel(type), item.Title, DisplayLabels.ContentStatusLabel(item.Status));
        await _db.SaveChangesAsync();
        TempData["Toast"] = $"{TypeLabel(type)} „{item.Title}“ е запазено.";
        return RedirectToAction(nameof(Index), new { type });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SetStatus(int id, ContentStatus status)
    {
        var client = await _currentClient.GetCurrentClientAsync();
        var website = await _currentClient.GetPrimaryWebsiteAsync();
        if (client is null || website is null) return NotFound();
        if (!await CanEditContentAsync(client.Id)) return Forbid();
        if (status == ContentStatus.Published && !await CanPublishAsync(client.Id)) return Forbid();
        var item = await _db.PortalContentItems.FirstOrDefaultAsync(x => x.Id == id && x.WebsiteId == website.Id);
        if (item is null) return NotFound();
        item.Status = status == ContentStatus.Published ? ContentStatus.Published : ContentStatus.Draft;
        item.PublishedAtUtc = item.Status == ContentStatus.Published ? item.PublishedAtUtc ?? DateTime.UtcNow : null;
        item.UpdatedAtUtc = DateTime.UtcNow;
        item.UpdatedByUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        await _cmsOperations.LogAsync(website.Id, item.UpdatedByUserId, item.Status == ContentStatus.Published ? "Публикувано съдържание" : "Върнато в чернова", TypeLabel(item.Type), item.Title, string.Empty);
        await _db.SaveChangesAsync();
        TempData["Toast"] = item.Status == ContentStatus.Published ? "Съдържанието вече е видимо в сайта." : "Съдържанието е върнато в чернова.";
        return RedirectToAction(nameof(Index), new { type = item.Type });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Archive(int id)
    {
        var client = await _currentClient.GetCurrentClientAsync();
        var website = await _currentClient.GetPrimaryWebsiteAsync();
        if (client is null || website is null) return NotFound();
        if (!await CanEditContentAsync(client.Id)) return Forbid();
        var item = await _db.PortalContentItems.FirstOrDefaultAsync(x => x.Id == id && x.WebsiteId == website.Id);
        if (item is null) return NotFound();
        item.Status = ContentStatus.Archived;
        item.UpdatedAtUtc = DateTime.UtcNow;
        item.UpdatedByUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        await _cmsOperations.LogAsync(website.Id, item.UpdatedByUserId, "Архивирано съдържание", TypeLabel(item.Type), item.Title, "Скрито от публичния сайт.");
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Съдържанието е преместено в архив.";
        return RedirectToAction(nameof(Index), new { type = item.Type });
    }

    private async Task<bool> CanEditContentAsync(int clientAccountId)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId)) return false;
        var role = await _db.ClientMemberships.Where(x => x.ClientAccountId == clientAccountId && x.UserId == userId).Select(x => x.ClientRole).FirstOrDefaultAsync();
        return role is not null && ClientRoles.CanEditContent(role);
    }

    private async Task<bool> CanPublishAsync(int clientAccountId)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId)) return false;
        var role = await _db.ClientMemberships.Where(x => x.ClientAccountId == clientAccountId && x.UserId == userId)
            .Select(x => x.ClientRole).FirstOrDefaultAsync();
        return role is not null && ClientRoles.CanPublish(role);
    }

    private static string NormalizeType(string? type) => type?.ToLowerInvariant() switch { "event" => "Event", "document" => "Document", _ => "News" };
    private static string TypeLabel(string type) => type switch { "Event" => "Събитие", "Document" => "Документ", _ => "Новина" };
    private static string TrimTo(string? value, int max) { var clean = value?.Trim() ?? string.Empty; return clean.Length <= max ? clean : clean[..max]; }
    private static string Slugify(string value)
    {
        var slug = new string(value.Trim().Trim('/').ToLowerInvariant().Select(x => char.IsLetterOrDigit(x) ? x : '-').ToArray());
        while (slug.Contains("--")) slug = slug.Replace("--", "-");
        return string.IsNullOrWhiteSpace(slug.Trim('-')) ? $"item-{DateTime.UtcNow:yyyyMMddHHmm}" : slug.Trim('-');
    }
    private static string SanitizeHtml(string? html)
    {
        var clean = html?.Trim() ?? string.Empty;
        clean = Regex.Replace(clean, @"<\s*(script|style|iframe|object|embed|form)\b[^>]*>.*?<\s*/\s*\1\s*>", string.Empty, RegexOptions.IgnoreCase | RegexOptions.Singleline);
        clean = Regex.Replace(clean, @"\son\w+\s*=\s*(?:""[^""]*""|'[^']*'|[^\s>]+)", string.Empty, RegexOptions.IgnoreCase);
        return Regex.Replace(clean, @"javascript\s*:", string.Empty, RegexOptions.IgnoreCase);
    }
}
