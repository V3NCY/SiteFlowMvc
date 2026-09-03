using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SiteFlow.Data;
using SiteFlow.Models;
using SiteFlow.Services;
using SiteFlow.ViewModels;

namespace SiteFlow.Controllers;

[ApiController]
[Route("api/chatbot")]
[AllowAnonymous]
public class ChatbotApiController : ControllerBase
{
    private readonly ApplicationDbContext _db;
    private readonly IRequestWorkflowService _workflow;
    public ChatbotApiController(ApplicationDbContext db, IRequestWorkflowService workflow)
    {
        _db = db;
        _workflow = workflow;
    }

    [HttpGet("templates")]
    public async Task<IActionResult> Templates([FromQuery] string? websiteType, [FromQuery] string? industry)
    {
        var terms = $"{websiteType} {industry}".ToLowerInvariant();
        var templates = await _db.WebsiteTemplates.Where(x => x.IsPublished).OrderByDescending(x => x.SelectionCount).ToListAsync();

        var wantsChitalishte = ContainsAny(terms, "читалище", "chitalishte", "култур", "culture", "библиотека");
        var wantsUniversity = ContainsAny(terms, "университет", "university", "висше", "академ", "институт", "колеж", "факултет");
        var wantsKindergarten = ContainsAny(terms, "детска", "градина", "дг", "kindergarten");
        var wantsSchool = ContainsAny(terms, "учили", "school", "гимназ", "спортно", "обединено", "духовно", "специализирано", "частно");

        var filtered = templates;
        if (wantsChitalishte)
        {
            filtered = templates.Where(x => HasTemplateTerm(x, "читалище", "култур", "библиотека")).ToList();
        }
        else if (wantsUniversity)
        {
            filtered = templates.Where(x => HasTemplateTerm(x, "университет", "висше", "академ", "институт", "колеж", "факултет")).ToList();
        }
        else if (wantsKindergarten)
        {
            filtered = templates.Where(x => HasTemplateTerm(x, "детска градина", "градина", "kindergarten", "монтесори")).ToList();
        }
        else if (wantsSchool)
        {
            filtered = templates.Where(x => HasTemplateTerm(x, "училище", "гимназия", "school", "stem", "професионално") && !HasTemplateTerm(x, "детска градина", "градина", "читалище")).ToList();
        }

        if (filtered.Count < 3)
            filtered = templates;

        var ranked = filtered
            .Select(x => new { Template = x, Score = x.MatchingKeywords.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Count(keyword => terms.Contains(keyword.ToLowerInvariant())) })
            .OrderByDescending(x => x.Score)
            .ThenByDescending(x => x.Template.SelectionCount)
            .Take(3)
            .Select(x => new
            {
                x.Template.Id,
                x.Template.Name,
                x.Template.Slug,
                x.Template.Industry,
                x.Template.Description,
                PreviewUrl = string.IsNullOrWhiteSpace(x.Template.PreviewUrl) ? $"/template-preview/{x.Template.Slug}" : x.Template.PreviewUrl,
                x.Template.Accent
            });
        return Ok(ranked);
    }

    private static bool ContainsAny(string value, params string[] needles) =>
        needles.Any(value.Contains);

    private static bool HasTemplateTerm(WebsiteTemplate template, params string[] needles)
    {
        var haystack = $"{template.Name} {template.Industry} {template.Description} {template.MatchingKeywords}".ToLowerInvariant();
        return needles.Any(haystack.Contains);
    }

    [HttpPost("submit")]
    public async Task<IActionResult> Submit(ChatbotSubmitViewModel model)
    {
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        var request = new WebsiteRequest
        {
            CompanyName = model.CompanyName,
            NeispuoCode = model.NeispuoCode,
            ContactName = model.ContactName,
            Email = model.Email,
            Phone = model.Phone,
            WebsiteType = model.WebsiteType,
            DomainChoice = model.DomainChoice,
            DomainName = model.DomainName,
            Languages = model.Languages,
            Notes = model.Notes,
            WebsiteTemplateId = model.WebsiteTemplateId,
            Status = RequestStatus.Waiting,
            CreatedAtUtc = DateTime.UtcNow
        };
        _db.WebsiteRequests.Add(request);
        if (request.WebsiteTemplateId.HasValue)
        {
            var template = await _db.WebsiteTemplates.FindAsync(request.WebsiteTemplateId.Value);
            if (template is not null) template.SelectionCount++;
        }
        await _db.SaveChangesAsync();

        await _workflow.EnsureTaskForRequestAsync(request, request.Status);
        await _db.SaveChangesAsync();

        return Ok(new { requestId = request.Id, reference = $"REQ-{request.Id:0000}", message = "Your website request was sent successfully." });
    }
}
