using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SiteFlow.Data;
using SiteFlow.Models;
using SiteFlow.Services;

namespace SiteFlow.Areas.Admin.Controllers;

[Area("Admin"), Authorize(Roles = "Admin,Staff")]
public class RequestsController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IRequestWorkflowService _workflow;
    private readonly IWebsiteProvisioningService _provisioning;
    public RequestsController(
        ApplicationDbContext db,
        UserManager<ApplicationUser> userManager,
        IRequestWorkflowService workflow,
        IWebsiteProvisioningService provisioning)
    {
        _db = db;
        _userManager = userManager;
        _workflow = workflow;
        _provisioning = provisioning;
    }

    public async Task<IActionResult> Index(string? q, RequestStatus? status)
    {
        var model = await BuildRequestsListAsync(q, status);
        ViewBag.Query = q;
        ViewBag.Status = status;
        ViewBag.CurrentUserId = _userManager.GetUserId(User);
        ViewBag.ReturnUrl = Url.Action(nameof(Index), "Requests", new { area = "Admin", q, status }) ?? "/Admin/Requests";
        return View(model);
    }

    public async Task<IActionResult> LiveList(string? q, RequestStatus? status)
    {
        ViewBag.ReturnUrl = Url.Action(nameof(Index), "Requests", new { area = "Admin", q, status }) ?? "/Admin/Requests";
        return PartialView("_RequestsLiveList", await BuildRequestsListAsync(q, status));
    }

    public async Task<IActionResult> Details(int id)
    {
        var request = await _db.WebsiteRequests.Include(x => x.WebsiteTemplate).Include(x => x.AssignedToUser).FirstOrDefaultAsync(x => x.Id == id && !x.IsArchived);
        if (request is null) return NotFound();
        var staff = await _userManager.GetUsersInRoleAsync("Staff");
        var admins = await _userManager.GetUsersInRoleAsync("Admin");
        ViewBag.Staff = staff.Concat(admins).Where(x => x.IsActive).DistinctBy(x => x.Id).OrderBy(x => x.Department).ThenBy(x => x.DisplayName).ToList();
        ViewBag.CurrentUserId = _userManager.GetUserId(User);
        ViewBag.RequestTasks = await _db.TeamOrders
            .Include(x => x.AssignedToUser)
            .Where(x => x.Notes.Contains(RequestMarker(request)))
            .OrderBy(x => x.Status == WorkStatus.Done)
            .ThenBy(x => x.DueAtUtc)
            .ThenByDescending(x => x.CreatedAtUtc)
            .ToListAsync();
        ViewBag.LinkedWebsite = await FindLinkedWebsiteAsync(request);
        ViewBag.NextStatus = NextStatus(request.Status);
        ViewBag.CanProvisionTestSite = await CanProvisionTestSiteAsync();
        ViewBag.CanLaunchOfficialSite = await CanLaunchOfficialSiteAsync();
        var suggestedSlug = WebsiteProvisioningService.Slugify(request.CompanyName);
        ViewBag.SuggestedTestDomain = $"{(string.IsNullOrWhiteSpace(suggestedSlug) ? $"req-{request.Id:0000}" : suggestedSlug)}-test.siteflow.local";
        return View(request);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Update(int id, RequestStatus status, string? assignedToUserId)
    {
        var request = await _db.WebsiteRequests.FindAsync(id);
        if (request is null) return NotFound();
        if (status == RequestStatus.Online && await HasOpenCustomTasksAsync(request))
        {
            TempData["Toast"] = "Заявката не може да стане онлайн, докато има незавършени уточнения или действия.";
            return RedirectToAction(nameof(Details), new { id });
        }
        var previousStatus = request.Status;
        if (previousStatus == RequestStatus.ForAdmin && status == RequestStatus.ForDesigner && !request.WebsiteId.HasValue)
        {
            TempData["Toast"] = "Първо създайте тестовия сайт. След това системата ще предаде заявката към дизайнера автоматично.";
            return RedirectToAction(nameof(Details), new { id });
        }
        var previousAssigneeId = request.AssignedToUserId;
        var selectedAssigneeId = string.IsNullOrWhiteSpace(assignedToUserId) ? null : assignedToUserId;
        var shouldAutoRoute = previousStatus != status && (string.IsNullOrWhiteSpace(selectedAssigneeId) || selectedAssigneeId == previousAssigneeId);
        request.Status = status;
        request.AssignedToUserId = selectedAssigneeId;
        var routedAssigneeId = await _workflow.EnsureTaskForRequestAsync(request, status, shouldAutoRoute ? null : request.AssignedToUserId);
        if (shouldAutoRoute && !string.IsNullOrWhiteSpace(routedAssigneeId))
            request.AssignedToUserId = routedAssigneeId;
        if (previousStatus != status || previousAssigneeId != request.AssignedToUserId)
            await EnsureStageHandoffAsync(request, previousAssigneeId, request.AssignedToUserId);
        await SyncLinkedWebsiteAsync(request, status);
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Заявката е обновена.";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Take(int id, string? returnUrl)
    {
        var request = await _db.WebsiteRequests.FindAsync(id);
        if (request is null || request.IsArchived) return NotFound();
        var userId = _userManager.GetUserId(User);
        if (string.IsNullOrWhiteSpace(userId)) return Forbid();

        request.AssignedToUserId = userId;
        if (request.Status == RequestStatus.Waiting)
            request.Status = RequestStatus.InContact;
        await _workflow.EnsureTaskForRequestAsync(request, request.Status, userId);
        await _db.SaveChangesAsync();
        TempData["Toast"] = $"Заявка REQ-{request.Id:0000} е поета.";
        if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl)) return LocalRedirect(returnUrl);
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Advance(int id)
    {
        var request = await _db.WebsiteRequests.FirstOrDefaultAsync(x => x.Id == id && !x.IsArchived);
        if (request is null) return NotFound();

        if (request.Status == RequestStatus.ForAdmin)
        {
            TempData["Toast"] = "Етапът за системен админ приключва чрез „Създай тестов сайт и предай на дизайнер“.";
            return RedirectToAction(nameof(Details), new { id });
        }
        if (request.Status == RequestStatus.ReadyToLaunch && !await CanLaunchOfficialSiteAsync())
            return Forbid();

        var nextStatus = NextStatus(request.Status);
        if (nextStatus is null)
        {
            TempData["Toast"] = "За този статус няма автоматичен следващ етап.";
            return RedirectToAction(nameof(Details), new { id });
        }
        if (nextStatus == RequestStatus.Online && await HasOpenCustomTasksAsync(request))
        {
            TempData["Toast"] = "Първо завършете всички уточнения и действия по заявката.";
            return RedirectToAction(nameof(Details), new { id });
        }

        var previousAssigneeId = request.AssignedToUserId;
        request.Status = nextStatus.Value;
        var routedAssigneeId = await _workflow.EnsureTaskForRequestAsync(request, request.Status);
        if (!string.IsNullOrWhiteSpace(routedAssigneeId)) request.AssignedToUserId = routedAssigneeId;
        await EnsureStageHandoffAsync(request, previousAssigneeId, request.AssignedToUserId);
        await SyncLinkedWebsiteAsync(request, request.Status);
        await _db.SaveChangesAsync();
        TempData["Toast"] = $"Заявката премина в „{DisplayLabels.RequestStatusLabel(request.Status)}“.";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ConfirmClientApproval(int id, string channel, string? note, string? officialDomain)
    {
        var request = await _db.WebsiteRequests.FirstOrDefaultAsync(x => x.Id == id && !x.IsArchived);
        if (request is null) return NotFound();
        if (request.Status is not RequestStatus.QA and not RequestStatus.NeedsReview)
        {
            TempData["Toast"] = "Клиентско одобрение се записва след прегледа и QA.";
            return RedirectToAction(nameof(Details), new { id });
        }
        var website = await FindLinkedWebsiteAsync(request);
        if (website is null)
        {
            TempData["Toast"] = "Заявката още няма свързан тестов сайт.";
            return RedirectToAction(nameof(Details), new { id });
        }

        var actorId = _userManager.GetUserId(User);
        if (string.IsNullOrWhiteSpace(actorId)) return Forbid();
        var channelLabel = channel switch
        {
            "Email" => "Писмено по имейл",
            "Sales" => "Чрез търговеца",
            _ => "Устно потвърждение"
        };
        if (!string.IsNullOrWhiteSpace(officialDomain))
            request.DomainName = officialDomain.Trim().Replace("https://", "", StringComparison.OrdinalIgnoreCase).Replace("http://", "", StringComparison.OrdinalIgnoreCase).Trim('/');

        var previousAssigneeId = request.AssignedToUserId;
        request.Status = RequestStatus.ReadyToLaunch;
        var sysAdminId = await _workflow.EnsureTaskForRequestAsync(request, request.Status);
        if (!string.IsNullOrWhiteSpace(sysAdminId)) request.AssignedToUserId = sysAdminId;
        await EnsureStageHandoffAsync(request, previousAssigneeId, request.AssignedToUserId);
        website.Status = WebsiteStatus.ReadyToLaunch;
        _db.TeamOrders.Add(new TeamOrder
        {
            Title = $"Клиентът одобри сайта по REQ-{request.Id:0000}",
            Notes = $"{CustomTaskMarker(request)}APPROVAL · {channelLabel} · {TrimTo(note, 700)}",
            ClientAccountId = website.ClientAccountId,
            AssignedToUserId = actorId,
            Priority = WorkPriority.Normal,
            Status = WorkStatus.Done,
            CreatedAtUtc = DateTime.UtcNow
        });
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Одобрението е записано и сайтът е предаден на системния администратор за официално пускане.";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ProvisionTestSite(int id, string? testDomain)
    {
        if (!await CanProvisionTestSiteAsync()) return Forbid();

        var request = await _db.WebsiteRequests
            .Include(x => x.WebsiteTemplate)
            .FirstOrDefaultAsync(x => x.Id == id && !x.IsArchived);
        if (request is null) return NotFound();
        if (request.Status != RequestStatus.ForAdmin)
        {
            TempData["Toast"] = "Тестов сайт се създава, когато заявката е на етап „За системен админ“.";
            return RedirectToAction(nameof(Details), new { id });
        }

        Website? website = null;
        if (request.WebsiteId.HasValue)
        {
            website = await _db.Websites
                .Include(x => x.ClientAccount)
                .FirstOrDefaultAsync(x => x.Id == request.WebsiteId.Value && !x.IsArchived);
        }

        if (website is null)
        {
            website = await _provisioning.CreateTestSiteAsync(
                request.CompanyName,
                request.ContactName,
                request.Email,
                request.Phone,
                request.WebsiteTemplateId,
                testDomain,
                _userManager.GetUserId(User));
            request.WebsiteId = website.Id;
        }

        var marker = RequestMarker(request);
        var requestTasks = await _db.TeamOrders.Where(x => x.Notes.Contains(marker)).ToListAsync();
        foreach (var task in requestTasks) task.ClientAccountId = website.ClientAccountId;

        var previousAssigneeId = request.AssignedToUserId;
        request.Status = RequestStatus.ForDesigner;
        var designerId = await _workflow.EnsureTaskForRequestAsync(request, request.Status);
        if (!string.IsNullOrWhiteSpace(designerId)) request.AssignedToUserId = designerId;
        await EnsureStageHandoffAsync(request, previousAssigneeId, request.AssignedToUserId);
        await _db.SaveChangesAsync();

        TempData["Toast"] = $"Тестовият сайт {website.Domain} е готов и заявката е предадена на дизайнера.";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> AddActionItem(
        int requestId,
        string title,
        string? details,
        string? assignedToUserId,
        WorkPriority priority,
        DateTime? dueAt)
    {
        var request = await _db.WebsiteRequests.FirstOrDefaultAsync(x => x.Id == requestId && !x.IsArchived);
        if (request is null) return NotFound();
        if (string.IsNullOrWhiteSpace(title))
        {
            TempData["Toast"] = "Опишете какво трябва да бъде уточнено или извършено.";
            return RedirectToAction(nameof(Details), new { id = requestId });
        }

        var assigneeId = string.IsNullOrWhiteSpace(assignedToUserId) ? _userManager.GetUserId(User) : assignedToUserId;
        if (string.IsNullOrWhiteSpace(assigneeId) || !await _db.Users.AnyAsync(x => x.Id == assigneeId && x.IsActive)) return Forbid();

        var website = await FindLinkedWebsiteAsync(request);
        _db.TeamOrders.Add(new TeamOrder
        {
            Title = title.Trim(),
            Notes = $"{CustomTaskMarker(request)}{Guid.NewGuid():N} · {(details ?? string.Empty).Trim()}",
            ClientAccountId = website?.ClientAccountId,
            AssignedToUserId = assigneeId,
            Priority = priority,
            Status = assigneeId == _userManager.GetUserId(User) ? WorkStatus.InProgress : WorkStatus.Queued,
            DueAtUtc = dueAt.HasValue ? DateTime.SpecifyKind(dueAt.Value, DateTimeKind.Local).ToUniversalTime() : null,
            CreatedAtUtc = DateTime.UtcNow
        });
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Уточнението е добавено като задача към заявката.";
        return RedirectToAction(nameof(Details), new { id = requestId });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateActionItem(int requestId, int taskId, WorkStatus status)
    {
        var request = await _db.WebsiteRequests.FirstOrDefaultAsync(x => x.Id == requestId && !x.IsArchived);
        if (request is null) return NotFound();
        var marker = CustomTaskMarker(request);
        var task = await _db.TeamOrders.FirstOrDefaultAsync(x => x.Id == taskId && x.Notes.Contains(marker));
        if (task is null) return NotFound();

        task.Status = status;
        await _db.SaveChangesAsync();
        TempData["Toast"] = status == WorkStatus.Done
            ? "Уточнението е отбелязано като завършено."
            : "Статусът на уточнението е обновен.";
        return RedirectToAction(nameof(Details), new { id = requestId });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteActionItem(int requestId, int taskId)
    {
        var request = await _db.WebsiteRequests.FirstOrDefaultAsync(x => x.Id == requestId && !x.IsArchived);
        if (request is null) return NotFound();
        var marker = CustomTaskMarker(request);
        var task = await _db.TeamOrders.FirstOrDefaultAsync(x => x.Id == taskId && x.Notes.Contains(marker));
        if (task is null) return NotFound();

        _db.TeamOrders.Remove(task);
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Уточнението е премахнато от заявката.";
        return RedirectToAction(nameof(Details), new { id = requestId });
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var request = await _db.WebsiteRequests.Include(x => x.WebsiteTemplate).FirstOrDefaultAsync(x => x.Id == id && !x.IsArchived);
        if (request is null) return NotFound();
        ViewBag.Templates = await _db.WebsiteTemplates.Where(x => x.IsPublished).OrderBy(x => x.Name).ToListAsync();
        return View(request);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(WebsiteRequest model)
    {
        var request = await _db.WebsiteRequests.FirstOrDefaultAsync(x => x.Id == model.Id && !x.IsArchived);
        if (request is null) return NotFound();
        request.CompanyName = model.CompanyName.Trim();
        request.NeispuoCode = model.NeispuoCode?.Trim() ?? "";
        request.ContactName = model.ContactName?.Trim() ?? "";
        request.Email = model.Email.Trim();
        request.Phone = model.Phone?.Trim() ?? "";
        request.WebsiteType = model.WebsiteType?.Trim() ?? "";
        request.DomainChoice = model.DomainChoice?.Trim() ?? "";
        request.DomainName = model.DomainName?.Trim() ?? "";
        request.Languages = model.Languages?.Trim() ?? "BG";
        request.Notes = model.Notes?.Trim() ?? "";
        request.WebsiteTemplateId = model.WebsiteTemplateId;
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Данните по заявката са редактирани.";
        return RedirectToAction(nameof(Details), new { id = request.Id });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Archive(int id, string? reason)
    {
        var request = await _db.WebsiteRequests.FindAsync(id);
        if (request is null) return NotFound();
        if (!string.IsNullOrWhiteSpace(request.PendingArchiveAction))
        {
            TempData["Toast"] = "За тази заявка вече има действие, което чака одобрение.";
            return RedirectToAction(nameof(Index));
        }
        RequestArchiveApproval(request, "Archive", reason);
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Архивирането е изпратено за одобрение от друг супер админ.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id, string? reason)
    {
        var request = await _db.WebsiteRequests.FindAsync(id);
        if (request is null) return NotFound();
        if (!string.IsNullOrWhiteSpace(request.PendingArchiveAction))
        {
            TempData["Toast"] = "За тази заявка вече има действие, което чака одобрение.";
            return RedirectToAction(nameof(Index));
        }
        RequestArchiveApproval(request, "Delete", reason);
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Изтриването е изпратено за одобрение от друг супер админ.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Restore(int id)
    {
        if (!await CanSeeArchiveAsync()) return Forbid();
        var request = await _db.WebsiteRequests.FindAsync(id);
        if (request is null) return NotFound();
        request.IsArchived = false;
        request.IsDeleted = false;
        request.ArchivedAtUtc = null;
        request.ArchivedByUserId = null;
        request.ArchiveReason = "";
        request.PendingArchiveAction = "";
        request.ArchiveRequestedAtUtc = null;
        request.ArchiveRequestedByUserId = null;
        Website? linkedWebsite = null;
        if (request.WebsiteId.HasValue)
            linkedWebsite = await _db.Websites.FirstOrDefaultAsync(x => x.Id == request.WebsiteId.Value);
        else
            linkedWebsite = await _db.Websites.Include(x => x.ClientAccount).FirstOrDefaultAsync(x =>
                (request.DomainName != "" && x.Domain == request.DomainName) || x.ClientAccount.CompanyName == request.CompanyName);
        if (linkedWebsite is not null)
        {
            linkedWebsite.IsArchived = false;
            linkedWebsite.IsDeleted = false;
            linkedWebsite.ArchivedAtUtc = null;
            linkedWebsite.ArchivedByUserId = null;
            linkedWebsite.ArchiveReason = "";
            linkedWebsite.PendingArchiveAction = "";
            linkedWebsite.ArchiveRequestedAtUtc = null;
            linkedWebsite.ArchiveRequestedByUserId = null;
        }
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Заявката и свързаният сайт са върнати в активните списъци.";
        return RedirectToAction("Index", "Archive", new { area = "Admin" });
    }

    private void RequestArchiveApproval(WebsiteRequest request, string action, string? reason)
    {
        request.PendingArchiveAction = action;
        request.ArchiveRequestedAtUtc = DateTime.UtcNow;
        request.ArchiveRequestedByUserId = _userManager.GetUserId(User);
        request.ArchiveReason = string.IsNullOrWhiteSpace(reason)
            ? action == "Delete" ? "Заявено изтриване." : "Заявено архивиране."
            : reason.Trim();
    }

    private async Task<bool> CanSeeArchiveAsync()
    {
        await Task.CompletedTask;
        return User.IsInRole("Admin") || User.IsInRole(TeamRoles.SuperAdmin) || User.IsInRole(TeamRoles.SysAdmin);
    }

    private async Task<List<WebsiteRequest>> BuildRequestsListAsync(string? q, RequestStatus? status)
    {
        var query = _db.WebsiteRequests.Include(x => x.WebsiteTemplate).Include(x => x.AssignedToUser)
            .Where(x => !x.IsArchived && !x.IsDeleted &&
                (!x.WebsiteId.HasValue || _db.Websites.Any(w => w.Id == x.WebsiteId.Value && !w.IsArchived && !w.IsDeleted)))
            .AsQueryable();
        if (!string.IsNullOrWhiteSpace(q))
        {
            q = q.Trim();
            query = query.Where(x => x.CompanyName.Contains(q) || x.Email.Contains(q) || x.DomainName.Contains(q) || x.NeispuoCode.Contains(q));
        }
        if (status.HasValue) query = query.Where(x => x.Status == status);
        return await query.OrderByDescending(x => x.CreatedAtUtc).ToListAsync();
    }

    private async Task<bool> HasOpenCustomTasksAsync(WebsiteRequest request) =>
        await _db.TeamOrders.AnyAsync(x => x.Notes.Contains(CustomTaskMarker(request)) && x.Status != WorkStatus.Done);

    private async Task<Website?> FindLinkedWebsiteAsync(WebsiteRequest request)
    {
        if (request.WebsiteId.HasValue)
        {
            return await _db.Websites
                .Include(x => x.ClientAccount)
                .FirstOrDefaultAsync(x => x.Id == request.WebsiteId.Value && !x.IsArchived);
        }

        if (request.Status is RequestStatus.Waiting or RequestStatus.InContact or RequestStatus.ForAdmin)
            return null;

        var query = _db.Websites.Include(x => x.ClientAccount).Where(x => !x.IsArchived);
        return await query.FirstOrDefaultAsync(x =>
            x.ClientAccount.CompanyName == request.CompanyName ||
            (!string.IsNullOrWhiteSpace(request.DomainName) && x.Domain == request.DomainName));
    }

    private async Task SyncLinkedWebsiteAsync(WebsiteRequest request, RequestStatus status)
    {
        var website = await FindLinkedWebsiteAsync(request);
        if (website is null) return;

        if (status == RequestStatus.Online)
        {
            if (!string.IsNullOrWhiteSpace(request.DomainName) && !request.DomainName.Contains("siteflow.local", StringComparison.OrdinalIgnoreCase))
            {
                website.Domain = request.DomainName;
                website.CheckUrl = request.DomainName.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                    ? request.DomainName
                    : $"https://{request.DomainName}";
            }
            website.Status = WebsiteStatus.Healthy;
            website.MaintenanceMode = false;
            website.IsMonitoringEnabled = true;
        }
        else if (status is RequestStatus.NeedsReview or RequestStatus.QA or RequestStatus.ReadyToLaunch)
        {
            website.Status = WebsiteStatus.ReadyToLaunch;
        }
        else if (status == RequestStatus.Error)
        {
            website.Status = WebsiteStatus.Warning;
        }
    }

    private static RequestStatus? NextStatus(RequestStatus status) => status switch
    {
        RequestStatus.Waiting => RequestStatus.InContact,
        RequestStatus.InContact => RequestStatus.ForAdmin,
        RequestStatus.ForAdmin => RequestStatus.ForDesigner,
        RequestStatus.ForDesigner => RequestStatus.NeedsReview,
        RequestStatus.NeedsReview => RequestStatus.QA,
        RequestStatus.QA => null,
        RequestStatus.ReadyToLaunch => RequestStatus.Online,
        RequestStatus.NeedsAttention or RequestStatus.Error => RequestStatus.InContact,
        _ => null
    };

    private static string RequestMarker(WebsiteRequest request) => $"REQ-{request.Id:0000}";
    private static string CustomTaskMarker(WebsiteRequest request) => $"{RequestMarker(request)}:CUSTOM:";

    private async Task<bool> CanProvisionTestSiteAsync()
    {
        await Task.CompletedTask;
        return User.IsInRole("Admin") || User.IsInRole(TeamRoles.SuperAdmin) || User.IsInRole(TeamRoles.SysAdmin);
    }

    private async Task<bool> CanLaunchOfficialSiteAsync()
    {
        await Task.CompletedTask;
        return User.IsInRole("Admin") || User.IsInRole(TeamRoles.SuperAdmin) || User.IsInRole(TeamRoles.SysAdmin);
    }

    private async Task EnsureStageHandoffAsync(WebsiteRequest request, string? fromUserId, string? toUserId)
    {
        fromUserId ??= _userManager.GetUserId(User);
        if (string.IsNullOrWhiteSpace(fromUserId) || string.IsNullOrWhiteSpace(toUserId) || fromUserId == toUserId) return;
        if (request.Status is RequestStatus.Online or RequestStatus.Denied) return;

        var duplicate = await _db.TeamHandoffs.AnyAsync(x => x.WebsiteRequestId == request.Id && x.ToUserId == toUserId &&
            x.Status != HandoffStatus.Completed && x.Title.Contains($"{request.Status}"));
        if (duplicate) return;

        var prior = await _db.TeamHandoffs.Where(x => x.WebsiteRequestId == request.Id && x.Status != HandoffStatus.Completed).ToListAsync();
        foreach (var item in prior)
        {
            item.Status = HandoffStatus.Completed;
            item.CompletedAtUtc = DateTime.UtcNow;
            item.ResponseNote = string.IsNullOrWhiteSpace(item.ResponseNote) ? "Етапът е придвижен към следващия екип." : item.ResponseNote;
        }

        var fromUser = await _db.Users.FindAsync(fromUserId);
        var toUser = await _db.Users.FindAsync(toUserId);
        if (fromUser is null || toUser is null) return;
        var website = request.WebsiteId.HasValue ? await _db.Websites.FindAsync(request.WebsiteId.Value) : null;
        _db.TeamHandoffs.Add(new TeamHandoff
        {
            WebsiteRequestId = request.Id,
            WebsiteId = website?.Id,
            ClientAccountId = website?.ClientAccountId,
            FromUserId = fromUserId,
            ToUserId = toUserId,
            FromRole = await FunctionalRoleAsync(fromUser),
            ToRole = await FunctionalRoleAsync(toUser),
            Title = $"{request.Status}: {DisplayLabels.RequestStatusLabel(request.Status)} · {request.CompanyName}",
            Instructions = StageInstructions(request.Status),
            Priority = request.Status is RequestStatus.Error or RequestStatus.NeedsAttention ? WorkPriority.High : WorkPriority.Normal,
            DueAtUtc = DateTime.UtcNow.AddHours(request.Status == RequestStatus.ForDesigner ? 24 : 8)
        });
    }

    private async Task<string> FunctionalRoleAsync(ApplicationUser user)
    {
        var roles = await _userManager.GetRolesAsync(user);
        return roles.FirstOrDefault(TeamRoles.FunctionalRoles.Contains) ?? "Staff";
    }

    private static string StageInstructions(RequestStatus status) => status switch
    {
        RequestStatus.ForAdmin => "Създайте тестов домейн, подгответе миграцията и предайте готова среда на дизайнера.",
        RequestStatus.ForDesigner => "Оформете цветове, структура, менюта и съдържание върху тестовия сайт.",
        RequestStatus.NeedsReview or RequestStatus.QA => "Проверете визуално, технически, структурно и правописно. Върнете конкретни забележки към точния човек.",
        RequestStatus.ReadyToLaunch => "Клиентът е одобрил сайта. Качете го на официалния домейн, проверете DNS, SSL и формите, след което го отбележете като онлайн.",
        RequestStatus.InContact => "Потвърдете брифа и липсващата информация с клиента.",
        RequestStatus.NeedsAttention => "Свържете се отново и опишете резултата.",
        RequestStatus.Error => "Диагностицирайте проблема и посочете конкретното решение.",
        _ => "Приемете етапа и опишете резултата преди следващото предаване."
    };

    private static string TrimTo(string? value, int max)
    {
        var clean = value?.Trim() ?? string.Empty;
        return clean.Length <= max ? clean : clean[..max];
    }
}
