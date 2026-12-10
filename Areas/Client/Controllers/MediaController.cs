using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using SiteFlow.Data;
using SiteFlow.Models;
using SiteFlow.Services;

namespace SiteFlow.Areas.Client.Controllers;

[Area("Client"), Authorize(Roles = "Client")]
public class MediaController : Controller
{
    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase) { ".jpg", ".jpeg", ".png", ".webp", ".gif", ".svg", ".mp4", ".webm", ".mov", ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx", ".txt", ".zip" };
    private const long MaxUploadBytes = 100 * 1024 * 1024;

    private readonly ApplicationDbContext _db;
    private readonly ICurrentClientService _currentClient;
    private readonly IWebHostEnvironment _environment;

    public MediaController(ApplicationDbContext db, ICurrentClientService currentClient, IWebHostEnvironment environment)
    {
        _db = db;
        _currentClient = currentClient;
        _environment = environment;
    }

    public async Task<IActionResult> Index()
    {
        var website = await _currentClient.GetPrimaryWebsiteAsync();
        if (website is null) return NotFound();
        ViewBag.CanEdit = await CanEditContentAsync(website.ClientAccountId);
        return View(await _db.MediaAssets.Where(x => x.WebsiteId == website.Id && x.Folder != MediaAsset.InternalDocumentsFolder).OrderByDescending(x => x.UploadedAtUtc).ToListAsync());
    }

    [HttpPost, ValidateAntiForgeryToken]
    [RequestSizeLimit(MaxUploadBytes)]
    public async Task<IActionResult> Upload(IFormFile? file, string? folder)
    {
        var website = await _currentClient.GetPrimaryWebsiteAsync();
        if (website is null) return NotFound();
        if (!await CanEditContentAsync(website.ClientAccountId)) return Forbid();
        if (file is null || file.Length == 0)
        {
            TempData["Toast"] = "Изберете файл.";
            return RedirectToAction(nameof(Index));
        }
        if (file.Length > MaxUploadBytes)
        {
            TempData["Toast"] = "Максималният размер е 100 MB.";
            return RedirectToAction(nameof(Index));
        }

        var extension = Path.GetExtension(file.FileName);
        if (!AllowedExtensions.Contains(extension))
        {
            TempData["Toast"] = "Позволени са снимки, видео, PDF, Office документи, текст и ZIP файлове.";
            return RedirectToAction(nameof(Index));
        }

        var webRoot = _environment.WebRootPath ?? Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");
        var relativeFolder = Path.Combine("uploads", website.Id.ToString());
        var uploadFolder = Path.Combine(webRoot, relativeFolder);
        Directory.CreateDirectory(uploadFolder);
        var storedName = $"{Guid.NewGuid():N}{extension.ToLowerInvariant()}";
        var physicalPath = Path.Combine(uploadFolder, storedName);
        await using (var stream = System.IO.File.Create(physicalPath)) await file.CopyToAsync(stream);

        _db.MediaAssets.Add(new MediaAsset
        {
            WebsiteId = website.Id,
            FileName = Path.GetFileName(file.FileName),
            Url = $"/uploads/{website.Id}/{storedName}",
            ContentType = file.ContentType ?? "application/octet-stream",
            SizeBytes = file.Length,
            IsOptimized = false,
            Folder = string.IsNullOrWhiteSpace(folder) ? "Общи" : folder.Trim(),
            UploadedAtUtc = DateTime.UtcNow
        });
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Файлът е качен в галерията.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateMetadata(int id, string? folder, string? tags, string? altText)
    {
        var website = await _currentClient.GetPrimaryWebsiteAsync();
        if (website is null) return NotFound();
        if (!await CanEditContentAsync(website.ClientAccountId)) return Forbid();
        var asset = await _db.MediaAssets.FirstOrDefaultAsync(x => x.Id == id
            && x.WebsiteId == website.Id
            && x.Folder != MediaAsset.InternalDocumentsFolder);
        if (asset is null) return NotFound();
        asset.Folder = string.IsNullOrWhiteSpace(folder) ? "Общи" : folder.Trim();
        asset.Tags = tags?.Trim() ?? string.Empty;
        asset.AltText = altText?.Trim() ?? string.Empty;
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Данните за файла са обновени.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var website = await _currentClient.GetPrimaryWebsiteAsync();
        if (website is null) return NotFound();
        if (!await CanEditContentAsync(website.ClientAccountId)) return Forbid();

        var asset = await _db.MediaAssets.FirstOrDefaultAsync(x => x.Id == id
            && x.WebsiteId == website.Id
            && x.Folder != MediaAsset.InternalDocumentsFolder);
        if (asset is null) return NotFound();
        _db.MediaAssets.Remove(asset);
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Файлът е премахнат от галерията.";
        return RedirectToAction(nameof(Index));
    }

    private async Task<bool> CanEditContentAsync(int clientAccountId)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId)) return false;
        var role = await _db.ClientMemberships
            .Where(x => x.ClientAccountId == clientAccountId && x.UserId == userId)
            .Select(x => x.ClientRole)
            .FirstOrDefaultAsync();
        return role is not null && ClientRoles.CanEditContent(role);
    }
}
