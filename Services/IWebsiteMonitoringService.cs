namespace SiteFlow.Services;
public interface IWebsiteMonitoringService
{
    Task<int> RunAllAsync(CancellationToken cancellationToken = default);
}
