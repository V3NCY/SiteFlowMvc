using SiteFlow.Models;
namespace SiteFlow.Services;
public interface ICurrentClientService
{
    Task<ClientAccount?> GetCurrentClientAsync();
    Task<Website?> GetPrimaryWebsiteAsync();
}
