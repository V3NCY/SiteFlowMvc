using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SiteFlow.Data;
using SiteFlow.Models;
using SiteFlow.Services;
using SiteFlow.ViewModels;

namespace SiteFlow.Areas.Client.Controllers;

[Area("Client"), Authorize(Roles = "Client")]
public class ApprovalController : Controller
{
    private const string FeedbackForm = "Одобрение на проект";
    private readonly ApplicationDbContext _db;
    private readonly ICurrentClientService _currentClient;
    private readonly UserManager<ApplicationUser> _userManager;

    public ApprovalController(ApplicationDbContext db, ICurrentClientService currentClient, UserManager<ApplicationUser> userManager)
    {
        _db = db;
        _currentClient = currentClient;
        _userManager = userManager;
    }

    public async Task<IActionResult> Index()
    {
        var client = await _currentClient.GetCurrentClientAsync();
        var website = await _currentClient.GetPrimaryWebsiteAsync();
        if (client is null || website is null) return NotFound();
        return View(new ClientApprovalViewModel
        {
            Client = client,
            Website = website,
            Feedback = await _db.FormSubmissions.Where(x => x.WebsiteId == website.Id && x.FormName == FeedbackForm).OrderByDescending(x => x.CreatedAtUtc).ToListAsync(),
            PreviewUrl = $"/site/{client.Slug}"
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Submit(string kind, string? page, string? message)
    {
        var website = await _currentClient.GetPrimaryWebsiteAsync();
        var user = await _userManager.GetUserAsync(User);
        if (website is null || user is null) return NotFound();
        var isApproval = string.Equals(kind, "approve", StringComparison.OrdinalIgnoreCase);
        if (!isApproval && string.IsNullOrWhiteSpace(message))
        {
            TempData["Toast"] = "Опишете желаната корекция.";
            return RedirectToAction(nameof(Index));
        }
        var cleanMessage = isApproval ? "Клиентът одобрява текущата версия за финална проверка." : message!.Trim()[..Math.Min(message.Trim().Length, 2000)];
        _db.FormSubmissions.Add(new FormSubmission
        {
            WebsiteId = website.Id,
            FormName = FeedbackForm,
            SubmitterName = user.DisplayName,
            Email = user.Email ?? string.Empty,
            Status = isApproval ? "Approved" : "New",
            PayloadJson = JsonSerializer.Serialize(new { kind = isApproval ? "approval" : "change", page = (page ?? string.Empty).Trim(), message = cleanMessage }),
            CreatedAtUtc = DateTime.UtcNow
        });
        await _db.SaveChangesAsync();
        TempData["Toast"] = isApproval ? "Одобрението е изпратено към екипа." : "Бележката е изпратена към екипа.";
        return RedirectToAction(nameof(Index));
    }
}
