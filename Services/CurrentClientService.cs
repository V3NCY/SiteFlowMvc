using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using SiteFlow.Data;
using SiteFlow.Models;

namespace SiteFlow.Services;

public class CurrentClientService : ICurrentClientService
{
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly ApplicationDbContext _db;

    public CurrentClientService(IHttpContextAccessor httpContextAccessor, ApplicationDbContext db)
    {
        _httpContextAccessor = httpContextAccessor;
        _db = db;
    }

    public async Task<ClientAccount?> GetCurrentClientAsync()
    {
        var userId = _httpContextAccessor.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId)) return null;
        return await _db.ClientMemberships.Where(x => x.UserId == userId).Select(x => x.ClientAccount).FirstOrDefaultAsync();
    }

    public async Task<Website?> GetPrimaryWebsiteAsync()
    {
        var client = await GetCurrentClientAsync();
        if (client is null) return null;
        return await _db.Websites.Include(x => x.WebsiteTemplate).FirstOrDefaultAsync(x => x.ClientAccountId == client.Id && !x.IsArchived);
    }
}
