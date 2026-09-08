using SiteFlow.Models;

namespace SiteFlow.ViewModels;

public class HandoffCenterViewModel
{
    public List<TeamHandoff> Handoffs { get; set; } = new();
    public List<ApplicationUser> Staff { get; set; } = new();
    public List<WebsiteRequest> Requests { get; set; } = new();
    public Dictionary<string, string> RoleByUserId { get; set; } = new();
    public string CurrentUserId { get; set; } = string.Empty;
    public string Filter { get; set; } = "active";
    public int? SelectedRequestId { get; set; }
    public int PendingCount { get; set; }
    public int MineCount { get; set; }
    public int OverdueCount { get; set; }
    public List<OperationsRadarItem> Radar { get; set; } = new();
}

public class OperationsRadarItem
{
    public string Level { get; set; } = "normal";
    public string Title { get; set; } = string.Empty;
    public string Detail { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
}
