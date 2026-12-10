using SiteFlow.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SiteFlow.Data;
using SiteFlow.Services;
using System.Security.Claims;

namespace SiteFlow.Areas.Client.Controllers;

[Area("Client"), Authorize(Roles = "Client"), RequiresService(ServiceFeatures.Forms)]
public class FormsController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly ICurrentClientService _currentClient;
    private readonly ICmsOperationsService _cmsOperations;
    public FormsController(ApplicationDbContext db, ICurrentClientService currentClient, ICmsOperationsService cmsOperations) { _db = db; _currentClient = currentClient; _cmsOperations = cmsOperations; }
    public async Task<IActionResult> Index()
    {
        var website = await _currentClient.GetPrimaryWebsiteAsync();
        if (website is null) return NotFound();
        return View(await _db.FormSubmissions.Where(x => x.WebsiteId == website.Id).OrderByDescending(x => x.CreatedAtUtc).ToListAsync());
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Update(int id, string status, string? internalNotes)
    {
        var website = await _currentClient.GetPrimaryWebsiteAsync();
        if (website is null) return NotFound();
        var item = await _db.FormSubmissions.FirstOrDefaultAsync(x => x.Id == id && x.WebsiteId == website.Id);
        if (item is null) return NotFound();
        item.Status = status is "InProgress" or "Waiting" or "Done" ? status : "New";
        item.InternalNotes = internalNotes?.Trim() ?? string.Empty;
        item.HandledAtUtc = item.Status == "Done" ? DateTime.UtcNow : null;
        await _cmsOperations.LogAsync(website.Id, User.FindFirstValue(ClaimTypes.NameIdentifier), "Обработено запитване", "Запитване", item.SubmitterName, item.Status);
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Запитването е обновено.";
        return RedirectToAction(nameof(Index));
    }
}
