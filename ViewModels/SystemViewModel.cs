using SiteFlow.Models;
namespace SiteFlow.ViewModels;
public class SystemViewModel
{
    public int Healthy { get; set; }
    public int Warning { get; set; }
    public int Critical { get; set; }
    public int Total { get; set; }
    public List<MonitoringIncident> Incidents { get; set; } = new();
    public List<Website> Websites { get; set; } = new();
}
