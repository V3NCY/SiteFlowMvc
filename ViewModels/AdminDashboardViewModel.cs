using SiteFlow.Models;
namespace SiteFlow.ViewModels;
public class AdminDashboardViewModel
{
    public int ActiveSites { get; set; }
    public int OpenIncidents { get; set; }
    public int CriticalIncidents { get; set; }
    public int NewRequests { get; set; }
    public decimal AverageUptime { get; set; }
    public List<WebsiteRequest> LatestRequests { get; set; } = new();
    public List<WebsiteRequest> ActiveAssignedRequests { get; set; } = new();
    public List<MonitoringIncident> LatestIncidents { get; set; } = new();
    public List<TeamOrder> TeamOrders { get; set; } = new();
    public List<Website> Websites { get; set; } = new();
    public List<Website> MonitoringSites { get; set; } = new();
}
