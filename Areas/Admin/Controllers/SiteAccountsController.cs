using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SiteFlow.Data;
using SiteFlow.Models;
using SiteFlow.ViewModels;

namespace SiteFlow.Areas.Admin.Controllers;

/// <summary>
/// "Акаунти и достъпи" for one dossier: CMS users of the client (create, role, reset password)
/// and stored logins for the site (imported + added by the team). Passwords are only revealed to Admins and every reveal is logged.
/// </summary>
[Area("Admin"), Authorize(Roles = "Admin,Staff")]
public class SiteAccountsController : Controller
{
    private const string AuditEntity = "Достъп";
    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IDataProtector _importedProtector;
    private readonly IDataProtector _credentialProtector;

    public SiteAccountsController(ApplicationDbContext db, UserManager<ApplicationUser> userManager, IDataProtectionProvider protection)
    {
        _db = db;
        _userManager = userManager;
        _importedProtector = protection.CreateProtector("SiteFlow.ManagedSiteCredentials.v1");
        _credentialProtector = protection.CreateProtector("SiteFlow.SiteCredentials.v1");
    }

    [HttpGet]
    public async Task<IActionResult> Index(int websiteId)
    {
        var website = await _db.Websites.AsNoTracking().Include(x => x.ClientAccount)
            .FirstOrDefaultAsync(x => x.Id == websiteId && !x.IsDeleted);
        if (website is null) return NotFound();

        var profile = await _db.ManagedSiteProfiles.AsNoTracking().FirstOrDefaultAsync(x => x.WebsiteId == websiteId);
        var imported = new List<ImportedCredentialRow>();
        var importedError = false;
        if (!string.IsNullOrWhiteSpace(profile?.ProtectedCredentials))
        {
            var values = TryReadImported(profile.ProtectedCredentials);
            if (values is null) importedError = true;
            else imported = values.Select(x => new ImportedCredentialRow { Key = x.Key, IsSecret = IsSecretKey(x.Key), Value = IsSecretKey(x.Key) ? string.Empty : x.Value }).ToList();
        }

        return View(new SiteAccountsViewModel
        {
            Website = website,
            Client = website.ClientAccount,
            Members = await _db.ClientMemberships.AsNoTracking().Include(x => x.User)
                .Where(x => x.ClientAccountId == website.ClientAccountId)
                .OrderByDescending(x => x.ClientRole == ClientRoles.SiteOwner).ThenBy(x => x.User.DisplayName).ToListAsync(),
            Credentials = await _db.SiteCredentials.AsNoTracking().Where(x => x.WebsiteId == websiteId).OrderBy(x => x.Label).ToListAsync(),
            Imported = imported,
            ImportedError = importedError,
            AccessLog = await _db.CmsAuditEntries.AsNoTracking()
                .Where(x => x.WebsiteId == websiteId && x.EntityType == AuditEntity)
                .OrderByDescending(x => x.CreatedAtUtc).Take(15).ToListAsync(),
            CanRevealSecrets = User.IsInRole("Admin"),
            OneTimePassword = TempData["OneTimePassword"] as string,
            OneTimePasswordFor = TempData["OneTimePasswordFor"] as string
        });
    }

    // ---------- CMS users ----------

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "Admin")]
    public async Task<IActionResult> CreateUser(int websiteId, string email, string? username, string? displayName, string clientRole, string? password)
    {
        var website = await _db.Websites.Include(x => x.ClientAccount).FirstOrDefaultAsync(x => x.Id == websiteId && !x.IsDeleted);
        if (website is null) return NotFound();
        email = (email ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(email)) return Back(websiteId, "Имейлът е задължителен.");

        clientRole = NormalizeRole(clientRole);
        if (clientRole == ClientRoles.SiteOwner && await _db.ClientMemberships.AnyAsync(x => x.ClientAccountId == website.ClientAccountId && x.ClientRole == ClientRoles.SiteOwner))
            return Back(websiteId, "Сайтът вече има главен клиентски администратор.");

        var generated = string.IsNullOrWhiteSpace(password);
        var initialPassword = generated ? GeneratePassword() : password!.Trim();

        var user = await _userManager.FindByEmailAsync(email);
        var isNewUser = user is null;
        if (user is null)
        {
            user = new ApplicationUser
            {
                UserName = string.IsNullOrWhiteSpace(username) ? email : username.Trim(),
                Email = email,
                EmailConfirmed = true,
                DisplayName = string.IsNullOrWhiteSpace(displayName) ? email : displayName.Trim(),
                Department = "Client",
                JobTitle = ClientRoles.Label(clientRole),
                IsActive = true
            };
            var created = await _userManager.CreateAsync(user, initialPassword);
            if (!created.Succeeded) return Back(websiteId, string.Join(" ", created.Errors.Select(x => x.Description)));
        }
        else if (await _userManager.IsInRoleAsync(user, "Admin") || await _userManager.IsInRoleAsync(user, "Staff"))
        {
            return Back(websiteId, "Този имейл принадлежи на служител. Използвайте друг имейл за клиентски достъп.");
        }

        if (!await _userManager.IsInRoleAsync(user, "Client")) await _userManager.AddToRoleAsync(user, "Client");
        if (await _db.ClientMemberships.AnyAsync(x => x.ClientAccountId == website.ClientAccountId && x.UserId == user.Id))
            return Back(websiteId, "Този потребител вече има достъп до сайта.");

        _db.ClientMemberships.Add(new ClientMembership { ClientAccountId = website.ClientAccountId, UserId = user.Id, ClientRole = clientRole });
        await AuditAsync(websiteId, "Създаден акаунт", user.DisplayName, $"{user.Email} · {ClientRoles.Label(clientRole)}{(isNewUser ? "" : " · съществуващ потребител")}");
        await _db.SaveChangesAsync();

        if (isNewUser)
        {
            TempData["OneTimePassword"] = initialPassword;
            TempData["OneTimePasswordFor"] = $"{user.UserName} ({user.Email})";
            return Back(websiteId, "Акаунтът е създаден.");
        }
        return Back(websiteId, "Съществуващият потребител е свързан със сайта. Паролата му не е променена – използвайте „Нова парола“, ако е нужно.");
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "Admin")]
    public async Task<IActionResult> UpdateUser(int websiteId, int membershipId, string clientRole, bool isActive)
    {
        var membership = await MembershipAsync(websiteId, membershipId);
        if (membership is null) return NotFound();

        clientRole = NormalizeRole(clientRole);
        if (clientRole == ClientRoles.SiteOwner && membership.ClientRole != ClientRoles.SiteOwner &&
            await _db.ClientMemberships.AnyAsync(x => x.ClientAccountId == membership.ClientAccountId && x.ClientRole == ClientRoles.SiteOwner))
            return Back(websiteId, "Вече има главен клиентски администратор. Първо сменете неговата роля.");

        membership.ClientRole = clientRole;
        membership.User.JobTitle = ClientRoles.Label(clientRole);
        membership.User.IsActive = isActive;
        await AuditAsync(websiteId, "Променени права", membership.User.DisplayName, $"{ClientRoles.Label(clientRole)} · {(isActive ? "активен" : "спрян")}");
        await _db.SaveChangesAsync();
        return Back(websiteId, "Правата са обновени.");
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "Admin")]
    public async Task<IActionResult> ResetPassword(int websiteId, int membershipId, string? password)
    {
        var membership = await MembershipAsync(websiteId, membershipId);
        if (membership is null) return NotFound();
        var newPassword = string.IsNullOrWhiteSpace(password) ? GeneratePassword() : password.Trim();

        var token = await _userManager.GeneratePasswordResetTokenAsync(membership.User);
        var result = await _userManager.ResetPasswordAsync(membership.User, token, newPassword);
        if (!result.Succeeded) return Back(websiteId, string.Join(" ", result.Errors.Select(x => x.Description)));
        await _userManager.SetLockoutEndDateAsync(membership.User, null);
        await _userManager.ResetAccessFailedCountAsync(membership.User);

        await AuditAsync(websiteId, "Нова парола", membership.User.DisplayName, membership.User.Email ?? string.Empty);
        await _db.SaveChangesAsync();
        TempData["OneTimePassword"] = newPassword;
        TempData["OneTimePasswordFor"] = $"{membership.User.UserName} ({membership.User.Email})";
        return Back(websiteId, "Паролата е сменена.");
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "Admin")]
    public async Task<IActionResult> RemoveUser(int websiteId, int membershipId)
    {
        var membership = await MembershipAsync(websiteId, membershipId);
        if (membership is null) return NotFound();
        _db.ClientMemberships.Remove(membership);
        await AuditAsync(websiteId, "Премахнат достъп", membership.User.DisplayName, membership.User.Email ?? string.Empty);
        await _db.SaveChangesAsync();
        return Back(websiteId, "Достъпът до сайта е премахнат. Потребителският акаунт е запазен.");
    }

    // ---------- Stored site logins ----------

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "Admin")]
    public async Task<IActionResult> SaveCredential(int websiteId, int? id, string label, string? loginUrl, string? username, string? password, string? notes)
    {
        if (!await _db.Websites.AnyAsync(x => x.Id == websiteId && !x.IsDeleted)) return NotFound();
        if (string.IsNullOrWhiteSpace(label)) return Back(websiteId, "Въведете за какво е достъпът (напр. WordPress админ).");

        var credential = id.HasValue ? await _db.SiteCredentials.FirstOrDefaultAsync(x => x.Id == id && x.WebsiteId == websiteId) : null;
        if (id.HasValue && credential is null) return NotFound();
        if (credential is null)
        {
            credential = new SiteCredential { WebsiteId = websiteId };
            _db.SiteCredentials.Add(credential);
        }

        credential.Label = label.Trim();
        credential.LoginUrl = (loginUrl ?? string.Empty).Trim();
        credential.Username = (username ?? string.Empty).Trim();
        credential.Notes = (notes ?? string.Empty).Trim();
        if (!string.IsNullOrEmpty(password)) credential.ProtectedPassword = _credentialProtector.Protect(password);
        credential.UpdatedAtUtc = DateTime.UtcNow;
        credential.UpdatedByName = await UserNameAsync();
        await AuditAsync(websiteId, id.HasValue ? "Редактиран достъп" : "Добавен достъп", credential.Label, credential.Username);
        await _db.SaveChangesAsync();
        return Back(websiteId, "Достъпът е запазен.", "#logins");
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "Admin")]
    public async Task<IActionResult> DeleteCredential(int websiteId, int id)
    {
        var credential = await _db.SiteCredentials.FirstOrDefaultAsync(x => x.Id == id && x.WebsiteId == websiteId);
        if (credential is null) return NotFound();
        _db.SiteCredentials.Remove(credential);
        await AuditAsync(websiteId, "Изтрит достъп", credential.Label, credential.Username);
        await _db.SaveChangesAsync();
        return Back(websiteId, "Достъпът е изтрит.", "#logins");
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "Admin")]
    public async Task<IActionResult> Reveal(int websiteId, int? credentialId, string? importedKey)
    {
        string? value = null;
        string name;
        if (credentialId.HasValue)
        {
            var credential = await _db.SiteCredentials.AsNoTracking().FirstOrDefaultAsync(x => x.Id == credentialId && x.WebsiteId == websiteId);
            if (credential is null) return NotFound();
            name = credential.Label;
            if (!string.IsNullOrEmpty(credential.ProtectedPassword))
            {
                try { value = _credentialProtector.Unprotect(credential.ProtectedPassword); }
                catch (System.Security.Cryptography.CryptographicException) { return Json(new { ok = false, message = "Паролата не може да бъде разчетена (сменен ключ за криптиране)." }); }
            }
        }
        else if (!string.IsNullOrWhiteSpace(importedKey))
        {
            var profile = await _db.ManagedSiteProfiles.AsNoTracking().FirstOrDefaultAsync(x => x.WebsiteId == websiteId);
            var values = profile is null ? null : TryReadImported(profile.ProtectedCredentials);
            if (values is null || !values.TryGetValue(importedKey, out value)) return NotFound();
            name = $"Импорт: {importedKey}";
        }
        else return BadRequest();

        await AuditAsync(websiteId, "Показана парола", name, string.Empty);
        await _db.SaveChangesAsync();
        return Json(new { ok = true, value = value ?? string.Empty });
    }

    // ---------- helpers ----------

    private Dictionary<string, string>? TryReadImported(string? protectedJson)
    {
        if (string.IsNullOrWhiteSpace(protectedJson)) return null;
        try { return JsonSerializer.Deserialize<Dictionary<string, string>>(_importedProtector.Unprotect(protectedJson)); }
        catch (Exception ex) when (ex is CryptographicException or JsonException) { return null; }
    }

    private static bool IsSecretKey(string key) =>
        key.Contains("password", StringComparison.OrdinalIgnoreCase) || key.Contains("парола", StringComparison.OrdinalIgnoreCase) || key.Contains("Стари", StringComparison.OrdinalIgnoreCase);

    private Task<ClientMembership?> MembershipAsync(int websiteId, int membershipId) =>
        _db.ClientMemberships.Include(x => x.User)
            .FirstOrDefaultAsync(x => x.Id == membershipId && _db.Websites.Any(w => w.Id == websiteId && w.ClientAccountId == x.ClientAccountId));

    private static string NormalizeRole(string? role) =>
        role == ClientRoles.SiteOwner || ClientRoles.AssignableRoles.Contains(role) ? role! : ClientRoles.Editor;

    private static string GeneratePassword()
    {
        const string upper = "ABCDEFGHJKLMNPQRSTUVWXYZ", lower = "abcdefghijkmnopqrstuvwxyz", digits = "23456789", symbols = "!@#$%*-_";
        var all = upper + lower + digits + symbols;
        var chars = new List<char>
        {
            upper[RandomNumberGenerator.GetInt32(upper.Length)],
            lower[RandomNumberGenerator.GetInt32(lower.Length)],
            digits[RandomNumberGenerator.GetInt32(digits.Length)],
            symbols[RandomNumberGenerator.GetInt32(symbols.Length)]
        };
        while (chars.Count < 12) chars.Add(all[RandomNumberGenerator.GetInt32(all.Length)]);
        return new string(chars.OrderBy(_ => RandomNumberGenerator.GetInt32(1000)).ToArray());
    }

    private async Task AuditAsync(int websiteId, string action, string entityName, string details)
    {
        _db.CmsAuditEntries.Add(new CmsAuditEntry
        {
            WebsiteId = websiteId,
            UserId = _userManager.GetUserId(User),
            UserDisplayName = await UserNameAsync(),
            Action = action,
            EntityType = AuditEntity,
            EntityName = entityName.Length > 180 ? entityName[..180] : entityName,
            Details = details
        });
    }

    private async Task<string> UserNameAsync()
    {
        var user = await _userManager.GetUserAsync(User);
        return user?.DisplayName ?? User.Identity?.Name ?? "Екип";
    }

    private IActionResult Back(int websiteId, string message, string anchor = "#users")
    {
        TempData["Toast"] = message;
        return Redirect(Url.Action(nameof(Index), new { websiteId }) + anchor);
    }
}
