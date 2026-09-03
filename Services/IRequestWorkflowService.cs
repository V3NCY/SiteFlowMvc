using SiteFlow.Models;

namespace SiteFlow.Services;

public interface IRequestWorkflowService
{
    Task<string?> EnsureTaskForRequestAsync(WebsiteRequest request, RequestStatus status, string? preferredAssigneeId = null, CancellationToken cancellationToken = default);
}
