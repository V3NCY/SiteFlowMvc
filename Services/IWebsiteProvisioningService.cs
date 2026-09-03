using SiteFlow.Models;

namespace SiteFlow.Services;

public interface IWebsiteProvisioningService
{
    Task<Website> CreateTestSiteAsync(
        string companyName,
        string? contactName,
        string? contactEmail,
        string? contactPhone,
        int? websiteTemplateId,
        string? requestedDomain,
        string? createdByUserId,
        bool reuseExistingClient = true,
        CancellationToken cancellationToken = default);
}
