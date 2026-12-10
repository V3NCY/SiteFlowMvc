using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SiteFlow.Data;
using SiteFlow.Models;
using SiteFlow.ViewModels;
using SiteFlow.Services;

namespace SiteFlow.Areas.Admin.Controllers;

[Area("Admin"), Authorize(Roles = "Admin,Staff")]
public class WebsitesController : Controller
{
    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase) { ".jpg", ".jpeg", ".png", ".webp", ".gif", ".svg", ".mp4", ".webm", ".mov", ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx", ".txt", ".zip" };
    private const long MaxUploadBytes = 100 * 1024 * 1024;

    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IWebHostEnvironment _environment;

    public WebsitesController(ApplicationDbContext db, UserManager<ApplicationUser> userManager, IWebHostEnvironment environment)
    {
        _db = db;
        _userManager = userManager;
        _environment = environment;
    }

    public async Task<IActionResult> Index(string? q, WebsiteStatus? status)
    {
        var query = _db.Websites
            .Include(x => x.ClientAccount)
            .Include(x => x.WebsiteTemplate)
            .Include(x => x.ManagedProfile)
            .Where(x => !x.IsArchived && !x.IsDeleted)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(q))
        {
            q = q.Trim();
            query = query.Where(x => x.Name.Contains(q) || x.Domain.Contains(q) || x.ClientAccount.CompanyName.Contains(q));
        }

        if (status.HasValue) query = query.Where(x => x.Status == status);

        ViewBag.Query = q;
        ViewBag.Status = status;
        return View(await query.OrderBy(x => x.ClientAccount.CompanyName).ToListAsync());
    }

    public async Task<IActionResult> Dossiers(string? q)
    {
        var query = _db.Websites
            .Include(x => x.ClientAccount)
            .Include(x => x.WebsiteTemplate)
            .Include(x => x.ManagedProfile)
            .Where(x => !x.IsArchived && !x.IsDeleted)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(q))
        {
            q = q.Trim();
            query = query.Where(x => x.Name.Contains(q) || x.Domain.Contains(q) || x.ClientAccount.CompanyName.Contains(q));
        }

        ViewBag.Query = q;
        return View(await query.OrderBy(x => x.ClientAccount.CompanyName).ToListAsync());
    }

    [HttpGet]
    public async Task<IActionResult> Dossier(int id)
    {
        var website = await _db.Websites
            .AsSplitQuery()
            .Include(x => x.ClientAccount)
            .Include(x => x.WebsiteTemplate)
            .Include(x => x.Pages)
            .Include(x => x.MediaAssets)
            .Include(x => x.Incidents)
            .FirstOrDefaultAsync(x => x.Id == id && !x.IsArchived && !x.IsDeleted);
        if (website is null) return NotFound();

        var request = await _db.WebsiteRequests
            .Include(x => x.AssignedToUser)
            .Where(x => !x.IsArchived && !x.IsDeleted &&
                (x.CompanyName == website.ClientAccount.CompanyName ||
                 (!string.IsNullOrWhiteSpace(website.Domain) && x.DomainName == website.Domain)))
            .OrderByDescending(x => x.CreatedAtUtc)
            .FirstOrDefaultAsync();

        var requestMarker = request is null ? string.Empty : $"REQ-{request.Id:0000}";
        var tasksQuery = _db.TeamOrders
            .Include(x => x.AssignedToUser)
            .Where(x => x.ClientAccountId == website.ClientAccountId && !x.IsArchived && !x.IsDeleted);
        if (!string.IsNullOrWhiteSpace(requestMarker))
            tasksQuery = _db.TeamOrders
                .Include(x => x.AssignedToUser)
                .Where(x => !x.IsArchived && !x.IsDeleted && (x.ClientAccountId == website.ClientAccountId || x.Notes.Contains(requestMarker)));
        var tasks = await tasksQuery.OrderBy(x => x.Status).ThenBy(x => x.DueAtUtc).ToListAsync();

        var staffInRole = await _userManager.GetUsersInRoleAsync("Staff");
        var staff = staffInRole
            .Where(x => x.IsActive && !x.DisplayName.Contains("Legacy", StringComparison.OrdinalIgnoreCase))
            .OrderBy(StaffOrder)
            .ThenBy(x => x.DisplayName)
            .ToList();
        var clientUsers = await _db.ClientMemberships
            .Include(x => x.User)
            .Where(x => x.ClientAccountId == website.ClientAccountId)
            .OrderBy(x => x.User.DisplayName)
            .ToListAsync();

        var updaterIds = website.Pages
            .Where(x => !string.IsNullOrWhiteSpace(x.UpdatedByUserId))
            .Select(x => x.UpdatedByUserId!)
            .Distinct()
            .ToList();
        var updaters = await _db.Users.Where(x => updaterIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id);
        var activities = BuildActivities(website, request, tasks, updaters);
        var deadlines = tasks.Where(x => x.Status != WorkStatus.Done && x.DueAtUtc.HasValue).Select(x => x.DueAtUtc!.Value).ToList();
        var (currentStage, isCompleted) = ResolveStage(website, request);
        var managedProfile = await _db.ManagedSiteProfiles.FirstOrDefaultAsync(x => x.WebsiteId == website.Id);
        var paymentHistory = managedProfile is null
            ? new List<PaymentRecord>()
            : await _db.PaymentRecords.Where(x => x.ManagedSiteProfileId == managedProfile.Id).OrderByDescending(x => x.PaidOn).ThenByDescending(x => x.CreatedAtUtc).Take(20).ToListAsync();

        return View(new ClientDossierViewModel
        {
            Client = website.ClientAccount,
            Website = website,
            Request = request,
            ManagedProfile = managedProfile,
            PaymentHistory = paymentHistory,
            Tasks = tasks,
            Staff = staff,
            ClientUsers = clientUsers,
            Files = website.MediaAssets.Where(x => x.Folder == MediaAsset.InternalDocumentsFolder).OrderByDescending(x => x.UploadedAtUtc).ToList(),
            Activities = activities,
            CurrentStage = currentStage,
            IsCompleted = isCompleted,
            ProjectDeadlineUtc = deadlines.Count == 0 ? null : deadlines.Max(),
            Services = await _db.ClientServiceSubscriptions.AsNoTracking().Include(x => x.ServiceOffering).Include(x => x.Events)
                .Where(x => x.ClientAccountId == website.ClientAccountId)
                .OrderBy(x => x.Status == SubscriptionStatuses.Cancelled || x.Status == SubscriptionStatuses.Rejected || x.Status == SubscriptionStatuses.Completed)
                .ThenByDescending(x => x.RequestedAtUtc).Take(20).ToListAsync(),
            ServiceCatalog = await _db.ServiceOfferings.AsNoTracking().Where(x => x.IsActive).OrderBy(x => x.SortOrder).ThenBy(x => x.Name).ToListAsync(),
            SiteCredentialCount = await _db.SiteCredentials.CountAsync(x => x.WebsiteId == website.Id),
            Termination = await _db.ContractTerminations.AsNoTracking().Where(x => x.WebsiteId == website.Id && TerminationStages.Open.Contains(x.Stage)).OrderByDescending(x => x.CreatedAtUtc).FirstOrDefaultAsync(),
            PackageCard = await BuildPackageCardAsync(website)
        });
    }

    private async Task<SitePackageCardViewModel> BuildPackageCardAsync(Website website)
    {
        var packages = HttpContext.RequestServices.GetRequiredService<ISitePackageService>();
        return new SitePackageCardViewModel
        {
            Website = website,
            Package = await _db.SitePackages.AsNoTracking().FirstOrDefaultAsync(x => x.WebsiteId == website.Id),
            Usage = await packages.GetUsageAsync(website.Id),
            Corrections = await _db.FormSubmissions.AsNoTracking().Where(x => x.WebsiteId == website.Id && x.FormName == CorrectionRequests.FormName)
                .OrderByDescending(x => x.CreatedAtUtc).Take(30).ToListAsync(),
            Extras = await _db.SiteExtraCharges.AsNoTracking().Where(x => x.WebsiteId == website.Id)
                .OrderBy(x => x.Status == ExtraStatuses.Paid || x.Status == ExtraStatuses.Cancelled).ThenByDescending(x => x.CreatedAtUtc).Take(15).ToListAsync(),
            PaidThroughDate = await _db.ManagedSiteProfiles.AsNoTracking().Where(x => x.WebsiteId == website.Id).Select(x => x.PaidThroughDate).FirstOrDefaultAsync(),
            ReturnUrl = Url.Action("Dossier", new { id = website.Id }) + "#package"
        };
    }

    [HttpPost, ValidateAntiForgeryToken]
    [RequestSizeLimit(MaxUploadBytes)]
    public async Task<IActionResult> UploadDossierFile(int websiteId, IFormFile? file)
    {
        var website = await _db.Websites.FirstOrDefaultAsync(x => x.Id == websiteId && !x.IsArchived && !x.IsDeleted);
        if (website is null) return NotFound();
        if (file is null || file.Length == 0)
        {
            TempData["Toast"] = "Изберете файл за качване.";
            return RedirectToAction(nameof(Dossier), new { id = websiteId });
        }
        if (file.Length > MaxUploadBytes)
        {
            TempData["Toast"] = "Максималният размер на файла е 100 MB.";
            return RedirectToAction(nameof(Dossier), new { id = websiteId });
        }

        var extension = Path.GetExtension(file.FileName);
        if (!AllowedExtensions.Contains(extension))
        {
            TempData["Toast"] = "Позволени са снимки, видео, PDF, Office документи, текст и ZIP файлове.";
            return RedirectToAction(nameof(Dossier), new { id = websiteId });
        }

        var relativeFolder = Path.Combine("App_Data", "dossiers", website.Id.ToString());
        var folder = Path.Combine(_environment.ContentRootPath, relativeFolder);
        Directory.CreateDirectory(folder);
        var storedName = $"{Guid.NewGuid():N}{extension.ToLowerInvariant()}";
        var physicalPath = Path.Combine(folder, storedName);
        await using (var stream = System.IO.File.Create(physicalPath))
            await file.CopyToAsync(stream);

        _db.MediaAssets.Add(new MediaAsset
        {
            WebsiteId = website.Id,
            FileName = Path.GetFileName(file.FileName),
            Url = $"internal/{website.Id}/{storedName}",
            ContentType = string.IsNullOrWhiteSpace(file.ContentType) ? "application/octet-stream" : file.ContentType,
            SizeBytes = file.Length,
            IsOptimized = false,
            Folder = MediaAsset.InternalDocumentsFolder,
            UploadedAtUtc = DateTime.UtcNow
        });
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Файлът е добавен към клиентското досие.";
        return RedirectToAction(nameof(Dossier), new { id = websiteId });
    }

    [HttpGet]
    public async Task<IActionResult> DownloadDossierFile(int id)
    {
        var asset = await _db.MediaAssets.Include(x => x.Website)
            .FirstOrDefaultAsync(x => x.Id == id && x.Folder == MediaAsset.InternalDocumentsFolder && !x.Website.IsArchived && !x.Website.IsDeleted);
        if (asset is null) return NotFound();

        var storedName = Path.GetFileName(asset.Url);
        var physicalPath = Path.Combine(_environment.ContentRootPath, "App_Data", "dossiers", asset.WebsiteId.ToString(), storedName);
        if (!System.IO.File.Exists(physicalPath)) return NotFound();
        return PhysicalFile(physicalPath, asset.ContentType, asset.FileName);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleMonitoring(int id, string? returnTo)
    {
        var website = await _db.Websites.FirstOrDefaultAsync(x => x.Id == id && !x.IsArchived && !x.IsDeleted);
        if (website is null) return NotFound();

        var enabled = !website.IsMonitoringEnabled;

        if (enabled && string.IsNullOrWhiteSpace(website.Domain))
        {
            TempData["Toast"] = "Първо задайте домейн на сайта, за да включите AI мониторинга.";
            return string.Equals(returnTo, "Dossiers", StringComparison.OrdinalIgnoreCase)
                ? RedirectToAction(nameof(Dossiers))
                : RedirectToAction(nameof(Dossier), new { id });
        }

        if (enabled && string.IsNullOrWhiteSpace(website.CheckUrl))
        {
            var domain = website.Domain.Trim().TrimEnd('/');
            website.CheckUrl = domain.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                ? domain
                : $"https://{domain}";
        }

        website.IsMonitoringEnabled = enabled;
        await _db.SaveChangesAsync();
        TempData["Toast"] = enabled && website.MaintenanceMode
            ? "AI мониторингът е включен, но е паузиран, докато сайтът е в режим поддръжка."
            : enabled
            ? "AI мониторингът е включен. Сайтът вече може да бъде избран от Таблото."
            : "AI мониторингът е изключен за този сайт.";
        return string.Equals(returnTo, "Dossiers", StringComparison.OrdinalIgnoreCase)
            ? RedirectToAction(nameof(Dossiers))
            : RedirectToAction(nameof(Dossier), new { id });
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var website = await _db.Websites.Include(x => x.ClientAccount).Include(x => x.WebsiteTemplate).FirstOrDefaultAsync(x => x.Id == id && !x.IsArchived);
        if (website is null) return NotFound();
        ViewBag.Templates = await _db.WebsiteTemplates.Where(x => x.IsPublished).OrderBy(x => x.Name).ToListAsync();
        return View(website);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, string name, string? domain, int? websiteTemplateId, WebsiteStatus status, string defaultLanguage, string clientEditingMode, bool maintenanceMode, bool isMonitoringEnabled)
    {
        var website = await _db.Websites.FirstOrDefaultAsync(x => x.Id == id && !x.IsArchived);
        if (website is null) return NotFound();
        if (string.IsNullOrWhiteSpace(name))
        {
            TempData["Toast"] = "Името на сайта е задължително.";
            return RedirectToAction(nameof(Edit), new { id });
        }

        var cleanDomain = (domain ?? "").Trim().TrimEnd('/');
        website.Name = name.Trim();
        website.Domain = cleanDomain;
        website.CheckUrl = string.IsNullOrWhiteSpace(cleanDomain) ? "" : (cleanDomain.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? cleanDomain : $"https://{cleanDomain}");
        website.WebsiteTemplateId = websiteTemplateId;
        website.Status = status;
        website.DefaultLanguage = string.IsNullOrWhiteSpace(defaultLanguage) ? "bg" : defaultLanguage.Trim();
        website.ClientEditingMode = clientEditingMode;
        website.MaintenanceMode = maintenanceMode;
        website.IsMonitoringEnabled = isMonitoringEnabled;
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Сайтът е редактиран.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Archive(int id, string? reason)
    {
        var website = await _db.Websites.Include(x => x.ClientAccount).FirstOrDefaultAsync(x => x.Id == id);
        if (website is null) return NotFound();
        if (!string.IsNullOrWhiteSpace(website.PendingArchiveAction))
        {
            TempData["Toast"] = "За този сайт вече има действие, което чака одобрение.";
            return RedirectToAction(nameof(Index));
        }
        RequestArchiveApproval(website, "Archive", reason);
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Архивирането е изпратено за одобрение от друг супер админ.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id, string? reason)
    {
        var website = await _db.Websites.FindAsync(id);
        if (website is null) return NotFound();
        if (!string.IsNullOrWhiteSpace(website.PendingArchiveAction))
        {
            TempData["Toast"] = "За този сайт вече има действие, което чака одобрение.";
            return RedirectToAction(nameof(Index));
        }
        RequestArchiveApproval(website, "Delete", reason);
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Изтриването е изпратено за одобрение от друг супер админ.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Restore(int id)
    {
        if (!await CanSeeArchiveAsync()) return Forbid();
        var website = await _db.Websites.FindAsync(id);
        if (website is null) return NotFound();
        website.IsArchived = false;
        website.IsDeleted = false;
        website.ArchivedAtUtc = null;
        website.ArchivedByUserId = null;
        website.ArchiveReason = "";
        website.PendingArchiveAction = "";
        website.ArchiveRequestedAtUtc = null;
        website.ArchiveRequestedByUserId = null;
        var linkedRequests = await _db.WebsiteRequests
            .Where(x => x.WebsiteId == website.Id ||
                (!x.WebsiteId.HasValue && x.CompanyName == website.ClientAccount.CompanyName) ||
                (!x.WebsiteId.HasValue && x.DomainName != "" && x.DomainName == website.Domain))
            .ToListAsync();
        foreach (var request in linkedRequests)
        {
            request.IsArchived = false;
            request.IsDeleted = false;
            request.ArchivedAtUtc = null;
            request.ArchivedByUserId = null;
            request.ArchiveReason = "";
            request.PendingArchiveAction = "";
            request.ArchiveRequestedAtUtc = null;
            request.ArchiveRequestedByUserId = null;
        }
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Сайтът и свързаната заявка са върнати в активните списъци.";
        return RedirectToAction("Index", "Archive", new { area = "Admin" });
    }

    private void RequestArchiveApproval(Website website, string action, string? reason)
    {
        website.PendingArchiveAction = action;
        website.ArchiveRequestedAtUtc = DateTime.UtcNow;
        website.ArchiveRequestedByUserId = _userManager.GetUserId(User);
        website.ArchiveReason = string.IsNullOrWhiteSpace(reason)
            ? action == "Delete" ? "Заявено изтриване." : "Заявено архивиране."
            : reason.Trim();
    }

    private async Task<bool> CanSeeArchiveAsync()
    {
        await Task.CompletedTask;
        return User.IsInRole("Admin") || User.IsInRole(TeamRoles.SuperAdmin) || User.IsInRole(TeamRoles.SysAdmin);
    }

    private static int StaffOrder(ApplicationUser user)
    {
        var profile = $"{user.Department} {user.JobTitle}".ToLowerInvariant();
        if (profile.Contains("call")) return 0;
        if (profile.Contains("sys") || profile.Contains("infrastructure")) return 1;
        if (profile.Contains("design")) return 2;
        if (profile.Contains("qa") || profile.Contains("quality")) return 3;
        return 4;
    }

    private static (int CurrentStage, bool IsCompleted) ResolveStage(Website website, WebsiteRequest? request)
    {
        if (request?.Status == RequestStatus.Online || website.Status == WebsiteStatus.Healthy)
            return (4, true);
        if (website.Status == WebsiteStatus.ReadyToLaunch || request?.Status is RequestStatus.NeedsReview or RequestStatus.QA)
            return (4, false);
        if (request?.Status == RequestStatus.ForDesigner)
            return (3, false);
        if (request?.Status == RequestStatus.ForAdmin)
            return (string.IsNullOrWhiteSpace(website.Domain) ? 1 : 2, false);
        if (request?.Status is RequestStatus.Waiting or RequestStatus.InContact or RequestStatus.NeedsAttention)
            return (0, false);
        return website.Status == WebsiteStatus.Setup ? (1, false) : (0, false);
    }

    private static List<ClientDossierActivityViewModel> BuildActivities(
        Website website,
        WebsiteRequest? request,
        IEnumerable<TeamOrder> tasks,
        IReadOnlyDictionary<string, ApplicationUser> updaters)
    {
        var activities = new List<ClientDossierActivityViewModel>();
        if (request is not null)
        {
            activities.Add(new ClientDossierActivityViewModel
            {
                ActorName = request.AssignedToUser?.DisplayName ?? request.ContactName,
                ActorClass = DisplayLabels.OwnerColorClass(request.AssignedToUser),
                Description = $"Заявката е регистрирана със статус „{DisplayLabels.RequestStatusLabel(request.Status)}“.",
                OccurredAtUtc = request.CreatedAtUtc
            });
        }

        activities.AddRange(tasks.Select(task => new ClientDossierActivityViewModel
        {
            ActorName = task.AssignedToUser?.DisplayName ?? "Екип SiteFlow",
            ActorClass = DisplayLabels.OwnerColorClass(task.AssignedToUser),
            Description = $"{DisplayLabels.WorkStatusLabel(task.Status)}: {task.Title}",
            OccurredAtUtc = task.CreatedAtUtc
        }));
        activities.AddRange(website.MediaAssets.Select(asset => new ClientDossierActivityViewModel
        {
            ActorName = "Клиентски CMS",
            ActorClass = "owner-default",
            Description = $"Добавен е файл „{asset.FileName}“.",
            OccurredAtUtc = asset.UploadedAtUtc
        }));
        activities.AddRange(website.Pages.Select(page =>
        {
            var updater = !string.IsNullOrWhiteSpace(page.UpdatedByUserId) && updaters.TryGetValue(page.UpdatedByUserId, out var user) ? user : null;
            return new ClientDossierActivityViewModel
            {
                ActorName = updater?.DisplayName ?? "Клиентски CMS",
                ActorClass = DisplayLabels.OwnerColorClass(updater),
                Description = $"Обновена е страница „{page.Title}“.",
                OccurredAtUtc = page.UpdatedAtUtc
            };
        }));
        activities.AddRange(website.Incidents.Select(incident => new ClientDossierActivityViewModel
        {
            ActorName = "AI мониторинг",
            ActorClass = incident.Severity == IncidentSeverity.Critical ? "owner-critical" : "owner-default",
            Description = $"Засечен сигнал: {incident.Title}",
            OccurredAtUtc = incident.DetectedAtUtc
        }));

        return activities.OrderByDescending(x => x.OccurredAtUtc).Take(8).ToList();
    }
}
