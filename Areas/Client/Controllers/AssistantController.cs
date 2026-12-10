using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SiteFlow.Data;
using SiteFlow.Models;
using SiteFlow.Services;
using SiteFlow.ViewModels;

namespace SiteFlow.Areas.Client.Controllers;

[Area("Client"), Authorize(Roles = "Client"), RequiresService(ServiceFeatures.Assistant)]
public class AssistantController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly ICurrentClientService _currentClient;
    private readonly ICmsOperationsService _cmsOperations;
    private readonly IAiContentService _aiContent;
    private readonly ILogger<AssistantController> _logger;

    public AssistantController(ApplicationDbContext db, ICurrentClientService currentClient, ICmsOperationsService cmsOperations, IAiContentService aiContent, ILogger<AssistantController> logger)
    {
        _db = db;
        _currentClient = currentClient;
        _cmsOperations = cmsOperations;
        _aiContent = aiContent;
        _logger = logger;
    }

    [HttpGet]
    public async Task<IActionResult> Index(string? type, string? topic)
    {
        var client = await _currentClient.GetCurrentClientAsync();
        if (client is null) return NotFound();
        return View(new ClientAssistantViewModel
        {
            Type = NormalizeType(type),
            Topic = topic?.Trim() ?? string.Empty,
            CanEdit = await CanEditAsync(client.Id),
            AiConfigured = _aiContent.IsConfigured,
            AiModel = _aiContent.ModelName
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Generate(ClientAssistantViewModel model, CancellationToken cancellationToken)
    {
        var client = await _currentClient.GetCurrentClientAsync();
        if (client is null) return NotFound();
        model.CanEdit = await CanEditAsync(client.Id);
        model.AiConfigured = _aiContent.IsConfigured;
        model.AiModel = _aiContent.ModelName;
        if (!model.CanEdit) return Forbid();
        model.Type = NormalizeType(model.Type);
        model.Topic = TrimTo(model.Topic, 180);
        model.Audience = TrimTo(model.Audience, 100);
        model.Tone = TrimTo(model.Tone, 100);
        if (string.IsNullOrWhiteSpace(model.Topic))
        {
            ModelState.AddModelError(nameof(model.Topic), "Опишете темата с няколко думи.");
            return View("Index", model);
        }

        if (!_aiContent.IsConfigured)
        {
            model.AiError = "Боби още няма свързан OpenAI API ключ. Добавете OPENAI_API_KEY към средата на приложението.";
            return View("Index", model);
        }

        try
        {
            var variants = await _aiContent.GenerateVariantsAsync(new AiContentRequest(
                ContentTypeLabel(model.Type),
                model.Topic,
                model.Audience,
                model.Tone,
                client.CompanyName,
                TrimTo(model.InstitutionType, 100)), cancellationToken);
            model.Variants = variants.Select(x => new AiDraftVariantViewModel
            {
                Label = TrimTo(x.Label, 60),
                Title = TrimTo(x.Title, 180),
                Summary = TrimTo(x.Summary, 500),
                BodyHtml = SanitizeHtml(x.BodyHtml)
            }).ToList();
            model.HasDraft = model.Variants.Count > 0;
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Bobi AI generation failed for client {ClientId}", client.Id);
            model.AiError = exception is InvalidOperationException
                ? exception.Message
                : "Боби не успя да се свърже с AI услугата. Опитайте отново след малко.";
        }
        ModelState.Clear();
        return View("Index", model);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateDraft(ClientAssistantViewModel model)
    {
        var client = await _currentClient.GetCurrentClientAsync();
        var website = await _currentClient.GetPrimaryWebsiteAsync();
        if (client is null || website is null) return NotFound();
        if (!await CanEditAsync(client.Id)) return Forbid();
        model.Type = NormalizeType(model.Type);
        if (string.IsNullOrWhiteSpace(model.Title) || string.IsNullOrWhiteSpace(model.BodyHtml))
        {
            TempData["Toast"] = "Черновата е празна. Подгответе я отново.";
            return RedirectToAction(nameof(Index));
        }

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (model.Type == "Page")
        {
            var slug = await UniquePageSlugAsync(website.Id, model.Title);
            var page = new CmsPage
            {
                WebsiteId = website.Id,
                Title = TrimTo(model.Title, 180),
                Slug = slug,
                BodyHtml = TrimTo(SanitizeHtml(model.BodyHtml), 10000),
                Status = ContentStatus.Draft,
                MenuOrder = await _db.CmsPages.CountAsync(x => x.WebsiteId == website.Id),
                UpdatedByUserId = userId,
                UpdatedAtUtc = DateTime.UtcNow
            };
            _db.CmsPages.Add(page);
            await _cmsOperations.LogAsync(website.Id, userId, "Боби създаде чернова", "Страница", page.Title, "Черновата очаква човешки преглед.");
        }
        else
        {
            var item = new PortalContentItem
            {
                WebsiteId = website.Id,
                Type = model.Type,
                Title = TrimTo(model.Title, 180),
                Slug = await UniqueContentSlugAsync(website.Id, model.Type, model.Title),
                Summary = TrimTo(model.Summary, 500),
                BodyHtml = TrimTo(SanitizeHtml(model.BodyHtml), 10000),
                Status = ContentStatus.Draft,
                CreatedAtUtc = DateTime.UtcNow,
                UpdatedAtUtc = DateTime.UtcNow,
                UpdatedByUserId = userId
            };
            _db.PortalContentItems.Add(item);
            await _cmsOperations.LogAsync(website.Id, userId, "Боби създаде чернова", model.Type == "Event" ? "Събитие" : "Новина", item.Title, "Черновата очаква човешки преглед.");
        }

        await _db.SaveChangesAsync();
        TempData["Toast"] = "Черновата е създадена. Прегледайте я преди публикуване.";
        return RedirectToAction("Index", "Publishing", new { area = "Client" });
    }

    private async Task<bool> CanEditAsync(int clientAccountId)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId)) return false;
        var role = await _db.ClientMemberships.AsNoTracking().Where(x => x.ClientAccountId == clientAccountId && x.UserId == userId)
            .Select(x => x.ClientRole).FirstOrDefaultAsync();
        return role is not null && ClientRoles.CanEditContent(role);
    }

    private async Task<string> UniquePageSlugAsync(int websiteId, string title)
    {
        var baseSlug = Slugify(title);
        var slug = baseSlug;
        var suffix = 2;
        while (await _db.CmsPages.AnyAsync(x => x.WebsiteId == websiteId && x.Slug == slug)) slug = $"{baseSlug}-{suffix++}";
        return slug;
    }

    private async Task<string> UniqueContentSlugAsync(int websiteId, string type, string title)
    {
        var baseSlug = Slugify(title);
        var slug = baseSlug;
        var suffix = 2;
        while (await _db.PortalContentItems.AnyAsync(x => x.WebsiteId == websiteId && x.Type == type && x.Slug == slug)) slug = $"{baseSlug}-{suffix++}";
        return slug;
    }

    private static string NormalizeType(string? type) => type?.ToLowerInvariant() switch
    {
        "event" => "Event",
        "page" => "Page",
        _ => "News"
    };

    private static string ContentTypeLabel(string type) => type switch
    {
        "Event" => "Събитие",
        "Page" => "Страница",
        _ => "Новина"
    };

    private static string Slugify(string value)
    {
        var slug = new string(value.Trim().ToLowerInvariant().Select(x => char.IsLetterOrDigit(x) ? x : '-').ToArray());
        while (slug.Contains("--")) slug = slug.Replace("--", "-");
        return string.IsNullOrWhiteSpace(slug.Trim('-')) ? $"content-{DateTime.UtcNow:yyyyMMddHHmm}" : slug.Trim('-');
    }

    private static string TrimTo(string? value, int max)
    {
        var clean = value?.Trim() ?? string.Empty;
        return clean.Length <= max ? clean : clean[..max];
    }

    private static string SanitizeHtml(string? html)
    {
        var clean = html?.Trim() ?? string.Empty;
        clean = Regex.Replace(clean, @"<\s*(script|style|iframe|object|embed|form)\b[^>]*>.*?<\s*/\s*\1\s*>", string.Empty, RegexOptions.IgnoreCase | RegexOptions.Singleline);
        clean = Regex.Replace(clean, @"\son\w+\s*=\s*(?:""[^""]*""|'[^']*'|[^\s>]+)", string.Empty, RegexOptions.IgnoreCase);
        clean = Regex.Replace(clean, @"\sstyle\s*=\s*(?:""[^""]*""|'[^']*'|[^\s>]+)", string.Empty, RegexOptions.IgnoreCase);
        return Regex.Replace(clean, @"javascript\s*:", string.Empty, RegexOptions.IgnoreCase);
    }
}
