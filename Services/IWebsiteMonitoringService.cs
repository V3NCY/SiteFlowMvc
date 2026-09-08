namespace SiteFlow.Services;
public interface IWebsiteMonitoringService
{
    Task<int> RunAllAsync(CancellationToken cancellationToken = default);
    Task<int> RunSelectedAsync(IReadOnlyCollection<int> websiteIds, CancellationToken cancellationToken = default);
}
